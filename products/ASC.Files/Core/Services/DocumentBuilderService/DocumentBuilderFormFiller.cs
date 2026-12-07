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
    FilesMessageService filesMessageService,
    SocketManager socketManager,
    WebhookManager webhookManager,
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

    // the field data of a form is far smaller; the limit only bounds what an answer of the service can make us read
    private const int MaxFormsDataLength = 16 * 1024 * 1024;
    private static readonly TimeSpan _formsDataReadTimeout = TimeSpan.FromMinutes(1);

    private const string BuildFailureHint = "The document service could not fill the form: it may be damaged or not an ONLYOFFICE form";

    private const string ListScriptName = "ListFormFields.docbuilder";
    private const string FieldsFileName = "fields.txt";
    private const string ListFailureHint = "The document service could not open the file: it may be damaged";

    // the fields are listed while the request waits, so the build gets less time than a queued one
    private static readonly TimeSpan _listFieldsTimeout = TimeSpan.FromMinutes(2);

    // the key holds the version and the modification time, so an entry is never older than the file; the duration only
    // bounds how long the field values stay in the cache
    private static readonly TimeSpan _fieldsCacheDuration = TimeSpan.FromMinutes(10);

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
    /// whether the caller can fill the form now. The form is read by the document builder while the call waits, unless
    /// the fields of the same version of the file were read a short while ago.
    /// </summary>
    public async Task<FormFieldsDto> GetFieldsAsync(int fileId, bool mine, CancellationToken cancellationToken)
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

        var ownRoles = roomType == FolderType.VirtualDataRoom
            ? DecideOwnRoles(await fileDao.GetFormRoles(file.Id).ToListAsync(cancellationToken), authContext.CurrentAccount.ID)
            : null;

        var list = await GetFieldListAsync(file, cancellationToken);
        var target = await TryResolveAsync(fileId);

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

        return new FormFieldsDto
        {
            YourRoles = ownRoles?.Order(StringComparer.Ordinal).ToList(),
            CanFill = target != null && !(list.PlainPdf && target.RoleName != null),
            Fields = fields
        };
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
    private async Task<FormTarget> TryResolveAsync(int fileId)
    {
        try
        {
            return await ResolveAsync(fileId, false);
        }
        catch (Exception e) when (e is SecurityException or InvalidOperationException or ArgumentException or ItemNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// The fields of the file as the listing script reads them, kept for a while by the version of the file. A read is
    /// made under a lock per user, so that one user keeps at most one listing build busy at a time.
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

        IDistributedLockHandle handle;
        try
        {
            handle = await distributedLockProvider.TryAcquireFairLockAsync(GetFieldsLockKey(tenantId, authContext.CurrentAccount.ID), cancellationToken: cancellationToken);
        }
        catch (DistributedLockException)
        {
            throw new CustomHttpException(HttpStatusCode.TooManyRequests, "Another listing of form fields of yours is still running: try again later");
        }

        await using (handle)
        {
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

    private async Task<FormFieldList> ReadFieldsAsync(File<int> file, CancellationToken cancellationToken)
    {
        var template = await DocumentBuilderScriptHelper.ReadTemplateFromEmbeddedResource(ListScriptName)
            ?? throw new InvalidOperationException($"{ListScriptName} template not found");

        var sourceUrl = await scriptRunner.GetBuilderUrlAsync(daoFactory.GetFileDao<int>(), file);
        var script = template.Replace("${sourceFileUrl}", JsonSerializer.Serialize(sourceUrl, _scriptStringOptions));

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_listFieldsTimeout);

        try
        {
            var urls = await scriptRunner.BuildAsync(script, null, () => Task.CompletedTask, deadline.Token, ListFailureHint);

            if (!urls.TryGetValue(FieldsFileName, out var fieldsUrl))
            {
                throw new InvalidOperationException("The document service did not return the fields of the form");
            }

            return await ReadJsonAsync<FormFieldList>(fieldsUrl, deadline.Token);
        }
        catch (Exception ex) when (FormFieldsExtractor.IsFileError(ex))
        {
            throw new ArgumentException(ex.Message, nameof(file), ex);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // a timeout, an unreachable service or an answer that does not read says nothing about the caller's file
            logger.WarnFieldsNotListed(ex, file.Id);

            throw new CustomHttpException(HttpStatusCode.BadGateway, deadline.IsCancellationRequested
                ? $"The document service did not read the form within {_listFieldsTimeout.TotalMinutes.ToString(CultureInfo.InvariantCulture)} minutes"
                : "The document service could not read the form: try again later");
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
        var (draft, created) = target.Draft != null ? (target.Draft, false) : await GetDraftAsync(target);

        File<int> result;
        try
        {
            await CheckNotEditedAsync(draft);

            var (formUrl, formsDataUrl) = await BuildAsync(draft, fields, null, submit, sign, heartbeat, cancellationToken);

            await using (await LockAndRecheckAsync(draft, null, submit))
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
            await DeleteDraftAsync(draft, target.Form);
            throw;
        }

        logger.InformationFormFilled(target.Form.Id, result.Id, submit);

        if (!submit)
        {
            // the draft stays in "In progress", for the owner to go on with in the editor or to submit later
            await AnnounceSavedAsync(result, headers);

            return result;
        }

        // the editor drops the draft when its session closes after the submission; no session ends here
        await DeleteDraftAsync(draft, target.Form);

        await AnnounceAsync(result, headers);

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

        await CheckNotEditedAsync(form);

        var (formUrl, formsDataUrl) = await BuildAsync(form, fields, target.RoleName, submit, target.Completes ? sign : null, heartbeat, cancellationToken);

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
                    formsDataUrl: formsDataUrl);
            }
        }

        var result = submitted ?? saved;
        logger.InformationFormFilled(form.Id, result.Id, submit);

        if (saved != null)
        {
            await AnnounceSavedAsync(saved, headers);
        }

        if (submitted != null)
        {
            if (saved == null)
            {
                await AnnounceUpdateAsync(submitted);
            }

            await PublishSubmitWebhookAsync(submitted);
        }

        return result;
    }

    /// <summary>
    /// The build reads the file and takes long. Before the save, under a lock per file that keeps two fills apart, the
    /// file is resolved again: a version saved meanwhile, a turn of the roles that moved, a stop, a lock or an editor
    /// session refuses the fill instead of overwriting what happened during the build. Answers with the lock and the
    /// fresh target. <paramref name="built"/> is the target the build was made for, null for a draft.
    /// </summary>
    private async Task<RecheckedTarget> LockAndRecheckAsync(File<int> source, FormTarget built, bool submit)
    {
        var handle = await distributedLockProvider.TryAcquireFairLockAsync(GetFillLockKey(source.Id));
        try
        {
            var fresh = await ResolveAsync(source.Id, submit);
            var current = fresh.Draft ?? fresh.Form;

            CheckUnchanged(source.Version, current.Version, built?.RoleName, fresh.RoleName, built?.Completes ?? false, fresh.Completes);
            await CheckNotEditedAsync(current);

            return new RecheckedTarget(handle, fresh);
        }
        catch
        {
            await handle.DisposeAsync();
            throw;
        }
    }

    public static string GetFillLockKey(int fileId) => fileId + "_fill";

    /// <summary>
    /// Refuses a fill whose file got another version during the build, whose role is no longer the one to fill, or
    /// whose submission now completes the form or no longer does: the build signed only a completing one.
    /// </summary>
    public static void CheckUnchanged(int builtVersion, int currentVersion, string builtRole, string currentRole, bool builtCompletes, bool currentCompletes)
    {
        if (builtVersion != currentVersion)
        {
            throw new InvalidOperationException("The form was changed while it was being filled: fill it again");
        }

        if (!string.Equals(builtRole, currentRole, StringComparison.Ordinal) || builtCompletes != currentCompletes)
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
    /// that submits), and a plain PDF as a PDF. Answers with the filled form and its field data.
    /// </summary>
    private async Task<(string FormUrl, string FormsDataUrl)> BuildAsync(File<int> source, string fields, string roleName, bool submit, BuilderSign sign, Func<Task> heartbeat, CancellationToken cancellationToken)
    {
        var template = await DocumentBuilderScriptHelper.ReadTemplateFromEmbeddedResource(ScriptName)
            ?? throw new InvalidOperationException($"{ScriptName} template not found");

        var sourceUrl = await scriptRunner.GetBuilderUrlAsync(daoFactory.GetFileDao<int>(), source);
        var script = template
            .Replace("${sourceFileUrl}", JsonSerializer.Serialize(sourceUrl, _scriptStringOptions))
            .Replace("${roleName}", ToScriptString(roleName))
            .Replace("${submit}", submit ? "true" : "false")
            // only the submission that completes the form is signed
            .Replace("${completes}", sign != null ? "true" : "false");

        // the document service signs only a build that saves one PDF and nothing else, so the field data are read from
        // an unsigned build and the filled form is signed by a second one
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

        var script = "builder.OpenFile(" + JsonSerializer.Serialize(sourceUrl, _scriptStringOptions) + ");\n" +
                     "builder.SaveFile(\"" + format + "\", \"" + FormFileName + "\");\n" +
                     "builder.CloseFile();\n";

        var urls = await scriptRunner.BuildAsync(script, null, heartbeat, cancellationToken, BuildFailureHint, sign);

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
        await CopyLimitedAsync(response, copy, limit, "The filled form the document service returned is too large", deadline.Token);
        copy.Position = 0;

        return await scriptRunner.GetBuilderUrlAsync(copy, extension);
    }

    // a body of the document service, read under the caller's deadline and never past the limit
    private static async Task CopyLimitedAsync(HttpResponseMessage response, Stream target, long limit, string tooLarge, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength > limit)
        {
            throw new InvalidOperationException(tooLarge);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);

        var buffer = new byte[81920];
        long copied = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            copied += read;
            if (copied > limit)
            {
                throw new InvalidOperationException(tooLarge);
            }

            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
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

        var fileDao = daoFactory.GetFileDao<int>();
        var folderDao = daoFactory.GetFolderDao<int>();

        var file = (await fileDao.GetFileAsync(fileId)).NotFoundIfNull("File not found");

        // first, so that a caller without the right learns nothing more about the file
        if (!await CanFillAsync(file))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        if (!file.IsPdf)
        {
            throw new ArgumentException("Only a PDF form can be filled", nameof(fileId));
        }

        if (file.RootFolderType == FolderType.TRASH)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_ViewTrashItem);
        }

        var (roomId, _, roomType) = await folderDao.GetParentRoomInfoFromFileEntryAsync(file);

        CheckSubmittable(roomType, submit);

        return roomType switch
        {
            FolderType.FillingFormsRoom => await ResolveFillingRoomAsync(file, await GetRoomAsync(roomId)),
            FolderType.VirtualDataRoom => await ResolveVirtualDataRoomAsync(file, await GetRoomAsync(roomId)),
            FolderType.USER => await ResolvePersonalAsync(file),
            _ => throw new ArgumentException("Only a form in \"My documents\", a room for filling forms or a virtual data room can be filled this way", nameof(fileId))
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

    private async Task<Folder<int>> GetRoomAsync(int roomId)
    {
        var room = (await daoFactory.GetFolderDao<int>().GetFolderAsync(roomId)).NotFoundIfNull("Folder not found");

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
    private async Task<FormTarget> ResolveVirtualDataRoomAsync(File<int> file, Folder<int> room)
    {
        await CheckFillableInPlaceAsync(file);

        var fileDao = daoFactory.GetFileDao<int>();
        var roles = await fileDao.GetFormRoles(file.Id).ToListAsync();

        var properties = await fileDao.GetProperties(file.Id);
        var decision = DecideVirtualDataRoomTurn(roles, authContext.CurrentAccount.ID, properties?.FormFilling?.FillingStopedDate);

        return decision.Refusal switch
        {
            RoleTurnRefusal.Stopped => throw new InvalidOperationException("Filling of the form has been stopped"),
            RoleTurnRefusal.Completed => throw new ArgumentException("The form has been filled out already", "fileId"),
            RoleTurnRefusal.NotYourTurn => throw new SecurityException("It is not the turn of a role of yours to fill the form"),
            _ => new FormTarget(FillMode.VirtualDataRoom, file, null, room, decision.RoleName, decision.Completes)
        };
    }

    /// <summary>
    /// Whose turn it is to fill a form of a virtual data room, decided as the editor's submission decides it. A form
    /// without roles is filled by no role and its submission completes nothing. Otherwise the step is the lowest sequence
    /// with a role not submitted, and the caller's first role not submitted has to be of that step. The submission
    /// completes the form when every other user of the same role at that step has submitted and no role follows.
    /// </summary>
    public static RoleTurn DecideVirtualDataRoomTurn(IReadOnlyCollection<FormRole> roles, Guid userId, DateTime? fillingStopped)
    {
        if (roles is not { Count: > 0 })
        {
            return new RoleTurn(RoleTurnRefusal.None, null, false);
        }

        if (fillingStopped is { } stopped && stopped != DateTime.MinValue)
        {
            return new RoleTurn(RoleTurnRefusal.Stopped, null, false);
        }

        var pending = roles.Where(r => !r.Submitted).ToList();
        if (pending.Count == 0)
        {
            return new RoleTurn(RoleTurnRefusal.Completed, null, false);
        }

        var step = pending.Min(r => r.Sequence);
        var myRole = pending.Where(r => r.UserId == userId).MinBy(r => r.Sequence);
        if (myRole == null || myRole.Sequence != step)
        {
            return new RoleTurn(RoleTurnRefusal.NotYourTurn, null, false);
        }

        var completes = roles
            .Where(r => r.Sequence == myRole.Sequence && r.RoleName == myRole.RoleName && r.UserId != userId)
            .All(r => r.Submitted)
            && !roles.Any(r => r.Sequence > myRole.Sequence);

        return new RoleTurn(RoleTurnRefusal.None, myRole.RoleName, completes);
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

        // the client the build itself goes through, so that an installation without SSL verification reads it too
        var httpClient = httpClientFactory.CreateClient(GetHttpClientName(await filesLinkUtility.GetDocServiceSslVerificationAsync()));
        using var response = await httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        response.EnsureSuccessStatusCode();

        using var limited = new MemoryStream();
        await CopyLimitedAsync(response, limited, MaxFormsDataLength, "The field data the document service returned is too large", deadline.Token);

        // the text file the builder saves may start with a byte order mark
        var text = Encoding.UTF8.GetString(limited.GetBuffer(), 0, (int)limited.Length).Trim().TrimStart('﻿');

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
            throw new ArgumentException($"A value does not fit its field: {Quote(result.Invalid)}. A check box takes true or false, a list one of its items, a date a valid date, a text no more characters than its limit", "fields");
        }

        if (submit && result.Missing is { Count: > 0 })
        {
            throw new ArgumentException($"Required fields are left empty: {Quote(result.Missing)}", "fields");
        }

        static string Quote(IEnumerable<string> keys) => string.Join(", ", keys.Select(key => $"\"{key}\""));
    }

    private async Task DeleteDraftAsync(File<int> draft, File<int> form)
    {
        try
        {
            // the owner may have opened the draft in the editor since; the editor deletes it when its session closes
            if (await fileTracker.IsEditingAsync(draft.Id, false))
            {
                return;
            }

            var linkDao = daoFactory.GetLinkDao<int>();
            var unlinked = false;
            if (await linkDao.GetLinkedAsync(form.Id) == draft.Id)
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

    private async Task AnnounceAsync(File<int> submitted, IDictionary<string, StringValues> headers)
    {
        try
        {
            var user = await userManager.GetUsersAsync(authContext.CurrentAccount.ID);
            await filesMessageService.SendAsync(MessageAction.FormSubmit, submitted, headers, user.DisplayUserName(false, displayUserSettingsHelper), submitted.Title);
        }
        catch (Exception e)
        {
            logger.WarnSubmissionNotAudited(e, submitted.Id);
        }

        try
        {
            await webhookManager.PublishAsync(WebhookTrigger.FormSubmit, submitted);
        }
        catch (Exception e)
        {
            logger.WarnSubmissionWebhookNotSent(e, submitted.Id);
        }
    }

    // a save without a submission records what the editor's save and a builder script record
    private async Task AnnounceSavedAsync(File<int> file, IDictionary<string, StringValues> headers)
    {
        await AnnounceUpdateAsync(file);

        try
        {
            await filesMessageService.SendAsync(MessageAction.FileUpdated, file, headers, file.Title);
        }
        catch (Exception e)
        {
            logger.WarnSaveNotAudited(e, file.Id);
        }

        try
        {
            await webhookManager.PublishAsync(WebhookTrigger.FileUpdated, file);
        }
        catch (Exception e)
        {
            logger.WarnSaveWebhookNotSent(e, file.Id);
        }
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

    // the submission in "My documents" or a virtual data room writes no FormSubmit audit record: the form has no
    // original form, and the records of a virtual data room come from the submission itself
    private async Task PublishSubmitWebhookAsync(File<int> submitted)
    {
        try
        {
            await webhookManager.PublishAsync(WebhookTrigger.FormSubmit, submitted);
        }
        catch (Exception e)
        {
            logger.WarnSubmissionWebhookNotSent(e, submitted.Id);
        }
    }

    private enum FillMode
    {
        FillingRoom,
        Personal,
        VirtualDataRoom
    }

    private sealed record FormTarget(FillMode Mode, File<int> Form, File<int> Draft, Folder<int> Room, string RoleName = null, bool Completes = false);

    private sealed record RecheckedTarget(IDistributedLockHandle Handle, FormTarget Target) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => Handle.DisposeAsync();
    }
}

/// <summary>
/// Why a caller cannot fill a form of a virtual data room now, or <see cref="None"/>.
/// </summary>
public enum RoleTurnRefusal
{
    None,
    Stopped,
    Completed,
    NotYourTurn
}

/// <summary>
/// Whose turn it is in a form of a virtual data room: the caller's role and whether its submission completes the form.
/// </summary>
public sealed record RoleTurn(RoleTurnRefusal Refusal, string RoleName, bool Completes);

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

    /// <summary>The keys whose value does not fit the field: a check box, a list, a date or a text over its limit.</summary>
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
