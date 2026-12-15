// Copyright (C) Ascensio System SIA, 2009-2026
//
// This program is a free software product. You can redistribute it and/or
// modify it under the terms of the GNU Affero General Public License (AGPL)
// version 3 as published by the Free Software Foundation, together with the
// additional terms provided in the LICENSE file.
//
// This program is distributed WITHOUT ANY WARRANTY, without even the implied
// warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. For
// details, see the GNU AGPL at: https://www.gnu.org/licenses/agpl-3.0.html
//
// You can contact Ascensio System SIA by email at info@onlyoffice.com
// or by postal mail at 20A-6 Ernesta Birznieka-Upisha Street, Riga,
// LV-1050, Latvia, European Union.
//
// The interactive user interfaces in modified versions of the Program
// are required to display Appropriate Legal Notices in accordance with
// Section 5 of the GNU AGPL version 3.
//
// No trademark rights are granted under this License.
//
// All non-code elements of the Product, including illustrations,
// icon sets, and technical writing content, are licensed under the
// Creative Commons Attribution-ShareAlike 4.0 International License:
// https://creativecommons.org/licenses/by-sa/4.0/legalcode
//
// This license applies only to such non-code elements and does not
// modify or replace the licensing terms applicable to the Program's
// source code, which remains licensed under the GNU Affero General
// Public License v3.
//
// SPDX-License-Identifier: AGPL-3.0-only

namespace ASC.Files.Core.Services.DocumentBuilderService;

