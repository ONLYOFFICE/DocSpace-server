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

namespace ASC.Files.Api;

[ConstraintRoute("int")]
public class FilesControllerInternal(
    FilesControllerHelper filesControllerHelper,
    FileStorageService fileStorageService,
    FileDeleteOperationsManager fileOperationsManager,
    FileOperationDtoHelper fileOperationDtoHelper,
    FolderDtoHelper folderDtoHelper,
    FileDtoHelper fileDtoHelper,
    ApiContext apiContext,
    FileShareDtoHelper fileShareDtoHelper,
    HistoryApiHelper historyApiHelper,
    IFusionCache hybridCache,
    EditHistoryMapper editHistoryMapper,
    IDaoFactory daoFactory,
    FileSecurity fileSecurity,
    DocumentServiceHelper documentServiceHelper,
    DocumentServiceConnector documentServiceConnector,
    PathProvider pathProvider,
    UserManager userManager,
    AuthContext authContext,
    GlobalStore globalStore,
    BaseCommonLinkUtility baseCommonLinkUtility,
    EncryptionKeyPairDtoHelper encryptionKeyPairDtoHelper,
    RecoveryKeyManager recoveryKeyManager)
    : FilesController<int>(
        filesControllerHelper,
        fileStorageService,
        fileOperationsManager,
        fileOperationDtoHelper,
        folderDtoHelper,
        fileDtoHelper,
        apiContext,
        fileShareDtoHelper,
        hybridCache,
        editHistoryMapper,
        daoFactory,
        fileSecurity,
        documentServiceHelper,
        documentServiceConnector,
        pathProvider,
        userManager,
        authContext,
        globalStore,
        baseCommonLinkUtility,
        encryptionKeyPairDtoHelper,
        recoveryKeyManager)
{
    /// <remarks>
    /// Returns the activity log of one file from the portal audit trail. The log shows who renamed, moved, shared,
    /// converted, locked, or edited the file, and when. Requires read access to the file. Other callers get 403. A
    /// file inside an AI project has no log, so the call returns 403 for it to everyone. The call is read-only.
    /// Entries come newest first. The call merges the events of one action into one entry, and its
    /// `related` list holds the others. The response headers carry the total number of entries, not the body. If no
    /// file has this id, the call returns 404. The call returns 400 if `fromDate` or `toDate` has no `Z` or UTC
    /// offset. To read the log of a folder or a room, use `GET api/2.0/files/folder/{folderId}/log`.
    /// </remarks>
    /// <summary>
    /// Get file history
    /// </summary>
    /// <path>api/2.0/files/file/{fileId}/log</path>
    /// <collection>list</collection>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The activity entries of the file, newest first", typeof(IAsyncEnumerable<HistoryDto>))]
    [SwaggerResponse(400, "A parameter has the wrong type, the `count` is outside its allowed range, or `fromDate` or `toDate` is not a date and time ending in `Z` or a UTC offset")]
    [SwaggerResponse(403, "The caller has no read access to the file, or the file lies inside an AI project")]
    [SwaggerResponse(404, "No file with this identifier exists")]
    [HttpGet("file/{fileId:int}/log")]
    public IAsyncEnumerable<HistoryDto> GetFileHistory(HistoryRequestDto inDto)
    {
        return historyApiHelper.GetFileHistoryAsync(inDto.FileId, inDto.FromDate, inDto.ToDate, inDto.StartIndex, inDto.Count);
    }
}

public class FilesControllerThirdparty(
    FilesControllerHelper filesControllerHelper,
    FileStorageService fileStorageService,
    FileDeleteOperationsManager fileOperationsManager,
    FileOperationDtoHelper fileOperationDtoHelper,
    FolderDtoHelper folderDtoHelper,
    FileDtoHelper fileDtoHelper,
    ApiContext apiContext,
    FileShareDtoHelper fileShareDtoHelper,
    IFusionCache hybridCache,
    EditHistoryMapper editHistoryMapper,
    IDaoFactory daoFactory,
    FileSecurity fileSecurity,
    DocumentServiceHelper documentServiceHelper,
    DocumentServiceConnector documentServiceConnector,
    PathProvider pathProvider,
    UserManager userManager,
    AuthContext authContext,
    GlobalStore globalStore,
    BaseCommonLinkUtility baseCommonLinkUtility,
    EncryptionKeyPairDtoHelper encryptionKeyPairDtoHelper,
    RecoveryKeyManager recoveryKeyManager)
    : FilesController<string>(
        filesControllerHelper,
        fileStorageService,
        fileOperationsManager,
        fileOperationDtoHelper,
        folderDtoHelper,
        fileDtoHelper,
        apiContext,
        fileShareDtoHelper,
        hybridCache,
        editHistoryMapper,
        daoFactory,
        fileSecurity,
        documentServiceHelper,
        documentServiceConnector,
        pathProvider,
        userManager,
        authContext,
        globalStore,
        baseCommonLinkUtility,
        encryptionKeyPairDtoHelper,
        recoveryKeyManager);

