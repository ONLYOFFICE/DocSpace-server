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
/// Runs a document builder script written by a caller against the files of this portal. The script addresses a file by
/// its portal identifier, which is resolved here into an address the document service can download, once the caller has
/// been shown to have access to it.
/// </summary>
[Scope]
public class DocumentBuilderScriptRunner(
    ILogger<DocumentBuilderScriptRunner> logger,
    IDaoFactory daoFactory,
    FileSecurity fileSecurity,
    PathProvider pathProvider,
    DocumentServiceConnector documentServiceConnector,
    FileConverter fileConverter,
    EntryManager entryManager,
    FilesMessageService filesMessageService,
    WebhookManager webhookManager,
    LockerManager lockerManager,
    FileTrackerHelper fileTracker,
    SocketManager socketManager)
{
    /// <summary>
    /// A call that opens a portal file, with the identifier the caller wrote in place of the address. Both objects the
    /// document builder exposes are accepted, and so is the temporary-file flavour used when a script compares two
    /// documents.
    /// </summary>
    private static readonly Regex _openFileCall = new(
        """\b(?:builder|builderJS)\s*\.\s*(?<method>OpenFile|OpenTmpFile)\s*\(\s*(?<quote>["'])(?<id>[^"']*)\k<quote>""",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// An address written out in the script. Only the two schemes are looked for: the bare "//" of a scheme-relative
    /// address is also how the document builder starts a comment, and rejecting it would reject ordinary scripts.
    /// </summary>
    private static readonly Regex _absoluteUrl = new(
        "https?://",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>
    /// The same call on any receiver and with anything at all between the brackets. Counting these against the calls
    /// that name a file literally on the builder itself is what catches both an address assembled at run time and the
    /// builder reached through a name of its own, neither of which the literal pattern above would ever see.
    /// </summary>
    private static readonly Regex _anyOpenFileCall = new(
        """\.\s*(?:OpenFile|OpenTmpFile)\s*\(""",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// A call that creates a new file, on any receiver and whatever the format looks like. A script that neither
    /// creates a file nor opens one has no document to work on, and the document builder reports that only later, when
    /// the save finds nothing open.
    /// </summary>
    private static readonly Regex _anyCreateFileCall = new(
        """\.\s*CreateFile\s*\(""",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// The name a script saves a result under, the second argument of SaveFile. It is the key the caller uses to say
    /// where that result goes, so only a literal one can be matched; a name assembled at run time is invisible here
    /// and its result falls back to the default folder. The literal has to end the argument: the first piece of
    /// <c>"cert_" + i + ".pdf"</c> is not a name.
    /// </summary>
    private static readonly Regex _saveFileCall = new(
        """\.\s*SaveFile\s*\(\s*(?<q1>["'])[^"']*\k<q1>\s*,\s*(?<q2>["'])(?<name>[^"']*)\k<q2>(?=\s*[,)])""",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex _anySaveFileCall = new(
        """\.\s*SaveFile\s*\(""",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// SaveFile on the builder object itself. The document builder runs such a line as a command of its own, which
    /// takes quoted literals only: a name put together in the script, or the call inside a loop, fails the whole
    /// build with error -3. The same call on builderJS is ordinary script code. A member or a name that only ends in
    /// "builder" (<c>cfg.builder</c>, <c>$builder</c>) is not the builder; the text of a string literal is not told
    /// apart and is moved too.
    /// </summary>
    private static readonly Regex _builderSaveFileCommand = new(
        """(?<![\w$.])builder(?=\s*\.\s*SaveFile\s*\()""",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Reaching the builder object by index, which is how the name of a method is hidden from the patterns above.
    /// </summary>
    private static readonly Regex _builderIndexer = new(
        """\b(?:builder|builderJS)\s*\[""",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// The format a script asks a new file to be created in. Only a quoted format is looked at, because the builder
    /// also takes the numeric format codes, and one written without quotes is left for it to judge.
    /// </summary>
    private static readonly Regex _createFileCall = new(
        """\b(?:builder|builderJS)\s*\.\s*CreateFile\s*\(\s*(?<quote>["'])(?<type>[^"']*)\k<quote>""",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private const string ScriptFileName = "script.docbuilder";

    // travels in an event bus message, as the script does
    private const int MaxArgumentLength = 2 * 1024 * 1024;

    // each OpenFile call costs an access check and a full copy of the file in the temporary storage
    private const int MaxOpenFileCalls = 20;

    // a call inside a loop saves more than once, so the files a build produced are counted again after it; that count
    // bounds what is stored, not the work of the build
    private const int MaxSaveFileCalls = 20;

    // a script that never ends would hold a worker slot for good; the document service is not told to stop
    private static readonly TimeSpan _maxBuildTime = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The portal files and folders a run touches: the files the script opens or replaces and the folders it saves
    /// into. Read off the request only; <see cref="ValidateAsync"/> checks them.
    /// </summary>
    public static (List<int> Files, List<int> Folders) GetEntries(string script, int? folderId, Dictionary<string, FileBuilderOutputData> outputs)
    {
        List<int> files = [];
        List<int> folders = [];

        if (!string.IsNullOrEmpty(script))
        {
            foreach (Match match in _openFileCall.Matches(script))
            {
                if (int.TryParse(match.Groups["id"].Value, CultureInfo.InvariantCulture, out var id))
                {
                    files.Add(id);
                }
            }
        }

        foreach (var output in outputs?.Values ?? Enumerable.Empty<FileBuilderOutputData>())
        {
            if (output?.FileId is { } fileId)
            {
                files.Add(fileId);
            }

            if (output?.FolderId is { } outputFolderId)
            {
                folders.Add(outputFolderId);
            }
        }

        if (folderId.HasValue)
        {
            folders.Add(folderId.Value);
        }

        return ([.. files.Distinct()], [.. folders.Distinct()]);
    }

    /// <summary>
    /// Checks everything that can be refused without building. The web side calls it to fail fast; the worker
    /// checks again when it runs.
    /// </summary>
    public async Task ValidateAsync(string script, int? folderId, Dictionary<string, FileBuilderOutputData> outputs, string argument)
    {
        CheckScript(script);
        CheckArgument(argument);

        await ResolveOutputsAsync(script, outputs);

        var (_, source, _) = await ResolveFilesAsync(script, publishCopies: false);

        var homeless = _saveFileCall.Matches(script)
            .Select(match => match.Groups["name"].Value)
            .FirstOrDefault(name => outputs is null || !outputs.ContainsKey(name));

        // a name put together at run time cannot be listed in outputs, so it always needs a folder to fall back to
        var built = _anySaveFileCall.Count(script) > _saveFileCall.Count(script);

        if (folderId.HasValue)
        {
            await GetWritableFolderAsync(folderId.Value);
        }
        else if (source != null)
        {
            if (homeless != null || built)
            {
                await GetWritableFolderAsync(source.ParentId);
            }
        }
        else if (homeless != null)
        {
            throw new ArgumentException($"\"{homeless}\" has nowhere to go: name a folder for it, or one for the request", nameof(outputs));
        }
        else if (built)
        {
            throw new ArgumentException("A file saved under a name the script puts together has nowhere to go: name a folder for the request", nameof(folderId));
        }
        else if (outputs is not { Count: > 0 })
        {
            throw new ArgumentException("The script opens no file and the request names no folder, so there is nowhere to save the result", nameof(folderId));
        }
    }

    /// <summary>
    /// Runs <paramref name="script"/> and puts each file it produced where <paramref name="outputs"/> says, keyed by
    /// the name the script saved it under: over an existing file as a new version of it, or into a folder as a new
    /// file. A produced file the map does not mention goes to <paramref name="folderId"/>, and failing that to the
    /// folder of the file the script opened. Saved files are added to <paramref name="saved"/> one by one, so a run
    /// that fails part way still reports them. <paramref name="heartbeat"/> is called between the steps, so the queue
    /// does not drop a long run as abandoned.
    /// </summary>
    public async Task RunAsync(
        string script,
        int? folderId,
        Dictionary<string, FileBuilderOutputData> outputs,
        string argument,
        IDictionary<string, StringValues> headers,
        List<File<int>> saved,
        Func<Task> heartbeat,
        CancellationToken cancellationToken)
    {
        CheckScript(script);
        CheckArgument(argument);

        var targets = await ResolveOutputsAsync(script, outputs);

        var (prepared, source, opened) = await ResolveFilesAsync(script, publishCopies: true, heartbeat);

        foreach (var file in opened)
        {
            await filesMessageService.SendAsync(MessageAction.FileOpenedByDocumentBuilder, file, headers, file.Title);
        }

        var urls = await BuildAsync(RouteSaveFileThroughScript(prepared), argument, heartbeat, cancellationToken);

        await SaveAsync(urls, targets, source, folderId, headers, saved, heartbeat);
    }

    private static void CheckArgument(string argument)
    {
        if (argument == null)
        {
            return;
        }

        if (argument.Length > MaxArgumentLength)
        {
            throw new ArgumentException("The argument is too long", nameof(argument));
        }

        var root = JsonSerializer.Deserialize<JsonElement>(argument);

        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("The argument must be a JSON object", nameof(argument));
        }

        if (HasAddress(root))
        {
            throw new ArgumentException("The argument must not carry an address", nameof(argument));
        }
    }

    // decoded values, so a JSON escape does not hide an address
    private static bool HasAddress(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.String => _absoluteUrl.IsMatch(element.GetString()),
            JsonValueKind.Object => element.EnumerateObject().Any(property => _absoluteUrl.IsMatch(property.Name) || HasAddress(property.Value)),
            JsonValueKind.Array => element.EnumerateArray().Any(HasAddress),
            _ => false
        };
    }

    private static void CheckScript(string script)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(script);

        // The portal resolves the files a script may touch, so an address written out by hand would step around that.
        // This is a guard rail rather than a boundary: the script is arbitrary code and can build an address it never
        // spells out. What keeps the caller honest is the access check, not this.
        if (_absoluteUrl.IsMatch(script))
        {
            throw new ArgumentException("The script must address a portal file by its identifier, not by an address", nameof(script));
        }

        if (_builderIndexer.IsMatch(script))
        {
            throw new ArgumentException("The script must call the document builder by name, not through an indexer", nameof(script));
        }

        CheckCreatedFormats(script);

        // Every file the script opens has to be named by a literal identifier on the builder itself, or the portal
        // cannot tell which file it is about to hand over. A call whose argument is put together at run time, or one
        // made through a name the script gave the builder, is refused rather than passed on.
        if (_anyOpenFileCall.Matches(script).Count != _openFileCall.Matches(script).Count)
        {
            throw new ArgumentException("Every OpenFile call must be made on the document builder and name a portal file by a literal identifier", nameof(script));
        }

        if (_anyOpenFileCall.Count(script) > MaxOpenFileCalls)
        {
            throw new ArgumentException($"The script may call OpenFile at most {MaxOpenFileCalls} times", nameof(script));
        }

        if (_anySaveFileCall.Count(script) > MaxSaveFileCalls)
        {
            throw new ArgumentException($"The script may call SaveFile at most {MaxSaveFileCalls} times", nameof(script));
        }

        if (!_anyOpenFileCall.IsMatch(script) && !_anyCreateFileCall.IsMatch(script))
        {
            throw new ArgumentException("The script has to create a file with CreateFile or open one with OpenFile", nameof(script));
        }
    }

    /// <summary>
    /// Refuses a script that asks for a new file in a format that is plainly the identifier of an existing one.
    /// CreateFile takes the format of the file to create, and a caller who reads it as the file to open gets a bare
    /// document service error instead of an answer. Only an all-digit format is refused, so that a format this
    /// document service knows and this portal has never heard of still reaches it.
    /// </summary>
    private static void CheckCreatedFormats(string script)
    {
        var identifier = _createFileCall.Matches(script)
            .Select(match => match.Groups["type"].Value)
            .FirstOrDefault(type => type.Length > 0 && type.All(char.IsAsciiDigit));

        if (identifier != null)
        {
            throw new ArgumentException($"CreateFile expects the format of the file to create, such as docx, and not a file identifier, got \"{identifier}\"", nameof(script));
        }
    }

    /// <summary>
    /// Checks every file the script opens and, when <paramref name="publishCopies"/> is set, replaces its identifier
    /// with an address the document service can download it from. Answers with the script, the file it opened first
    /// and every file it opens.
    /// </summary>
    private async Task<(string Script, File<int> Source, ICollection<File<int>> Opened)> ResolveFilesAsync(string script, bool publishCopies, Func<Task> heartbeat = null)
    {
        var fileDao = daoFactory.GetFileDao<int>();
        var prepared = new StringBuilder(script);
        var checkedFiles = new Dictionary<int, File<int>>();
        File<int> source = null;

        // Walked backwards so that replacing one call does not move the offsets of the calls before it. The first call
        // of the script is therefore the last one seen, which is what leaves it in source.
        foreach (var match in _openFileCall.Matches(script).Reverse())
        {
            var id = match.Groups["id"];

            if (!int.TryParse(id.Value, CultureInfo.InvariantCulture, out var fileId))
            {
                throw new ArgumentException($"{match.Groups["method"].Value} expects the identifier of a portal file, got \"{id.Value}\"", nameof(script));
            }

            if (!checkedFiles.TryGetValue(fileId, out var file))
            {
                file = (await fileDao.GetFileAsync(fileId)).NotFoundIfNull("File not found");

                // the script can change what it opens, so read or fill-only access is not enough
                if (!await fileSecurity.CanEditAsync(file))
                {
                    throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_EditFile);
                }

                if (!await fileSecurity.CanCopyAsync(file))
                {
                    throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_CopyFile);
                }

                if (await DocSpaceHelper.IsConversionForbiddenAsync(file, daoFactory.GetCacheFolderDao<int>()))
                {
                    throw new InvalidOperationException($"File {fileId} lies in a private room or in a room with a watermark, which a script cannot open");
                }

                logger.DebugScriptOpensFile(fileId);
                checkedFiles[fileId] = file;
            }

            // A copy per call, even for a file opened twice: the portal drops a temporary copy once it has been read.
            if (publishCopies)
            {
                prepared.Remove(id.Index, id.Length).Insert(id.Index, await GetBuilderUrlAsync(fileDao, file));
                await heartbeat();
            }

            if (match.Groups["method"].Value == "OpenFile")
            {
                source = file;
            }
        }

        return (prepared.ToString(), source, checkedFiles.Values);
    }

    /// <summary>
    /// Publishes the content of a file to the portal temporary storage and answers with the address the document
    /// builder downloads it from. The stream address of a file cannot be used here: it asks the caller for the
    /// signature header the document service adds to its own requests, and the builder, which fetches the file itself,
    /// sends no such header. The temporary address is authorised by its key alone, and the portal drops the copy as
    /// soon as it has been read.
    /// </summary>
    internal async Task<string> GetBuilderUrlAsync(IFileDao<int> fileDao, File<int> file)
    {
        await using var stream = await fileDao.GetFileStreamAsync(file);

        return await GetBuilderUrlAsync(stream, FileUtility.GetFileExtension(file.Title));
    }

    /// <summary>
    /// Publishes a content to the portal temporary storage, as for a file, and answers with the address the document
    /// builder downloads it from.
    /// </summary>
    internal async Task<string> GetBuilderUrlAsync(Stream stream, string extension)
    {
        var url = await pathProvider.GetTempUrlAsync(stream, extension);

        return documentServiceConnector.ReplaceCommunityAddress(url);
    }

    /// <summary>
    /// Converts a form the builder saved as docxf into a PDF form. A form the builder saves as PDF itself reopens as
    /// a plain PDF, where a script finds no form fields to read or fill.
    /// </summary>
    internal async Task<string> ConvertToPdfFormAsync(string docxfUrl)
    {
        var (percent, url, _) = await documentServiceConnector.GetConvertedUriAsync(docxfUrl, "docxf", "pdf", Guid.NewGuid().ToString(), null, null, null, null, null, false, true);

        return percent >= 100 && !string.IsNullOrEmpty(url)
            ? url
            : throw new InvalidOperationException("The document service did not convert the filled form");
    }

    /// <summary>
    /// Runs the script and answers with the address of each file it saved, keyed by the name it saved it under. An
    /// error -3 of the document service names no cause; <paramref name="failureHint"/> is added to it, and without one
    /// the usual causes of an error in a caller's script are.
    /// </summary>
    internal async Task<Dictionary<string, string>> BuildAsync(string script, string argument, Func<Task> heartbeat, CancellationToken cancellationToken, string failureHint = null, BuilderSign sign = null)
    {
        failureHint ??= "The script may have an error. A loop cannot create or close a document: create or open " +
                        "one before the loop, clear it with Api.GetDocument().RemoveAllElements() where each file needs new " +
                        "content, and save each file under a name of its own";

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(script));

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_maxBuildTime);

        Dictionary<string, string> urls;

        try
        {
            // Started asynchronously and polled by the issued key, as DocumentBuilderTask does. No key of our own: the
            // service reads it as a poll for a build it never started and answers "cannot read run file".
            (var key, urls) = await documentServiceConnector.DocbuilderRequestFromFileAsync(stream, ScriptFileName, new BuilderFromFileBody { Async = true, Argument = argument == null ? null : JsonSerializer.Deserialize<JsonElement>(argument), Sign = sign });

            while (urls == null)
            {
                if (string.IsNullOrEmpty(key))
                {
                    throw new InvalidOperationException("The document service did not hand back a key for the build");
                }

                await Task.Delay(1000, deadline.Token);

                (key, urls) = await documentServiceConnector.DocbuilderRequestAsync(key, null, true, deadline.Token);
                await heartbeat();
            }
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"The build did not finish within {_maxBuildTime.TotalMinutes} minutes");
        }
        catch (Exception ex) when (ex.InnerException is DocumentServiceException { Code: DocumentServiceException.ErrorCode.Convert })
        {
            // error -3 names neither a cause nor a line, so the answer keeps it and adds the usual causes
            throw new InvalidOperationException(ex.Message + ". " + failureHint, ex);
        }

        CheckProducedFiles(urls.Count);

        logger.InformationScriptProducedFiles(urls.Count);

        return urls;
    }

    /// <summary>
    /// Moves every SaveFile call made on the builder object to builderJS, where a name put together in the script and
    /// a call inside a loop work too. Other calls are left alone.
    /// </summary>
    public static string RouteSaveFileThroughScript(string script)
    {
        return _builderSaveFileCommand.Replace(script, "builderJS");
    }

    /// <summary>
    /// Refuses a build that produced no file or more than the script may save. The whole run is refused before any
    /// file is stored, so a loop that saves too often leaves nothing behind.
    /// </summary>
    public static void CheckProducedFiles(int count)
    {
        if (count == 0)
        {
            throw new ArgumentException("The script produced no file. It has to save one with SaveFile");
        }

        if (count > MaxSaveFileCalls)
        {
            throw new ArgumentException($"The script saved {count} files, and at most {MaxSaveFileCalls} are allowed. None of them was stored");
        }
    }

    /// <summary>
    /// Turns each requested destination into a loaded target, refusing anything that cannot work before the build
    /// runs: a key that names no saved file, a slot that is neither a file to replace nor a folder to fill, a title
    /// on a replacement, a format that does not match the file it would become a version of, or a place the caller
    /// may not write. The loaded files and folders are returned so the save does not read them again.
    /// </summary>
    private async Task<Dictionary<string, OutputTarget>> ResolveOutputsAsync(string script, Dictionary<string, FileBuilderOutputData> outputs)
    {
        var targets = new Dictionary<string, OutputTarget>(StringComparer.Ordinal);
        if (outputs is not { Count: > 0 })
        {
            return targets;
        }

        var saved = _saveFileCall.Matches(script)
            .Select(match => match.Groups["name"].Value)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var (name, output) in outputs)
        {
            if (!saved.Contains(name))
            {
                throw new ArgumentException($"The script saves no file named \"{name}\"", nameof(outputs));
            }

            if (output == null || output.FileId.HasValue == output.FolderId.HasValue)
            {
                throw new ArgumentException($"\"{name}\" has to name either a file to replace or a folder to save into", nameof(outputs));
            }

            if (output.FileId.HasValue)
            {
                if (!string.IsNullOrEmpty(output.Title))
                {
                    throw new ArgumentException($"\"{name}\" replaces a file, which keeps its own title", nameof(outputs));
                }

                var file = await GetEditableFileAsync(output.FileId.Value);

                var produced = FileUtility.GetFileExtension(name);
                var current = FileUtility.GetFileExtension(file.Title);
                if (!produced.Equals(current, StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException($"\"{name}\" is a {produced} file and cannot become a version of a {current} one", nameof(outputs));
                }

                targets[name] = new OutputTarget(file, null, null);
                continue;
            }

            targets[name] = new OutputTarget(null, await GetWritableFolderAsync(output.FolderId.Value), output.Title);
        }

        return targets;
    }

    // the checks the save runs, so a file that cannot be replaced is refused before the build
    private async Task<File<int>> GetEditableFileAsync(int fileId)
    {
        var file = (await daoFactory.GetFileDao<int>().GetFileAsync(fileId)).NotFoundIfNull("File not found");

        if (!await fileSecurity.CanEditAsync(file))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_EditFile);
        }

        if (await lockerManager.FileLockedForMeAsync(file.Id))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_LockedFile);
        }

        if (await fileTracker.IsEditingAsync(file.Id, false))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_UpdateEditingFile);
        }

        if (file.RootFolderType == FolderType.TRASH)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_ViewTrashItem);
        }

        if (await DocSpaceHelper.IsConversionForbiddenAsync(file, daoFactory.GetCacheFolderDao<int>()))
        {
            throw new InvalidOperationException($"File {fileId} lies in a private room or in a room with a watermark, where a result cannot replace it");
        }

        return file;
    }

    private async Task<Folder<int>> GetWritableFolderAsync(int folderId)
    {
        var folder = (await daoFactory.GetFolderDao<int>().GetFolderAsync(folderId)).NotFoundIfNull("Folder not found");

        if (DocSpaceHelper.IsRoomsSectionRoot(folder.FolderType) || !await fileSecurity.CanCreateAsync(folder))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }

        if (await DocSpaceHelper.IsConversionForbiddenAsync(folder, daoFactory.GetCacheFolderDao<int>()))
        {
            throw new InvalidOperationException($"Folder {folderId} lies in a private room or in a room with a watermark, where a result cannot be saved");
        }

        return folder;
    }

    /// <summary>
    /// Puts each produced file where <see cref="ResolveOutputsAsync"/> settled it: a new version of an existing file,
    /// or a new file in a folder. A produced file the request did not mention falls back to the folder it named, and
    /// failing that to the folder of the file the script opened.
    /// </summary>
    private async Task SaveAsync(
        Dictionary<string, string> urls,
        Dictionary<string, OutputTarget> targets,
        File<int> source,
        int? folderId,
        IDictionary<string, StringValues> headers,
        List<File<int>> saved,
        Func<Task> heartbeat)
    {
        foreach (var (name, url) in urls)
        {
            await heartbeat();

            var extension = FileUtility.GetFileExtension(name);

            if (targets.TryGetValue(name, out var target))
            {
                if (target.File != null)
                {
                    var file = await entryManager.SaveEditingAsync(target.File.Id, extension, url, null, keepLink: true);
                    saved.Add(file);

                    await socketManager.UpdateFileAsync(file);
                    await filesMessageService.SendAsync(MessageAction.FileUpdated, file, headers, file.Title);
                    await webhookManager.PublishAsync(WebhookTrigger.FileUpdated, file);
                    continue;
                }

                var chosen = string.IsNullOrEmpty(target.Title) ? name : target.Title;
                await SaveNewFileAsync(target.Folder, url, extension, chosen, headers, saved);
                continue;
            }

            var parentId = folderId ?? source?.ParentId
                ?? throw new ArgumentException($"\"{name}\" has nowhere to go: name a folder for it, or one for the request");

            await SaveNewFileAsync(await GetWritableFolderAsync(parentId), url, extension, name, headers, saved);
        }
    }

    private async Task SaveNewFileAsync(Folder<int> folder, string url, string extension, string title, IDictionary<string, StringValues> headers, List<File<int>> saved)
    {
        var file = await fileConverter.SaveConvertedFileAsync(folder, url, extension, title, updateIfExist: false, headers, MessageAction.FileCreated);
        saved.Add(file);

        await fileConverter.AnnounceCreatedFileAsync(file, folder);
    }

    /// <summary>A produced file's settled destination: a file to replace, or a folder and the title to save under.</summary>
    private sealed record OutputTarget(File<int> File, Folder<int> Folder, string Title);
}