/// <summary>
/// Fills the fields of a form with the document builder and saves it, or submits it the way the editor submits a filled
/// form, asking the document service to sign the completed form. In a form filling room the fill is made on the caller's draft of the form,
/// which is created first when the caller names the form itself and has no draft of it yet; the form the room offers
/// stays as it was. In "My documents" and in a virtual data room the form itself is filled, as the editor fills it
/// there; in a virtual data room only by the role whose turn it is, and only the fields of that role. A form in
/// "My documents" is only saved: the editor submits none there.
/// </summary>
[Scope]
public class DocumentBuilderFormFiller(
    ILogger<DocumentBuilderFormFiller> logger,
    IDaoFactory daoFactory,
    FileSecurity fileSecurity,
    AuthContext authContext,
    EntryManager entryManager,
    LockerManager lockerManager,
    FileTrackerHelper fileTracker,
    DocumentBuilderScriptRunner scriptRunner,
    FormFieldsExtractor formFieldsExtractor,
    SavedFileAnnouncer savedFileAnnouncer,
    SocketManager socketManager,
    UserManager userManager,
    DisplayUserSettingsHelper displayUserSettingsHelper,
    IHttpClientFactory httpClientFactory,
    FilesLinkUtility filesLinkUtility,
    IDistributedLockProvider distributedLockProvider,
    IFusionCache fusionCache,
    TenantManager tenantManager,
    SetupInfo setupInfo,
    TempStream tempStream)
{
    private const string ScriptName = "FillFormFields.docbuilder";
    private const string FilledFormFileName = "filledform.pdf";
    private const string FilledPdfFileName = "filled.pdf";
    private const string FormFileName = "form.pdf";
    private const string FormsDataFileName = "formsdata.txt";

    // the values travel in an event bus message, as a script does
    private const int MaxFieldsLength = 2 * 1024 * 1024;
    private const int MaxFields = 1000;

    private static readonly TimeSpan _formsDataReadTimeout = TimeSpan.FromMinutes(1);

    private const string BuildFailureHint = "The document service could not fill the form: it may be damaged or not an ONLYOFFICE form";

    private const string ListScriptName = "ListFormFields.docbuilder";
    private const string ListFailureHint = "The document service could not open the file: it may be damaged";

    /// <summary>
    /// How long the build that lists the fields may take: the fields are listed while the request waits, so the build
    /// gets less time than a queued one.
    /// </summary>
    public static readonly TimeSpan ListFieldsTimeout = TimeSpan.FromMinutes(2);

    // the key holds the version and the modification time, so an entry is never older than the file; the duration only
    // bounds how long the field values stay in the cache
    private static readonly TimeSpan _fieldsCacheDuration = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How long a listing waits for another listing of the same file, to read its fields then: the build time of that
    /// listing, and a minute for the copy of the file to the temporary storage, which no deadline bounds. The holder of
    /// the file lock takes no lock after it.
    /// </summary>
    public static readonly TimeSpan SameFileListingWait = ListFieldsTimeout + TimeSpan.FromMinutes(1);

    // a failure that lasts is reported once in this while per portal and kind of failure, not on every listing
    private static readonly TimeSpan _fieldsWarningInterval = TimeSpan.FromMinutes(10);

    private const string SubmitSignReason = "Form submitted";

    // the default encoder escapes "&", which the script engine does not decode in a string literal
    private static readonly JsonSerializerOptions _scriptStringOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly JsonSerializerOptions _resultOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>
    /// The values serialized as the build takes them, once they have been checked.
    /// </summary>
    public static string SerializeFields(Dictionary<string, string> fields)
    {
        CheckFields(fields);

        var serialized = JsonSerializer.Serialize(fields);
        if (serialized.Length > MaxFieldsLength)
        {
            throw new ArgumentException("The field values are too long", nameof(fields));
        }

        return serialized;
    }

    private static void CheckFields(Dictionary<string, string> fields)
    {
        if (fields is not { Count: > 0 })
        {
            throw new ArgumentException("Give a value for at least one field", nameof(fields));
        }

        if (fields.Count > MaxFields)
        {
            throw new ArgumentException($"At most {MaxFields} fields can be filled at once", nameof(fields));
        }

        if (fields.Keys.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("A field key must not be empty", nameof(fields));
        }
    }

    private static Dictionary<string, string> DeserializeFields(string fields)
    {
        var values = string.IsNullOrEmpty(fields) ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(fields);
        CheckFields(values);

        return values;
    }

    /// <summary>
    /// Checks everything that can be refused without building. The web side calls it to fail fast; the worker checks
    /// again when it runs.
    /// </summary>
    public async Task ValidateAsync(int fileId, string fields, bool submit)
    {
        DeserializeFields(fields);
        await ResolveAsync(fileId, submit);
    }

    /// <summary>
    /// Fills the form with the values and saves it, or submits it. Answers with the file the values went into: the
    /// caller's draft in "In progress" or, submitted, the completed form in the room's "Done" folder; in "My documents"
    /// and in a virtual data room the form itself.
    /// </summary>
    public async Task<File<int>> FillAsync(int fileId, string fields, bool submit, string baseUri, IDictionary<string, StringValues> headers, Func<Task> heartbeat, CancellationToken cancellationToken)
    {
        DeserializeFields(fields);

        var target = await ResolveAsync(fileId, submit);
        var sign = submit ? CreateSubmitSign(baseUri) : null;

        return target.Mode == FillMode.FillingRoom
            ? await FillDraftAsync(target, fields, sign, headers, heartbeat, cancellationToken)
            : await FillInPlaceAsync(target, fields, sign, headers, heartbeat, cancellationToken);
    }

    /// <summary>
    /// Lists the fields of a PDF form as the fill takes their values, marks the ones that are the caller's, and tells
    /// the caller's roles and whether the caller can fill the form now. The form is read by the document builder while
    /// the call waits, unless the fields of the same version of the file were read a short while ago.
    /// </summary>
    public async Task<(List<string> YourRoles, bool CanFill, List<FormFieldDto> Fields)> GetFieldsAsync(int fileId, bool mine, CancellationToken cancellationToken)
    {
        if (authContext.CurrentAccount.ID == ASC.Core.Configuration.Constants.Guest.ID)
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        var fileDao = daoFactory.GetFileDao<int>();
        var folderDao = daoFactory.GetFolderDao<int>();

        var file = (await fileDao.GetFileAsync(fileId)).NotFoundIfNull("File not found");

        // first, so that a caller without the right learns nothing more about the file
        if (!await fileSecurity.CanReadAsync(file))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_ReadFile);
        }

        if (!file.IsPdf)
        {
            throw new ArgumentException("Only the fields of a PDF form can be listed", nameof(fileId));
        }

        var (roomId, _, roomType) = await folderDao.GetParentRoomInfoFromFileEntryAsync(file);
        var room = roomId == 0 ? null : await folderDao.GetFolderAsync(roomId);

        // the document service cannot open the encrypted content of a private room
        if (room != null && DocSpaceHelper.LocatedInPrivateRoom(room))
        {
            throw new InvalidOperationException("The fields of a form in a private room cannot be listed");
        }

        // the values are the content of the file as text: a caller who may not copy it, or a room with a watermark, gets
        // the fields without them, as a script is refused such a file
        var withValues = await fileSecurity.CanCopyAsync(file) && !await DocSpaceHelper.IsConversionForbiddenAsync(file, daoFactory.GetCacheFolderDao<int>());

        var roles = roomType == FolderType.VirtualDataRoom ? await fileDao.GetFormRoles(file.Id).ToListAsync(cancellationToken) : null;
        var ownRoles = roles != null ? DecideOwnRoles(roles, authContext.CurrentAccount.ID) : null;

        var list = await GetFieldListAsync(file, cancellationToken);
        var target = await TryResolveAsync(file, new FormPlace(roomId, roomType, room, roles));

        var fields = new List<FormFieldDto>();
        foreach (var entry in list.Fields ?? [])
        {
            var field = entry.Map();
            field.Fillable = IsFillable(field.Type, entry.ReadOnly, field.Key);
            field.Mine = IsMine(field.Role, ownRoles, target?.RoleName);

            if (!withValues)
            {
                field.Value = null;
            }

            if (!mine || field.Mine)
            {
                fields.Add(field);
            }
        }

        return (ownRoles?.Order(StringComparer.Ordinal).ToList(), target != null && !(list.PlainPdf && target.RoleName != null), fields);
    }

    /// <summary>
    /// The roles assigned to the user in a form of a virtual data room, or null when the form has no roles assigned
    /// and every field is the user's.
    /// </summary>
    public static IReadOnlySet<string> DecideOwnRoles(IReadOnlyCollection<FormRole> roles, Guid userId)
    {
        if (roles is not { Count: > 0 })
        {
            return null;
        }

        return roles.Where(r => r.UserId == userId).Select(r => r.RoleName).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// A field is the caller's when the form has no roles assigned, or when it belongs to a role of the caller; a field
    /// of no role is then nobody's, as the fill of a role leaves it alone.
    /// </summary>
    public static bool IsOwn(string fieldRole, IReadOnlySet<string> ownRoles)
    {
        return ownRoles == null || (fieldRole != null && ownRoles.Contains(fieldRole));
    }

    /// <summary>
    /// The kind of a field from the form type the document builder reports.
    /// </summary>
    public static FormFieldType ToFieldType(string builderType)
    {
        return builderType switch
        {
            "textForm" => FormFieldType.Text,
            "complexForm" => FormFieldType.Complex,
            "checkBoxForm" => FormFieldType.CheckBox,
            "radioButtonForm" => FormFieldType.RadioButton,
            "comboBoxForm" => FormFieldType.ComboBox,
            "dropDownForm" => FormFieldType.DropDown,
            "dateForm" => FormFieldType.Date,
            "pictureForm" => FormFieldType.Picture,
            "signatureForm" => FormFieldType.Signature,
            _ => FormFieldType.Other
        };
    }

    /// <summary>
    /// The kinds the fill script sets; it reports a picture, a signature and an unknown kind back instead.
    /// </summary>
    public static bool IsFillable(FormFieldType type)
    {
        return type is FormFieldType.Text or FormFieldType.Complex or FormFieldType.CheckBox or FormFieldType.RadioButton
            or FormFieldType.ComboBox or FormFieldType.DropDown or FormFieldType.Date;
    }

    /// <summary>
    /// Whether a fill can set the field: a kind the fill script sets, not marked read-only, and with a key the fill
    /// takes.
    /// </summary>
    public static bool IsFillable(FormFieldType type, bool readOnly, string key)
    {
        return !readOnly && IsFillable(type) && !string.IsNullOrWhiteSpace(key);
    }

    /// <summary>
    /// A field is the caller's to fill. While a role of the caller has the turn in a virtual data room, the fields of
    /// that role only, as the fill takes no other; otherwise the fields of any role of the caller.
    /// </summary>
    public static bool IsMine(string fieldRole, IReadOnlySet<string> ownRoles, string turnRole)
    {
        return turnRole != null
            ? string.Equals(fieldRole, turnRole, StringComparison.Ordinal)
            : IsOwn(fieldRole, ownRoles);
    }

    // the checks a save makes before it is queued, so the answer matches what the fill call does now
    private async Task<FormTarget> TryResolveAsync(File<int> file, FormPlace place)
    {
        try
        {
            return await ResolveAsync(file, false, place);
        }
        catch (Exception e) when (e is SecurityException or InvalidOperationException or ArgumentException or ItemNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// The fields of the file as the listing script reads them, kept for a while by the version of the file. A listing
    /// that does not find them takes a lock per user, so that one user runs one listing at a time, and inside it a lock
    /// per file, so that the members who list one form wait for one build and read its fields. The file lock is only
    /// ever taken while the user lock is held, never the other way round.
    /// </summary>
    private async Task<FormFieldList> GetFieldListAsync(File<int> file, CancellationToken cancellationToken)
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        var key = GetFieldsCacheKey(tenantId, file.Id, file.Version, file.ModifiedOn);

        var cached = await fusionCache.TryGetAsync<FormFieldList>(key, token: cancellationToken);
        if (cached.HasValue)
        {
            return cached.Value;
        }

        await using var userLock = await FormOperationLock.AcquireAsync(distributedLockProvider, logger, GetFieldsLockKey(tenantId, authContext.CurrentAccount.ID),
            "Another listing of form fields of yours is still running: try again later", cancellationToken: cancellationToken);
        await using var fileLock = await FormOperationLock.AcquireAsync(distributedLockProvider, logger, GetFieldsFileLockKey(tenantId, file.Id),
            "Another listing of the fields of this form is still running: try again later", SameFileListingWait, cancellationToken);

        // a listing of the same version that ran while this one waited
        cached = await fusionCache.TryGetAsync<FormFieldList>(key, token: cancellationToken);
        if (cached.HasValue)
        {
            return cached.Value;
        }

        var list = await ReadFieldsAsync(file, cancellationToken);
        await fusionCache.SetAsync(key, list, _fieldsCacheDuration, token: cancellationToken);

        return list;
    }

    /// <summary>
    /// The key of the fields of one version of a file. The modification time is part of it, since a version can be
    /// replaced in place.
    /// </summary>
    public static string GetFieldsCacheKey(int tenantId, int fileId, int version, DateTime modifiedOn)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{tenantId}formfields{fileId}-{version}-{modifiedOn.Ticks}");
    }

    public static string GetFieldsLockKey(int tenantId, Guid userId)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{tenantId}formfields{userId}");
    }

    public static string GetFieldsFileLockKey(int tenantId, int fileId)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{tenantId}formfieldsfile{fileId}");
    }

    /// <summary>
    /// The mark that keeps a failed listing from being logged again for a while. A failure of the document service (it
    /// fails, is unreachable or answers too late) has one mark per portal; an answer that does not read as the fields
    /// has one per file, so that it hides neither a failure of the service nor the answer for another file.
    /// </summary>
    public static string GetFieldsWarningCacheKey(int tenantId, int fileId, Exception failure)
    {
        return failure is JsonException or InvalidOperationException
            ? string.Create(CultureInfo.InvariantCulture, $"{tenantId}formfieldswarned{fileId}")
            : string.Create(CultureInfo.InvariantCulture, $"{tenantId}formfieldswarned");
    }

    /// <summary>
    /// Whether a lasting failure is to be logged now: true the first time, then false until <paramref name="interval"/>
    /// has passed since the mark was set. Two callers that look at once may both get true.
    /// </summary>
    public static async Task<bool> TakeWarningTurnAsync(IFusionCache cache, string key, TimeSpan interval)
    {
        if ((await cache.TryGetAsync<bool>(key)).HasValue)
        {
            return false;
        }

        await cache.SetAsync(key, true, interval);

        return true;
    }

    private async Task<FormFieldList> ReadFieldsAsync(File<int> file, CancellationToken cancellationToken)
    {
        try
        {
            var json = await formFieldsExtractor.ReadFileAsync(file, ListScriptName, ListFieldsTimeout, cancellationToken);

            return JsonSerializer.Deserialize<FormFieldList>(json, _resultOptions)
                ?? throw new InvalidOperationException("The document service returned no fields of the form");
        }
        catch (Exception ex) when (FormFieldsExtractor.IsFileError(ex))
        {
            throw new ArgumentException(ex.Message + ". " + ListFailureHint, nameof(file), ex);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // a timeout, an unreachable service or an answer that does not read says nothing about the caller's file
            if (await IsFieldsWarningDueAsync(file.Id, ex))
            {
                logger.WarnFieldsNotListed(ex, file.Id);
            }

            throw new CustomHttpException(HttpStatusCode.BadGateway, ex is TimeoutException
                ? $"The document service did not read the form within {ListFieldsTimeout.TotalMinutes.ToString(CultureInfo.InvariantCulture)} minutes"
                : "The document service could not read the form: try again later");
        }
    }

    // a cache that cannot be reached must not replace the failure being reported, so it lets the warning through
    private async Task<bool> IsFieldsWarningDueAsync(int fileId, Exception failure)
    {
        try
        {
            return await TakeWarningTurnAsync(fusionCache, GetFieldsWarningCacheKey(tenantManager.GetCurrentTenantId(), fileId, failure), _fieldsWarningInterval);
        }
        catch (Exception)
        {
            return true;
        }
    }

    /// <summary>
    /// The texts of the signature the build asks the document service for on a submitted form. The location is the
    /// portal's host.
    /// </summary>
    public static BuilderSign CreateSubmitSign(string baseUri)
    {
        var location = Uri.TryCreate(baseUri, UriKind.Absolute, out var uri) ? uri.Host : null;

        return new BuilderSign { Reason = SubmitSignReason, Location = location };
    }

    /// <summary>
    /// The editor submits no form in "My documents": a form there can only be filled and saved.
    /// </summary>
    public static void CheckSubmittable(FolderType roomType, bool submit)
    {
        if (submit && roomType == FolderType.USER)
        {
            throw new ArgumentException("A form in \"My documents\" cannot be submitted: fill it without submitting", "submit");
        }
    }

    private async Task<File<int>> FillDraftAsync(FormTarget target, string fields, BuilderSign sign, IDictionary<string, StringValues> headers, Func<Task> heartbeat, CancellationToken cancellationToken)
    {
        var submit = sign != null;
        var userName = await GetUserNameAsync();
        var (draft, created) = target.Draft != null ? (target.Draft, false) : await GetDraftAsync(target);

        File<int> result;
        try
        {
            // the draft as stored, as the check before the save reads it again: a draft just created holds the time of
            // its save more precisely than the database keeps it
            draft = (await daoFactory.GetFileDao<int>().GetFileAsync(draft.Id)).NotFoundIfNull("File not found");

            await CheckNotEditedAsync(draft);

            var (formUrl, formsDataUrl) = await BuildAsync(draft, fields, null, false, submit, sign, heartbeat, cancellationToken);

            await using (await LockAndRecheckAsync(draft, target, submit))
            {
                result = submit
                    ? await entryManager.SaveEditingAsync(
                        draft.Id,
                        "pdf",
                        formUrl,
                        null,
                        FilesCommonResource.CommentSubmitFillForm,
                        checkRight: false,
                        forceSave: ForcesaveType.UserSubmit,
                        keepLink: true,
                        formsDataUrl: formsDataUrl)
                    : await entryManager.SaveEditingAsync(draft.Id, "pdf", formUrl, null, FilesCommonResource.CommentEdit, checkRight: false, keepLink: true);
            }
        }
        catch (Exception) when (created)
        {
            // a draft this call made and could not fill would be left in "In progress" with nothing in it
            await DeleteDraftAsync(draft, target.Form, target.Room.Id);
            throw;
        }

        logger.InformationFormFilled(target.Form.Id, result.Id, submit);

        if (!submit)
        {
            // the draft stays in "In progress", for the owner to go on with in the editor or to submit later
            await AnnounceUpdateAsync(result);
            await savedFileAnnouncer.AnnounceAsync(result, false, false, userName, headers);

            return result;
        }

        // the editor drops the draft when its session closes after the submission; no session ends here
        await DeleteDraftAsync(draft, target.Form);

        // a draft is always a copy of a form of the room
        await savedFileAnnouncer.AnnounceAsync(result, true, true, userName, headers);

        return result;
    }

    /// <summary>
    /// Fills the form itself and saves or submits it, as the editor does in "My documents" and in a virtual data room.
    /// Only the submission that completes the form is signed: a role that passes the turn on leaves it unsigned.
    /// </summary>
    private async Task<File<int>> FillInPlaceAsync(FormTarget target, string fields, BuilderSign sign, IDictionary<string, StringValues> headers, Func<Task> heartbeat, CancellationToken cancellationToken)
    {
        var submit = sign != null;
        var form = target.Form;
        var userName = await GetUserNameAsync();

        await CheckNotEditedAsync(form);

        var (formUrl, formsDataUrl) = await BuildAsync(form, fields, target.RoleName, target.RoleFilled, submit, target.Completes ? sign : null, heartbeat, cancellationToken);

        File<int> saved = null;
        File<int> submitted = null;
        await using (var fresh = await LockAndRecheckAsync(form, target, submit))
        {
            // a submission in a virtual data room that does not complete the form saves no content: it only records the
            // role as submitted, or nothing without roles. The editor keeps the values through its own save first
            if (!submit || !fresh.Target.Completes)
            {
                saved = await entryManager.SaveEditingAsync(form.Id, "pdf", formUrl, null, FilesCommonResource.CommentEdit, checkRight: false);
            }

            if (submit)
            {
                submitted = await entryManager.SaveEditingAsync(
                    form.Id,
                    "pdf",
                    formUrl,
                    null,
                    FilesCommonResource.CommentSubmitFillForm,
                    checkRight: false,
                    forceSave: ForcesaveType.UserSubmit,
                    formsDataUrl: formsDataUrl,
                    submissionClaim: fresh.SubmissionLocked ? new FormSubmissionClaim(fresh.Target.RoleName, fresh.Target.RoleFilled, fresh.Target.Completes) : null);
            }
        }

        var result = submitted ?? saved;
        logger.InformationFormFilled(form.Id, result.Id, submit);

        await AnnounceUpdateAsync(result);

        // the submission of the form itself writes no FormSubmit record: it has no original form, and the records of a
        // virtual data room come from the submission itself
        if (saved != null)
        {
            await savedFileAnnouncer.AnnounceAsync(saved, false, false, userName, headers);
        }

        if (submitted != null)
        {
            await savedFileAnnouncer.AnnounceAsync(submitted, true, false, userName, headers);
        }

        return result;
    }

    /// <summary>
    /// The build reads the file and takes long. Before the save, under a lock per file that keeps two fills apart, the
    /// file is resolved again: a save meanwhile (see <see cref="FormFileStamp"/>), a turn of the roles that moved, a
    /// stop, a lock or an editor session refuses the fill instead of overwriting what happened during the build. A
    /// submission in a virtual data room also takes the submission lock of the form after the fill lock, so that no
    /// submission from the editor moves the turn between this check and the fill's own submission. Answers with the
    /// locks and the fresh target. <paramref name="source"/> is the file as stored when the build read it;
    /// <paramref name="built"/> is the target the build was made for, including the original form for a draft.
    /// </summary>
    private async Task<RecheckedTarget> LockAndRecheckAsync(File<int> source, FormTarget built, bool submit)
    {
        var handle = await FormOperationLock.AcquireAsync(distributedLockProvider, logger, GetFillLockKey(source.Id));
        FormOperationLock submission = null;
        try
        {
            if (submit && built.Mode == FillMode.VirtualDataRoom)
            {
                submission = await FormOperationLock.AcquireAsync(distributedLockProvider, logger, FormRoleQueue.GetSubmissionLockKey(source.Id));
            }

            var fresh = await ResolveAsync(source.Id, submit);
            var current = fresh.Draft ?? fresh.Form;

            CheckSameLocation(built.Mode, built.Room?.Id, built.Form.Id, fresh.Mode, fresh.Room?.Id, fresh.Form.Id);
            CheckUnchanged(FormFileStamp.Of(source), FormFileStamp.Of(current), built.RoleName, fresh.RoleName, built.RoleFilled, fresh.RoleFilled, built.Completes, fresh.Completes);
            await CheckNotEditedAsync(current);

            return new RecheckedTarget(fresh, submission != null, ReleaseLocksAsync);
        }
        catch
        {
            await ReleaseLocksAsync();
            throw;
        }

        async ValueTask ReleaseLocksAsync()
        {
            if (submission != null)
            {
                await submission.DisposeAsync();
            }

            await handle.DisposeAsync();
        }
    }

    public static string GetFillLockKey(int fileId) => fileId + "_fill";

    /// <summary>
    /// Refuses a fill whose form now resolves to another kind of place, another room or another original form than
    /// the one the build was made for: the form was moved, or its draft was relinked, while it was built.
    /// </summary>
    internal static void CheckSameLocation(FillMode builtMode, int? builtRoomId, int builtFormId, FillMode currentMode, int? currentRoomId, int currentFormId)
    {
        if (builtMode != currentMode || builtRoomId != currentRoomId || builtFormId != currentFormId)
        {
            throw new InvalidOperationException("The location or source of the form changed while it was being filled: fill it again");
        }
    }

    /// <summary>
    /// Whether a fill whose build failed deletes the draft it created: only while the draft is still linked to the form,
    /// unchanged since it was created and in the room the build was made for.
    /// </summary>
    internal static bool ShouldDiscardFailedDraft(bool linked, FormFileStamp created, FormFileStamp current, int? currentRoomId, int builtRoomId)
    {
        return linked && current != null && created == current && currentRoomId == builtRoomId;
    }

    /// <summary>
    /// The error a fill operation reports to its caller: a lock that was not acquired is reported as a busy form,
    /// without the internal lock key its message carries.
    /// </summary>
    public static string GetFillErrorMessage(Exception e)
    {
        return e is DistributedLockException ? "The form is busy: try again later" : e.Message;
    }

    /// <summary>
    /// Refuses a fill whose file was saved (as a new version or over the same one), or renamed during the build, whose
    /// role is no longer the one to fill, whose submission now fills its role or no longer does (the build marked the
    /// role filled only for the last user of it), or whose submission now completes the form or no longer does: the
    /// build signed only a completing one.
    /// </summary>
    public static void CheckUnchanged(FormFileStamp built, FormFileStamp current, string builtRole, string currentRole, bool builtRoleFilled, bool currentRoleFilled, bool builtCompletes, bool currentCompletes)
    {
        if (built != current)
        {
            throw new InvalidOperationException("The form was changed while it was being filled: fill it again");
        }

        if (!string.Equals(builtRole, currentRole, StringComparison.Ordinal) || builtRoleFilled != currentRoleFilled || builtCompletes != currentCompletes)
        {
            throw new InvalidOperationException("The turn of the roles changed while the form was being filled: fill it again");
        }
    }

    /// <summary>
    /// A text as the script reads it, made of character codes: a quote or a backslash written into the script text
    /// would end the literal or fail the build.
    /// </summary>
    public static string ToScriptString(string value)
    {
        return value == null
            ? "null"
            : "String.fromCharCode(" + string.Join(",", value.Select(c => ((int)c).ToString(CultureInfo.InvariantCulture))) + ")";
    }

    /// <summary>
    /// Runs the fill script over the file and checks what it reports. The script saves an ONLYOFFICE form as a PDF form,
    /// a submitted one with roles marked filled (every role when the submission completes the form, otherwise the role
    /// that submits once <paramref name="roleFilled"/>: no other user of that role is left to submit), and a plain PDF
    /// as a PDF. Answers with the filled form and its field data.
    /// </summary>
    private async Task<(string FormUrl, string FormsDataUrl)> BuildAsync(File<int> source, string fields, string roleName, bool roleFilled, bool submit, BuilderSign sign, Func<Task> heartbeat, CancellationToken cancellationToken)
    {
        var template = await DocumentBuilderScriptHelper.ReadTemplateFromEmbeddedResource(ScriptName)
            ?? throw new InvalidOperationException($"{ScriptName} template not found");

        var sourceUrl = await scriptRunner.GetBuilderUrlAsync(daoFactory.GetFileDao<int>(), source);
        // only the submission that completes the form is signed
        var script = CreateFillScript(template, sourceUrl, roleName, roleFilled, submit, sign != null);

        // the document service signs only a build that saves one PDF and nothing else (10.0.5 refuses a signed build of
        // several files with error -7), so the field data are read from an unsigned build and a second one signs the form
        var urls = await scriptRunner.BuildAsync(script, fields, heartbeat, cancellationToken, BuildFailureHint);

        if (!urls.TryGetValue(FormsDataFileName, out var formsDataUrl))
        {
            throw new InvalidOperationException("The document service did not return the filled form");
        }

        var result = await ReadJsonAsync<FillResult>(formsDataUrl, cancellationToken);
        CheckFilled(result, submit);

        if (!urls.TryGetValue(GetFilledFileName(result.PlainPdf), out var formUrl))
        {
            throw new InvalidOperationException("The document service did not return the filled form");
        }

        await heartbeat();

        if (sign != null)
        {
            formUrl = await SignAsync(formUrl, GetSaveFormat(result.PlainPdf), sign, heartbeat, cancellationToken);
        }

        return (formUrl, formsDataUrl);
    }

    /// <summary>
    /// The fill script of one build: the template with the address of the form, the role that fills it, whether its
    /// submission fills that role and whether it completes the form.
    /// </summary>
    public static string CreateFillScript(string template, string sourceUrl, string roleName, bool roleFilled, bool submit, bool completes)
    {
        return template
            .Replace("${sourceFileUrl}", JsonSerializer.Serialize(sourceUrl, _scriptStringOptions))
            .Replace("${roleName}", ToScriptString(roleName))
            .Replace("${roleFilled}", roleFilled ? "true" : "false")
            .Replace("${submit}", submit ? "true" : "false")
            .Replace("${completes}", completes ? "true" : "false");
    }

    /// <summary>
    /// The script of the signing build: the filled form opened and saved again in <paramref name="format"/>, as the only
    /// file of the build.
    /// </summary>
    public static string CreateResaveScript(string sourceUrl, string format)
    {
        return "builder.OpenFile(" + JsonSerializer.Serialize(sourceUrl, _scriptStringOptions) + ");\n" +
               "builder.SaveFile(\"" + format + "\", \"" + FormFileName + "\");\n" +
               "builder.CloseFile();\n";
    }

    /// <summary>
    /// The file of the fill build that holds the filled form. The script saves both: a plain PDF keeps its fields only
    /// in the PDF it saves, and an ONLYOFFICE form only in the PDF form it saves.
    /// </summary>
    public static string GetFilledFileName(bool plainPdf) => plainPdf ? FilledPdfFileName : FilledFormFileName;

    /// <summary>
    /// The builder format a filled form is saved in again: "form" keeps the fields and roles of an ONLYOFFICE form, which
    /// "pdf" turns into a plain PDF, and "pdf" keeps the fields of a plain PDF, which "form" drops.
    /// </summary>
    public static string GetSaveFormat(bool plainPdf) => plainPdf ? "pdf" : "form";

    /// <summary>
    /// Has the document service sign the filled form: the form goes through the builder again, saved as the only file
    /// of the build, in <paramref name="format"/>. Answers with the signed form.
    /// </summary>
    private async Task<string> SignAsync(string formUrl, string format, BuilderSign sign, Func<Task> heartbeat, CancellationToken cancellationToken)
    {
        var sourceUrl = await RepublishAsync(formUrl, ".pdf", cancellationToken);

        var urls = await scriptRunner.BuildAsync(CreateResaveScript(sourceUrl, format), null, heartbeat, cancellationToken, BuildFailureHint, sign);

        await heartbeat();

        return urls.TryGetValue(FormFileName, out var signedUrl)
            ? signedUrl
            : throw new InvalidOperationException("The document service did not return the signed form");
    }

    /// <summary>
    /// Copies a result of the document service to the portal temporary storage and answers with the address the
    /// document service fetches it from. The service gives out its results at the address the portal called it by,
    /// which it may not reach itself: from inside its container, "localhost" is not the service.
    /// </summary>
    private async Task<string> RepublishAsync(string url, string extension, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_formsDataReadTimeout);

        // the filled form is saved as a file of the portal, so it cannot be larger than a file the portal takes
        var limit = (await tenantManager.GetCurrentTenantQuotaAsync())?.MaxFileSize ?? setupInfo.AvailableFileSize;

        var httpClient = httpClientFactory.CreateClient(GetHttpClientName(await filesLinkUtility.GetDocServiceSslVerificationAsync()));
        using var response = await httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        response.EnsureSuccessStatusCode();

        await using var copy = tempStream.Create();
        await DocumentBuilderScriptHelper.CopyLimitedAsync(response, copy, limit, "The filled form the document service returned is too large", deadline.Token);
        copy.Position = 0;

        return await scriptRunner.GetBuilderUrlAsync(copy, extension);
    }

    // a form or a draft open in the editor would be submitted under the hands of whoever fills it there
    private async Task CheckNotEditedAsync(File<int> file)
    {
        if (await fileTracker.IsEditingAsync(file.Id, false))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_UpdateEditingFile);
        }
    }

    /// <summary>
    /// What the fill works on, by where the form lies. Refuses what the editor refuses to fill.
    /// </summary>
    private async Task<FormTarget> ResolveAsync(int fileId, bool submit)
    {
        if (authContext.CurrentAccount.ID == ASC.Core.Configuration.Constants.Guest.ID)
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        var file = (await daoFactory.GetFileDao<int>().GetFileAsync(fileId)).NotFoundIfNull("File not found");

        return await ResolveAsync(file, submit, null);
    }

    /// <summary>
    /// <see cref="ResolveAsync(int, bool)"/> for a file already read; <paramref name="place"/>, when given, is where
    /// the caller has found it, so that it is not read again.
    /// </summary>
    private async Task<FormTarget> ResolveAsync(File<int> file, bool submit, FormPlace place)
    {
        // first, so that a caller without the right learns nothing more about the file
        if (!await CanFillAsync(file))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        if (!file.IsPdf)
        {
            throw new ArgumentException("Only a PDF form can be filled", "fileId");
        }

        if (file.RootFolderType == FolderType.TRASH)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_ViewTrashItem);
        }

        int roomId;
        FolderType roomType;
        if (place != null)
        {
            (roomId, roomType) = (place.RoomId, place.RoomType);
        }
        else
        {
            (roomId, _, roomType) = await daoFactory.GetFolderDao<int>().GetParentRoomInfoFromFileEntryAsync(file);
        }

        CheckSubmittable(roomType, submit);

        return roomType switch
        {
            FolderType.FillingFormsRoom => await ResolveFillingRoomAsync(file, await GetRoomAsync(roomId, place?.Room)),
            FolderType.VirtualDataRoom => await ResolveVirtualDataRoomAsync(file, await GetRoomAsync(roomId, place?.Room), place?.Roles),
            FolderType.USER => await ResolvePersonalAsync(file),
            // the right to fill forms is given in these places only, so a form anywhere else is refused as without it
            _ => throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException)
        };
    }

    // the editor lets the owner of a form in "My documents" fill it as well as edit it
    private async Task<bool> CanFillAsync(File<int> file)
    {
        if (await fileSecurity.CanFillFormsAsync(file))
        {
            return true;
        }

        return file.RootFolderType == FolderType.USER && file.CreateBy == authContext.CurrentAccount.ID && await fileSecurity.CanEditAsync(file);
    }

    private async Task<Folder<int>> GetRoomAsync(int roomId, Folder<int> known)
    {
        var room = known ?? (await daoFactory.GetFolderDao<int>().GetFolderAsync(roomId)).NotFoundIfNull("Folder not found");

        // the document service cannot open the encrypted content of a private room
        if (DocSpaceHelper.LocatedInPrivateRoom(room))
        {
            throw new InvalidOperationException("A form in a private room cannot be filled this way");
        }

        return room;
    }

    private async Task<FormTarget> ResolveFillingRoomAsync(File<int> file, Folder<int> room)
    {
        var parent = (await daoFactory.GetFolderDao<int>().GetFolderAsync(file.ParentId)).NotFoundIfNull("Folder not found");

        switch (parent.FolderType)
        {
            case FolderType.FormFillingFolderDone:
                throw new ArgumentException("The form has been submitted already: fill the form the room offers", "fileId");

            case FolderType.FormFillingFolderInProgress:
                return new FormTarget(FillMode.FillingRoom, await ResolveDraftOwnerAsync(file), file, room);

            default:
                await CheckFillingStartedAsync(file);

                // the editor fills no form while it is being edited, unless the caller already has a draft of it
                if (await daoFactory.GetLinkDao<int>().GetLinkedAsync(file.Id) == 0 && await fileTracker.IsEditingAsync(file.Id, false))
                {
                    throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_UpdateEditingFile);
                }

                return new FormTarget(FillMode.FillingRoom, file, null, room);
        }
    }

    // the editor fills a form in "My documents" in the file itself, by its owner or by whoever may fill it
    private async Task<FormTarget> ResolvePersonalAsync(File<int> file)
    {
        await CheckFillableInPlaceAsync(file);

        return new FormTarget(FillMode.Personal, file, null, null);
    }

    /// <summary>
    /// A form of a virtual data room is filled in the file itself. Once roles are assigned, only a member with a role
    /// whose turn it is fills it, as the editor lets them; without roles, whoever may fill it.
    /// </summary>
    private async Task<FormTarget> ResolveVirtualDataRoomAsync(File<int> file, Folder<int> room, List<FormRole> knownRoles)
    {
        await CheckFillableInPlaceAsync(file);

        var fileDao = daoFactory.GetFileDao<int>();
        var roles = knownRoles ?? await fileDao.GetFormRoles(file.Id).ToListAsync();

        var properties = await fileDao.GetProperties(file.Id);
        var decision = FormRoleQueue.Decide(roles, authContext.CurrentAccount.ID, properties?.FormFilling?.FillingStopedDate);

        return decision.Refusal switch
        {
            RoleTurnRefusal.Stopped => throw new InvalidOperationException("Filling of the form has been stopped"),
            RoleTurnRefusal.Completed => throw new ArgumentException("The form has been filled out already", "fileId"),
            RoleTurnRefusal.NotYourTurn => throw new SecurityException("It is not the turn of a role of yours to fill the form"),
            _ => new FormTarget(FillMode.VirtualDataRoom, file, null, room, decision.RoleName, decision.RoleFilled, decision.Completes)
        };
    }

    private async Task CheckFillableInPlaceAsync(File<int> file)
    {
        if (file.IsCompletedForm)
        {
            throw new ArgumentException("The form has been filled out already", "fileId");
        }

        if (await lockerManager.FileLockedForMeAsync(file.Id))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_LockedFile);
        }

        await CheckNotEditedAsync(file);
    }

    /// <summary>
    /// The form a draft in "In progress" was made from, when the draft is the caller's own and still fits the form.
    /// </summary>
    private async Task<File<int>> ResolveDraftOwnerAsync(File<int> draft)
    {
        var fileDao = daoFactory.GetFileDao<int>();

        var sourceId = await daoFactory.GetLinkDao<int>().GetSourceAsync(draft.Id);
        if (sourceId == 0 || draft.CreateBy != authContext.CurrentAccount.ID)
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        if (await lockerManager.FileLockedForMeAsync(draft.Id))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_LockedFile);
        }

        var form = (await fileDao.GetFileAsync(sourceId)).NotFoundIfNull("File not found");
        await CheckFillingStartedAsync(form);

        if (IsObsolete(await fileDao.GetProperties(draft.Id), form))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_FillFormDraftObsolete);
        }

        return form;
    }

    private async Task CheckFillingStartedAsync(File<int> form)
    {
        var properties = await daoFactory.GetFileDao<int>().GetProperties(form.Id);
        if (properties?.FormFilling?.StartFilling != true)
        {
            throw new InvalidOperationException("Filling of the form has not been started");
        }
    }

    // a draft of an earlier version of the form cannot be submitted
    private static bool IsObsolete(EntryProperties<int> draftProperties, File<int> form)
    {
        var version = draftProperties?.FormFilling?.OriginalFormVersion ?? 0;

        return version != 0 && version != form.Version;
    }

    /// <summary>
    /// The caller's draft of the form, created when there is none; a draft of an earlier version of the form is
    /// unlinked and left where it is, as the editor leaves it.
    /// </summary>
    private async Task<(File<int> Draft, bool Created)> GetDraftAsync(FormTarget target)
    {
        var fileDao = daoFactory.GetFileDao<int>();
        var linkDao = daoFactory.GetLinkDao<int>();

        var linkedId = await linkDao.GetLinkedAsync(target.Form.Id);
        if (linkedId != 0 && IsObsolete(await fileDao.GetProperties(linkedId), target.Form))
        {
            await linkDao.DeleteLinkAsync(target.Form.Id);
        }

        var (draft, folderIfNew) = await entryManager.GetFillFormDraftAsync(target.Form, target.Room.Id);

        return (draft, folderIfNew != null);
    }

    // reads a text file the builder saved, which holds one JSON object
    private async Task<TResult> ReadJsonAsync<TResult>(string url, CancellationToken cancellationToken) where TResult : class
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_formsDataReadTimeout);

        var text = await formFieldsExtractor.ReadResultAsync(url, deadline.Token);

        return JsonSerializer.Deserialize<TResult>(text, _resultOptions)
            ?? throw new InvalidOperationException("The document service returned no field data");
    }

    /// <summary>
    /// Refuses a fill the editor would not submit, or one that would drop a value without a word. A fill that is only
    /// saved may leave required fields empty, as the editor saves them.
    /// </summary>
    public static void CheckFilled(FillResult result, bool submit)
    {
        if (result.Unknown is { Count: > 0 })
        {
            throw new ArgumentException($"The form has no field with the key {Quote(result.Unknown)}", "fields");
        }

        if (result.RolesUnsupported)
        {
            throw new InvalidOperationException("The document service cannot tell which fields belong to a role, so the form cannot be filled by a role this way");
        }

        if (result.Foreign is { Count: > 0 })
        {
            throw new ArgumentException($"The fields of another role cannot be filled: {Quote(result.Foreign)}", "fields");
        }

        if (result.Unsupported is { Count: > 0 })
        {
            throw new ArgumentException($"A picture, a signature, a button or a read-only field cannot be filled this way: {Quote(result.Unsupported)}", "fields");
        }

        if (result.Unmatched is { Count: > 0 })
        {
            throw new ArgumentException($"No radio button of {Quote(result.Unmatched)} has the choice given", "fields");
        }

        if (result.Invalid is { Count: > 0 })
        {
            throw new ArgumentException($"A value does not fit its field: {Quote(result.Invalid)}. A check box takes true or false, a list one of its items, a date a valid date, a text no more characters than its limit, a field of several parts one text per part joined by dots", "fields");
        }

        if (submit && result.Missing is { Count: > 0 })
        {
            throw new ArgumentException($"Required fields are left empty: {Quote(result.Missing)}", "fields");
        }

        static string Quote(IEnumerable<string> keys) => string.Join(", ", keys.Select(key => $"\"{key}\""));
    }

    private async Task DeleteDraftAsync(File<int> draft, File<int> form, int? failedBuildRoomId = null)
    {
        try
        {
            // the owner may have opened the draft in the editor since; the editor deletes it when its session closes
            if (await fileTracker.IsEditingAsync(draft.Id, false))
            {
                return;
            }

            var linkDao = daoFactory.GetLinkDao<int>();
            var linked = await linkDao.GetLinkedAsync(form.Id) == draft.Id;
            if (failedBuildRoomId.HasValue)
            {
                // A failed build may have discovered that its draft was moved, replaced or relinked.
                // Only discard the unchanged draft that this request created.
                var current = linked ? await daoFactory.GetFileDao<int>().GetFileAsync(draft.Id) : null;
                int? currentRoomId = current == null ? null : (await daoFactory.GetFolderDao<int>().GetParentRoomInfoFromFileEntryAsync(current)).RoomId;
                if (!ShouldDiscardFailedDraft(linked, FormFileStamp.Of(draft), current == null ? null : FormFileStamp.Of(current), currentRoomId, failedBuildRoomId.Value))
                {
                    return;
                }
            }

            var unlinked = false;
            if (linked)
            {
                await linkDao.DeleteLinkAsync(form.Id);
                unlinked = true;
            }

            await entryManager.DeleteFillFormDraftAsync(draft);

            if (unlinked)
            {
                // creating the draft announced the link; clients that show the form read it again
                await socketManager.UpdateFileAsync(form);
            }
        }
        catch (Exception e)
        {
            // what the call did or refused stands; the draft stays in "In progress", where its owner can delete it
            logger.WarnDraftNotDeleted(e, draft.Id);
        }
    }

    private async Task<string> GetUserNameAsync()
    {
        var user = await userManager.GetUsersAsync(authContext.CurrentAccount.ID);

        return user.DisplayUserName(false, displayUserSettingsHelper);
    }

    // no editor session tells the clients that show the file
    private async Task AnnounceUpdateAsync(File<int> file)
    {
        try
        {
            await socketManager.UpdateFileAsync(file);
        }
        catch (Exception e)
        {
            logger.WarnFormUpdateNotSent(e, file.Id);
        }
    }

    public enum FillMode
    {
        FillingRoom,
        Personal,
        VirtualDataRoom
    }

    // where a file lies, as a caller has read it already: its room and, in a virtual data room, the roles of the form
    private sealed record FormPlace(int RoomId, FolderType RoomType, Folder<int> Room, List<FormRole> Roles);

    private sealed record FormTarget(FillMode Mode, File<int> Form, File<int> Draft, Folder<int> Room, string RoleName = null, bool RoleFilled = false, bool Completes = false);

    // the locks of a fill that passed its check before the save: the fill lock, and the submission lock of a submission
    // in a virtual data room, released in the opposite order
    private sealed record RecheckedTarget(FormTarget Target, bool SubmissionLocked, Func<ValueTask> ReleaseLocks) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ReleaseLocks();
    }
}