public abstract class FilesController<T>(
    FilesControllerHelper filesControllerHelper,
    FileStorageService fileStorageService,
    FileDeleteOperationsManager fileOperationsManager,
    FileOperationDtoHelper fileOperationDtoHelper,
    FolderDtoHelper folderDtoHelper,
    FileDtoHelper fileDtoHelper,
    ApiContext apiContext,
    FileShareDtoHelper fileShareDtoHelper,
    IFusionCache hybridCache,
    EditHistoryMapper editHistoryMapper,
    IDaoFactory daoFactory,
    FileSecurity fileSecurity,
    DocumentServiceHelper documentServiceHelper,
    DocumentServiceConnector documentServiceConnector,
    PathProvider pathProvider,
    UserManager userManager,
    AuthContext authContext,
    GlobalStore globalStore,
    BaseCommonLinkUtility baseCommonLinkUtility,
    EncryptionKeyPairDtoHelper encryptionKeyPairDtoHelper,
    RecoveryKeyManager recoveryKeyManager)
    : ApiControllerBase(folderDtoHelper, fileDtoHelper)
{
    /// <remarks>
    /// Closes or reopens a revision group in the version history of a file. It returns every stored version of the
    /// file, newest first. A `version` of 0 means the current version. With `continueVersion=false`, the call copies
    /// the current version as a new version. That version starts a new revision group, so later edits no longer
    /// extend the previous one. For an older `version`, or while someone edits the file, it changes nothing. With
    /// `continueVersion=true`, the call merges the revision group after `version` into the group of `version`. If no
    /// group follows it, nothing changes. Requires the right to change the version history, which a room manager and
    /// a content creator have. Other callers get 403, including an editor. The call changes data. Do not repeat it.
    /// With `continueVersion=false`, a repeat adds another version only if `version` is 0. With
    /// `continueVersion=true`, each call merges the next revision group, if any, into the group of `version`. If the
    /// body has no `version`, the call returns 400. If the file or the version does not exist, the call returns 404.
    /// If copying the current version exceeds the room or user storage quota, the call returns 402. A file that another
    /// user locked also returns 403. The call does not work for a file in the trash or on a third-party storage.
    /// An encrypted file of a private room returns 403 for every caller.
    /// </remarks>
    /// <summary>
    /// Change version history
    /// </summary>
    /// <path>api/2.0/files/file/{fileId}/history</path>
    /// <collection>list</collection>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The versions of the file after the change", typeof(IAsyncEnumerable<FileDto<int>>))]
    [SwaggerResponse(400, "The request body cannot be read or has no `version`")]
    [SwaggerResponse(402, "Copying the current version needs more space than the room or user storage quota leaves")]
    [SwaggerResponse(403, "The caller may not change the version history of the file, or the file is locked by somebody else, or the file is an encrypted file of a private room")]
    [SwaggerResponse(404, "The file id, or the requested version of it, resolves to nothing")]
    [HttpPut("file/{fileId}/history")]
    public IAsyncEnumerable<FileDto<T>> ChangeVersionHistory(ChangeHistoryRequestDto<T> inDto)
    {
        return filesControllerHelper.ChangeHistoryAsync(inDto.FileId, inDto.File.Version, inDto.File.ContinueVersion);
    }

    /// <remarks>
    /// Returns the conversion status of a file as a list with one entry or none. With `start=true`, the call also
    /// starts the conversion with the format from the portal settings and no password. Requires read access to the
    /// file. Other callers get 403. With `start=true`, the call also requires the right to convert, which a room
    /// manager and a content creator have. Without `start`, the call is read-only. With `start=true`, it queues work.
    /// This is the call to poll after `PUT api/2.0/files/file/{fileId}/checkconversion`. Repeat it until `progress`
    /// is 100 or the list is empty. Read the converted file from `file` and the reason of a failure from `error`. The
    /// call returns a finished entry once and then deletes it. It deletes the entry of a stopped conversion a few
    /// minutes later. So an empty list means the result was already returned, the conversion never started, or no
    /// file has this id. If `fileId` is neither a number nor the id of a third-party file, the call returns 404.
    /// </remarks>
    /// <summary>
    /// Get conversion status
    /// </summary>
    /// <path>api/2.0/files/file/{fileId}/checkconversion</path>
    /// <collection>list</collection>
    [Tags("Files / Operations")]
    [SwaggerResponse(200, "The conversion entry of the file, or an empty list when the portal has none", typeof(IAsyncEnumerable<ConversationResultDto>))]
    [SwaggerResponse(403, "The caller cannot read the file, or, with `start=true`, may not convert it")]
    [SwaggerResponse(404, "The file id is neither a number nor the id of a file in a known third-party storage")]
    [HttpGet("file/{fileId}/checkconversion")]
    public IAsyncEnumerable<ConversationResultDto> CheckConversionStatus(CheckConversionStatusRequestDto<T> inDto)
    {
        return filesControllerHelper.CheckConversionAsync(new CheckConversionRequestDto<T>
        {
            FileId = inDto.FileId,
            StartConvert = inDto.Start
        });
    }

    /// <remarks>
    /// Returns a download address for the current version of a file as a plain string. The address carries a
    /// time-limited key, so an app that cannot sign in can download the file. Requires read access to the file. Other
    /// callers get 403. The call is read-only, but each call creates a new key. The address stops working when its
    /// key expires. It keeps the version that was current when the call built it. To download the content, follow the
    /// address. If no file has this id, the call returns 404. For a caller who may only fill forms, a form whose
    /// filling has not started returns 400. For an address that the document service signs, use
    /// `GET api/2.0/files/file/{fileId}/presigned`.
    /// </remarks>
    /// <summary>
    /// Get file download link
    /// </summary>
    /// <path>api/2.0/files/file/{fileId}/presigneduri</path>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The download address of the current file version", typeof(string))]
    [SwaggerResponse(400, "The file is a PDF form in a form-filling room whose filling has not started, and the caller may only fill forms there")]
    [SwaggerResponse(403, "The caller cannot read the file")]
    [SwaggerResponse(404, "The file id resolves to nothing")]
    [HttpGet("file/{fileId}/presigneduri")]
    public async Task<string> GetPresignedUri(FileIdRequestDto<T> inDto)
    {
        return await filesControllerHelper.GetPresignedUri(inDto.FileId);
    }

    /// <remarks>
    /// Returns `true` if a file is a PDF form made in the editors, and `false` otherwise. Requires read access to the
    /// file. Other callers get 403. The call is read-only. The call reads the start of the file and looks for the
    /// mark that the editors write into their forms. So an ordinary PDF and a PDF form from other software return
    /// `false`. A file without the PDF extension returns `false` without a read. Form filling can start only for a
    /// file that returns `true`. To read the state of the filling, use `GET api/2.0/files/file/{fileId}/formroles`.
    /// If no file has this id, the call returns 404.
    /// </remarks>
    /// <summary>
    /// Check the PDF file
    /// </summary>
    /// <path>api/2.0/files/file/{fileId}/isformpdf</path>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "True when the file is a PDF form made in the editors, false otherwise", typeof(bool))]
    [SwaggerResponse(403, "The caller cannot read the file")]
    [SwaggerResponse(404, "The file id resolves to nothing")]
    [HttpGet("file/{fileId}/isformpdf")]
    public async Task<bool> isFormPDF(FileIdRequestDto<T> inDto)
    {
        return await filesControllerHelper.isFormPDF(inDto.FileId);
    }

    /// <remarks>
    /// Copies a file into a folder under a new title and returns the copy. If the new title has another extension,
    /// the call converts the content. The extension of `destTitle` decides the action. The same extension as the
    /// source copies the content as it is. Another extension makes the document service convert it first. With
    /// `toForm=true`, the call converts a document into a PDF form. Requires read access to the file and the right to
    /// create files in the destination folder. Other callers get 403. The call changes data. Do not repeat it. Each
    /// call adds another copy. If `destFolderId` is neither a number nor a string, the call copies nothing and
    /// returns an empty body. It also returns 403 for an encrypted file, and for a file or a destination in a private
    /// room. If the file or the folder does not exist, the call returns 404. If the copy exceeds the storage quota or
    /// the converted content exceeds the maximum upload size, the call returns 402. If the installation does not
    /// accept the format of the new title, the call returns 415. If the new title is empty and the source has no
    /// extension, the call returns 400. It also returns 400 if `destFolderId` is a number that is not a 32-bit integer.
    /// To copy many items without conversion, use `PUT api/2.0/files/fileops/copy`.
    /// If the destination folder is in a full connected storage other than SharePoint, the call returns 400.
    /// The user has to free up space there first.
    /// </remarks>
    /// <summary>
    /// Copy a file
    /// </summary>
    /// <path>api/2.0/files/file/{fileId}/copyas</path>
    [RaisesWebhook(WebhookTrigger.FileCreated)]
    [RaisesWebhook(WebhookTrigger.FileUploaded, When = "as well when the copy is converted to another format")]
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The copy that was created", typeof(FileEntryBaseDto))]
    [SwaggerResponse(400, "The request body cannot be read or has no `destTitle` or `destFolderId`, `destFolderId` is a number that is not a 32-bit integer, the new title is empty while the source file has no extension, the document service refuses the source (it is protected with a password, too large, or cannot be converted to the new format), or the connected storage other than SharePoint that holds the destination folder has no free space left in its own account; free up space there and repeat the call")]
    [SwaggerResponse(402, "The copy does not fit into the storage quota of the portal, the room or the user, or the converted content exceeds the maximum upload size")]
    [SwaggerResponse(403, "The caller may not read the file, the destination folder does not exist, the caller may not create files in it, or the file or the destination lies in a private room")]
    [SwaggerResponse(404, "The file or the destination folder does not exist")]
    [SwaggerResponse(415, "The installation filters uploads and does not accept the format of the new title")]
    [SwaggerResponse(502, "The document service did not answer the conversion request or failed the conversion")]
    [HttpPost("file/{fileId}/copyas")]
    public async Task<FileEntryBaseDto> CopyFileAs(CopyAsRequestDto<T> inDto)
    {
        // ReadInt32Id answers a destFolderId that is not a 32-bit integer with 400; GetInt32 threw a 500.
        return inDto.File.DestFolderId.ValueKind switch
        {
            JsonValueKind.Number => await filesControllerHelper.CopyFileAsAsync(inDto.FileId, FileOperationsManager.ReadInt32Id(inDto.File.DestFolderId), inDto.File.DestTitle, inDto.File.Password, inDto.File.ToForm),
            JsonValueKind.String => await filesControllerHelper.CopyFileAsAsync(inDto.FileId, inDto.File.DestFolderId.GetString(), inDto.File.DestTitle, inDto.File.Password, inDto.File.ToForm),
            _ => null
        };
    }

    /// <remarks>
    /// Creates a file in a folder and returns the stored file. The extension in `title` decides the format. The call
    /// changes a known text, spreadsheet, or presentation extension to DOCX, XLSX, or PPTX. It adds DOCX to a title
    /// without an extension. It keeps an unknown extension and the few formats that the portal stores as they are. With
    /// `enableExternalExt=true`, the call keeps the extension of `title` in lower case and does not change the format.
    /// If `templateId` is set, the call copies that file, which the caller must be able to read. A numeric `templateId`
    /// is set even when it is 0. Otherwise, `formUrl` copies a template file from the template gallery. Without both,
    /// the call uses the blank template of the format in the caller's language. Requires the right to create files in
    /// the folder. Other callers get 403. The call changes data. Do not repeat it. Each call creates another file. The
    /// call returns 403 in the Rooms root, the archive, and the template sections, even for a DocSpace admin. It also
    /// returns 403 for a missing or unreadable `templateId` file. The server downloads `formUrl` only under the address
    /// the installation trusts for the gallery's files. It must have the same scheme, host, and port. Its path must
    /// lie inside the trusted path. It must have no user info. Its path must end with the extension of the stored
    /// title. Any other address, or one that is too long, returns 400, and the server does not request it. An empty
    /// `formUrl` counts as none. With a `templateId`, `formUrl` is not checked, but one over 2048 characters still
    /// returns 400. A `formId` other than 0 returns 400. Send the address of the template file in `formUrl` instead.
    /// With a `formUrl`, the call returns 404 when the installation trusts no address for the gallery's files. It also returns 404 when the host of the file says it has no such file. A string `templateId` that
    /// matches no third-party file also returns 404. The call returns 502 if the host of the file is unreachable or
    /// takes over 30 seconds. It also returns 502 if the host answers with another error or a redirect. The server does
    /// not follow redirects. A file over 50 MB also returns 502. A PDF without
    /// a PDF header in its first 1024 bytes also returns 502. A DOCX, XLSX, or PPTX without a ZIP signature also
    /// returns 502. A failed creation can make up to 3 attempts to get the file. The server counts download requests
    /// per host over 30 seconds. A request fails if it times out or fails before a valid answer. An error status of a
    /// template file is not a failure. The server stops asking that host for 30 seconds after a failed request. This happens when at
    /// least half of 5 or more requests failed. Meanwhile, requests to that host fail immediately, and the call
    /// returns 502. This holds for all portals of the server process. The gallery availability check can still return
    /// `true` then. If the new file exceeds the storage quota, the call returns 402. The call returns 400 if `title` is
    /// missing, empty, or too long. It also returns 400 if `templateId` is a number that is not a 32-bit integer. A
    /// folder id of 0 means My documents of the caller. A guest without My documents gets 404 for it. To create the
    /// file in your own section, use `POST api/2.0/files/@my/file`.
    /// If the folder is in a full connected storage other than SharePoint, the call returns 400.
    /// The user has to free up space there first.
    /// </remarks>
    /// <summary>
    /// Create a file
    /// </summary>
    /// <path>api/2.0/files/{folderId}/file</path>
    [RaisesWebhook(WebhookTrigger.FileCreated)]
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The file created in the folder: its id and the title the portal actually stored, whose extension may differ from the requested one; `thumbnailStatus` says whether the preview is already built", typeof(FileDto<int>))]
    [SwaggerResponse(400, "The request body cannot be read or has no `title`, the title is empty or longer than 165 characters, `templateId` is a number that is not a 32-bit integer, `formId` is not 0, `formUrl` is longer than 2048 characters, is not an absolute address, has user info, lies outside the address the installation trusts for the gallery's files or does not end with the extension of the stored title, or the connected storage other than SharePoint that holds the folder has no free space left in its own account; free up space there and repeat the call")]
    [SwaggerResponse(402, "The new file does not fit into the storage quota of the portal, the room or the user")]
    [SwaggerResponse(403, "The caller may not create files in the folder, the folder does not exist or is a section where files cannot be created, the `templateId` file does not exist or cannot be read, or the file is not a PDF and the folder lies in a form-filling room")]
    [SwaggerResponse(404, "The folder id is 0 and the caller is a guest without My documents, the folder id or `templateId` is a string that is not the id of an item in a known third-party storage, or a `formUrl` is given and the installation trusts no address for the gallery's files or the host of the file said it has no such file")]
    [SwaggerResponse(502, "The host of the `formUrl` file cannot be reached, took more than 30 seconds, answered with another error status or with a redirect, or returned a file over 50 MB, a PDF without a PDF header in its first 1024 bytes, or a DOCX, XLSX, or PPTX without a ZIP signature; or a failed download request left at least half of 5 or more requests to that host within 30 seconds failed (timed out or failed before a valid answer), so the server stops asking it for 30 seconds")]
    [HttpPost("{folderId}/file")]
    public async Task<FileDto<T>> CreateFile(CreateFileRequestDto<T> inDto)
    {
        return await filesControllerHelper.CreateFileAsync(inDto.FolderId, inDto.File.Title, inDto.File.TemplateId, inDto.File.FormUrl, inDto.File.FormId, inDto.File.EnableExternalExt);
    }

    /// <remarks>
    /// Creates an HTML file in a folder from `content`, or saves it as a new version of a file. It returns the stored
    /// file. The call adds `.html` to the title if the title does not end with it. The parameter `createNewIfExist`
    /// works the opposite way to its name. With `true`, the call updates the file with this title and adds a version
    /// to its history. With `false`, the default, each call creates another file with a unique title, such as
    /// `Notes (1).html`. The call never updates a file that is locked, encrypted, in the trash, or open for editing.
    /// It also never updates a file that the caller cannot edit. In these cases, it creates a new file instead.
    /// Requires the right to create files in the folder. Other callers get 403. The call changes data. Do not repeat
    /// it. Each call adds a file or a version. If the folder does not exist, the call returns 404. If the content
    /// exceeds the maximum upload size or the storage quota, the call returns 402. If `content` is missing, the call
    /// returns 400. To create the file in the caller's own section, use `POST api/2.0/files/@my/html`. If the folder is
    /// in a full connected storage other than SharePoint, the call returns 400. The user has to free up space there
    /// first.
    /// </remarks>
    /// <summary>
    /// Create an HTML file
    /// </summary>
    /// <path>api/2.0/files/{folderId}/html</path>
    [RaisesWebhook(WebhookTrigger.FileCreated, When = "for a new file and for a new version of an existing file")]
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The created or updated HTML file", typeof(FileDto<int>))]
    [SwaggerResponse(400, "The request body cannot be read or has no `title` or `content`, or the title is empty, blank or longer than 165 characters, or the connected storage other than SharePoint that holds the folder has no free space left in its own account; free up space there and repeat the call")]
    [SwaggerResponse(402, "The content exceeds the maximum upload size, or the file does not fit into the storage quota of the portal, the room or the user")]
    [SwaggerResponse(403, "The caller may not create files in this folder, the folder is a section where files cannot be created, or the folder lies in a form-filling room, which takes PDF files only")]
    [SwaggerResponse(404, "The folder does not exist")]
    [HttpPost("{folderId}/html")]
    public async Task<FileDto<T>> CreateHtmlFile(CreateTextOrHtmlFileRequestDto<T> inDto)
    {
        return await filesControllerHelper.CreateHtmlFileAsync(inDto.FolderId, inDto.File.Title, inDto.File.Content, !inDto.File.CreateNewIfExist);
    }

    /// <remarks>
    /// Creates a text file in a folder from `content`, or saves it as a new version of a file. It returns the stored
    /// file. The call adds `.txt` to the title, or `.html` if the content has something like an HTML tag. It adds no
    /// extension if the title already ends with it. The parameter `createNewIfExist` works the opposite way to its
    /// name. With `true`, the call updates the file with this title and adds a version to its history. With `false`,
    /// the default, each call creates another file with a unique title, such as `Notes (1).txt`. The call never
    /// updates a file that is locked, encrypted, in the trash, or open for editing. It also never updates a file that
    /// the caller cannot edit. In these cases, it creates a new file instead. Requires the right to create files in
    /// the folder. Other callers get 403. The call changes data. Do not repeat it. Each call adds a file or a
    /// version. If the folder does not exist, the call returns 404. If the content exceeds the maximum upload size or
    /// the storage quota, the call returns 402. If `content` is missing, the call returns 400. To create the file in
    /// your own section, use `POST api/2.0/files/@my/text`.
    /// If the folder is in a full connected storage other than SharePoint, the call returns 400.
    /// The user has to free up space there first.
    /// </remarks>
    /// <summary>
    /// Create a text file
    /// </summary>
    /// <path>api/2.0/files/{folderId}/text</path>
    [RaisesWebhook(WebhookTrigger.FileCreated, When = "for a new file and for a new version of an existing file")]
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The created or updated text file", typeof(FileDto<int>))]
    [SwaggerResponse(400, "The request body cannot be read or has no `title` or `content`, or the title is empty, blank or longer than 165 characters, or the connected storage other than SharePoint that holds the folder has no free space left in its own account; free up space there and repeat the call")]
    [SwaggerResponse(402, "The content exceeds the maximum upload size, or the file does not fit into the storage quota of the portal, the room or the user")]
    [SwaggerResponse(403, "The caller may not create files in this folder, the folder is a section where files cannot be created, or the folder lies in a form-filling room, which takes PDF files only")]
    [SwaggerResponse(404, "The folder does not exist")]
    [HttpPost("{folderId}/text")]
    public async Task<FileDto<T>> CreateTextFile(CreateTextOrHtmlFileRequestDto<T> inDto)
    {
        return await filesControllerHelper.CreateTextFileAsync(inDto.FolderId, inDto.File.Title, inDto.File.Content, !inDto.File.CreateNewIfExist);
    }

    /// <remarks>
    /// Queues the deletion of a file. It returns the file operations of the caller, including this one. By default,
    /// the call moves the file to the trash, where you can restore it. With `immediately=true`, the call deletes the
    /// file for good. It always deletes for good a file in the trash or on a third-party storage. The same applies to
    /// an encrypted file of a private room.
    /// Requires the right to delete the file. Other callers get 403, including an editor. A room manager has this
    /// right, and a content creator has it for their own files. The call queues work. Do not repeat it. A repeat
    /// after the move to the trash deletes the file for good. The file may still be there when the response arrives.
    /// Repeat `GET api/2.0/files/fileops` until the operation has `finished` set to true. Then read its `error` to
    /// learn if the deletion failed. With `deleteAfter=true`,
    /// `GET api/2.0/files/fileops` stops listing the operation when it ends. So you cannot read its result. With
    /// `returnSingleOperation=true`, the call returns only this deletion. If the file is locked by another user or
    /// open for editing, the call returns 403. If no file has this id, the call returns 404. To delete several items,
    /// use `PUT api/2.0/files/fileops/delete`.
    /// </remarks>
    /// <summary>
    /// Delete a file
    /// </summary>
    /// <path>api/2.0/files/file/{fileId}</path>
    /// <collection>list</collection>
    [RaisesWebhook(WebhookTrigger.FileTrashed, When = "once the queued operation moves the file to the trash")]
    [RaisesWebhook(WebhookTrigger.FileDeleted, When = "instead when the file is deleted for good, not moved to the trash")]
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The file operations of the caller, including the deletion just queued", typeof(IAsyncEnumerable<FileOperationDto>))]
    [SwaggerResponse(403, "The caller may not delete the file, or the file is locked by somebody else or open in an editing session")]
    [SwaggerResponse(404, "The file id resolves to nothing")]
    [HttpDelete("file/{fileId}")]
    public async IAsyncEnumerable<FileOperationDto> DeleteFile(DeleteRequestDto<T> inDto)
    {
        var taskId = await fileOperationsManager.Publish([], [inDto.FileId], false, !inDto.File.DeleteAfter, inDto.File.Immediately);

        foreach (var e in await fileOperationsManager.GetOperationResults(inDto.ReturnSingleOperation ? taskId : null))
        {
            yield return await fileOperationDtoHelper.GetAsync(e);
        }
    }

    /// <remarks>
    /// Returns the result of a completed form-filling session. It holds the filled copy, the original form, and the
    /// submission number in the room. It also holds the room and the account that started the filling. Anyone can
    /// call it without signing in. The session id in `fillingSessionId` is the only secret. The call is read-only.
    /// The portal keeps the result only for a limited time after the filling ends. So request it soon after the
    /// document service reports the session id. The call returns 404 for a session that never completed, has expired,
    /// or has a wrong format. If `fillingSessionId` is missing, the call returns 400. To read the filled copy, use
    /// `GET api/2.0/files/file/{fileId}`.
    /// </remarks>
    /// <summary>
    /// Get form-filling result
    /// </summary>
    /// <path>api/2.0/files/file/fillresult</path>
    /// <requiresAuthorization>false</requiresAuthorization>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The result of the completed form-filling session", typeof(FillingFormResultDto<int>))]
    [SwaggerResponse(400, "The `fillingSessionId` is missing or empty")]
    [SwaggerResponse(404, "The portal has no completed form-filling session with this identifier, or its result has expired")]
    [AllowAnonymous]
    [HttpGet("file/fillresult")]
    public async Task<FillingFormResultDto<T>> GetFillResult(GetFillResultRequestDto inDto)
    {
        var completedFormId = await hybridCache.GetOrDefaultAsync<string>(inDto.FillingSessionId);

        if (completedFormId != null)
        {
            return await filesControllerHelper.GetFillResultAsync((T)Convert.ChangeType(completedFormId, typeof(T)));
        }
        throw new ItemNotFoundException();
    }

    /// <remarks>
    /// Returns what an editor needs to show the changes of one file version. It holds the address, key, and format of
    /// the version, and the same for the version before it. It also holds the address of the changes and a token that
    /// signs the answer for the document service. A `version` of 0 means the current version. Requires the right to
    /// read the file history, which editing access gives. Other callers get 403, including read-only and commenting
    /// access. An anonymous caller and a file in a third-party storage also get 403. The call is read-only. The
    /// fields `changesUrl` and `previous` are set only if the portal stored the changes of the version. An editing
    /// session stores them, and an uploaded version has none. If there is no earlier version, `previous` points to a
    /// blank template. The addresses carry their own time-limited keys. If the file or the version does not exist,
    /// the call returns 404. To list the versions, use `GET api/2.0/files/file/{fileId}/edit/history`.
    /// An encrypted file of a private room returns 403 for every caller.
    /// </remarks>
    /// <summary>
    /// Get changes URL
    /// </summary>
    /// <path>api/2.0/files/file/{fileId}/edit/diff</path>
    /// <requiresAuthorization>false</requiresAuthorization>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The addresses and keys the editor needs to show the changes", typeof(EditHistoryDataDto))]
    [SwaggerResponse(403, "The caller may not read the history of the file (an anonymous caller, read-only or commenting access), or the file lies in a third-party storage, or the file is an encrypted file of a private room")]
    [SwaggerResponse(404, "The file id, or the requested version of it, resolves to nothing")]
    [AllowAnonymous]
    [HttpGet("file/{fileId}/edit/diff")]
    public async Task<EditHistoryDataDto> GetEditDiffUrl(EditDiffUrlRequestDto<T> inDto)
    {
        var version = inDto.Version;
        var fileId = inDto.FileId;

        var fileDao = daoFactory.GetFileDao<T>();

        var file = version > 0
            ? await fileDao.GetFileAsync(fileId, version)
            : await fileDao.GetFileAsync(fileId);

        if (file == null)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
    }

        if (!await fileSecurity.CanReadHistoryAsync(file))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_ReadFile);
        }

        if (file.ProviderEntry)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_BadRequest);
        }

        var result = new EditHistoryDataDto
        {
            FileType = file.ConvertedExtension.Trim('.'),
            Key = await documentServiceHelper.GetDocKeyAsync(file),
            Url = documentServiceConnector.ReplaceCommunityAddress(pathProvider.GetFileStreamUrl(file)),
            Version = version
        };

        if (await fileDao.ContainChangesAsync(file.Id, file.Version))
        {
            string previousKey;
            string sourceFileUrl;
            string sourceExt;

            var history = await fileDao.GetFileHistoryAsync(file.Id).ToListAsync();
            var previousFileStable = history.OrderByDescending(r => r.Version).FirstOrDefault(r => r.Version < file.Version);
            if (previousFileStable != null)
            {
                sourceFileUrl = pathProvider.GetFileStreamUrl(previousFileStable);
                sourceExt = previousFileStable.ConvertedExtension;

                previousKey = await documentServiceHelper.GetDocKeyAsync(previousFileStable);
            }
            else
            {
                var culture = (await userManager.GetUsersAsync(authContext.CurrentAccount.ID)).GetCulture();
                var storeTemplate = await globalStore.GetStoreTemplateAsync();
                var fileExt = FileUtility.GetFileExtension(file.Title);
                var path = await globalStore.GetNewDocTemplatePath(storeTemplate, fileExt, culture);
                var uri = await storeTemplate.GetUriAsync("", path);

                sourceFileUrl = baseCommonLinkUtility.GetFullAbsolutePath(uri.ToString());
                sourceExt = fileExt.Trim('.');

                previousKey = DocumentServiceConnector.GenerateRevisionId(Guid.NewGuid().ToString());
            }

            result.Previous = new EditHistoryUrlDto { Key = previousKey, Url = documentServiceConnector.ReplaceCommunityAddress(sourceFileUrl), FileType = sourceExt.Trim('.') };

            result.ChangesUrl = documentServiceConnector.ReplaceCommunityAddress(pathProvider.GetFileChangesUrl(file));
        }

        result.Token = documentServiceHelper.GetSignature(result);

        return result;
    }

    /// <remarks>
    /// Returns the editing revisions of a file, oldest first. The list has only the versions that a person saved,
    /// without the autosaves of editing sessions. That is how it differs from
    /// `GET api/2.0/files/file/{fileId}/history`. Requires the right to read the file history, which editing access
    /// gives. Other callers get 403, including read-only and commenting access. An anonymous caller and a file in a
    /// third-party storage also get 403. The call is read-only. If no file has this id, the call returns 404. To show
    /// the changes of a version, use `GET api/2.0/files/file/{fileId}/edit/diff`. To restore a version, use
    /// `POST api/2.0/files/file/{fileId}/restoreversion`.
    /// An encrypted file of a private room returns 403 for every caller.
    /// </remarks>
    /// <summary>
    /// Get version history
    /// </summary>
    /// <path>api/2.0/files/file/{fileId}/edit/history</path>
    /// <collection>list</collection>
    /// <requiresAuthorization>false</requiresAuthorization>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The editing revisions of the file, oldest first", typeof(IAsyncEnumerable<EditHistoryDto>))]
    [SwaggerResponse(403, "The caller may not read the history of the file (an anonymous caller, read-only or commenting access), or the file lies in a third-party storage, or the file is an encrypted file of a private room")]
    [SwaggerResponse(404, "The file id resolves to nothing")]
    [AllowAnonymous]
    [HttpGet("file/{fileId}/edit/history")]
    public IAsyncEnumerable<EditHistoryDto> GetEditHistory(FileIdRequestDto<T> inDto)
    {
        return fileStorageService.GetEditHistoryAsync(inDto.FileId).Select(editHistoryMapper.MapToDto);
    }

    /// <remarks>
    /// Returns a file with its state for the caller. The state includes the actions that the caller may perform and the
    /// sharing rights that give access. A `version` of -1 means the current version. Requires read access to the file.
    /// Other callers get 403. An anonymous caller without an external link gets 401. The call is read-only. Some files
    /// lie in another person's section, in a folder that the caller cannot read. For them, the answer names the Shared
    /// with me section as the folder. If the file or the version does not exist, the call returns 404. For a caller who
    /// may only fill forms, a form whose filling has not started also returns 404. To read every version, use `GET
    /// api/2.0/files/file/{fileId}/history`. While the end-to-end encrypted rooms app is off, a private room and its
    /// items also return 404.
    /// </remarks>
    /// <summary>
    /// Get file information
    /// </summary>
    /// <path>api/2.0/files/file/{fileId}</path>
    /// <requiresAuthorization>false</requiresAuthorization>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The file as it is stored, with the state it has for the caller", typeof(FileDto<int>))]
    [SwaggerResponse(401, "An anonymous caller has no external link")]
    [SwaggerResponse(403, "The caller cannot read the file")]
    [SwaggerResponse(404, "The file id, or the requested version of it, resolves to nothing, or the file is a PDF form in a form-filling room whose filling has not started and the caller may only fill forms there, or it is a private room or lies in one while the encrypted rooms app is off")]
    [AllowAnonymous]
    [HttpGet("file/{fileId}")]
    public async Task<FileDto<T>> GetFileInfo(FileInfoRequestDto<T> inDto)
    {
        return await filesControllerHelper.GetFileInfoAsync(inDto.FileId, inDto.Version);
    }


    /// <remarks>
    /// Returns every stored version of a file, newest first, each in the shape of a file. Unlike the list of
    /// `GET api/2.0/files/file/{fileId}/edit/history`, this list includes the autosaves of editing sessions. Requires
    /// the right to read the file history. Other callers get 403, including a DocSpace admin with only read access
    /// and an anonymous caller. In a room, a room manager and a content creator have this right. In a personal
    /// section, editing access is enough. The call is read-only. If no file has this id, the call also returns 403.
    /// If `fileId` is neither a number nor the id of a third-party file, the call returns 404. To restore a version,
    /// use `POST api/2.0/files/file/{fileId}/restoreversion`. To close or reopen a revision group, use
    /// `PUT api/2.0/files/file/{fileId}/history`.
    /// An encrypted file of a private room returns 403 for every caller.
    /// </remarks>
    /// <summary>
    /// Get file versions
    /// </summary>
    /// <path>api/2.0/files/file/{fileId}/history</path>
    /// <collection>list</collection>
    /// <requiresAuthorization>false</requiresAuthorization>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "Every stored version of the file, newest first", typeof(IAsyncEnumerable<FileDto<int>>))]
    [SwaggerResponse(403, "The caller may not read the history of the file, or the file id resolves to nothing, or the file is an encrypted file of a private room")]
    [SwaggerResponse(404, "The file id is neither a number nor the id of a file in a known third-party storage")]
    [AllowAnonymous]
    [HttpGet("file/{fileId}/history")]
    public IAsyncEnumerable<FileDto<T>> GetFileVersionInfo(FileIdRequestDto<T> inDto)
    {
        return filesControllerHelper.GetFileVersionInfoAsync(inDto.FileId);
    }

    /// <remarks>
    /// Locks a file so that only its owner and room managers can change it, or removes the lock. It returns the file
    /// with its lock state. With `lockFile=true`, the call removes all other users from the editing session of the
    /// file. The lock then blocks editing, renaming, and deleting for everyone except its owner and room managers. With
    /// `lockFile=false`, the call adds a note about the unlock to the comment of the current version. A file in a
    /// third-party storage gets no note. Requires the right to lock the file, which a room manager and a content
    /// creator have. Other callers get 403. A file in the trash also returns 403. Only a room manager can remove a lock
    /// that another user set. The call changes data. You can repeat it with the same body. A repeated call changes
    /// nothing and returns the file again. If no file has this id, the call returns 404.
    /// An encrypted file of a private room returns 403 for every caller.
    /// </remarks>
    /// <summary>
    /// Lock a file
    /// </summary>
    /// <path>api/2.0/files/file/{fileId}/lock</path>
    [RaisesWebhook(WebhookTrigger.FileUpdated, When = "on every call, even one that changes nothing, and twice for an unlock in portal storage")]
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The file with its lock state as it now stands", typeof(FileDto<int>))]
    [SwaggerResponse(403, "The caller may not lock or unlock the file, or the file is an encrypted file of a private room")]
    [SwaggerResponse(404, "The file id resolves to nothing")]
    [HttpPut("file/{fileId}/lock")]
    public async Task<FileDto<T>> LockFile(LockFileRequestDto<T> inDto)
    {
        return await filesControllerHelper.LockFileAsync(inDto.FileId, inDto.File.LockFile);
    }

    /// <remarks>
    /// Turns the Custom Filter mode of a spreadsheet on or off and returns the file. In this mode, the sorting and
    /// filters of one user are visible only to that user. With the mode off, all users share the filters again.
    /// Turning it on removes other users from the editing session. Requires the right to use the mode, which a room
    /// manager has. Other callers get 403, including read-only access. Only the user who turned the mode on, a room
    /// manager, or a DocSpace admin can turn it off. Other users get 403. The call
    /// changes data, and you can repeat it with the same body. If the format does not support the mode, the call
    /// returns 400. If no file has this id, the call returns 404.
    /// An encrypted file of a private room returns 403 for every caller.
    /// </remarks>
    /// <summary>
    /// Set the Custom Filter editing mode
    /// </summary>
    /// <path>api/2.0/files/file/{fileId}/customfilter</path>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The spreadsheet with its Custom Filter state as it now stands", typeof(FileDto<int>))]
    [SwaggerResponse(400, "The file is not in a format that supports the Custom Filter mode")]
    [SwaggerResponse(403, "The caller may not use the Custom Filter mode on the file, or somebody else switched the mode on and the caller is neither a room manager nor a DocSpace admin, or the file is an encrypted file of a private room")]
    [SwaggerResponse(404, "The file id resolves to nothing")]
    [HttpPut("file/{fileId}/customfilter")]
    public async Task<FileDto<T>> SetCustomFilterTag(FileCustomFilterRequestDto<T> inDto)
    {
        var result = await fileStorageService.SetCustomFilterTagAsync(inDto.FileId, inDto.Parameters.Enabled);

        return await _fileDtoHelper.GetAsync(result);
    }

    /// <remarks>
    /// Restores an earlier version of a file and returns the editing revisions after the restore. The call stores the
    /// content of the version again as a new version, with a comment that names it. The versions in between stay.
    /// With `url`, the call takes the content from that address instead. The document service uses it to return a
    /// document with some changes rolled back. Requires the right to change the version history. Other callers
    /// get 403, including an anonymous caller. With `url`, the call also requires editing access. The call changes
    /// data. Do not repeat it. Each call adds another version. The call deletes the links to drafts of the file. It
    /// marks the file as new for the other users who can read it. If `version` is missing or is the current version,
    /// the call returns 400. Without `url`, a `version` above the current one copies the current version. If the file
    /// or the version does not exist, the call returns 404. If the content exceeds
    /// the storage quota, the call returns 402. A file that another user locked also returns 403. Without `url`, the
    /// call does not work for an encrypted file or a file that someone is editing. It also does not work for a file in
    /// the trash or on a third-party storage.
    /// </remarks>
    /// <summary>
    /// Restore a file version
    /// </summary>
    /// <path>api/2.0/files/file/{fileId}/restoreversion</path>
    /// <collection>list</collection>
    /// <requiresAuthorization>false</requiresAuthorization>
    [RaisesWebhook(WebhookTrigger.FileUpdated)]
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The editing revisions of the file after the restore", typeof(IAsyncEnumerable<EditHistoryDto>))]
    [SwaggerResponse(400, "The version is missing or is already the current one, `url` is not an absolute address, or the document service refuses to convert the content at `url`")]
    [SwaggerResponse(402, "The restored content does not fit into the storage quota")]
    [SwaggerResponse(403, "The caller may not change the version history of the file, the file is locked by somebody else, or, with `url`, the caller may not edit the file or the file is being edited")]
    [SwaggerResponse(404, "The file id or the requested version resolves to nothing")]
    [SwaggerResponse(502, "With `url`, the address did not answer or answered with an error, or the document service failed to convert the content")]
    [AllowAnonymous]
    [HttpPost("file/{fileId}/restoreversion")]
    public IAsyncEnumerable<EditHistoryDto> RestoreFileVersion(RestoreVersionRequestDto<T> inDto)
    {
        return fileStorageService.RestoreVersionAsync(inDto.FileId, inDto.Version, inDto.Url).Select(editHistoryMapper.MapToDto);
    }

    /// <remarks>
    /// Starts the conversion of a file into an editable format and returns the conversion entry to poll. You can omit
    /// the whole body. If `outputType` is empty, the call uses the default format for the type of the file. With
    /// `createNewIfExist=true`, the call creates a new file beside the source. With `false`, the default, it replaces
    /// the converted file that already exists. With `sync=true`, the call converts within the request and returns the
    /// finished result. Use it only for small documents. Requires the right to convert the file, which a room manager
    /// and a content creator have. Other callers get 403. Without `sync`, the call queues work. While a queued
    /// conversion runs, a repeated call without `sync` queues nothing. Otherwise, each call converts the file again.
    /// After this call, repeat `GET api/2.0/files/file/{fileId}/checkconversion` until `progress` is 100. Then read the
    /// converted file from `file`. If the format needs no conversion, the call queues nothing and returns the current
    /// status. For a file that needs conversion, an `outputType` it cannot convert to returns 400. To save a PDF copy
    /// in another folder, use `POST api/2.0/files/file/{id}/saveaspdf`.
    /// </remarks>
    /// <summary>
    /// Start file conversion
    /// </summary>
    /// <path>api/2.0/files/file/{fileId}/checkconversion</path>
    /// <collection>list</collection>
    [Tags("Files / Operations")]
    [SwaggerResponse(200, "The conversion entry to poll, or the finished result when the conversion is synchronous", typeof(IAsyncEnumerable<ConversationResultDto>))]
    [SwaggerResponse(400, "`outputType` names a format the portal cannot convert this file to")]
    [SwaggerResponse(403, "The caller may not convert the file")]
    [HttpPut("file/{fileId}/checkconversion")]
    public IAsyncEnumerable<ConversationResultDto> StartFileConversion(StartConversionRequestDto<T> inDto)
    {
        inDto.CheckConversion ??= new CheckConversionRequestDto<T>();
        inDto.CheckConversion.FileId = inDto.FileId;

        return filesControllerHelper.StartConversionAsync(inDto.CheckConversion);
    }

    /// <remarks>
    /// Changes the comment of one version of a file and returns the stored comment. An empty comment clears it.
    /// Requires the right to change the version history, which a room manager and a content creator have. Other
    /// callers get 403, including an editor of another user's file. The call changes data, and you can repeat it with
    /// the same body. If the version does not exist, the call returns 400. If no file has this id, the call
    /// returns 404. A file that another user locked or a file in the trash also returns 403. An encrypted file of a
    /// private room returns 403 for every caller. To read the comments of all versions, use
    /// `GET api/2.0/files/file/{fileId}/edit/history`.
    /// </remarks>
    /// <summary>
    /// Update a comment
    /// </summary>
    /// <path>api/2.0/files/file/{fileId}/comment</path>
    [RaisesWebhook(WebhookTrigger.FileUpdated)]
    [Tags("Files / Operations")]
    [SwaggerResponse(200, "The comment as it was stored", typeof(string))]
    [SwaggerResponse(400, "The request body cannot be read or has no `version`, the version is below 1 or does not exist, or the comment is longer than 255 characters")]
    [SwaggerResponse(403, "The caller may not change the version history of the file, the file is locked by somebody else, or it is an encrypted file of a private room")]
    [SwaggerResponse(404, "The file id resolves to nothing")]
    [HttpPut("file/{fileId}/comment")]
    public async Task<string> UpdateFileComment(UpdateCommentRequestDto<T> inDto)
    {
        return await filesControllerHelper.UpdateCommentAsync(inDto.FileId, inDto.File.Version, inDto.File.Comment);
    }

    /// <remarks>
    /// Renames a file, restores one of its versions, or both, and returns the file. A non-empty `title` renames the
    /// file but keeps the stored extension. So a rename cannot change the format. An empty `title` keeps the name. A
    /// `lastVersion` above 0 restores that version as `POST api/2.0/files/file/{fileId}/restoreversion` does. With
    /// both fields empty, the call only reads the file. Requires editing access to the file. Other callers get 403,
    /// including a DocSpace admin who is not a room member. Renaming the file of another user also requires the room
    /// manager role. A content creator can rename their own files. An anonymous caller without an external link
    /// gets 401. The call changes data. You can repeat a rename with the same body, but each restore adds a version.
    /// In Dropbox, SharePoint, and WebDAV storages, a rename changes the file id. A repeat then needs the new id from
    /// the response. A rename marks the file as new for the other users who can read it. If `lastVersion` is the
    /// current version, the call returns 400. A `lastVersion` above the current one copies the current version. If
    /// the file or `lastVersion` does not exist, the call returns 404. For
    /// a caller who may only fill forms, a form whose filling has not started also returns 404. If the restore
    /// exceeds the room or user storage quota, the call returns 402. A file that another user locked also returns 403.
    /// If the file is in a full connected storage other than SharePoint, the call can return 400. The user has to free
    /// up space there first.
    /// An encrypted file of a private room returns 403 for every caller.
    /// </remarks>
    /// <summary>
    /// Update a file
    /// </summary>
    /// <path>api/2.0/files/file/{fileId}</path>
    /// <requiresAuthorization>false</requiresAuthorization>
    [RaisesWebhook(WebhookTrigger.FileUpdated, When = "for a rename that takes effect, and again for a switch to `lastVersion`")]
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The file after the rename, the restore, or both", typeof(FileDto<int>))]
    [SwaggerResponse(400, "The title is longer than 165 characters, or `lastVersion` is the current version, or the connected storage other than SharePoint that holds the file has no free space left in its own account; free up space there and repeat the call")]
    [SwaggerResponse(401, "An anonymous caller has no external link")]
    [SwaggerResponse(402, "Restoring `lastVersion` needs more space than the room or user storage quota leaves")]
    [SwaggerResponse(403, "The caller may not read or rename the file or change its version, or the file is locked by somebody else, or the file is an encrypted file of a private room")]
    [SwaggerResponse(404, "The file id, or `lastVersion` of it, resolves to nothing, or the file is a PDF form in a form-filling room whose filling has not started and the caller may only fill forms there")]
    [AllowAnonymous]
    [HttpPut("file/{fileId}")]
    public async Task<FileDto<T>> UpdateFile(UpdateFileRequestDto<T> inDto)
    {
        return await filesControllerHelper.UpdateFileAsync(inDto.FileId, inDto.File.Title, inDto.File.LastVersion);
    }

    /// <remarks>
    /// Replaces the content of a file with an uploaded file and returns the updated file. The call takes the first
    /// file of the form, or the `file` field if the form has none. Requires editing access to the file. Other callers
    /// get 403. The call changes data. Do not repeat it. Each call saves the content again. If no file has this id,
    /// the call returns 404.
    /// </remarks>
    /// <summary>Update file contents</summary>
    /// <path>api/2.0/files/{fileId}/update</path>
    [RaisesWebhook(WebhookTrigger.FileUpdated)]
    [ApiExplorerSettings(IgnoreApi = true)]
    [Tags("Files / Files")]
    [SwaggerResponse(200, "Updated file information", typeof(FileDto<int>))]
    [SwaggerResponse(403, "The caller may not edit the file")]
    [SwaggerResponse(404, "File not found")]
    [HttpPut("{fileId}/update")]
    public async Task<FileDto<T>> UpdateFileStreamFromForm(FileStreamRequestDto<T> inDto)
    {
        IEnumerable<IFormFile> files = Request.Form.Files;
        var file = files.Any() ? files.First() : inDto.File;

        return await filesControllerHelper.UpdateFileStreamAsync(file.OpenReadStream(), inDto.FileId, inDto.FileExtension, inDto.Encrypted, inDto.Forcesave);
    }

    /// <remarks>
    /// Returns the primary external link of a file, and creates it if the file has none. The body sets only a new link: its
    /// rights, lifetime, password, download restriction, and sign-in requirement. In a personal section, a link without
    /// `expirationDate` never expires. A new link to a PDF allows filling, except in a public room, where it is read-only.
    /// For a form in a form-filling room, the call returns the link of the room. Requires the right to share the file,
    /// except in a private room. Other callers get 403. The call changes data only when it creates the link. You can repeat
    /// it. Later calls return the existing link and ignore the body. If the primary link was revoked, the call creates a
    /// new one with a new ID. Until then, `GET api/2.0/files/file/{id}/link` returns 404. The call returns 403 if links to
    /// this file cannot have this access level, or the link limit is reached. It also returns 403 if the portal allows
    /// external links only in public rooms. It returns 400 if the password does not meet the password policy or
    /// `expirationDate` is over 10 years ahead. If no file has this id, the call returns 404. The address is in
    /// `sharedTo.shareLink`. To change the link, use `PUT api/2.0/files/file/{id}/links`. On an item of a private room, a
    /// link needs `linkPublicKey`, `linkPrivateKeyEnc`, and `linkProofHash`. It may also carry `linkSecretWraps`, the
    /// link's secret wrapped for the room owner and room managers. Such a link is read-only and takes
    /// `passwordRequired` instead of `password`. A new link without `passwordRequired` asks for a password. Only a file
    /// link with `expirationDate` may set `passwordRequired` to false. On other items, the call ignores
    /// `passwordRequired`, `linkSecretWraps`, and the key fields. A visitor opens such a link only with its proof,
    /// through `POST api/2.0/files/share/{key}/password`. In a private room, only the room owner and room managers
    /// create links. Other callers get 403. Such a link without key fields also returns 403. One with other access or
    /// with `denyDownload` also returns 403. It also returns 403 if `passwordRequired` is false on any other link. Such
    /// links are closed while the portal setting for them or the encrypted rooms app is off. An archived room and a
    /// Virtual Data Room that restricts downloading also close them. Then the call returns 403. It returns 400 if
    /// `linkPublicKey` or `linkProofHash` is not base64 of 32 bytes. An empty or too long `linkPrivateKeyEnc` also
    /// returns 400. A sent `password` also returns 400. A wrap in `linkSecretWraps` for anybody but the room owner and
    /// room managers also returns 400.
    /// </remarks>
    /// <summary>
    /// Create the file primary external link
    /// </summary>
    /// <path>api/2.0/files/file/{id}/link</path>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The primary external link of the file", typeof(FileShareDto))]
    [SwaggerResponse(400, "The title or password is longer than 255 characters, the password does not meet the portal password policy, or `expirationDate` lies more than 10 years ahead, a key field of a link of a private item is not of its size or not canonical base64, such a link carries `password`, or `linkSecretWraps` names anybody but the room owner and room managers")]
    [SwaggerResponse(403, "The caller may not share the file or, in a private room, manage its links, the access level is not available for links to this file, the link limit is reached, or the admin restricts external links to public rooms, or a link of a private item lacks key fields, asks for more than reading or for `denyDownload`, or breaks the `passwordRequired` rule, or links of private items are closed by the portal setting, the encrypted rooms app, an archived room, or a Virtual Data Room that restricts downloading")]
    [SwaggerResponse(404, "The file does not exist")]
    [HttpPost("file/{id}/link")]
    public async Task<FileShareDto> CreateFilePrimaryExternalLink(FileLinkRequestDto<T> inDto)
    {
        var linkAce = await fileStorageService.GetPrimaryExternalLinkAsync(
            inDto.Id,
            FileEntryType.File,
            inDto.File.Access,
            expirationDate: inDto.File.ExpirationDate,
            requiredAuth: inDto.File.Internal,
            allowUnlimitedDate: true,
            denyDownload: inDto.File.DenyDownload,
            password: inDto.File.Password,
            recreateRevoked: true,
            keyMaterial: LinkKeyMaterial.From(inDto.File.LinkPublicKey, inDto.File.LinkPrivateKeyEnc, inDto.File.LinkProofHash, inDto.File.LinkSecretWraps.Map()),
            passwordRequired: inDto.File.PasswordRequired);

        return await fileShareDtoHelper.Get(linkAce);
    }

    /// <remarks>
    /// Returns the primary external link of a file, and creates it on the first call if the file has none. The new link
    /// has read rights, no password, and no expiration date. For a PDF form in a form-filling room, the call returns
    /// the link of the room. Requires the right to share the file, which its author and a room manager have. Other
    /// callers get 403. In a private room, only the room owner and room managers get the link. There the call never
    /// creates one. If the file has no link, it returns 403. An anonymous caller gets 401. The call changes data only
    /// on the first call, and later calls return the same link. If the primary link was revoked, the call returns 404
    /// and does not create it again. The address is in `sharedTo.shareLink`. If `count` is outside its allowed range,
    /// the call returns 400. To list all links of the file, use `GET api/2.0/files/file/{id}/links`.
    /// </remarks>
    /// <summary>
    /// Get the file primary external link
    /// </summary>
    /// <path>api/2.0/files/file/{id}/link</path>
    /// <requiresAuthorization>false</requiresAuthorization>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The primary external link of the file", typeof(FileShareDto))]
    [SwaggerResponse(400, "A parameter has the wrong type, or the `count` is outside its allowed range")]
    [SwaggerResponse(401, "An anonymous caller has no external link")]
    [SwaggerResponse(403, "The caller may not share the file")]
    [SwaggerResponse(404, "The file does not exist, or its primary link was revoked")]
    [AllowAnonymous]
    [HttpGet("file/{id}/link")]
    public async Task<FileShareDto> GetFilePrimaryExternalLink(FilePrimaryIdRequestDto<T> inDto)
    {
        var linkAce = await fileStorageService.GetPrimaryExternalLinkAsync(inDto.Id, FileEntryType.File, allowUnlimitedDate: true);

        return await fileShareDtoHelper.Get(linkAce);
    }

    /// <remarks>
    /// Returns the external links of a file. Requires read access to the file. Other callers get 403. A caller who
    /// cannot share the file gets no links, except in a public room, where reading links is enough. In a private room,
    /// the room owner and room managers see the links of its files. The call is read-only. The response headers carry
    /// the total number of links, not the body. A file without links returns an empty list. The list includes the
    /// primary link after `GET api/2.0/files/file/{id}/link` creates it. For a PDF form in a form-filling room, the
    /// call adds the link of the room at the end. If no file has this id, the call returns 404. If `count` is outside
    /// its allowed range, the call returns 400. To change or revoke a link, use `PUT api/2.0/files/file/{id}/links`
    /// with its id.
    /// </remarks>
    /// <summary>
    /// Get file external links
    /// </summary>
    /// <path>api/2.0/files/file/{id}/links</path>
    /// <collection>list</collection>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The external links of the file", typeof(IAsyncEnumerable<FileShareDto>))]
    [SwaggerResponse(400, "A parameter has the wrong type, or the `count` is outside its allowed range")]
    [SwaggerResponse(403, "The caller cannot read the file")]
    [SwaggerResponse(404, "The file id resolves to nothing")]
    [HttpGet("file/{id}/links")]
    public async IAsyncEnumerable<FileShareDto> GetFileLinks(FilePrimaryIdRequestDto<T> inDto)
    {
        var offset = inDto.StartIndex;
        var count = inDto.Count;

        var totalCount = await fileStorageService.GetPureSharesCountAsync(inDto.Id, FileEntryType.File, ShareFilterType.ExternalLink, null);

        apiContext.SetCount(Math.Min(totalCount - offset, count)).SetTotalCount(totalCount);

        await foreach (var ace in fileStorageService.GetPureSharesAsync(inDto.Id, FileEntryType.File, ShareFilterType.ExternalLink, null, offset, count))
        {
            yield return await fileShareDtoHelper.Get(ace);
        }
    }

    /// <remarks>
    /// Creates an external link of a file, or changes or revokes one, and returns the link. The value of `linkId`
    /// decides the action. An unused id, including the empty one, creates a link. The id of an existing link changes
    /// that link. The call applies every field each time, so a field that you leave out goes back to its default. An
    /// `access` of `None` revokes the link, and the call returns an empty body. A later read does not create a revoked
    /// primary link again. With `primary=true`, the link becomes the primary link of the file. For a PDF form in a
    /// form-filling room, `FillForms` and `None` change the link of the room. Requires the right to share the file,
    /// except in a private room. Other callers get 403. The call changes data. Do not repeat a call with an empty
    /// `linkId`. Each such call creates another link. With any other `linkId`, you can repeat it with the same body.
    /// The call returns 403 if links to this file cannot have this access level, or the link limit is reached. It also
    /// returns 403 if the portal settings for external links forbid the change. It returns 400 if the password does not
    /// meet the password policy or `expirationDate` is over 10 years ahead. A past `expirationDate` leaves the date of
    /// the link as it is. If no file has this id, the call returns 404. On an item of a private room, a new link needs `linkPublicKey`, `linkPrivateKeyEnc`, and `linkProofHash`. A
    /// change of a link may leave them out. It may send only `linkSecretWraps`, to add a manager's wrap of the link's
    /// secret. A new password sends a new `linkPrivateKeyEnc` and `linkProofHash` with the same `linkPublicKey`. Such a
    /// link is read-only and takes `passwordRequired` instead of `password`. A new link without `passwordRequired` asks
    /// for a password. A changed link keeps its value, and only new key fields may change it. Only a file link with
    /// `expirationDate` may set `passwordRequired` to false. On other items, the call ignores `passwordRequired`,
    /// `linkSecretWraps`, and the key fields. A visitor opens such a link only with its proof, through `POST
    /// api/2.0/files/share/{key}/password`. In a private room, only the room owner and room managers set and revoke
    /// links. Other callers get 403. A new such link without key fields also returns 403. One with other access or with
    /// `denyDownload` also returns 403. It also returns 403 if `passwordRequired` is false on any other link. Such
    /// links are closed while the portal setting for them or the encrypted rooms app is off. An archived room and a
    /// Virtual Data Room that restricts downloading also close them. Then setting a link returns 403. Revoking returns
    /// 403 too in an archived room and while the app is off. It returns 400 if `linkPublicKey` or `linkProofHash` is
    /// not base64 of 32 bytes. An empty or too long `linkPrivateKeyEnc` also returns 400. A sent `password` also
    /// returns 400. A wrap in `linkSecretWraps` for anybody but the room owner and room managers also returns 400. A
    /// new `linkId` that belongs to a user, a group, or another link also returns 400. A changed link with another
    /// `linkPublicKey` also returns 400. A changed `passwordRequired` without new key fields also returns 400. A change
    /// made while the link is being revoked returns 404. A change sent after the revocation sets a new link
    /// under that id.
    /// </remarks>
    /// <summary>
    /// Set a file external link
    /// </summary>
    /// <path>api/2.0/files/file/{id}/links</path>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The link as it now stands, or nothing when it was revoked", typeof(FileShareDto))]
    [SwaggerResponse(400, "The title or password is longer than 255 characters, the password does not meet the portal password policy, or `expirationDate` lies more than 10 years ahead, a key field of a link of a private item is not of its size or not canonical base64, such a link carries `password`, a new `linkId` belongs to a user, a group, or another link, `linkSecretWraps` names anybody but the room owner and room managers, a changed link carries another `linkPublicKey`, or a changed `passwordRequired` comes without new key fields")]
    [SwaggerResponse(403, "The caller may not share the file or, in a private room, manage its links, the access level is not available for links to this file, the link limit is reached, or the admin's restriction on external links forbids the change, or a link of a private item lacks key fields, asks for more than reading or for `denyDownload`, or breaks the `passwordRequired` rule, or links of private items are closed by the portal setting, the encrypted rooms app, an archived room, or a Virtual Data Room that restricts downloading")]
    [SwaggerResponse(404, "The file id resolves to nothing, or a revocation of the link took effect while the change was under way")]
    [HttpPut("file/{id}/links")]
    public async Task<FileShareDto> SetFileExternalLink(FileLinkRequestDto<T> inDto)
    {
        var linkAce = await fileStorageService.SetExternalLinkAsync(
            inDto.Id,
            FileEntryType.File,
            inDto.File.LinkId,
            inDto.File.Title,
            inDto.File.Access,
            inDto.File.ExpirationDate,
            inDto.File.Password,
            inDto.File.DenyDownload,
            inDto.File.Internal,
            inDto.File.Primary,
            LinkKeyMaterial.From(inDto.File.LinkPublicKey, inDto.File.LinkPrivateKeyEnc, inDto.File.LinkProofHash, inDto.File.LinkSecretWraps.Map()),
            inDto.File.PasswordRequired);

        return linkAce is not null ? await fileShareDtoHelper.Get(linkAce) : null;
    }

    /// <remarks>
    /// Moves a file to a position in its folder and returns the file with its new `order`. Positions start at 1. The
    /// call shifts the file at that position and all files after it, so the folder has no gaps. A position past the
    /// end puts the file last. In a dotted path such as `1.2.3`, the call reads only the last part. The order matters
    /// only in rooms with indexed contents. Elsewhere, the call stores it, but nothing uses it. Requires editing
    /// access to the file. Other callers get 403. The call changes data, and you can repeat it with the same body. If
    /// no file has this id, the call returns 404. If `order` is below 1 or is not a number, the call returns 400. To
    /// move several items, use `PUT api/2.0/files/order`.
    /// </remarks>
    /// <summary>
    /// Set file order
    /// </summary>
    /// <path>api/2.0/files/{fileId}/order</path>
    [RaisesWebhook(WebhookTrigger.FileUpdated, When = "when the order changes")]
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The file with the position it now holds", typeof(FileDto<int>))]
    [SwaggerResponse(400, "The request body cannot be read, or `order` is below 1 or is neither a number nor a dotted path ending in one")]
    [SwaggerResponse(403, "The caller may not reorder this file")]
    [SwaggerResponse(404, "The file does not exist")]
    [HttpPut("{fileId}/order")]
    public async Task<FileDto<T>> SetFileOrder(OrderFileRequestDto<T> inDto)
    {
        var file = await fileStorageService.SetFileOrder(inDto.FileId, inDto.Order.Order);

        return await _fileDtoHelper.GetAsync(file);
    }

    /// <remarks>
    /// Moves several files and folders to new positions and returns the moved entries with their positions. Each item
    /// of `items` names an entry, its type, and its position from 1. In a dotted path such as `1.2.3`, the call reads
    /// only the last part. The call applies the items one by one in the sent order, and each item shifts its
    /// neighbors. So the result depends on the order of `items`. Requires the right to manage the room of every
    /// entry, which a room manager has. Other callers get 403. An entry outside a room also returns 403. The call
    /// changes data, and you can repeat it with the same body. The request is not one transaction. If an item fails,
    /// the items before it stay moved. The order matters only in rooms with indexed contents. If an entry does not
    /// exist or has the wrong `entryType`, the call returns 404. If an `order` is below 1 or is not a number, the
    /// call returns 400. For one file, use `PUT api/2.0/files/{fileId}/order`.
    /// </remarks>
    /// <summary>
    /// Set order of files
    /// </summary>
    /// <path>api/2.0/files/order</path>
    /// <collection>list</collection>
    [RaisesWebhook(WebhookTrigger.FolderUpdated, When = "for every folder in the list whose order changes")]
    [RaisesWebhook(WebhookTrigger.FileUpdated, When = "for every file in the list whose order changes")]
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The files and folders that were moved, with the positions they now hold", typeof(IAsyncEnumerable<FileEntryDto<int>>))]
    [SwaggerResponse(400, "The request body cannot be read or has no `items`, an item has no `entryId` or `entryType`, or an `order` is below 1 or is neither a number nor a dotted path ending in one")]
    [SwaggerResponse(403, "The caller may not administer the room of an entry, or an entry lies outside any room")]
    [SwaggerResponse(404, "An entry does not exist or is sent with the wrong `entryType`")]
    [HttpPut("order")]
    public IAsyncEnumerable<FileEntryDto<T>> SetFilesOrder(OrdersRequestDto<T> inDto)
    {
        return fileStorageService.SetOrderAsync(inDto.Items).Select<FileEntry<T>, FileEntryDto<T>>(
            async (e, _) => e.FileEntryType == FileEntryType.Folder ?
                await _folderDtoHelper.GetAsync(e as Folder<T>) :
                await _fileDtoHelper.GetAsync(e as File<T>));
    }

    /// <remarks>
    /// Converts a file to PDF and saves the PDF as a new file in the folder from the body. It returns the created
    /// file, and the source stays as it is. The call adds `.pdf` to `title`. An empty `title` uses the name of the
    /// source. The document service converts the file within the request, so the call takes as long as the
    /// conversion. Requires read access to the source file and the right to create files in the destination folder.
    /// Other callers get 403. The call changes data. Do not repeat it. Each call adds another PDF with the same
    /// title. In a third-party storage, each PDF gets a unique title instead. The call marks the result as new in the
    /// room. It saves the result as a PDF form if the portal recognizes the source as a form. If the body has no
    /// `folderId` or `title`, the call returns 400. A source with a password, a too large source, or a format without
    /// PDF conversion also returns 400. If the file or the folder does not exist, the call returns 404. If the PDF
    /// exceeds the storage quota, the call returns 402. To convert the file itself, use `PUT
    /// api/2.0/files/file/{fileId}/checkconversion`. If the destination folder is in a full connected storage other
    /// than SharePoint, the call returns 400. The user has to free up space there first. If the document service does
    /// not answer or fails, the call returns 502 and creates no PDF.
    /// </remarks>
    /// <summary>
    /// Save a file as PDF
    /// </summary>
    /// <path>api/2.0/files/file/{id}/saveaspdf</path>
    [RaisesWebhook(WebhookTrigger.FileCreated)]
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The PDF file that was created", typeof(FileDto<int>))]
    [SwaggerResponse(400, "The request body cannot be read or has no `folderId` or `title`, the document service refuses the source (it is protected with a password, too large, or cannot be converted to PDF), or the connected storage other than SharePoint that holds the destination folder has no free space left in its own account; free up space there and repeat the call")]
    [SwaggerResponse(402, "The PDF does not fit into the storage quota of the portal, the room or the user")]
    [SwaggerResponse(403, "The caller cannot read the source file or may not create files in the destination folder")]
    [SwaggerResponse(404, "The source file or the destination folder does not exist")]
    [SwaggerResponse(502, "The document service did not answer, failed to convert the file, or the converted copy could not be fetched from it; no PDF is created")]
    [HttpPost("file/{id}/saveaspdf")]
    public async Task<FileDto<T>> SaveFileAsPdf(SaveAsPdfRequestDto<T> inDto)
    {
        return await filesControllerHelper.SaveAsPdf(inDto.Id, inDto.File.FolderId, inDto.File.Title);
    }

    /// <remarks>
    /// Assigns the roles of a PDF form to users and starts the filling. The call marks the form as being filled and
    /// records the caller as the user who started it. It notifies the users in the roles, except the caller. Members
    /// who may only fill forms can then see the form. Each role has a name, an account, and a sequence number that
    /// sets the turn. Roles with the same number are filled in parallel, and different numbers make a queue. The call
    /// replaces the whole set of roles. In a virtual data room, an empty role list resets a stopped filling and
    /// deletes the assignment. Elsewhere, or before a stop, an empty list returns 403. The call
    /// reads the form id only from `formId` in the body. Send the same value in the route. The form must be a PDF in
    /// a room. Requires the right to start or reset the filling, which a room manager and a content creator have.
    /// Other callers get 403. The call changes data. Do not repeat it. In a virtual data room, a repeated call
    /// returns 403. In a form-filling room, each call notifies the users in the roles again. If `roles` is missing,
    /// the call returns 400. If the form does not exist, the call returns 403. To read the stored roles, use
    /// `GET api/2.0/files/file/{fileId}/formroles`.
    /// </remarks>
    /// <summary>
    /// Save form role mapping
    /// </summary>
    /// <path>api/2.0/files/file/{fileId}/formrolemapping</path>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The roles were stored and the filling was started or reset")]
    [SwaggerResponse(400, "The request body cannot be read or has no `formId` or `roles`, or `roles` is null")]
    [SwaggerResponse(403, "The caller may not start or reset the filling of this form, the form does not exist, or the file is not a PDF or lies outside a room")]
    // The handler reads the id from the body (`formId`), not from the route, so nothing binds this
    // placeholder; the client sends the same value in both places.
    [SwaggerPathParameter("fileId", "The form the role mapping belongs to. Send the same value as the `formId` of the request body, which is the one the handler reads.")]
    [HttpPost("file/{fileId}/formrolemapping")]
    public async Task SaveFormRoleMapping(SaveFormRoleMappingDto<T> inDto)
    {
        await fileStorageService.SaveFormRoleMapping(inDto.FormId, inDto.Roles.Select(r => r.Map()));
    }

    /// <remarks>
    /// Returns the roles of a PDF form with the state of each. The roles of earlier turns are complete, and the roles
    /// of later turns are waiting. The role of the current turn is yours to fill, or in progress if its user opened
    /// the form. After a stop, the role where the filling stopped shows as stopped. A form whose filling never
    /// started returns an empty list. Requires read access to the form. Other callers get 403. The call is read-only.
    /// The file must be a PDF form or a filled copy of one, and another file returns 403. If no file has this id, the
    /// call returns 404. To assign the roles, use `POST api/2.0/files/file/{fileId}/formrolemapping`.
    /// </remarks>
    /// <summary>
    /// Get form roles
    /// </summary>
    /// <path>api/2.0/files/file/{fileId}/formroles</path>
    /// <collection>list</collection>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The roles of the form with the state of each", typeof(IEnumerable<FormRoleDto>))]
    [SwaggerResponse(403, "The caller has no read access to the form, or the file is not a PDF")]
    [SwaggerResponse(404, "No file with this identifier exists")]
    [HttpGet("file/{fileId}/formroles")]
    public IAsyncEnumerable<FormRoleDto> GetAllFormRoles(FileIdRequestDto<T> inDto)
    {
        return fileStorageService.GetAllFormRoles(inDto.FileId);
    }

    /// <remarks>
    /// Changes the filling state of a PDF form as `action` sets. In a form-filling room, `Start` (2) opens the form
    /// for filling to members who may only fill forms. If the form version differs from the one that `Edit`
    /// remembered, `Start` also deletes the drafts of the previous round. The action `Stop` (0) stops the filling.
    /// In a virtual data room, it records who stopped it and at which role. It also notifies the users of the other
    /// roles. In a form-filling room, `Stop` closes the form for filling. The action `Resume` (1) continues a stopped
    /// filling and clears that record. The action `Edit` (3) returns the form to editing, closes it for filling, and
    /// remembers the version.
    /// The call reads the form id only from `formId` in the body. Send the same value in the route. The form must be
    /// a PDF in a room. The action `Start` requires the right to start the filling, which a room manager and a
    /// content creator have. Other callers get 403. Only a room manager can stop a filling that another user started.
    /// A content creator gets 403 there. In a form-filling room, `Edit` requires editing access to the form. The call
    /// changes data. You can repeat `Resume` and `Edit` with the same body. A repeated `Stop` returns 403 in a
    /// virtual data room and changes nothing in a form-filling room. Do not repeat `Start` in a form-filling room. A
    /// repeat can delete the drafts that users started after the first call. In a virtual data room the action waits
    /// for the active fill. If the lock wait expires (30 seconds by default), the call returns 503 and can be retried. If the body has no `formId`, the call
    /// returns 400. If `action` is not a known value, the call returns 403. To read the resulting state, use
    /// `GET api/2.0/files/file/{fileId}/formroles`.
    /// </remarks>
    /// <summary>
    /// Perform form filling action
    /// </summary>
    /// <path>api/2.0/files/file/{fileId}/manageformfilling</path>
    [RaisesWebhook(WebhookTrigger.FormStopped, When = "for every `Stop`, even a repeated one, and for `Edit` that ends a started filling")]
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The action was applied to the form")]
    [SwaggerResponse(400, "The request body cannot be read or has no `formId`")]
    [SwaggerResponse(403, "The form does not exist, is not a PDF or lies outside a room, the caller may not start or stop its filling or, in a form-filling room, put it back into editing, or `action` is not one of the known values")]
    [SwaggerResponse(503, "The virtual data room form is busy. Try again later.")]
    // Same shape as formrolemapping above: the id travels in the body, the route placeholder is
    // unbound, and the client fills both with the same value.
    [SwaggerPathParameter("fileId", "The form the action applies to. Send the same value as the `formId` of the request body, which is the one the handler reads.")]
    [HttpPut("file/{fileId}/manageformfilling")]
    public async Task ManageFormFilling(ManageFormFillingDto<T> inDto)
    {
        await fileStorageService.ManageFormFilling(inDto.FormId, inDto.Action);
    }

    /// <remarks>
    /// Reports which fields of the original PDF form of a form-filling room the user renamed in the editor since it opened
    /// `version`, told apart by the field ids the editor keeps. The editor sends it while editing, only when
    /// `GET api/2.0/files/file/{fileId}/openedit` returns `trackFormFieldChanges` true. The caller
    /// needs the right to edit the form; once its filling is started, a content creator keeps it only for a form they
    /// created or started. A report replaces the previous one of the same `sessionId`, even after a forcesave, and one
    /// whose `sequence` is not above the last of that session is dropped, so a repeated or late call is harmless; give
    /// every editor tab its own `sessionId`. A field left out of `renames` kept its key. When the editor saves the
    /// version, a renamed field keeps its earlier answers under its new name in the forms database and the spreadsheet
    /// report. Ignored, still with 200: a `version` the form does not have yet, a compared one older than the last
    /// earlier version with responses, a new session past 20 of one user on one version, a report past the renames the
    /// form can keep. With Document Server Community Edition the call is refused with 403.
    /// </remarks>
    /// <summary>
    /// Report renamed form fields
    /// </summary>
    /// <path>api/2.0/files/file/{fileId}/fieldchanges</path>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The report was taken; a late, repeated or surplus one is dropped without an error")]
    [SwaggerResponse(400, "The request body is missing, `version` is less than 1, `sequence` is negative, `renames` has more than 500 entries or a null one, a key is empty or longer than 255 characters, or `sessionId` is longer than 64 characters or has other characters than letters, digits, hyphens and underscores")]
    [SwaggerResponse(403, "The file is not a PDF form of a form-filling room, it is a copy of a form, the caller may not edit it, or the document editors are Community Edition, which do not track renamed fields")]
    [SwaggerResponse(404, "No file with this identifier exists")]
    [HttpPut("file/{fileId}/fieldchanges")]
    public Task SetFormFieldChanges(SetFormFieldChangesRequestDto inDto)
    {
        return fileStorageService.SetEditorFieldRenamesAsync(inDto.FileId, inDto.Changes.Version, inDto.Changes.Sequence, inDto.Changes.SessionId, inDto.Changes.Renames);
    }

    /// <remarks>
    /// Returns all submissions of a PDF form. The field `metadata` describes the form fields in layout order, and
    /// `submissions` has one record per completed copy. The call returns only the submissions of the version that is
    /// being filled now. The spreadsheet report of `POST api/2.0/files/file/{fileId}/xlsx` covers every version, one
    /// sheet per group of versions with the same fields. Requires read access to the form. Other callers get 403.
    /// The call is read-only. The call also returns 403 if the file does not exist or is not a PDF form. It returns
    /// 403 if the filling never started, the file is a filled copy, or the form left its room. To read the roles and
    /// whose turn it is, use `GET api/2.0/files/file/{fileId}/formroles`.
    /// </remarks>
    /// <summary>
    /// Get form submission results
    /// </summary>
    /// <path>api/2.0/files/file/{fileId}/submissions</path>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The submissions collected for the form, with the description of its fields", typeof(FormSubmissionsDto))]
    [SwaggerResponse(403, "The form does not exist or is not a PDF, the caller has no read access to it, its filling has not started, it is a copy rather than the original form, or it lies outside the room its filling was started in")]
    [HttpGet("file/{fileId}/submissions")]
    public Task<FormSubmissionsDto> GetFormSubmissions(FileIdRequestDto<int> inDto)
    {
        return fileStorageService.GetSubmissionsByFormId(inDto.FileId);
    }

    /// <remarks>
    /// Returns the keys that the caller needs to decrypt a file of an end-to-end encrypted private room. The field
    /// `userKeys` holds the key pairs of the caller, and `fileKeys` the file keys issued to the caller. The call never
    /// returns the keys of other users. Requires read access to the file. Other callers get 403. If the file does not
    /// exist, the call also returns 403. The call is read-only. Without a key pair, `userKeys` is null. An empty
    /// `fileKeys` means that no key was issued to the caller, whether or not the file is encrypted. A file in a
    /// third-party storage also returns an empty `fileKeys`. If `fileId` is neither a number nor the id of a
    /// third-party file, the call returns 404. To issue keys, use `PUT api/2.0/files/{fileId}/access`. To manage your
    /// own key pairs, use `api/2.0/privacyroom/keys`.
    /// </remarks>
    /// <summary>
    /// Get file encryption information
    /// </summary>
    /// <path>api/2.0/files/{fileId}/access</path>
    /// <param name="fileId">The file whose encryption keys are read. Only a file in an end-to-end encrypted
    /// private room has any.</param>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The key pairs of the caller and the file keys issued to them", typeof(FileEncryptionInfoDto))]
    [SwaggerResponse(403, "The file does not exist, or the caller has no read access to it")]
    [SwaggerResponse(404, "The file id is neither a number nor the id of a file in a known third-party storage")]
    [HttpGet("{fileId}/access")]
    public async Task<FileEncryptionInfoDto> GetEncryptionInfoAsync(T fileId)
    {
        var fileKeys = await fileStorageService.GetOwnFileKeysAsync(fileId);
        var userKeys = await encryptionKeyPairDtoHelper.GetKeyPairAsync();

        return new FileEncryptionInfoDto
        {
            UserKeys = userKeys,
            FileKeys = fileKeys.Select(r => r.Map()).ToList()
        };
    }

    /// <remarks>
    /// Stores the file keys that let the named users open a file of an end-to-end encrypted private room. Each entry
    /// names the account, the public key, and the key encrypted with it. The portal therefore never gets the plain key.
    /// Before the call, encrypt the key for each recipient with the public key from `GET
    /// api/2.0/files/file/{fileId}/publickeys`. The call stores the keys of the named accounts and keeps all other
    /// keys. Your own stored key is always replaced. A caller who may change the room's access replaces the stored key
    /// of any account or link. The room owner and room managers have this right. Anyone else replaces it only when it
    /// was made for a key pair the recipient no longer holds. Otherwise the call keeps the stored key. It returns the
    /// recipient in `refusedUserIds`. A stored key is also kept if the recipient's key pairs cannot be read.
    /// Another call may store a first key or a key for another key pair meanwhile. That key is kept too, with its
    /// recipient in `refusedUserIds`. For a link, the
    /// current key is the one made for the link's own `id`. Requires read access to the file and the right to create
    /// content in the room. Other callers get 403. The
    /// call changes data. You can repeat it with the same body. A missing file or one outside a private room also
    /// returns 403. If `fileId` is neither a number nor the id of a third-party file, the call returns 404. A recipient
    /// may also be a working external link that covers the file. Take its id and public key from the `isLink` entries
    /// of `GET api/2.0/privacyroom/{roomId}/access`. The call skips other recipients without read access to the file,
    /// and links of other items or revoked links. It returns them in `skippedUserIds`. On a self-hosted installation, a
    /// recipient may also be the recovery key, by the `id` in `recoveryKey` of `GET api/2.0/files/settings`. Its key is
    /// stored once per file. If the file already has one, the call keeps it and returns the `id` in
    /// `alreadyWrittenUserIds`. A disabled key takes nothing, and its `id` is in `skippedUserIds`. If
    /// the key is replaced during the call, its former `id` is there too. A body
    /// that names one recipient twice, the recovery key included, returns 400. An entry that is null also returns 400. An
    /// empty `privateKeyEnc` or one longer than 4096 characters also returns 400. A key of the recovery key
    /// of the wrong size, version, maker, or `publicKeyId` also returns 400. Then nothing is stored for any recipient. If the
    /// data store fails, the call returns 500. Some keys may then be stored. To read the keys, use
    /// `GET api/2.0/files/{fileId}/access`.
    /// </remarks>
    /// <summary>
    /// Set file encryption information
    /// </summary>
    /// <path>api/2.0/files/{fileId}/access</path>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The file keys of the recipients who can read the file were stored; the others are listed in `skippedUserIds`, a recovery key whose key the file already holds in `alreadyWrittenUserIds`, and a recipient whose key was kept in `refusedUserIds`", typeof(FileKeysWrittenDto))]
    [SwaggerResponse(400, "The body names a recipient twice, holds an entry that is null, or has a `privateKeyEnc` that is empty or longer than 4096 characters; or the key for the recovery key is not canonical base64 of 102 bytes of format version 3 whose maker is the caller, or its `publicKeyId` is not the id of the recovery key")]
    [SwaggerResponse(403, "The file does not exist, the caller may not issue keys for it, or the file is not in a private room")]
    [SwaggerResponse(404, "The file id is neither a number nor the id of a file in a known third-party storage")]
    [SwaggerResponse(500, "The data store failed while the keys were checked or stored; some keys may be stored, so repeat the call")]
    [HttpPut("{fileId}/access")]
    public async Task<FileKeysWrittenDto> SetEncryptionInfoAsync(AccessRequestDto<T> inDto)
    {
        if (inDto.Keys?.Contains(null) == true)
        {
            throw new ArgumentException(null, nameof(inDto.Keys));
        }

        var result = await fileStorageService.SetEncryptionInfoAsync(inDto.FileId, inDto.Keys.Project());

        if (result.StoredRecoveryKeyId is { } keyId)
        {
            await recoveryKeyManager.RecordWrapsStoredAsync(keyId, [inDto.FileId]);
        }

        return result.Map();
    }
}

