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

namespace ASC.Web.Files.Utils;

[Scope]
public partial class FileUploader(
    FileUtility fileUtility,
    UserManager userManager,
    TenantManager tenantManager,
    AuthContext authContext,
    SetupInfo setupInfo,
    MaxTotalSizeStatistic maxTotalSizeStatistic,
    FileMarker fileMarker,
    FileConverter fileConverter,
    IDaoFactory daoFactory,
    Global global,
    FilesLinkUtility filesLinkUtility,
    FilesMessageService filesMessageService,
    FileSecurity fileSecurity,
    LockerManager lockerManager,
    IServiceProvider serviceProvider,
    ChunkedUploadSessionHolder chunkedUploadSessionHolder,
    FileTrackerHelper fileTracker,
    SocketManager socketManager,
    FileChecker fileChecker,
    TempStream tempStream,
    WebhookManager webhookManager,
    VectorizationGlobalSettings vectorizationGlobalSettings)
{
    public async Task<File<T>> ExecAsync<T>(T folderId, string title, long contentLength, Stream data, bool createNewIfExist, bool deleteConvertStatus = true)
    {
        var file = await VerifyFileUploadAsync(folderId, title, contentLength, !createNewIfExist);

        var dao = daoFactory.GetFileDao<T>();
        file = await dao.SaveFileAsync(file, data);

        if (file.IsPdf)
        {
            await StopFormFillingIfNeededAsync(file.Id, dao);
        }

        var linkDao = daoFactory.GetLinkDao<T>();
        await linkDao.DeleteAllLinkAsync(file.Id);

        await fileMarker.MarkAsNewAsync(file);

        if (fileConverter.EnableAsUploaded && fileConverter.MustConvert(file))
        {
            await fileConverter.ExecAsynchronouslyAsync(file, deleteConvertStatus, !createNewIfExist);
        }

        await webhookManager.PublishAsync(WebhookTrigger.FileCreated, file);

        return file;
    }

    private async Task<File<T>> VerifyFileUploadAsync<T>(T folderId, string fileName, bool updateIfExists, string relativePath = null, bool chunked = false)
    {
        fileName = Global.ReplaceInvalidCharsAndTruncate(fileName);

        if (global.EnableUploadFilter && !fileUtility.ExtsUploadable.Contains(FileUtility.GetFileExtension(fileName)))
        {
            throw new NotSupportedException(FilesCommonResource.ErrorMessage_NotSupportedFormat);
        }

        folderId = await GetFolderIdAsync(folderId, string.IsNullOrEmpty(relativePath) ? null : relativePath.Split('/').ToList(), chunked);

        var fileDao = daoFactory.GetFileDao<T>();
        var file = await fileDao.GetFileAsync(folderId, fileName);

        if (updateIfExists && await CanEditAsync(file))
        {
            file.Title = fileName;
            file.ConvertedType = null;
            file.Comment = FilesCommonResource.CommentUpload;
            file.Version++;
            file.VersionGroup++;
            file.Encrypted = false;
            file.ThumbnailStatus = Thumbnail.Waiting;

            return file;
        }

        if (!updateIfExists && file != null)
        {
            fileName = await fileDao.GetAvailableTitleAsync(fileName, folderId);
        }

        var newFile = serviceProvider.GetService<File<T>>();
        newFile.ParentId = folderId;
        newFile.Title = fileName;

        return newFile;
    }

    private async Task<File<T>> VerifyFileUploadAsync<T>(T folderId, string fileName, long fileSize, bool updateIfExists)
    {
        var maxUploadSize = await GetMaxFileSizeAsync(folderId);

        if (fileSize > maxUploadSize)
        {
            throw FileSizeComment.GetFileSizeException(maxUploadSize);
        }

        var file = await VerifyFileUploadAsync(folderId, fileName, updateIfExists);
        file.ContentLength = fileSize;

        return file;
    }

    private async Task<bool> CanEditAsync<T>(File<T> file)
    {
        return file != null
               && await fileSecurity.CanEditAsync(file)
               && !await userManager.IsGuestAsync(authContext.CurrentAccount.ID)
               && !await lockerManager.FileLockedForMeAsync(file.Id)
               && !await fileTracker.IsEditingAsync(file.Id)
               && file.RootFolderType != FolderType.TRASH
               && !file.Encrypted;
    }

    private async Task<T> GetFolderIdAsync<T>(T folderId, IList<string> relativePath, bool chunked = false)
    {
        var folderDao = daoFactory.GetFolderDao<T>();
        var folder = await daoFactory.GetCacheFolderDao<T>().GetFolderAsync(folderId);

        if (folder == null)
        {
            throw new DirectoryNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        var attachToProject = chunked && folder.FolderType == FolderType.AiProjectRoom;

        if (DocSpaceHelper.IsRoomsSectionRoot(folder.FolderType) ||
            !(attachToProject ? await fileSecurity.CanUseAiAsync(folder) : await fileSecurity.CanCreateAsync(folder)))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }

        if (relativePath is { Count: > 0 })
        {
            var subFolderTitle = Global.ReplaceInvalidCharsAndTruncate(relativePath.FirstOrDefault());

            if (!string.IsNullOrEmpty(subFolderTitle))
            {
                if (folder.FolderType is FolderType.Knowledge or FolderType.KnowledgeRoom or FolderType.InstructionsRoom or FolderType.AiProjectRoom)
                {
                    throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_Create);
                }

                folder = await folderDao.GetFolderAsync(subFolderTitle, folder.Id);

                if (folder == null)
                {
                    var newFolder = serviceProvider.GetService<Folder<T>>();
                    newFolder.Title = subFolderTitle;
                    newFolder.ParentId = folderId;

                    folderId = await folderDao.SaveFolderAsync(newFolder);
                    folder = await folderDao.GetFolderAsync(folderId);
                    await socketManager.CreateFolderAsync(folder);
                    await filesMessageService.SendAsync(MessageAction.FolderCreated, folder, folder.Title);
                }

                folderId = folder.Id;

                relativePath.RemoveAt(0);
                folderId = await GetFolderIdAsync(folderId, relativePath);
            }
        }

        return folderId;
    }

    #region chunked upload

    public async Task<File<T>> VerifyChunkedUploadAsync<T>(T folderId, string fileName, long fileSize, bool updateIfExists, string relativePath = null)
    {
        // a negative size opened a session that could never be finalized: no sum of parts equals it
        ArgumentOutOfRangeException.ThrowIfNegative(fileSize);

        var maxUploadSize = await GetMaxFileSizeAsync(folderId, true);

        if (fileSize > maxUploadSize)
        {
            throw FileSizeComment.GetFileSizeException(maxUploadSize);
        }

        var file = await VerifyFileUploadAsync(folderId, fileName, updateIfExists, relativePath, true);
        file.ContentLength = fileSize;

        return file;
    }

    public async Task VerifyFolderForUploadAsync<T>(T folderId)
    {
        await GetFolderIdAsync(folderId, null, true);
    }

    public async Task<File<T>> VerifyChunkedUploadForEditing<T>(T fileId, long fileSize)
    {
        var fileDao = daoFactory.GetFileDao<T>();

        var file = await fileDao.GetFileAsync(fileId);

        if (file == null)
        {
            throw new FileNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        // -1 is the size WebDAV sends when the body comes without Content-Length: the content is still saved over the file
        ArgumentOutOfRangeException.ThrowIfLessThan(fileSize, -1);

        var maxUploadSize = await GetMaxFileSizeAsync(file.ParentId, true);

        if (fileSize > maxUploadSize)
        {
            throw FileSizeComment.GetFileSizeException(maxUploadSize);
        }

        if (!await CanEditAsync(file))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_EditFile);
        }

        file.ConvertedType = null;
        file.Comment = FilesCommonResource.CommentUpload;
        file.Encrypted = false;
        file.ThumbnailStatus = Thumbnail.Waiting;

        file.ContentLength = fileSize;

        return file;
    }

    public async Task<ChunkedUploadSession<T>> InitiateUploadAsync<T>(T folderId, T fileId, string fileName, long contentLength, bool encrypted, bool keepVersion = false, ApiDateTime createOn = null)
    {
        // every way of opening a session ends here, the chunk handler's included, which skips the verify methods for a
        // new file. -1 stands for a size not known in advance (WebDAV sends it for a body without Content-Length, and the
        // third-party DAOs handle it); anything below it can never be completed
        ArgumentOutOfRangeException.ThrowIfLessThan(contentLength, -1);

        var file = serviceProvider.GetService<File<T>>();
        file.Id = fileId;
        file.ParentId = folderId;
        file.Title = fileName;
        file.ContentLength = contentLength;
        file.CreateOn = createOn;

        var dao = daoFactory.GetFileDao<T>();
        // a request that has read the folder already (GetFolderIdAsync of an upload) gets it from the cache DAO without a
        // query; the answer with the session lists its parents
        var folderDao = daoFactory.GetCacheFolderDao<T>();

        var folder = await folderDao.GetFolderAsync(folderId);

        var (_, _, roomType) = folder != null ? await folderDao.GetParentRoomInfoFromFileEntryAsync(folder) : default;

        if (folder != null && await folderDao.GetParentFoldersAsync(folderId).FirstOrDefaultAsync(f => f.IsRoom) is { SettingsPrivate: true })
        {
            // Refused here rather than at the end of the upload, where the write path would refuse it anyway.
            if (!encrypted)
            {
                throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_Create);
            }

            // The server sees this name in the clear, so a client only ever sends a generated one.
            if (!EncryptedFileNameRegex().IsMatch(fileName))
            {
                throw new ArgumentException(FilesCommonResource.ErrorMessage_BadRequest, nameof(fileName));
            }
        }

        if (folder is { FolderType: FolderType.Knowledge } || roomType == FolderType.KnowledgeRoom)
        {
            if (!vectorizationGlobalSettings.IsSupportedContentExtraction(fileName))
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_NotSupportedFormat);
            }

            if (contentLength > vectorizationGlobalSettings.MaxContentLength)
            {
                throw FileSizeComment.GetFileSizeException(vectorizationGlobalSettings.MaxContentLength);
            }
        }

        if (folder is { FolderType: FolderType.AiProjectRoom } &&
            FileUtility.GetFileTypeByFileName(fileName) != FileType.Image &&
            !vectorizationGlobalSettings.IsSupportedContentExtraction(fileName))
        {
            throw new ArgumentException(FilesCommonResource.ErrorMessage_NotSupportedFormat, nameof(fileName));
        }

        var uploadSession = await dao.CreateUploadSessionAsync(file, contentLength);

        uploadSession.Expired = uploadSession.Created + ChunkedUploadSessionHolder.SlidingExpiration;
        uploadSession.Location = filesLinkUtility.GetUploadChunkLocationUrl(uploadSession.Id);
        uploadSession.TenantId = tenantManager.GetCurrentTenantId();
        uploadSession.UserId = authContext.CurrentAccount.ID;
        uploadSession.FolderId = folderId;
        uploadSession.CultureName = CultureInfo.CurrentUICulture.Name;
        uploadSession.Encrypted = encrypted;
        uploadSession.KeepVersion = keepVersion;

        await chunkedUploadSessionHolder.StoreSessionAsync(uploadSession);

        return uploadSession;
    }

    public async Task<ChunkedUploadSession<T>> UploadChunkAsync<T>(string uploadId, Stream stream, long chunkLength, int? chunkNumber = null)
    {
        var uploadSession = await GetOwnSessionAsync<T>(uploadId);
        uploadSession.Expired = DateTime.UtcNow + ChunkedUploadSessionHolder.SlidingExpiration;

        if (chunkLength > setupInfo.ChunkUploadSize)
        {
            throw FileSizeComment.GetFileSizeException(await setupInfo.MaxUploadSize(tenantManager, maxTotalSizeStatistic));
        }

        // parts are counted from 1: a part 0 or -1 used to be stored under a name the assembly never reads, and the
        // call answered as if it had been taken
        if (chunkNumber.HasValue)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(chunkNumber.Value, 1, nameof(chunkNumber));
        }

        var fileType = FileUtility.GetFileTypeByFileName(uploadSession.File.Title);
        var dao = daoFactory.GetFileDao<T>();

        if (fileType == FileType.Pdf)
        {
            var isFirstChunk = false;
            if (!chunkNumber.HasValue)
            {
                int.TryParse(uploadSession.GetItemOrDefault<string>("ChunkNumber"), out var number);
                if (number == 0)
                {
                    isFirstChunk = true;
                }
                number++;
                uploadSession.Items["ChunkNumber"] = number.ToString();
            }
            else if (chunkNumber == 1)
            {
                isFirstChunk = true;
            }

            if (isFirstChunk)
            {
                var memoryStream = new MemoryStream();
                await stream.CopyToAsync(memoryStream);

                bool isForm;
                var cloneStreamForCheck = await tempStream.CloneMemoryStream(memoryStream, 300);
                try
                {
                    isForm = await fileChecker.CheckExtendedPDFstream(cloneStreamForCheck);
                }
                finally
                {
                    await cloneStreamForCheck.DisposeAsync();
                }

                uploadSession.File.Category = isForm ? (int)FilterType.PdfForm : (int)FilterType.Pdf;

                var cloneStreamForSave = await tempStream.CloneMemoryStream(memoryStream);
                try
                {
                    await dao.UploadChunkAsync(uploadSession, cloneStreamForSave, chunkLength, chunkNumber);
                }
                finally
                {
                    await memoryStream.DisposeAsync();
                    await cloneStreamForSave.DisposeAsync();
                }

                if (!uploadSession.UseChunks && uploadSession.File?.IsPdf == true)
                {
                    await StopFormFillingIfNeededAsync(uploadSession.File.Id, dao);
                }

                return uploadSession;
            }
        }


        await dao.UploadChunkAsync(uploadSession, stream, chunkLength, chunkNumber);

        return uploadSession;
    }

    public async Task<ChunkedUploadSession<T>> FinalizeUploadSessionAsync<T>(string uploadId)
    {
        var uploadSession = await GetOwnSessionAsync<T>(uploadId);
        var dao = daoFactory.GetFileDao<T>();

        uploadSession.File = await dao.FinalizeUploadSessionAsync(uploadSession);

        if (uploadSession.File.IsPdf)
        {
            await StopFormFillingIfNeededAsync(uploadSession.File.Id, dao);
        }

        await chunkedUploadSessionHolder.RemoveSessionAsync(uploadSession);

        return uploadSession;
    }

    public async Task DeleteLinkAndMarkAsync<T>(File<T> file)
    {
        var linkDao = daoFactory.GetLinkDao<T>();

        var t1 = linkDao.DeleteAllLinkAsync(file.Id);
        var t2 = fileMarker.MarkAsNewAsync(file).AsTask();

        await Task.WhenAll(t1, t2);
    }

    [GeneratedRegex("^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}(\\.[a-z0-9]+)?$")]
    private static partial Regex EncryptedFileNameRegex();

    /// <summary>Aborts a session reached through the folder it was opened against; any other folder has no such session.</summary>
    public async Task AbortUploadAsync<T>(string uploadId, T folderId)
    {
        var uploadSession = await chunkedUploadSessionHolder.GetSessionAsync<T>(uploadId);

        if (!Equals(uploadSession.FolderId, folderId))
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        await AbortUploadAsync(uploadSession);
    }

    public async Task AbortUploadAsync<T>(string uploadId)
    {
        await AbortUploadAsync(await chunkedUploadSessionHolder.GetSessionAsync<T>(uploadId));
    }

    private async Task AbortUploadAsync<T>(ChunkedUploadSession<T> uploadSession)
    {
        DemandSessionOwner(uploadSession);

        await daoFactory.GetFileDao<T>().AbortUploadSessionAsync(uploadSession);

        await chunkedUploadSessionHolder.RemoveSessionAsync(uploadSession);
    }

    /// <summary>
    /// Reads an upload session for a caller who is about to write into it, finalize it or close it: only the one who
    /// opened the session may do that.
    /// </summary>
    public async Task<ChunkedUploadSession<T>> GetOwnSessionAsync<T>(string uploadId)
    {
        var uploadSession = await chunkedUploadSessionHolder.GetSessionAsync<T>(uploadId);

        DemandSessionOwner(uploadSession);

        return uploadSession;
    }

    // A session belongs to whoever opened it (set in InitiateUploadAsync), and only that account writes parts
    // into it, finalizes it or aborts it, as the upload handler does; knowing the id of a session is not enough.
    private void DemandSessionOwner<T>(ChunkedUploadSession<T> uploadSession)
    {
        if (uploadSession.UserId != authContext.CurrentAccount.ID)
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }
    }

    public Task<long> GetTransferredBytesCountAsync<T>(ChunkedUploadSession<T> uploadSession)
    {
        var dao = daoFactory.GetFileDao<T>();

        return dao.GetTransferredBytesCountAsync(uploadSession);
    }


    private async Task<long> GetMaxFileSizeAsync<T>(T folderId, bool chunkedUpload = false)
    {
        var folderDao = daoFactory.GetFolderDao<T>();

        return await folderDao.GetMaxUploadSizeAsync(folderId, chunkedUpload);
    }

    private async Task StopFormFillingIfNeededAsync<T>(T fileId, IFileDao<T> dao)
    {
        var properties = await dao.GetProperties(fileId);
        if (properties?.FormFilling is { StartFilling: true })
        {
            properties.FormFilling.StartFilling = false;
            properties.FormFilling.IsVersionChanged = true;
            await serviceProvider.GetRequiredService<FormFillingReportCreator>().SaveFormPropertiesAsync(fileId, properties);
        }
    }

    #endregion
}