/// <summary>
/// What a fill compares to tell that the file was not changed while it was built: the version number, the modification
/// time, which a save and a rename set, the parent folder, and the size, since a save can replace a version under the same number and
/// MySQL keeps the time as a <c>datetime</c> of whole seconds (<c>DbFile</c>).
/// </summary>
public sealed record FormFileStamp(int Version, DateTime ModifiedOn, long ContentLength, int ParentId)
{
    public static FormFileStamp Of(File<int> file) => new(file.Version, file.ModifiedOn, file.ContentLength, file.ParentId);
}

/// <summary>
/// What the fill script reports back besides the field data: the keys it could not use and the required fields left
/// empty.
/// </summary>
public sealed class FillResult
{
    public List<string> Unknown { get; init; }
    public List<string> Unsupported { get; init; }
    public List<string> Unmatched { get; init; }
    public List<string> Missing { get; init; }

    /// <summary>The keys given for fields of another role than the one filling the form.</summary>
    public List<string> Foreign { get; init; }

    /// <summary>The form is filled by a role, and the document service tells no field's role.</summary>
    public bool RolesUnsupported { get; init; }

    /// <summary>
    /// The keys whose value does not fit the field: a check box, a list, a date, a text over its limit, or a field of
    /// several parts given another number of parts.
    /// </summary>
    public List<string> Invalid { get; init; }