public class FilesControllerCommon(
        GlobalFolderHelper globalFolderHelper,
        FileStorageService fileStorageService,
        FilesControllerHelper filesControllerHelperInternal,
        FolderDtoHelper folderDtoHelper,
        FileDtoHelper fileDtoHelper,
        CoreBaseSettings coreBaseSettings,
        RecoveryKeyManager recoveryKeyManager,
        ILogger<FilesControllerCommon> logger)
    : ApiControllerBase(folderDtoHelper, fileDtoHelper)
{
    /// <summary>The most files one call of the batch routes takes.</summary>
    public const int BatchLimit = 200;

    /// <summary>The most entries of <c>keys</c> one item of the batch write takes.</summary>
    public const int BatchItemKeysLimit = 500;

    /// <summary>The most entries of <c>keys</c> all items of one batch write have together.</summary>
    public const int BatchKeysLimit = 10_000;

    /// <remarks>
    /// Stores the file keys of several files of private rooms in one call. Each item handles one file as `PUT
    /// api/2.0/files/{fileId}/access` does, with the same checks and rules. The answer has one item per file, in the
    /// order sent. A refused file gets `error` with the status code and message of that refusal. Nothing is stored for
    /// that file, and the other files are not affected. A stored key the caller may not replace is no refusal. Its
    /// recipient is in the item's `refusedUserIds`, and the item has no `error`. Unlike the single call, an item with
    /// more than 500 keys gets `error` with 400. If the data store fails for a file, its item gets `error` with 500. The
    /// other files go on. Some keys of that file may be stored, so repeat the item. If the data store fails while the
    /// files are read, every item gets `error` with 500, and nothing is stored. Any signed-in user can call it. Each
    /// file requires read access and the right to create content in its room. The call exists on a self-hosted
    /// installation only. On other installations, every caller gets 403. The call changes data, and you can repeat it
    /// with the same body. The call returns 400 for more than 200 items or more than 10,000 keys in total. A repeated
    /// file also returns 400. A file id that is not a number returns 400 too. An item or an entry of `keys` that is null returns
    /// 400 too. If the portal cannot read its recovery key, the call returns 500 and stores nothing. An empty list
    /// returns an empty list. To read your own keys of several files, use `POST api/2.0/files/access/own`.
    /// </remarks>
    /// <summary>
    /// Set encryption information of several files
    /// </summary>
    /// <path>api/2.0/files/access</path>
    /// <collection>list</collection>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "One item per file in the order sent: the recipients skipped, already written or refused, or the refusal or failure of that file in `error`", typeof(IEnumerable<FileKeysBatchWrittenDto>))]
    [SwaggerResponse(400, "The body cannot be read, has more than 200 items or more than 10,000 entries of `keys`, names a file twice, has a file id that is not a number, or has an item or an entry of `keys` that is null")]
    [SwaggerResponse(403, "The installation is not self-hosted")]
    [SwaggerResponse(500, "The recovery key of the portal could not be read before the first file; a failure while a file is stored is its item's `error`")]
    [HttpPut("access")]
    public async Task<List<FileKeysBatchWrittenDto>> SetEncryptionInfoBatch([FromBody] List<SetEncryptionInfoBatchItemRequest> inDto)
    {
        DemandStandalone();

        // The shape of the whole call is decided before the first file is touched.
        if (inDto == null || inDto.Count > BatchLimit || inDto.Any(item => item == null || item.Keys?.Contains(null) == true) ||
            inDto.Select(item => item.FileId).Distinct().Count() != inDto.Count || inDto.Sum(item => item.Keys?.Count() ?? 0) > BatchKeysLimit)
        {
            throw new ArgumentException(null, nameof(inDto));
        }

        var result = new List<FileKeysBatchWrittenDto>(inDto.Count);
        var items = inDto.Select(item => (item.FileId, Keys: (item.Keys ?? []).Project().ToList())).ToList();
        // Read from the store once for the whole call, so every item decides on the same key and the same reads.
        var recoveryKey = await fileStorageService.ReadRecoveryKeyAsync();
        FileStorageService.FileKeysWritePlan<int> plan = null;
        Exception planFailure = null;
        try
        {
            // An item over the limit is refused below: no recipient of it is read.
            plan = await fileStorageService.PlanFileKeysWriteAsync(
                [.. items.Select(i => (i.FileId, i.Keys.Count > BatchItemKeysLimit ? [] : FileStorageService.PlannedRecipients(i.Keys)))]);
        }
        catch (FileKeysStoreException e)
        {
            // Every item fails as its own store failure would, and nothing is stored.
            logger.ErrorFileKeysBatchRead(e);
            planFailure = e;
        }

        Guid? recoveryKeyId = null;
        var recoveryFiles = new List<int>();
        var changedRooms = new HashSet<int>();
        var failedCount = 0;
        (int FileId, Exception Exception) firstFailure = default;

        try
        {
            await using var wraps = recoveryKeyManager.OpenWraps();

            // The reads of all files are in the plan; each file is decided and written on its own, with the refusals of
            // the single-file write.
            foreach (var item in items)
            {
                if (planFailure != null)
                {
                    result.Add(_itemFailed.Map(item.FileId));
                    continue;
                }

                try
                {
                    if (item.Keys.Count > BatchItemKeysLimit)
                    {
                        throw new ArgumentException(null, "keys");
                    }

                    var written = await fileStorageService.SetEncryptionInfoAsync(item.FileId, item.Keys, recoveryKey, plan, changedRooms, wraps);
                    if (written.StoredRecoveryKeyId is { } keyId)
                    {
                        recoveryKeyId = keyId;
                        recoveryFiles.Add(item.FileId);
                    }

                    result.Add(written.Map(item.FileId));
                }
                catch (Exception e) when (ApiRefusal.Of(e) is { } refusal)
                {
                    result.Add(refusal.Map(item.FileId));
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    // A failure of the store is no refusal: the item says so without detail, and the other files go on.
                    // Logged once per call, with the first failure.
                    if (failedCount++ == 0)
                    {
                        firstFailure = (item.FileId, e);
                    }

                    result.Add(_itemFailed.Map(item.FileId));
                }

                await wraps.ReleaseAtLimitAsync();
            }
        }
        finally
        {
            if (failedCount != 0)
            {
                logger.ErrorFileKeysBatchItems(failedCount, firstFailure.FileId, firstFailure.Exception);
            }

            foreach (var roomId in changedRooms)
            {
                await fileStorageService.AnnounceRoomFileKeysAsync(roomId);
            }

            // Also when the call is cancelled after some files: the wraps stored before it stay, so their record does too.
            if (recoveryKeyId is { } storedKeyId)
            {
                await recoveryKeyManager.RecordWrapsStoredAsync(storedKeyId, recoveryFiles);
            }
        }

        return result;
    }

    /// <remarks>
    /// Returns the file keys issued to the caller for several files. Each item reads one file as
    /// `GET api/2.0/files/{fileId}/access` does, with the same check. The call never returns the keys of other users,
    /// and it does not repeat `userKeys`. The answer has one item per file, and a file named twice gets one item. A file
    /// the caller cannot read, or that is not there, gets `error` with its status code instead of `fileKeys`. The other
    /// files are not affected. The field `viewUrl` is the address of the stored, encrypted content, as in
    /// `GET api/2.0/files/file/{fileId}`. Any signed-in user can call it. The call exists on a self-hosted installation
    /// only. On other installations, every caller gets 403. The call is read-only, although it uses POST. The call
    /// returns 400 if `fileIds` is missing or has more than 200 different ids. An id that is not a number also returns 400. An
    /// empty list returns an empty list. To read your key pairs, use `GET api/2.0/privacyroom/keys`.
    /// </remarks>
    /// <summary>
    /// Get own keys of several files
    /// </summary>
    /// <path>api/2.0/files/access/own</path>
    /// <collection>list</collection>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "One item per file: the caller's own file keys, or the refusal of that file in `error`", typeof(IEnumerable<OwnFileKeysBatchDto>))]
    [SwaggerResponse(400, "The body cannot be read, has no `fileIds`, has more than 200 different ids, or has an id that is not a number")]
    [SwaggerResponse(403, "The installation is not self-hosted")]
    [HttpPost("access/own")]
    public async Task<List<OwnFileKeysBatchDto>> GetOwnEncryptionInfoBatch(GetOwnEncryptionInfoBatchRequestDto inDto)
    {
        DemandStandalone();

        var fileIds = inDto?.FileIds?.Distinct().ToList();
        if (fileIds == null || fileIds.Count > BatchLimit)
        {
            throw new ArgumentException(null, nameof(inDto.FileIds));
        }

        var files = await fileStorageService.GetOwnFileKeysOfFilesAsync(fileIds);

        return
        [
            .. files.Select(f => f.Map())
        ];
    }

    /// <remarks>
    /// Deletes the caller's own file key of a file of an end-to-end encrypted private room. Use it when that key no
    /// longer opens the file. After this call, `GET api/2.0/privacyroom/{roomId}/access/missing` names the file for the
    /// caller. So a member of the room can issue the key again. No other key of the file is deleted. The call returns
    /// 409 and deletes nothing when nobody else could issue the key again. Another active user counts when they hold a key
    /// of the file for a key pair they have now. Their role in the room does not matter. If it does not let them add
    /// files, raise it before they issue the key. A wrap for the active recovery key also counts. A wrap for a former
    /// recovery key does not count, nor does the key of an external link. After a 409, repeat the call once the file has
    /// such a key or wrap. Requires read access to the file. Other callers get 403. On
    /// an installation that is not self-hosted, every caller gets 403. The call changes data. You can repeat it, and it
    /// returns 204 also when no key is stored. If no file has this id, the call returns 404. The call returns 400 for a
    /// file that is not an encrypted file of a private room. It returns 403 for a file of an archived room.
    /// </remarks>
    /// <summary>
    /// Delete own file key
    /// </summary>
    /// <path>api/2.0/files/{fileId}/access/own</path>
    [Tags("Files / Files")]
    [SwaggerResponse(204, "The caller holds no file key of the file now")]
    [SwaggerResponse(400, "The file is not an encrypted file of a private room")]
    [SwaggerResponse(403, "The caller cannot read the file, the room is archived, or the installation is not self-hosted")]
    [SwaggerResponse(404, "The file is not found")]
    [SwaggerResponse(409, "Nobody else could issue the key again, so it stays")]
    [HttpDelete("{fileId:int}/access/own")]
    public async Task<NoContentResult> DeleteOwnEncryptionInfo(FileIdRequestDto<int> inDto)
    {
        DemandStandalone();

        await fileStorageService.DeleteOwnFileKeyAsync(inDto.FileId);

        return NoContent();
    }

    private static readonly (int Status, string Message) _itemFailed = ((int)HttpStatusCode.InternalServerError, "The file keys could not be stored. Try again later.");

    private void DemandStandalone()
    {
        if (!coreBaseSettings.Standalone)
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }
    }

    /// <remarks>
    /// Creates a file in the "My documents" section of the caller and returns it. The extension in the title sets the
    /// format. The portal changes a known text, spreadsheet, or presentation extension to DOCX, XLSX, or PPTX. A title
    /// without an extension gets DOCX. The portal keeps an unknown extension and a few other formats. If
    /// `enableExternalExt` is true, the portal keeps the extension of the title in lower case. If `templateId` is set,
    /// the portal copies that file and ignores `formUrl`. A numeric `templateId` is set even when it is 0. Otherwise, a
    /// `formUrl` makes the portal copy that template file from the template gallery. If neither is set, the portal
    /// uses its blank template for the format and the language of the caller. If there is no such template, or
    /// `enableExternalExt` is true, the file is empty. Any signed-in user can call it, except a guest. A guest who has
    /// My documents gets 403. A guest without it gets 404. The call changes data. Do not repeat it. Each call creates
    /// another file. The returned title shows the extension that the portal stored. To create a file in a room or
    /// another folder, use `POST api/2.0/files/{folderId}/file`. The call returns 400 if `title` is missing, empty, or
    /// too long. A `templateId` number that is not a 32-bit integer also returns 400. The portal downloads `formUrl`
    /// only under the address the installation trusts for the gallery's files. It must have the same scheme, host, and
    /// port. Its path must lie inside the trusted path. It must have no user info. Its path must end with the extension
    /// of the stored title. Any other address, or one that is too long, returns 400, and the portal does not request it.
    /// An empty `formUrl` counts as none. With a `templateId`, `formUrl` is not checked, but one over 2048 characters
    /// still returns 400. A `formId` other than 0 returns 400. Send the address of the template file in `formUrl`
    /// instead. It returns 402 if the file does not fit into a storage quota. It returns 403
    /// if the `templateId` file does not exist or the caller cannot read it. A `formUrl` returns 404 when the
    /// installation trusts no address for the gallery's files. It also returns 404 when the host of the file says it
    /// has no such file. If a string `templateId` is not a file of a connected third-party storage, the call also returns
    /// 404. The call returns 502 if the host of the file is unreachable or takes over 30 seconds. It also returns 502
    /// if the host answers with another error or a redirect. The portal does not follow redirects. A file over 50 MB also returns 502. A PDF without a PDF header in its first 1024 bytes also returns 502.
    /// A DOCX, XLSX, or PPTX without a ZIP signature also returns 502. A failed creation can make up to 3 attempts to
    /// get the file. The server counts download requests per host over 30 seconds. A request fails if it times out or
    /// fails before a valid answer. An error status of a template file is not a failure. The server stops asking that host for 30
    /// seconds after a failed request. This happens when at least half of 5 or more requests failed. Meanwhile,
    /// requests to that host fail immediately, and the call returns 502. This holds for all portals of the server
    /// process. The gallery availability check can still return `true` then.
    /// </remarks>
    /// <summary>
    /// Create a file in My documents
    /// </summary>
    /// <path>api/2.0/files/@my/file</path>
    [RaisesWebhook(WebhookTrigger.FileCreated)]
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The file created in My documents: its id and the title the portal actually stored, whose extension may differ from the requested one; `thumbnailStatus` says whether the preview is already built", typeof(FileDto<int>))]
    [SwaggerResponse(400, "The request body cannot be read or has no `title`, the title is empty or longer than 165 characters, `templateId` is a number that is not a 32-bit integer, `formId` is not 0, or `formUrl` is longer than 2048 characters, is not an absolute address, has user info, lies outside the address the installation trusts for the gallery's files or does not end with the extension of the stored title")]
    [SwaggerResponse(402, "The new file does not fit into the storage quota of the portal, the room or the user")]
    [SwaggerResponse(403, "The caller is a guest whose My documents still exists, or the `templateId` file does not exist or cannot be read")]
    [SwaggerResponse(404, "The caller is a guest without My documents, `templateId` is a string that is not the id of a file in a known third-party storage, or a `formUrl` is given and the installation trusts no address for the gallery's files or the host of the file said it has no such file")]
    [SwaggerResponse(502, "The host of the `formUrl` file cannot be reached, took more than 30 seconds, answered with another error status or with a redirect, or returned a file over 50 MB, a PDF without a PDF header in its first 1024 bytes, or a DOCX, XLSX, or PPTX without a ZIP signature; or a failed download request left at least half of 5 or more requests to that host within 30 seconds failed (timed out or failed before a valid answer), so the server stops asking it for 30 seconds")]
    [HttpPost("@my/file")]
    public async Task<FileDto<int>> CreateFileInMyDocuments(CreateFileRequest<JsonElement> inDto)
    {
        return await filesControllerHelperInternal.CreateFileAsync(await globalFolderHelper.FolderMyAsync, inDto.Title, inDto.TemplateId, inDto.FormUrl, inDto.FormId, inDto.EnableExternalExt);
    }

    /// <remarks>
    /// Creates an HTML (.html) file in the "Common" section with the title and contents specified in the request.
    /// </remarks>
    /// <summary>Create an HTML file in the "Common" section</summary>
    /// <path>api/2.0/files/@common/html</path>
    [RaisesWebhook(WebhookTrigger.FileCreated, When = "whether the content creates a new file or is saved as a new version of an existing file")]
    [ApiExplorerSettings(IgnoreApi = true)]
    [Tags("Files / Files")]
    [SwaggerResponse(200, "New file information", typeof(FileDto<int>))]
    [SwaggerResponse(403, "The caller may not create files in the \"Common\" section")]
    [HttpPost("@common/html")]
    public async Task<FileDto<int>> CreateHtmlFileInCommon(CreateTextOrHtmlFileRequest inDto)
    {
        return await filesControllerHelperInternal.CreateHtmlFileAsync(await globalFolderHelper.FolderCommonAsync, inDto.Title, inDto.Content, !inDto.CreateNewIfExist);
    }

    /// <remarks>
    /// Creates an HTML file in the "My documents" section of the caller, or updates one with the same title. The call
    /// saves `content` as the file content and returns the file. The portal adds `.html` to a title without it. If
    /// `createNewIfExist` is true, the portal adds a version to the file with this title. If there is no such file,
    /// it creates one. If `createNewIfExist` is false, the default, the portal creates another file with a unique
    /// title, such as `Notes (1).html`. The portal does not update a file that is locked, open for editing, or
    /// encrypted. It creates another file with the same title instead. Any signed-in user can call it, except a
    /// guest. A guest who has My documents gets 403. Other guests get 404. The call changes data. A repeat with
    /// `createNewIfExist` true adds a version. A repeat with false adds a numbered copy. To create the file in a room
    /// or another folder, use `POST api/2.0/files/{folderId}/html`. The call returns 400 if `title` or `content` is
    /// missing, or if `title` is blank or too long. It returns 402 if the content is too large for an upload or for a
    /// storage quota.
    /// </remarks>
    /// <summary>
    /// Create an HTML file in My documents
    /// </summary>
    /// <path>api/2.0/files/@my/html</path>
    [RaisesWebhook(WebhookTrigger.FileCreated, When = "for a new file and for a new version of an existing file")]
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The created or updated HTML file", typeof(FileDto<int>))]
    [SwaggerResponse(400, "The request body cannot be read or has no `title` or `content`, or the title is empty, blank or longer than 165 characters")]
    [SwaggerResponse(402, "The content exceeds the maximum upload size, or the file does not fit into the storage quota of the portal, the room or the user")]
    [SwaggerResponse(403, "The caller is a guest whose My documents still exists, where a guest may not create files")]
    [SwaggerResponse(404, "The caller is a guest, who has no My documents")]
    [HttpPost("@my/html")]
    public async Task<FileDto<int>> CreateHtmlFileInMyDocuments(CreateTextOrHtmlFileRequest inDto)
    {
        return await filesControllerHelperInternal.CreateHtmlFileAsync(await globalFolderHelper.FolderMyAsync, inDto.Title, inDto.Content, !inDto.CreateNewIfExist);
    }

    /// <remarks>
    /// Creates a text (.txt) file in the "Common" section with the title and contents specified in the request.
    /// </remarks>
    /// <summary>Create a text file in the "Common" section</summary>
    /// <path>api/2.0/files/@common/text</path>
    [RaisesWebhook(WebhookTrigger.FileCreated, When = "whether the content creates a new file or is saved as a new version of an existing file")]
    [ApiExplorerSettings(IgnoreApi = true)]
    [Tags("Files / Files")]
    [SwaggerResponse(200, "New file information", typeof(FileDto<int>))]
    [HttpPost("@common/text")]
    public async Task<FileDto<int>> CreateTextFileInCommon(CreateTextOrHtmlFileRequest inDto)
    {
        return await filesControllerHelperInternal.CreateTextFileAsync(await globalFolderHelper.FolderCommonAsync, inDto.Title, inDto.Content, !inDto.CreateNewIfExist);
    }

    /// <remarks>
    /// Creates a text file in the "My documents" section of the caller, or updates one with the same title. The call
    /// saves `content` as the file content and returns the file. The portal uses the `.txt` extension. If `content`
    /// has a tag with attributes, it uses `.html` instead. A tag without a space inside, such as a bare `p` tag, does
    /// not count. The portal adds the extension to a title without it. If `createNewIfExist` is true, the portal adds
    /// a version to the file with this title. If there is no such file, it creates one. If `createNewIfExist` is
    /// false, the default, the portal creates another file with a unique title, such as `Notes (1).txt`. The portal
    /// does not update a file that is locked, open for editing, or encrypted. It creates another file with the same
    /// title instead. Any signed-in user can call it, except a guest. A guest who has My documents gets 403. Other
    /// guests get 404. The call changes data. A repeat with `createNewIfExist` true adds a version. A repeat with
    /// false adds a numbered copy. To create the file in a room or another folder, use
    /// `POST api/2.0/files/{folderId}/text`. The call returns 400 if `title` or `content` is missing, or if `title`
    /// is blank or too long. It returns 402 if the content is too large for an upload or for a storage quota.
    /// </remarks>
    /// <summary>
    /// Create a text file in My documents
    /// </summary>
    /// <path>api/2.0/files/@my/text</path>
    [RaisesWebhook(WebhookTrigger.FileCreated, When = "for a new file and for a new version of an existing file")]
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The created or updated text file", typeof(FileDto<int>))]
    [SwaggerResponse(400, "The request body cannot be read or has no `title` or `content`, or the title is empty, blank or longer than 165 characters")]
    [SwaggerResponse(402, "The content exceeds the maximum upload size, or the file does not fit into the storage quota of the portal, the room or the user")]
    [SwaggerResponse(403, "The caller is a guest whose My documents still exists, where a guest may not create files")]
    [SwaggerResponse(404, "The caller is a guest, who has no My documents")]
    [HttpPost("@my/text")]
    public async Task<FileDto<int>> CreateTextFileInMyDocuments(CreateTextOrHtmlFileRequest inDto)
    {
        return await filesControllerHelperInternal.CreateTextFileAsync(await globalFolderHelper.FolderMyAsync, inDto.Title, inDto.Content, !inDto.CreateNewIfExist);
    }

    /// <remarks>
    /// Starts building preview thumbnails for the files in `fileIds`. The call reads only `fileIds` from the body. It
    /// returns these ids unchanged, and an empty list without them. This answer does not confirm that the portal
    /// queued anything. The portal writes a failure to queue the work to its log and does not report it. The portal
    /// does not build thumbnails for files of a third-party storage. The call does not check access to the files. Any
    /// signed-in user can call it. Anyone with an external share link can call it without signing in. Other callers
    /// get 401. The call queues work. You can repeat it. The response has no thumbnails. To get one, poll
    /// `GET api/2.0/files/file/{fileId}` until `thumbnailStatus` shows that the thumbnail is created. Then read
    /// `thumbnailUrl`.
    /// </remarks>
    /// <summary>
    /// Queue file thumbnails
    /// </summary>
    /// <path>api/2.0/files/thumbnails</path>
    /// <collection>list</collection>
    /// <requiresAuthorization>false</requiresAuthorization>
    [Tags("Files / Files")]
    [SwaggerResponse(200, "The file ids from the request, echoed back", typeof(IEnumerable<JsonElement>))]
    [SwaggerResponse(401, "An anonymous caller has no external link")]
    [AllowAnonymous]
    [HttpPost("thumbnails")]
    public async Task<IEnumerable<JsonElement>> CreateThumbnails(BaseBatchRequestDto inDto)
    {
        // The endpoint only ever queues files; a request naming no files (folders only, or an
        // empty body) is answered with an empty list rather than an ArgumentNullException.
        if (inDto.FileIds == null)
        {
            return [];
        }

        return await fileStorageService.CreateThumbnailsAsync(inDto.FileIds.ToList());
    }
}