    /// <summary>
    /// The form opened as a plain PDF, with no ONLYOFFICE form layer: the PDF the script saved is the filled form, not
    /// the form it saved for the conversion.
    /// </summary>
    public bool PlainPdf { get; init; }
}

/// <summary>
/// What the field listing script reports.
/// </summary>
public sealed class FormFieldList
{
    /// <summary>
    /// The PDF has no ONLYOFFICE form layer, as a PDF from another editor or a form signed on its final submission:
    /// its fields are read as the PDF stores them, keyed by their full names.
    /// </summary>
    public bool PlainPdf { get; init; }

    public List<FormFieldEntry> Fields { get; init; }
}

/// <summary>
/// One field as the listing script reports it; <see cref="Type"/> is the form type of the document builder.
/// </summary>
public sealed class FormFieldEntry
{
    public string Key { get; init; }
    public string Type { get; init; }
    public string Role { get; init; }
    public bool Required { get; init; }

    /// <summary>A field of a plain PDF that the PDF marks read-only, which the fill script refuses to set.</summary>
    public bool ReadOnly { get; init; }

    public string Tip { get; init; }
    public string Placeholder { get; init; }
    public List<string> Options { get; init; }
    public string Format { get; init; }
    public int? MaxLength { get; init; }
    public int? Parts { get; init; }
    public string Value { get; init; }
}
