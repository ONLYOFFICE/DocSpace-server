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

using Document = ASC.ElasticSearch.Document;
namespace ASC.Files.Core.Data;

[Scope(typeof(IFileDao<int>))]
internal class FileDao(
        ILogger<FileDao> logger,
        FactoryIndexerFile factoryIndexer,
        FactoryIndexerForm factoryIndexerFormData,
        FactoryIndexerFileMetadata factoryIndexerFileMetadata,
        MetadataIndexHelper metadataIndexHelper,
        MetadataTemplatesCache metadataTemplatesCache,
        UserManager userManager,
        FileUtility fileUtility,
        IDbContextFactory<FilesDbContext> dbContextManager,
        TenantManager tenantManager,
        TenantUtil tenantUtil,
        SetupInfo setupInfo,
        MaxTotalSizeStatistic maxTotalSizeStatistic,
        SettingsManager settingsManager,
        AuthContext authContext,
        IServiceProvider serviceProvider,
        GlobalStore globalStore,
        GlobalFolder globalFolder,
        Global global,
        IDaoFactory daoFactory,
        ChunkedUploadSessionHolder chunkedUploadSessionHolder,
        SelectorFactory selectorFactory,
        CrossDao crossDao,
        Settings settings,
        FileMapper mapper,
        ThumbnailSettings thumbnailSettings,
        IQuotaService quotaService,
        EmailValidationKeyProvider emailValidationKeyProvider,
        StorageFactory storageFactory,
        TenantQuotaController tenantQuotaController,
        IDistributedLockProvider distributedLockProvider,
        FileIdAllocator fileIdAllocator,
        SocketManager socketManager,
        SecurityContext securityContext,
        TempStream tempStream,
        FileChecker fileChecker,
        FileHelper fileHelper,
        EntryManager entryManager,
        FileSharing fileSharing,
        FilesMessageService filesMessageService,
        QuotaSocketManager quotaSocketManager,
        CustomQuota customQuota,
        IEventBus eventBus,
        VectorizationGlobalSettings vectorizationGlobalSettings,
        DisplayUserSettingsHelper displayUserSettingsHelper)
    : AbstractDao(dbContextManager,
              userManager,
              tenantManager,
              tenantUtil,
              setupInfo,
              maxTotalSizeStatistic,
              settingsManager,
              authContext,
            serviceProvider,
            distributedLockProvider), IFileDao<int>
{

    // Saves that count the skills of a room hold it, in step with earlier versions of the server, which hold it for
    // every save. An id of a new file is reserved under the same key (FileIdAllocator).
    private const string LockKey = FileIdAllocator.LockKey;
    private const string FilePathPart = "file_";
    private const string FolderPathPart = "folder_";
    private const string FileIdGroupName = "id";
    private const int StorageDeleteParallelism = 8;

    private static readonly Regex _pattern = new($"{FilePathPart}(?'id'\\d+)", RegexOptions.Singleline | RegexOptions.Compiled);

    public Task InvalidateCacheAsync(int fileId)
    {
        return Task.CompletedTask;
    }

    public async Task<File<int>> GetFileAsync(int fileId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        var userId = _authContext.CurrentAccount.ID;

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var dbFile = await filesDbContext.DbFileQueryAsync(tenantId, userId, fileId);

        return mapper.MapDbFileQueryToDbFileInternal(dbFile);
    }

    public async Task<File<int>> GetFileAsync(int fileId, int fileVersion)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        var userId = _authContext.CurrentAccount.ID;

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var dbFile = await filesDbContext.DbFileQueryByFileVersionAsync(tenantId, userId, fileId, fileVersion);

        return mapper.MapDbFileQueryToDbFileInternal(dbFile);
    }

    public async Task<File<int>> GetFileAsync(int parentId, string title)
    {
        ArgumentException.ThrowIfNullOrEmpty(title);

        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var dbFile = await filesDbContext.DbFileQueryByTitleAsync(tenantId, title, parentId);

        return mapper.MapDbFileQueryToDbFileInternal(dbFile);
    }

    public async Task<File<int>> GetFileStableAsync(int fileId, int fileVersion = -1)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        var userId = _authContext.CurrentAccount.ID;

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var dbFile = await filesDbContext.DbFileQueryFileStableAsync(tenantId, userId, fileId, fileVersion);

        return mapper.MapDbFileQueryToDbFileInternal(dbFile);
    }

    public async IAsyncEnumerable<File<int>> GetFileHistoryAsync(int fileId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        await foreach (var e in filesDbContext.DbFileQueriesAsync(tenantId, fileId))
        {
            yield return mapper.MapDbFileQueryToDbFileInternal(e);
        }
    }

    public async IAsyncEnumerable<File<int>> GetFilesAsync(IEnumerable<int> fileIds)
    {
        if (fileIds == null || !fileIds.Any())
        {
            yield break;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        await foreach (var e in filesDbContext.DbFileQueriesByFileIdsAsync(tenantId, fileIds))
        {
            yield return mapper.MapDbFileQueryToDbFileInternal(e);
        }
    }

    public async IAsyncEnumerable<File<int>> GetFilesFilteredAsync(IEnumerable<int> fileIds, IEnumerable<int> excludeParentsIds, FilterType filterType, bool subjectGroup, Guid subjectID, string searchText, string[] extension, bool searchInContent,
        MetadataFilter metadataFilter = null)
    {
        if (fileIds == null || !fileIds.Any() || filterType == FilterType.FoldersOnly)
        {
            yield break;
        }

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var query = GetFileQuery(filesDbContext, r => fileIds.Contains(r.Id) && r.CurrentVersion);

        if (excludeParentsIds.Any())
        {
            query = query.Where(r => !filesDbContext.Tree.Any(t => t.FolderId == r.ParentId && excludeParentsIds.Contains(r.ParentId)));
        }

        query = await ApplyMetadataFilterAsync(query, filesDbContext, metadataFilter);

        var searchByText = !string.IsNullOrEmpty(searchText);
        var searchByExtension = !extension.IsNullOrEmpty();

        if (searchByText || searchByExtension)
        {
            var func = GetFuncForSearch(null, null, filterType, subjectGroup, subjectID, searchText, extension, searchInContent);

            var (success, searchIds) = await factoryIndexer.TrySelectIdsAsync(s => func(s).In(r => r.Id, fileIds.ToArray()));

            if (success)
            {
                query = query.Where(r => searchIds.Contains(r.Id));
            }
            else
            {
                if (searchByText)
                {
                    query = BuildSearch(query, searchText, SearchType.Any);
                }

                if (searchByExtension)
                {
                    query = BuildSearch(query, extension, SearchType.End);
                }
            }
        }

        if (subjectID != Guid.Empty)
        {
            if (subjectGroup)
            {
                var users = (await _userManager.GetUsersByGroupAsync(subjectID)).Select(u => u.Id).ToArray();
                query = query.Where(r => users.Contains(r.CreateBy));
            }
            else
            {
                query = query.Where(r => r.CreateBy == subjectID);
            }
        }

        switch (filterType)
        {
            case FilterType.DocumentsOnly:
            case FilterType.ImagesOnly:
            case FilterType.PresentationsOnly:
            case FilterType.SpreadsheetsOnly:
            case FilterType.ArchiveOnly:
            case FilterType.MediaOnly:
            case FilterType.DiagramsOnly:
            case FilterType.PdfForm:
            case FilterType.Pdf:
                query = query.Where(r => r.Category == (int)filterType);
                break;
            case FilterType.ByExtension:
                if (!string.IsNullOrEmpty(searchText))
                {
                    query = BuildSearch(query, searchText, SearchType.End);
                }
                break;
        }

        await foreach (var e in FromQuery(filesDbContext, query).AsAsyncEnumerable())
        {
            yield return mapper.MapDbFileQueryToDbFileInternal(e);
        }
    }

    public async IAsyncEnumerable<int> GetFilesAsync(int parentId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        await foreach (var e in filesDbContext.FileIdsAsync(tenantId, parentId))
        {
            yield return e;
        }
    }

    public async IAsyncEnumerable<File<int>> GetFilesAsync(int parentId, OrderBy orderBy, FilterType filterType, bool subjectGroup, Guid subjectID, string searchText, string[] extension,
        bool searchInContent, bool withSubfolders = false, bool excludeSubject = false, int offset = 0, int count = -1, int roomId = 0, bool withShared = false, bool containingMyFiles = false, FolderType parentType = FolderType.DEFAULT, FormsItemDto formsItemDto = null, bool applyFormStepFilter = false, bool applyFfrStartedFormsFilter = false, List<FolderType> folderType = null, MetadataFilter metadataFilter = null)
    {
        if (filterType == FilterType.FoldersOnly || count == 0)
        {
            yield break;
        }

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var q = await GetFilesQueryWithFilters(parentId, orderBy, filterType, subjectGroup, subjectID, searchText, searchInContent, withSubfolders, excludeSubject, roomId, extension, filesDbContext, formsItemDto, folderType, metadataFilter);

        if (containingMyFiles)
        {
            q = ApplyAdditionalFileFilters(q, filesDbContext, parentId, parentType, AdditionalFilterOption.MyFilesAndFolders);
        }
        if (applyFormStepFilter)
        {
            q = ApplyAdditionalFileFilters(q, filesDbContext, parentId, parentType, AdditionalFilterOption.FormsWithFillingRole);
        }
        if (applyFfrStartedFormsFilter)
        {
            q = ApplyAdditionalFileFilters(q, filesDbContext, parentId, parentType, AdditionalFilterOption.FfrStartedForms);
        }

        q = q.Skip(offset);

        if (count > 0)
        {
            q = q.Take(count);
        }

        var attachVectorizationStatus = parentType.IsKnowledgeStorage();

        var result = withShared
            ? FromQueryWithShared(filesDbContext, q, attachVectorizationStatus)
            : FromQuery(filesDbContext, q, attachVectorizationStatus);

        await foreach (var e in result.AsAsyncEnumerable())
        {
            yield return mapper.MapDbFileQueryToDbFileInternal(e);
        }
    }

    public async Task<Stream> GetFileStreamAsync(File<int> file, long offset)
    {
        return await (await globalStore.GetStoreAsync()).GetReadStreamAsync(string.Empty, GetUniqFilePath(file), offset);
    }

    public async Task<Stream> GetFileStreamAsync(File<int> file, long offset, long length)
    {
        return await (await globalStore.GetStoreAsync()).GetReadStreamAsync(string.Empty, GetUniqFilePath(file), offset, length);
    }

    public async Task<long> GetFileSizeAsync(File<int> file)
    {
        return await (await globalStore.GetStoreAsync()).GetFileSizeAsync(string.Empty, GetUniqFilePath(file));
    }

    public async Task<string> GetPreSignedUriAsync(File<int> file, TimeSpan expires, string shareKey = null)
    {
        var storage = await globalStore.GetStoreAsync();

        if (storage.IsSupportCdnUri && !fileUtility.CanWebEdit(file.Title)
            && (fileUtility.CanMediaView(file.Title) || fileUtility.CanImageView(file.Title)))
        {
            return (await storage.GetCdnPreSignedUriAsync(string.Empty, GetUniqFilePath(file), expires,
                new List<string>
                {
                    $"Content-Disposition:{ContentDispositionUtil.GetHeaderValue(file.Title, withoutBase: true)}",
                    $"Custom-Cache-Key:{file.ModifiedOn.Ticks}"
                })).ToString();
        }

        var path = GetUniqFilePath(file);
        var headers = new List<string>
        {
            string.Concat("Content-Disposition:", ContentDispositionUtil.GetHeaderValue(file.Title, withoutBase: true))
        };

        if (!_authContext.IsAuthenticated)
        {
            headers.Add(SecureHelper.GenerateSecureKeyHeader(path, emailValidationKeyProvider));
        }

        var url = (await storage.GetPreSignedUriAsync(string.Empty, path, expires, headers)).ToString();

        if (!string.IsNullOrEmpty(shareKey))
        {
            url = QueryHelpers.AddQueryString(url, FilesLinkUtility.ShareKey, shareKey);
        }

        return url;
    }

    public async Task<bool> IsSupportedPreSignedUriAsync(File<int> file)
    {
        return (await globalStore.GetStoreAsync()).IsSupportedPreSignedUri;
    }

    public async Task<Stream> GetFileStreamAsync(File<int> file)
    {
        return await GetFileStreamAsync(file, 0);
    }

    private async Task<Stream> GetFileStreamForTenantAsync(File<int> file, int? tenantId)
    {
        if (!tenantId.HasValue)
        {
            return await GetFileStreamAsync(file);
        }

        return await (await globalStore.GetStoreAsync(tenantId.Value)).GetReadStreamAsync(string.Empty, GetUniqFilePath(file), 0);
    }
    // Allows a file save to overshoot the portal (tariff) total-size quota within a grace of
    // SetupInfo.AvailableFileSize, mirroring the soft-overshoot behavior of custom room/user quota.
    // Returns true when the overshoot is within grace (file saved with a warning); the caller throws otherwise.
    // Callers hold the tenant_quota_{tenantId} fair lock across this check and the write that consumes the
    // quota, so the grace is granted at most once even under concurrent saves near the boundary (once
    // used > MaxTotalSize the next open falls back to viewer and further saves are rejected).
    private async Task<bool> TryAllowTenantQuotaGraceAsync(File<int> file)
    {
        var quota = await _tenantManager.GetCurrentTenantQuotaAsync();
        if (quota == null || quota.MaxTotalSize == 0)
        {
            return false;
        }

        // the per-file cap stays absolute - no grace
        if (quota.MaxFileSize != 0 && quota.MaxFileSize < file.ContentLength)
        {
            return false;
        }

        var used = await _maxTotalSizeStatistic.GetValueAsync();

        // already over the limit -> no grace (grace is consumed only once; serialized by the caller's lock)
        if (used > quota.MaxTotalSize)
        {
            return false;
        }

        if (used + file.ContentLength > quota.MaxTotalSize + _setupInfo.AvailableFileSize)
        {
            return false;
        }

        // the quota-row update path (TenantQuotaController.QuotaUsedCheckAsync) detects the same
        // soft-overshoot and fires TenantQuotaExceededAsync, so the socket is not raised here to avoid
        // notifying the client twice for a single save
        await filesMessageService.SendAsync(MessageAction.FileSavedButTenantQuotaExceeded, file, MessageInitiator.DocsService, file.Title);

        return true;
    }

    // Enforces the portal (tariff) total-size quota for a file content write. When the file does not fit in
    // the remaining quota, editor saves (allowQuotaGrace) may take a bounded soft overshoot; the returned lock
    // must be held by the caller across the write that consumes the quota, so the grace is granted at most once.
    // Returns (null, false) when the file fits; throws when the write is not allowed.
    private async Task<(IDistributedLockHandle TenantQuotaLock, bool GraceForThisSave)> EnforceTenantQuotaAsync(File<int> file, bool allowQuotaGrace, int tenantId)
    {
        var maxChunkedUploadSize = await _setupInfo.MaxChunkedUploadSize(_tenantManager, _maxTotalSizeStatistic);
        if (maxChunkedUploadSize >= file.ContentLength)
        {
            return (null, false);
        }

        // over the remaining tariff quota. Grace is opt-in per call: only editor saves pass allowQuotaGrace
        // (see EntryManager.SaveEditingAsync); uploads/conversions/copies keep the strict tariff limit
        if (!allowQuotaGrace)
        {
            throw FileSizeComment.GetFileSizeException(maxChunkedUploadSize);
        }

        // serialize the grace check with the write that consumes it via a tenant-scoped fair lock (held by the
        // caller until its method returns), so the overshoot is granted at most once under concurrency
        var tenantQuotaLock = await _distributedLockProvider.TryAcquireFairLockAsync($"tenant_quota_{tenantId}");
        try
        {
            if (!await TryAllowTenantQuotaGraceAsync(file))
            {
                await filesMessageService.SendAsync(MessageAction.FileNotSavedDueToTenantQuota, file, MessageInitiator.DocsService, file.Title);
                throw FileSizeComment.GetFileSizeException(maxChunkedUploadSize);
            }
        }
        catch
        {
            await tenantQuotaLock.DisposeAsync();
            throw;
        }

        return (tenantQuotaLock, true);
    }

    public async Task<File<int>> SaveFileAsync(File<int> file, Stream fileStream, bool allowQuotaGrace = false)
    {
        return await SaveFileAsync(file, fileStream, true, true, null, allowQuotaGrace);
    }

    public Task<File<int>> SaveFileAsync(File<int> file, Stream fileStream, Folder<int> parentFolder)
    {
        return SaveFileAsync(file, fileStream, true, true, null, false, null, parentFolder: parentFolder);
    }

    public Task<File<int>> SaveThreadFileAsync(File<int> file, Stream fileStream, Guid threadId)
    {
        return SaveFileAsync(file, fileStream, true, true, null, false, threadId);
    }

    /// <summary>
    /// A private room holds nothing but ciphertext, whichever way a file gets there. This sits on the write path
    /// itself so that a new way of creating a file cannot walk around it.
    /// </summary>
    private async Task DemandEncryptedInPrivateRoomAsync(File<int> file, int roomId)
    {
        if (!file.Encrypted && roomId != -1)
        {
            DemandEncryptedInPrivateRoom(file, await daoFactory.GetCacheFolderDao<int>().GetFolderAsync(roomId));
        }
    }

    private static void DemandEncryptedInPrivateRoom(File<int> file, Folder<int> room)
    {
        if (!file.Encrypted && room is { SettingsPrivate: true })
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }
    }

    public async Task<File<int>> SaveFormFileAsync(File<int> file, Stream fileStream, bool checkFolder)
    {
        return await SaveFileAsync(file, fileStream, true, checkFolder);
    }

    public Task<File<int>> SaveFileAsync(
        File<int> file,
        Stream fileStream,
        bool checkQuota,
        bool checkFolder,
        ChunkedUploadSession<int> uploadSession = null,
        bool allowQuotaGrace = false)
    {
        return SaveFileAsync(file, fileStream, checkQuota, checkFolder, uploadSession, allowQuotaGrace, null);
    }

    private async Task<File<int>> SaveFileAsync(
        File<int> file,
        Stream fileStream,
        bool checkQuota,
        bool checkFolder,
        ChunkedUploadSession<int> uploadSession,
        bool allowQuotaGrace,
        Guid? threadId,
        bool freeTitle = false,
        Folder<int> parentFolder = null)
    {
        ArgumentNullException.ThrowIfNull(file);

        var tenantId = _tenantManager.GetCurrentTenantId();

        var (tenantQuotaLock, graceForThisSave) = checkQuota
            ? await EnforceTenantQuotaAsync(file, allowQuotaGrace, tenantId)
            : ((IDistributedLockHandle)null, false);
        await using var quotaLockScope = tenantQuotaLock;

        var folderDao = daoFactory.GetFolderDao<int>();
        var fileDao = daoFactory.GetFileDao<int>();
        var currentFolder = (parentFolder?.Id == file.FolderIdDisplay ? parentFolder : await folderDao.GetFolderAsync(file.FolderIdDisplay))
            ?? throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);

        if (currentFolder is { FolderType: FolderType.Knowledge } &&
            file.ContentLength > vectorizationGlobalSettings.MaxContentLength)
        {
            throw FileSizeComment.GetFileSizeException(vectorizationGlobalSettings.MaxContentLength);
        }

        var (roomId, _, roomType) = await folderDao.GetParentRoomInfoFromFileEntryAsync(currentFolder);

        // A file saved straight into a room has that room as its folder; for a deeper one the room is read here once,
        // for the check of a private room and the quota settings. With a room quota it is read again inside the lock.
        Folder<int> currentRoom = null;
        if (roomId != -1)
        {
            currentRoom = roomId == currentFolder.Id ? currentFolder : await folderDao.GetFolderAsync(roomId);
        }

        DemandEncryptedInPrivateRoom(file, currentRoom);

        var inKnowledgeRoom = roomType == FolderType.KnowledgeRoom;
        if (inKnowledgeRoom)
        {
            ValidateKnowledgeRoomFile(file);
        }

        SkillFrontmatter skill = null;
        if (roomType == FolderType.InstructionsRoom)
        {
            (skill, fileStream) = await ReadSkillAsync(file, fileStream, uploadSession);
        }

        UserInfo user = null;
        string quotaLockKey;
        TenantEntityQuotaSettings roomQuotaSettings = null;
        TenantUserQuotaSettings userQuotaSettings = null;

        if (roomId != -1)
        {
            quotaLockKey = $"room_{roomId}";
            // a room changes its type only when the agent migration turns an AI agent into a Knowledge room (ClaimAiAgentRoomAsync),
            // which takes no quota lock; an upload racing with that conversion may still be checked against the room quota settings
            roomQuotaSettings = currentRoom.FolderType.IsAiHubRoom()
                ? await _settingsManager.LoadAsync<TenantAiAgentQuotaSettings>()
                : await _settingsManager.LoadAsync<TenantRoomQuotaSettings>();
        }
        else
        {
            user = await _userManager.GetUsersAsync(file.Id == 0 ? _authContext.CurrentAccount.ID : file.CreateBy);
            quotaLockKey = $"user_{user.Id}";
            userQuotaSettings = await _settingsManager.LoadAsync<TenantUserQuotaSettings>();
        }

        // the fair lock only serializes the quota check with the write that consumes the quota;
        // when no quota is enforced there is nothing to protect, so the lock is skipped
        var quotaEnabled = roomQuotaSettings is { EnableQuota: true } || userQuotaSettings is { EnableQuota: true };

        // The audit record of a save that went over the quota names the file by its title. A copy gets its title further
        // down, under the lock of the choice (TakeFreeTitleAsync), so its record is written there, with the title the
        // copy is stored under; every other save writes it where the quota is checked.
        Func<Task> savedOverQuotaNotice = null;

        await using (quotaEnabled ? await _distributedLockProvider.TryAcquireFairLockAsync(quotaLockKey) : null)
        {
            if (roomId != -1 && roomQuotaSettings is { EnableQuota: true })
            {
                // re-read the room inside the lock so Counter reflects writes from previously serialized uploads
                currentRoom = await folderDao.GetFolderAsync(roomId);

                var roomQuotaLimit = currentRoom.SettingsQuota == TenantEntityQuotaSettings.DefaultQuotaValue ? roomQuotaSettings.DefaultQuota : currentRoom.SettingsQuota;
                if (roomQuotaLimit != TenantEntityQuotaSettings.NoQuota)
                {
                    if (roomQuotaLimit - currentRoom.Counter < file.ContentLength)
                    {
                        if ((roomQuotaLimit * 2 < currentRoom.Counter + file.ContentLength) || roomQuotaLimit < currentRoom.Counter)
                        {
                            await filesMessageService.SendAsync(MessageAction.FileNotSavedDueToRoomQuota, file, MessageInitiator.DocsService, currentRoom.Title, file.Title);
                            throw FileSizeComment.GetRoomFreeSpaceException(roomQuotaLimit, currentRoom.FolderType is FolderType.AiProjectRoom);
                        }

                        await quotaSocketManager.RoomQuotaExceededAsync(roomId);
                        savedOverQuotaNotice = () => filesMessageService.SendAsync(MessageAction.FileSavedButRoomQuotaExceeded, file, MessageInitiator.DocsService, currentRoom.Title, file.Title);
                        if (!freeTitle)
                        {
                            await savedOverQuotaNotice();
                            savedOverQuotaNotice = null;
                        }
                    }
                }
            }
            else if (user != null && userQuotaSettings is { EnableQuota: true })
            {
                var userQuotaData = await _settingsManager.LoadAsync<UserQuotaSettings>(user);

                var userQuotaLimit = userQuotaData.UserQuota == userQuotaData.GetDefault().UserQuota ? userQuotaSettings.DefaultQuota : userQuotaData.UserQuota;

                if (userQuotaLimit != UserQuotaSettings.NoQuota)
                {
                    var userUsedSpace = Math.Max(0, (await quotaService.FindUserQuotaRowsAsync(tenantId, user.Id)).Where(r => !string.IsNullOrEmpty(r.Tag) && !string.Equals(r.Tag, Guid.Empty.ToString())).Sum(r => r.Counter));

                    if (userQuotaLimit - userUsedSpace < file.ContentLength)
                    {
                        if ((userQuotaLimit * 2 < userUsedSpace + file.ContentLength) || userQuotaLimit < userUsedSpace)
                        {
                            await filesMessageService.SendAsync(MessageAction.FileNotSavedDueToUserQuota, file, MessageInitiator.DocsService, user.DisplayUserName(false, displayUserSettingsHelper), file.Title);
                            throw FileSizeComment.GetUserFreeSpaceException(userQuotaLimit);
                        }
                        await quotaSocketManager.UserQuotaExceededAsync(file.CreateBy);
                        savedOverQuotaNotice = () => filesMessageService.SendAsync(MessageAction.FileSavedButUserQuotaExceeded, file, MessageInitiator.DocsService, user.DisplayUserName(false, displayUserSettingsHelper), file.Title);
                        if (!freeTitle)
                        {
                            await savedOverQuotaNotice();
                            savedOverQuotaNotice = null;
                        }
                    }
                }
            }

            var isNew = false;
            var metadataInherited = false;
            var cloneStreamForSave = new MemoryStream();
            var streamChange = false;
            var needVectorization = false;
            DbFilesSkill previousSkill = null;

            // The size of the content is added to the folders in the transaction of the file, with the other
            // writes to their rows, and taken back when the content is not stored after all. A write of its own
            // kept the rows of the parent folders, which the saves of a section share, locked through one more commit.
            await using var countedSize = new CountedFolderSize((folderId, size) => folderDao.ChangeTreeFolderSizeAsync(folderId, size), logger);

            await using (var filesDbContext = await _dbContextFactory.CreateDbContextAsync())
            {
                var parentFolders = await filesDbContext.DbFolderTreesAsync(file.ParentId).ToListAsync();

                var parentFoldersIds = parentFolders.Select(r => r.ParentId).ToList();

                // A folder of a form filling room keeps the separate write after the content is stored: a part of
                // its size goes to the root of the Forms section, which that write creates when it is missing.
                var sizeInTransaction = (fileStream != null || uploadSession != null) && file.ContentLength != 0
                    && !await filesDbContext.IsInsideFillingFormsRoomAsync(tenantId, currentFolder.Id);

                // A copy takes its title here and keeps the lock of the choice until its row is written: no other copy
                // finds the title free in between. The lock is released with the block, before the content is stored.
                // Taken before the locks below: a reservation of ids takes the lock a save with a skill holds.
                var newFileId = file.Id == 0 ? await fileIdAllocator.NextAsync() : 0;

                await using (freeTitle ? await TakeFreeTitleAsync(file) : null)
                await using (await TakeSaveLockAsync(tenantId, file.Id, skill != null))
                {
                    if (savedOverQuotaNotice != null)
                    {
                        await savedOverQuotaNotice();
                    }

                    var strategy = filesDbContext.Database.CreateExecutionStrategy();
                    var attempts = 0;
                    await strategy.ExecuteAsync(async () =>
                    {
                        // The strategy runs this block again when the database refuses the transaction for a while
                        // (a deadlock with another save of the folder). The rows the refused attempt added are still
                        // tracked by the context, and adding them once more would fail the save.
                        if (attempts++ > 0)
                        {
                            filesDbContext.ChangeTracker.Clear();
                        }

                        await using var tx = await filesDbContext.Database.BeginTransactionAsync();

                        // Locks the thread row until the transaction ends, so a soft delete cannot slip in between.
                        if (threadId.HasValue && await filesDbContext.TouchLiveThreadAsync(tenantId, threadId.Value, DateTime.UtcNow) == 0)
                        {
                            throw new ItemNotFoundException();
                        }

                        if (file.Id == 0)
                        {
                            file.Id = newFileId;
                            file.Version = 1;
                            file.VersionGroup = 1;
                            isNew = true;
                        }

                        file.Title = Global.ReplaceInvalidCharsAndTruncate(file.Title);
                        //make lowerCase
                        file.Title = FileUtility.ReplaceFileExtension(file.Title, FileUtility.GetFileExtension(file.Title));

                        file.ModifiedBy = _authContext.CurrentAccount.ID;
                        file.ModifiedOn = _tenantUtil.DateTimeNow();

                        if (file.CreateBy == Guid.Empty)
                        {
                            file.CreateBy = _authContext.CurrentAccount.ID;
                        }

                        if (file.CreateOn == default)
                        {
                            file.CreateOn = _tenantUtil.DateTimeNow();
                        }

                        if (!isNew)
                        {
                            await filesDbContext.DisableCurrentVersionAsync(tenantId, file.Id);
                        }

                        if ((isNew && currentFolder is { FolderType: FolderType.Knowledge }) || (inKnowledgeRoom && currentFolder.RootFolderType == FolderType.AiHub))
                        {
                            needVectorization = true;
                            file.VectorizationStatus = VectorizationStatus.InProgress;
                        }

                        var fileType = FileUtility.GetFileTypeByFileName(file.Title);

                        // Once for a save: the check reads the stream to its end, and a second attempt of the
                        // transaction keeps the copy the first one made.
                        if (!streamChange && fileType == FileType.Pdf && file.Category == (int)FilterType.None)
                        {
                            var originalCopyStream = new MemoryStream();
                            await fileStream.CopyToAsync(originalCopyStream);

                            var cloneStreamForCheck = await tempStream.CloneMemoryStream(originalCopyStream, 300);
                            cloneStreamForSave = await tempStream.CloneMemoryStream(originalCopyStream);
                            streamChange = true;
                            try
                            {
                                if (await fileChecker.CheckExtendedPDFstream(cloneStreamForCheck))
                                {
                                    file.Category = (int)FilterType.PdfForm;
                                }
                            }
                            finally
                            {
                                await originalCopyStream.DisposeAsync();
                                await cloneStreamForCheck.DisposeAsync();
                            }
                        }

                        var toInsert = new DbFile
                        {
                            Id = file.Id,
                            Version = file.Version,
                            VersionGroup = file.VersionGroup,
                            CurrentVersion = true,
                            ParentId = file.ParentId,
                            Title = file.Title,
                            ContentLength = file.ContentLength,
                            Category = file.Category != (int)FilterType.None ? file.Category : (int)file.FilterType,
                            CreateBy = file.CreateBy,
                            CreateOn = _tenantUtil.DateTimeToUtc(file.CreateOn),
                            ModifiedBy = file.ModifiedBy,
                            ModifiedOn = _tenantUtil.DateTimeToUtc(file.ModifiedOn),
                            ConvertedType = file.ConvertedType,
                            Comment = file.Comment,
                            Encrypted = file.Encrypted,
                            FileStatus = (int)file.FileStatus,
                            Forcesave = file.Forcesave,
                            ThumbnailStatus = file.ThumbnailStatus,
                            TenantId = tenantId
                        };

                        if (isNew)
                        {
                            await filesDbContext.Files.AddAsync(toInsert);
                        }
                        else
                        {
                            await filesDbContext.AddOrUpdateAsync(r => r.Files, toInsert);
                        }

                        if (isNew && currentFolder.FolderType == FolderType.AiProjectRoom)
                        {
                            await filesDbContext.Attachments.AddAsync(new DbAttachment
                            {
                                Id = Guid.CreateVersion7(),
                                TenantId = tenantId,
                                Kind = fileType == FileType.Image ? AttachmentKind.Image : AttachmentKind.File,
                                Title = file.Title,
                                EntryId = file.Id,
                                CreatedBy = file.CreateBy,
                                CreatedAt = DateTime.UtcNow
                            });
                        }

                        if (file.VectorizationStatus.HasValue)
                        {
                            await filesDbContext.AddOrUpdateAsync(
                            x => x.FileVectorization,
                            new DbFileVectorization
                                    {
                                        TenantId = tenantId,
                                        FileId = file.Id,
                                        Status = file.VectorizationStatus.Value,
                                        UpdatedOn = DateTime.UtcNow
                                    });
                        }

                        if (skill != null)
                        {
                            if (isNew)
                            {
                                await EnsureSkillsLimitAsync(filesDbContext, tenantId, file.ParentId);
                            }

                            previousSkill = await SaveSkillAsync(filesDbContext, tenantId, file.ParentId, file.Id, skill);
                        }

                        await filesDbContext.SaveChangesAsync();

                        // without a template there is no link to inherit: the tenants without metadata skip the two lookups
                        if (isNew && await metadataTemplatesCache.HasTemplatesAsync())
                        {
                            metadataInherited = await filesDbContext.ApplyMetadataCascadeLinksAsync(tenantId, file.Id, FileEntryType.File, file.ParentId, file.CreateBy);
                        }

                        // The date of the parent folders and their counter of files are written in the transaction of
                        // the file. They are rows that the saves under these folders share, and a commit of its own for
                        // each write made those saves wait for one another once more.
                        if (parentFoldersIds.Count > 0)
                        {
                            await filesDbContext.UpdateFoldersAsync(parentFoldersIds, _tenantUtil.DateTimeToUtc(file.ModifiedOn), file.ModifiedBy, tenantId);
                        }

                        if (isNew)
                        {
                            await IncrementCountAsync(filesDbContext, file.ParentId, tenantId, FileEntryType.File);
                        }

                        if (sizeInTransaction)
                        {
                            await filesDbContext.UpdateTreeFolderCounterAsync(tenantId, currentFolder.Id, file.ContentLength);
                        }

                        await tx.CommitAsync();
                    });

                    if (sizeInTransaction)
                    {
                        countedSize.Count(currentFolder.Id, file.ContentLength);
                    }

                    if (metadataInherited)
                    {
                        // the inherited values are visible to the SQL fallback at once, the index must not lag behind
                        await metadataIndexHelper.IndexEntriesAsync(FileEntryType.File, [file.Id]);
                    }

                    file.PureTitle = file.Title;
                    file.RootCreateBy = currentFolder.RootCreateBy;
                    file.RootFolderType = currentFolder.RootFolderType;

                    if (isNew)
                    {
                        file.Order = await SetCustomOrder(filesDbContext, file.Id, file.ParentId);
                    }
                }

                if (isNew)
                {
                    if (roomId != -1 && checkFolder)
                    {
                        if (currentRoom is { FolderType: FolderType.FillingFormsRoom } && currentRoom.RootFolderType != FolderType.RoomTemplates)
                        {
                            var fileProp = await fileDao.GetProperties(file.Id);
                            var extension = FileUtility.GetFileExtension(file.Title);

                            if (file.IsPdf || (extension is ".csv" or ".xlsx" && fileProp != null && Equals(fileProp.FormFilling.ResultsFolderId, file.ParentId)))
                            {
                                var properties = fileProp ?? new EntryProperties<int> { FormFilling = new FormFillingProperties<int>() };
                                if (!properties.FormFilling.StartFilling)
                                {
                                    var inProcessFormFolder = await folderDao.GetFoldersAsync(currentRoom.Id, FolderType.InProcessFormFolder).FirstOrDefaultAsync();
                                    var readyFormFolder = await folderDao.GetFoldersAsync(currentRoom.Id, FolderType.ReadyFormFolder).FirstOrDefaultAsync();

                                    if (inProcessFormFolder == null && readyFormFolder == null)
                                    {
                                        var (readyFormFolderId, inProcessFormFolderId) = await entryManager.InitSystemFormFillingFolders(currentRoom.Id, folderDao, file.CreateBy);
                                        var systemFormFillingFolders = new List<Folder<int>>
                                            {
                                                await folderDao.GetFolderAsync(readyFormFolderId),
                                                await folderDao.GetFolderAsync(inProcessFormFolderId)
                                            };
                                        foreach (var formFolder in systemFormFillingFolders)
                                        {
                                            var a = await fileSharing.GetSharedInfoAsync(formFolder);
                                            var u = a.Where(ace => ace is not { Access: FileShare.FillForms }).Select(ace => ace.Id).ToList();

                                            await socketManager.CreateFolderAsync(formFolder, u);
                                        }
                                    }

                                    properties.FormFilling.StartFilling = false;
                                    properties.FormFilling.OriginalFormId = file.Id;
                                    await fileDao.SaveProperties(file.Id, properties);

                                }
                            }
                            else
                            {
                                await DeleteFileAsync(file.Id, file.GetFileQuotaOwner());

                                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_UploadToFormRoom);
                            }
                        }
                    }
                }
            }

            if (fileStream != null)
            {
                try
                {
                    await SaveFileStreamAsync(file, streamChange ? cloneStreamForSave : fileStream, currentFolder, graceForThisSave, countedSize.Counted);
                }
                catch (Exception saveException)
                {
                    try
                    {
                        if (isNew)
                        {
                            await DeleteFileAsync(file.Id, file.GetFileQuotaOwner());
                        }
                        else if (!await IsExistOnStorageAsync(file))
                        {
                            await DeleteFileVersionAsync(file);

                            if (skill != null)
                            {
                                await RestoreSkillAsync(tenantId, file.Id, previousSkill);
                            }
                        }
                    }
                    catch (Exception deleteException)
                    {
                        throw new Exception(saveException.Message, deleteException);
                    }
                    throw;
                }
                finally
                {
                    await cloneStreamForSave.DisposeAsync();
                }
            }
            else
            {
                if (uploadSession != null)
                {
                    await chunkedUploadSessionHolder.MoveAsync(uploadSession, GetUniqFilePath(file), file.GetFileQuotaOwner());

                    if (!countedSize.Counted)
                    {
                        await folderDao.ChangeTreeFolderSizeAsync(currentFolder.Id, file.ContentLength);
                    }
                }
            }

            countedSize.Complete();

            await PublishFileEventAsync(new FileIndexIntegrationEvent(file.CreateBy, tenantId)
            {
                FileId = file.Id,
                Version = file.Version,
                Action = FileIndexAction.Index
            }, file.Id);

            if (needVectorization)
            {
                await PublishFileEventAsync(new VectorizationIntegrationEvent(file.CreateBy, tenantId)
                {
                    FileId = file.Id
                }, file.Id);
            }

            return await GetFileAsync(file.Id);
        }
    }

    public async Task<int> GetFilesCountAsync(int parentId, FilterType filterType, bool subjectGroup, Guid subjectId, string searchText, string[] extension, bool searchInContent,
        bool withSubfolders = false, bool excludeSubject = false, int roomId = 0, FormsItemDto formsItemDto = null, FolderType parentType = FolderType.DEFAULT, AdditionalFilterOption additionalFilterOption = AdditionalFilterOption.All, bool applyFormStepFilter = false, List<FolderType> folderType = null, MetadataFilter metadataFilter = null)
    {
        if (filterType == FilterType.FoldersOnly)
        {
            return 0;
        }

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var q = await GetFilesQueryWithFilters(parentId, null, filterType, subjectGroup, subjectId, searchText, searchInContent, withSubfolders, excludeSubject, roomId, extension, filesDbContext, formsItemDto, folderType, metadataFilter);
        if (additionalFilterOption != AdditionalFilterOption.All)
        {
            q = ApplyAdditionalFileFilters(q, filesDbContext, parentId, parentType, additionalFilterOption);
        }
        if (applyFormStepFilter)
        {
            q = ApplyAdditionalFileFilters(q, filesDbContext, parentId, parentType, AdditionalFilterOption.FormsWithFillingRole);
        }

        if (parentType == FolderType.Knowledge)
        {
            q = q.Join(
                    filesDbContext.FileVectorization,
                    f => f.Id,
                    v => v.FileId, (f, v) => new { f, v })
                .Where(x => x.v.Status == VectorizationStatus.Completed && x.v.DeletedOn == null)
                .Select(x => x.f);
        }

        return await q.CountAsync();
    }

    public async Task<int> GetSharedFilesCountAsync(int parentId)
    {
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var q = GetSharedFilesQuery(parentId, filesDbContext);

        return await q.CountAsync();
    }

    public async IAsyncEnumerable<File<int>> GetSharedFilesAsync(int parentId, int offset = 0, int count = -1)
    {
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var q = GetSharedFilesQuery(parentId, filesDbContext);

        q = q.Skip(offset);

        if (count > 0)
        {
            q = q.Take(count);
        }

        var result = FromQuery(filesDbContext, q);

        await foreach (var e in result.AsAsyncEnumerable())
        {
            yield return mapper.MapDbFileQueryToDbFileInternal(e);
        }
    }

    public async Task<File<int>> ReplaceFileVersionAsync(File<int> file, Stream fileStream, bool allowQuotaGrace = false)
    {
        ArgumentNullException.ThrowIfNull(file);

        if (file.Id == 0)
        {
            throw new ArgumentException("No file id or folder id toFolderId determine provider");
        }

        var tenantId = _tenantManager.GetCurrentTenantId();

        SkillFrontmatter skill = null;
        DbFilesSkill previousSkill = null;
        if (fileStream != null)
        {
            var (roomId, _, roomType) = await daoFactory.GetFolderDao<int>().GetParentRoomInfoFromFileEntryAsync(file);
            await DemandEncryptedInPrivateRoomAsync(file, roomId);
            if (roomType == FolderType.InstructionsRoom)
            {
                (skill, fileStream) = await ReadSkillAsync(file, fileStream, null);
            }
        }

        var (tenantQuotaLock, graceForThisSave) = await EnforceTenantQuotaAsync(file, allowQuotaGrace, tenantId);
        await using var quotaLockScope = tenantQuotaLock;

        await using (await TakeSaveLockAsync(tenantId, file.Id, skill != null))
        {
            await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
            var strategy = filesDbContext.Database.CreateExecutionStrategy();

            await strategy.ExecuteAsync(async () =>
            {
                await using var context = await _dbContextFactory.CreateDbContextAsync();
                await using var tx = await context.Database.BeginTransactionAsync();

                file.Title = Global.ReplaceInvalidCharsAndTruncate(file.Title);
                //make lowerCase
                file.Title = FileUtility.ReplaceFileExtension(file.Title, FileUtility.GetFileExtension(file.Title));

                file.ModifiedBy = _authContext.CurrentAccount.ID;
                file.ModifiedOn = _tenantUtil.DateTimeNow();
                if (file.CreateBy == Guid.Empty)
                {
                    file.CreateBy = _authContext.CurrentAccount.ID;
                }

                if (file.CreateOn == default)
                {
                    file.CreateOn = _tenantUtil.DateTimeNow();
                }

                var toUpdate = await context.DbFileByVersionAsync(tenantId, file.Id, file.Version);

                toUpdate.Version = file.Version;
                toUpdate.VersionGroup = file.VersionGroup;
                toUpdate.ParentId = file.ParentId;
                toUpdate.Title = file.Title;
                toUpdate.ContentLength = file.ContentLength;
                toUpdate.Category = (int)file.FilterType;
                toUpdate.CreateBy = file.CreateBy;
                toUpdate.CreateOn = _tenantUtil.DateTimeToUtc(file.CreateOn);
                toUpdate.ModifiedBy = file.ModifiedBy;
                toUpdate.ModifiedOn = _tenantUtil.DateTimeToUtc(file.ModifiedOn);
                toUpdate.ConvertedType = file.ConvertedType;
                toUpdate.Comment = file.Comment;
                toUpdate.Encrypted = file.Encrypted;
                toUpdate.Forcesave = file.Forcesave;
                toUpdate.ThumbnailStatus = file.ThumbnailStatus;

                context.Update(toUpdate);

                if (skill != null)
                {
                    previousSkill = await SaveSkillAsync(context, tenantId, file.ParentId, file.Id, skill);
                }

                await context.SaveChangesAsync();

                await tx.CommitAsync();
            });

            file.PureTitle = file.Title;

            var parentFolders = await filesDbContext.DbFolderTeesAsync(file.ParentId).ToListAsync();

            var parentFoldersIds = parentFolders.Select(r => r.ParentId).ToList();

            if (parentFoldersIds.Count > 0)
            {
                await filesDbContext.UpdateFoldersAsync(parentFoldersIds, _tenantUtil.DateTimeToUtc(file.ModifiedOn), file.ModifiedBy, tenantId);
            }
        }

        if (fileStream != null)
        {
            try
            {
                await DeleteVersionStreamAsync(file);
                await SaveFileStreamAsync(file, fileStream, allowQuotaGrace: graceForThisSave);
            }
            catch
            {
                if (!await IsExistOnStorageAsync(file))
                {
                    await DeleteFileVersionAsync(file);

                    if (skill != null)
                    {
                        await RestoreSkillAsync(tenantId, file.Id, previousSkill);
                    }
                }

                throw;
            }
        }

        await PublishFileEventAsync(new FileIndexIntegrationEvent(file.ModifiedBy, tenantId)
        {
            FileId = file.Id,
            Version = file.Version,
            Action = FileIndexAction.Index
        }, file.Id);

        return await GetFileAsync(file.Id);
    }

    public async Task DeleteFileVersionAsync(File<int> file, int version = 0)
    {
        if (file == null ||
            file.Id == 0 ||
            file.Version <= 1 ||
            version < 0)
        {
            return;
        }

        if (version == 0)
        {
            version = file.Version;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var strategy = filesDbContext.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            await using var context = await _dbContextFactory.CreateDbContextAsync();
            await using var tr = await context.Database.BeginTransactionAsync();

            await context.DeleteDbFilesByVersionAsync(tenantId, file.Id, version);
            if (version == file.Version)
            {
                await context.UpdateDbFilesByVersionAsync(tenantId, file.Id, version - 1);
            }

            await tr.CommitAsync();
        });
    }

    private async Task DeleteVersionStreamAsync(File<int> file)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        tenantQuotaController.Init(tenantId, ThumbnailTitle);
        var store = await storageFactory.GetStorageAsync(tenantId, FileConstant.StorageModule, tenantQuotaController);
        await store.DeleteDirectoryAsync(GetUniqFileVersionPath(file.Id, file.Version));
    }

    private async Task SaveFileStreamAsync(File<int> file, Stream stream, Folder<int> currentFolder = null, bool allowQuotaGrace = false, bool sizeCounted = false)
    {
        var folderDao = daoFactory.GetFolderDao<int>();

        await (await globalStore.GetStoreAsync()).SaveAsync(string.Empty, GetUniqFilePath(file), file.GetFileQuotaOwner(), stream, file.Title, allowQuotaGrace: allowQuotaGrace);

        if (sizeCounted)
        {
            return;
        }

        currentFolder ??= await folderDao.GetFolderAsync(file.FolderIdDisplay);

        await folderDao.ChangeTreeFolderSizeAsync(currentFolder.Id, file.ContentLength);
    }

    public async Task DeleteFileAsync(int fileId)
    {
        await DeleteFileAsync(fileId, Guid.Empty);
    }

    public async Task DeleteFileAsync(int fileId, Guid ownerId)
    {
        // single deletion goes through the batched path so that the set of cleaned-up
        // tables lives in one place
        await DeleteFilesAsync([KeyValuePair.Create(fileId, ownerId)]);
    }

    public async Task<IEnumerable<int>> DeleteFilesAsync(IEnumerable<KeyValuePair<int, Guid>> owners)
    {
        var files = owners.Where(f => f.Key != 0).ToList();
        if (files.Count == 0)
        {
            return [];
        }

        var fileIds = files.Select(f => f.Key).ToList();
        var fileIdsStrings = fileIds.Select(id => id.ToString()).ToList();
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var strategy = filesDbContext.Database.CreateExecutionStrategy();

        List<DbFile> toDeleteFiles = null;
        List<int> vectorizedFileIds = null;

        await strategy.ExecuteAsync(async () =>
        {
            await using var context = await _dbContextFactory.CreateDbContextAsync();
            await using var tx = await context.Database.BeginTransactionAsync();

            toDeleteFiles = await context.DbFilesByIdsAsync(tenantId, fileIds).ToListAsync();

            await context.DeleteTagLinksByFileIdsAsync(tenantId, fileIdsStrings);

            // vectorization rows are marked deleted (not removed): the vector store cleanup is
            // asynchronous, the background service purges the vectors and then the rows themselves
            vectorizedFileIds = await context.VectorizedFileIdsAsync(tenantId, fileIds).ToListAsync();
            if (vectorizedFileIds.Count > 0)
            {
                await context.MarkVectorizationDeletedByFileIdsAsync(tenantId, vectorizedFileIds);
            }

            await context.DeleteDbFilesByIdsAsync(tenantId, fileIds);

            if (toDeleteFiles.Any(f => SkillFrontmatter.IsSkillFile(f.Title)))
            {
                await context.DeleteSkillsAsync(tenantId, fileIds);
            }

            await context.DeleteTagsAsync(tenantId);
            // The key material of the links of these files goes first: their share records tell which links they are.
            await context.DeleteShareLinkSecretWrapsOfEntriesAsync(tenantId, fileIds, FileEntryType.File);
            await context.DeleteShareLinkKeysOfEntriesAsync(tenantId, fileIds, FileEntryType.File);
            await context.DeleteSecurityByFileIdsAsync(tenantId, fileIds);
            await context.DeleteOrderByFileIdsAsync(tenantId, fileIds);

            var entryEventsIds = await context.AuditEventsIdsByFileIdsAsync(fileIds).ToListAsync();
            await context.MarkAuditReferencesAsCorruptedAsync(entryEventsIds);
            await context.DeleteAuditReferencesByFileIdsAsync(fileIds);
            await context.DeleteFileKeysByFileIdsAsync(tenantId, fileIds);
            await context.DeleteFileLinksByIdsAsync(tenantId, fileIdsStrings);
            await context.DeleteFilesPropertiesByIdsAsync(tenantId, fileIdsStrings);
            await context.DeleteFormRoleMappingsByFileIdsAsync(tenantId, fileIds);
            await context.DeleteMetadataLinksByEntriesAsync(tenantId, fileIds, FileEntryType.File);
            await context.DeleteMetadataValuesByEntriesAsync(tenantId, fileIds, FileEntryType.File);

            await tx.CommitAsync();
        });

        // ids missing from the read (already deleted by a concurrent flow) get no follow-ups
        // and are excluded from the returned set, so the caller does not report them again
        var deletedIds = toDeleteFiles.Select(f => f.Id).Distinct().ToHashSet();

        if (deletedIds.Count == 0)
        {
            return deletedIds;
        }

        // the rows are already deleted at this point: every follow-up step below is
        // best-effort on its own, so one failure must not skip the others or make the
        // caller believe the deletion itself failed and retry it
        foreach (var folderGroup in toDeleteFiles.GroupBy(f => f.ParentId))
        {
            try
            {
                var filesCount = folderGroup.Select(f => f.Id).Distinct().Count();
                await filesDbContext.ChangeFilesCountAsync(tenantId, folderGroup.Key, -filesCount);
            }
            catch (Exception e)
            {
                logger.ErrorWithException(e);
            }
        }

        foreach (var fileId in vectorizedFileIds)
        {
            await PublishFileEventAsync(new VectorsDeletionIntegrationEvent(_authContext.CurrentAccount.ID, tenantId)
            {
                FileId = fileId
            }, fileId);
        }

        try
        {
            tenantQuotaController.Init(tenantId, ThumbnailTitle);
            var store = await storageFactory.GetStorageAsync(tenantId, FileConstant.StorageModule, tenantQuotaController);

            var deletedIdsSet = deletedIds.ToHashSet();

            // warm up the quota running total on this thread so the concurrent quota decrements
            // below only contend on the controller's in-memory arithmetic, not the blocking DB seed
            tenantQuotaController.PreloadCurrentSize();

            // file directories are independent of each other, so they are removed concurrently;
            // each removal stays best-effort on its own (the quota accounting inside only
            // decrements counters, no limit checks happen on the delete path)
            await Parallel.ForEachAsync(
                files.Where(f => deletedIdsSet.Contains(f.Key)),
                new ParallelOptions { MaxDegreeOfParallelism = StorageDeleteParallelism },
                async (file, _) =>
                {
                    try
                    {
                        await store.DeleteDirectoryAsync(file.Value, GetUniqFileDirectory(file.Key));
                    }
                    catch (Exception e)
                    {
                        logger.ErrorWithException(e);
                    }
                });
        }
        catch (Exception e)
        {
            logger.ErrorWithException(e);
        }

        foreach (var deletedId in deletedIds)
        {
            await PublishFileEventAsync(new FileIndexIntegrationEvent(_authContext.CurrentAccount.ID, tenantId)
            {
                FileId = deletedId,
                Action = FileIndexAction.Delete
            }, deletedId);
        }

        return deletedIds;
    }

    public async IAsyncEnumerable<(int FileId, int ProjectId, long Size)> GetChatDraftFilesAsync(IReadOnlyCollection<Guid> attachmentIds, Guid? createdBy)
    {
        if (attachmentIds.Count == 0)
        {
            yield break;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        await foreach (var file in filesDbContext.ChatDraftFilesAsync(tenantId, attachmentIds, createdBy))
        {
            yield return (file.Id, file.ProjectId, file.Size);
        }
    }

    public async Task<bool> IsExistAsync(string title, int folderId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        return await filesDbContext.DbFilesAnyAsync(tenantId, title, (int)FilterType.None, folderId);
    }

    public async Task<bool> IsExistAsync(string title, int category, int folderId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        return await filesDbContext.DbFilesAnyAsync(tenantId, title, category, folderId);
    }

    public async Task<string> GetAvailableTitleAsync(string requestTitle, int parentFolderId)
    {
        return await global.GetAvailableTitleAsync(requestTitle, parentFolderId, TitleTakenCheck(), FileEntryType.File);
    }

    /// <summary>
    /// Sets the title of a new file to the first free one of its folder and returns the held lock of that choice
    /// (<see cref="Global.AcquireAvailableTitleLockAsync"/>): the caller writes the row and then releases it.
    /// </summary>
    private async Task<IDistributedLockHandle> TakeFreeTitleAsync(File<int> file)
    {
        var titleLock = await global.AcquireAvailableTitleLockAsync(file.ParentId);

        try
        {
            file.Title = await Global.FindAvailableTitleAsync(file.Title, file.ParentId, TitleTakenCheck(), FileEntryType.File);
        }
        catch
        {
            // the caller never gets the lock, so it is released here; a release that fails must not replace the
            // failure of the search, and the lock then ends by its own expiry
            try
            {
                await titleLock.DisposeAsync();
            }
            catch (Exception e)
            {
                logger.ErrorWithException(e);
            }

            throw;
        }

        return titleLock;
    }

    /// <summary>
    /// The check of one choice of a free title: a title is taken when the folder has a file with it, except in an
    /// AI project, which keeps files of the same title. The kind of the folder is read once per choice.
    /// </summary>
    private Func<string, int, Task<bool>> TitleTakenCheck()
    {
        bool? inAiProject = null;

        return async (title, folderId) =>
        {
            if (!await IsExistAsync(title, folderId))
            {
                return false;
            }

            inAiProject ??= await GetFolderTypeAsync(folderId) == FolderType.AiProjectRoom;

            return !inAiProject.Value;
        };
    }

    private async Task<FolderType> GetFolderTypeAsync(int folderId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        return await filesDbContext.FolderTypeByIdAsync(tenantId, folderId);
    }

    public async Task<TTo> MoveFileAsync<TTo>(int fileId, TTo toFolderId, bool deleteLinks, string newTitle)
    {
        if (toFolderId is int tId)
        {
            return IdConverter.Convert<TTo>(await MoveFileAsync(fileId, tId, deleteLinks, newTitle, null));
        }

        if (toFolderId is string tsId)
        {
            return IdConverter.Convert<TTo>(await MoveFileAsync(fileId, tsId, deleteLinks));
        }

        throw new NotImplementedException();
    }

    public Task<int> MoveFileAsync(int fileId, int toFolderId, bool deleteLinks = false)
    {
        return MoveFileAsync(fileId, toFolderId, deleteLinks, null, null);
    }

    public async Task<int> MoveThreadFileAsync(int fileId, int toFolderId, Guid threadId, string title)
    {
        var newTitle = await GetAvailableTitleAsync(title, toFolderId);

        return await MoveFileAsync(fileId, toFolderId, false, newTitle, threadId);
    }

    /// <summary>
    /// Moves the file; a non-null <paramref name="newTitle"/> is stored on the current version in the same
    /// update, so the file arrives under it instead of being renamed afterwards.
    /// </summary>
    private async Task<int> MoveFileAsync(int fileId, int toFolderId, bool deleteLinks, string newTitle, Guid? threadId)
    {
        var title = newTitle == null ? null : Global.ReplaceInvalidCharsAndTruncate(newTitle);

        if (fileId == 0)
        {
            return 0;
        }

        var tagDao = daoFactory.GetTagDao<int>();
        var folderDao = daoFactory.GetFolderDao<int>();
        var toFolder = await folderDao.GetFolderAsync(toFolderId);
        var file = await GetFileAsync(fileId);
        var fromFolder = await folderDao.GetFolderAsync(file.ParentId);
        var fileContentLength = file.ContentLength;
        var tenantId = _tenantManager.GetCurrentTenantId();

        var (fromRoomId, _, fromRoomType) = await folderDao.GetParentRoomInfoFromFileEntryAsync(fromFolder);
        var (toRoomId, _, toRoomType) = await folderDao.GetParentRoomInfoFromFileEntryAsync(toFolder);

        var fromRoomTags = tagDao.GetTagsAsync(fileId, FileEntryType.File, TagType.FromRoom);
        var fromRoomTag = await fromRoomTags.FirstOrDefaultAsync();

        var trashId = await globalFolder.GetFolderTrashAsync(daoFactory);

        var toUser = await _userManager.GetUsersAsync(toFolder.RootCreateBy);
        var fromUser = await _userManager.GetUsersAsync(fromFolder.RootCreateBy);

        var fromKnowledgeBase = fromFolder.FolderType is FolderType.Knowledge || fromRoomType == FolderType.KnowledgeRoom;
        var toKnowledgeBase = toFolder.FolderType is FolderType.Knowledge || (toRoomType == FolderType.KnowledgeRoom && toFolder.RootFolderType == FolderType.AiHub);
        var sameKnowledgeBase = fromKnowledgeBase && toKnowledgeBase && fromRoomId == toRoomId;

        var needVectorization = toKnowledgeBase && !sameKnowledgeBase;
        var needDeleteVectors = fromKnowledgeBase && !toKnowledgeBase;

        var toInstructions = toRoomType == FolderType.InstructionsRoom && toFolder.RootFolderType == FolderType.AiHub;
        var needDeleteSkill = fromRoomType == FolderType.InstructionsRoom && !toInstructions;

        SkillFrontmatter skill = null;
        if (toInstructions)
        {
            skill = await ReadSkillAsync(file, title ?? file.Title);
        }

        if (toRoomId != -1 && fromRoomId != toRoomId)
        {
            var toRoom = toFolder.IsRoom ? toFolder : await folderDao.GetFolderAsync(toRoomId);
            TenantEntityQuotaSettings quotaSettings = toRoom.FolderType.IsAiHubRoom()
                   ? await _settingsManager.LoadAsync<TenantAiAgentQuotaSettings>()
                   : await _settingsManager.LoadAsync<TenantRoomQuotaSettings>();
            if (quotaSettings.EnableQuota)
            {
                var roomQuotaLimit = toRoom.SettingsQuota == TenantEntityQuotaSettings.DefaultQuotaValue ? quotaSettings.DefaultQuota : toRoom.SettingsQuota;
                if (roomQuotaLimit != TenantEntityQuotaSettings.NoQuota)
                {
                    if (roomQuotaLimit - toRoom.Counter < fileContentLength)
                    {
                        throw FileSizeComment.GetRoomFreeSpaceException(roomQuotaLimit, toRoom.FolderType is FolderType.AiProjectRoom);
                    }
                }
            }
        }
        else if (fromRoomId != -1 &&
                toFolder.FolderType is FolderType.USER or FolderType.DEFAULT &&
                toRoomId == -1 ||
                (fromFolder.Id == trashId && fromRoomTag != null))
        {
            var quotaUserSettings = await _settingsManager.LoadAsync<TenantUserQuotaSettings>();
            if (quotaUserSettings.EnableQuota)
            {
                var user = await _userManager.GetUsersAsync(toFolder.RootCreateBy);
                var userQuotaData = await _settingsManager.LoadAsync<UserQuotaSettings>(user);
                var userQuotaLimit = userQuotaData.UserQuota == userQuotaData.GetDefault().UserQuota ? quotaUserSettings.DefaultQuota : userQuotaData.UserQuota;
                var userUsedSpace = Math.Max(0, (await quotaService.FindUserQuotaRowsAsync(tenantId, user.Id)).Where(r => !string.IsNullOrEmpty(r.Tag) && !string.Equals(r.Tag, Guid.Empty.ToString())).Sum(r => r.Counter));
                if (userQuotaLimit != TenantEntityQuotaSettings.NoQuota)
                {
                    if (userQuotaLimit - userUsedSpace < fileContentLength)
                    {
                        throw FileSizeComment.GetUserFreeSpaceException(userQuotaLimit);
                    }
                }
            }
        }
        else
        {
            if (toUser != fromUser && toFolder.RootFolderType is FolderType.USER && fromFolder.RootFolderType is FolderType.USER)
            {
                var quotaUserSettings = await _settingsManager.LoadAsync<TenantUserQuotaSettings>();
                if (quotaUserSettings.EnableQuota)
                {
                    var toUserQuotaData = await _settingsManager.LoadAsync<UserQuotaSettings>(toUser);
                    var toUserQuotaLimit = toUserQuotaData.UserQuota == toUserQuotaData.GetDefault().UserQuota ? quotaUserSettings.DefaultQuota : toUserQuotaData.UserQuota;
                    var toUserUsedSpace = Math.Max(0, (await quotaService.FindUserQuotaRowsAsync(tenantId, toUser.Id)).Where(r => !string.IsNullOrEmpty(r.Tag) && !string.Equals(r.Tag, Guid.Empty.ToString())).Sum(r => r.Counter));
                    if (toUserQuotaLimit != TenantEntityQuotaSettings.NoQuota)
                    {
                        if (toUserQuotaLimit - toUserUsedSpace < fileContentLength)
                        {
                            await _settingsManager.SaveAsync(new UserQuotaSettings { UserQuota = toUserQuotaLimit + fileContentLength }, toUser);

                            _ = quotaSocketManager.ChangeCustomQuotaUsedValueAsync(tenantId, customQuota.GetFeature<UserCustomQuotaFeature>().Name, quotaUserSettings.EnableQuota, toUserUsedSpace, toUserQuotaLimit + fileContentLength, [toUser.Id]);
                        }
                    }
                }
            }
        }

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var strategy = filesDbContext.Database.CreateExecutionStrategy();

        await using var skillsLock = skill != null && fromRoomId != toRoomId
            ? await _distributedLockProvider.TryAcquireFairLockAsync(LockKey)
            : null;

        await strategy.ExecuteAsync(async () =>
        {
            await using var context = await _dbContextFactory.CreateDbContextAsync();

            var fromFolders = await context.ParentIdsAsync(tenantId, fileId).ToListAsync();

            var q = Query(context.Files).Where(r => r.Id == fileId);

            var metadataInherited = false;

            await using (var tx = await context.Database.BeginTransactionAsync())
            {
                // Locks the thread row until the transaction ends, so a soft delete cannot slip in between.
                if (threadId.HasValue && await context.TouchLiveThreadAsync(tenantId, threadId.Value, DateTime.UtcNow) == 0)
                {
                    throw new ItemNotFoundException();
                }

                var oldParentId = (await q.FirstOrDefaultAsync())?.ParentId;

                if (skill != null && fromRoomId != toRoomId)
                {
                    await EnsureSkillsLimitAsync(context, tenantId, toFolderId);
                    await EnsureSkillNameFreeAsync(context, tenantId, toFolderId, fileId, skill.Name);
                }

                if (trashId.Equals(toFolderId))
                {
                    await q.ExecuteUpdateAsync(f => f
                        .SetProperty(p => p.ParentId, toFolderId)
                        .SetProperty(p => p.ModifiedBy, _authContext.CurrentAccount.ID)
                        .SetProperty(p => p.ModifiedOn, DateTime.UtcNow));

                    await DeleteCustomOrder(filesDbContext, fileId);
                }
                else
                {
                    await q.ExecuteUpdateAsync(f => f
                        .SetProperty(p => p.ParentId, toFolderId)
                        .SetProperty(p => p.Title, p => title != null && p.CurrentVersion ? title : p.Title));
                    await SetCustomOrder(filesDbContext, fileId, toFolderId);
                }

                if (needVectorization)
                {
                    var vectorization = new DbFileVectorization
                    {
                        TenantId = tenantId,
                        FileId = fileId,
                        Status = VectorizationStatus.InProgress,
                        UpdatedOn = DateTime.UtcNow
                    };

                    await context.FileVectorization.AddOrUpdateAsync(vectorization);
                    await context.SaveChangesAsync();
                }

                if (skill != null)
                {
                    await SaveSkillAsync(context, tenantId, toFolderId, fileId, skill, checkName: false);
                    await context.SaveChangesAsync();
                }
                else if (needDeleteSkill)
                {
                    await context.DeleteSkillAsync(tenantId, fileId);
                }

                // reuse the values already resolved before the transaction: toFolder has not
                // changed, and oldFolder differs from fromFolder only on a concurrent move
                var toFolderRoomId = toRoomId;
                var oldFolder = fromFolder;
                var roomId = fromRoomId;

                if (oldParentId.HasValue && oldParentId.Value != fromFolder.Id)
                {
                    oldFolder = await folderDao.GetFolderAsync(oldParentId.Value);
                    (roomId, _, _) = await folderDao.GetParentRoomInfoFromFileEntryAsync(oldFolder);
                }

                var archiveId = await folderDao.GetFolderIDArchive(false);

                if (toFolderId == trashId && oldParentId.HasValue)
                {
                    var tagList = new List<Tag>();

                    if (roomId != -1)
                    {
                        tagList.Add(Tag.FromRoom(fileId, FileEntryType.File, _authContext.CurrentAccount.ID));
                    }

                    var origin = Tag.Origin(fileId, FileEntryType.File, oldParentId.Value, _authContext.CurrentAccount.ID);
                    tagList.Add(origin);
                    await tagDao.SaveTagsAsync(tagList);
                }
                else if (oldParentId == trashId || roomId != -1 || toFolderRoomId != -1)
                {
                    if (toFolderId != archiveId && oldFolder.Id != archiveId &&
                        toFolderRoomId == -1 &&
                        ((oldParentId == trashId && fromRoomTag != null) || roomId != -1))
                    {
                        file.RootCreateBy = toFolder.RootCreateBy;
                        file.RootFolderType = toFolder.FolderType;
                        await storageFactory.QuotaUsedAddAsync(
                            _tenantManager.GetCurrentTenantId(),
                            FileConstant.ModuleId, "",
                            WebItemManager.DocumentsProductID.ToString(),
                            file.ContentLength, file.GetFileQuotaOwner());
                    }
                    if (toFolderId != archiveId && oldFolder.Id != archiveId &&
                        toFolderRoomId != -1 &&
                        ((oldParentId == trashId && fromRoomTag == null) || roomId == -1))
                    {
                        await storageFactory.QuotaUsedDeleteAsync(
                            _tenantManager.GetCurrentTenantId(),
                            FileConstant.ModuleId, "",
                            WebItemManager.DocumentsProductID.ToString(),
                            file.ContentLength, file.GetFileQuotaOwner());
                    }
                    if (oldParentId == trashId)
                    {
                        await tagDao.RemoveTagLinksAsync(fileId, FileEntryType.File, TagType.FromRoom);
                        await tagDao.RemoveTagLinksAsync(fileId, FileEntryType.File, TagType.Origin);
                    }
                }

                if (toUser != fromUser && toFolder.RootFolderType is FolderType.USER && fromFolder.RootFolderType is FolderType.USER)
                {
                    await storageFactory.QuotaUsedAddAsync(
                        _tenantManager.GetCurrentTenantId(),
                        FileConstant.ModuleId, "",
                        WebItemManager.DocumentsProductID.ToString(),
                        file.ContentLength, toUser.Id);

                    await storageFactory.QuotaUsedDeleteAsync(
                        _tenantManager.GetCurrentTenantId(),
                        FileConstant.ModuleId, "",
                        WebItemManager.DocumentsProductID.ToString(),
                        file.ContentLength, fromUser.Id);
                }

                if (deleteLinks)
                {
                    await filesDbContext.Security.Where(x => x.TenantId == tenantId && x.InternalEntryId == fileId && x.EntryType == FileEntryType.File).ExecuteDeleteAsync();
                    await filesDbContext.DeleteTagLinksByTypeAsync(tenantId, fileId.ToString(), FileEntryType.File, TagType.RecentByLink);
                    await filesDbContext.DeleteTagsAsync(tenantId);
                    await filesDbContext.DeleteLinksAsync(tenantId, fileId, FileEntryType.File);
                }

                if (needDeleteVectors)
                {
                    needDeleteVectors = await context.MarkVectorizationDeletedAsync(tenantId, fileId) > 0;
                }

                if (toFolderId != trashId && await metadataTemplatesCache.HasTemplatesAsync())
                {
                    // stamped inside the transaction, otherwise a failure right after the commit
                    // would leave the moved file without the metadata inherited at the destination
                    metadataInherited = await context.ApplyMetadataCascadeLinksAsync(tenantId, fileId, FileEntryType.File, toFolderId, _authContext.CurrentAccount.ID);
                }

                // A file that goes to the trash takes the counters of its folders along in this transaction: the number
                // of files and the size, of the folders it leaves and of the trash. Written after the commit, each of
                // these writes was a commit of its own, for every file of a deletion. The other moves keep the
                // separate writes: they would hold the rows of two chains of shared folders at once, and a move out of
                // a form filling room gives a part of the size to the root of the Forms section by a write of its own.
                var countersInTransaction = trashId.Equals(toFolderId) && oldParentId.HasValue
                    && (file.ContentLength == 0 || !await context.IsInsideFillingFormsRoomAsync(tenantId, oldFolder.Id));

                if (countersInTransaction)
                {
                    foreach (var f in fromFolders)
                    {
                        await context.ChangeFilesCountAsync(tenantId, f, -1);
                    }

                    if (file.ContentLength != 0)
                    {
                        await context.UpdateTreeFolderCounterAsync(tenantId, oldFolder.Id, -file.ContentLength);
                        await context.UpdateTreeFolderCounterAsync(tenantId, toFolder.Id, file.ContentLength);
                    }

                    await context.ChangeFilesCountAsync(tenantId, toFolderId, 1);
                }

                await tx.CommitAsync();

                if (!countersInTransaction)
                {
                    foreach (var f in fromFolders)
                    {
                        await DecrementCountAsync(context, f, tenantId, FileEntryType.File);
                    }

                    if (oldParentId.HasValue)
                    {
                        await UpdateUsedFileSpace(
                            folderDao,
                            oldFolder,
                            toFolder,
                            file);
                    }

                    await IncrementCountAsync(context, toFolderId, tenantId, FileEntryType.File);
                }
            }

            if (metadataInherited)
            {
                await metadataIndexHelper.IndexEntriesAsync(FileEntryType.File, [fileId]);
            }

            // the worker refreshes the search document of the file: the ancestor chain stored in it is stale after a move
            await PublishFileEventAsync(new FileIndexIntegrationEvent(file.CreateBy, tenantId)
            {
                FileId = fileId,
                Action = FileIndexAction.UpdateFolders
            }, fileId);

            if (title != null)
            {
                await PublishFileEventAsync(new FileIndexIntegrationEvent(_authContext.CurrentAccount.ID, tenantId)
                {
                    FileId = fileId,
                    Action = FileIndexAction.UpdateInfo
                }, fileId);
            }

            if (needDeleteVectors)
            {
                await PublishFileEventAsync(new VectorsDeletionIntegrationEvent(_authContext.CurrentAccount.ID, tenantId)
                {
                    FileId = fileId
                }, fileId);
            }

            if (needVectorization)
            {
                await PublishFileEventAsync(new VectorizationIntegrationEvent(file.CreateBy, tenantId)
                {
                    FileId = fileId
        }, fileId);
            }
        });

        return fileId;
    }

    // Plain batched move: parents, owner and room stay compatible (checked by the caller),
    // so counters and sizes are aggregated and no quota/tag/link work is needed.
    // Only files whose parent still matches the caller's snapshot are moved; the rest
    // (moved concurrently) are excluded from the returned set.
    public async Task<IEnumerable<int>> MoveFilesAsync(IEnumerable<int> fileIds, int toFolderId, IEnumerable<int> fromParentIds = null)
    {
        var ids = fileIds.Where(id => id != 0).Distinct().ToList();
        if (ids.Count == 0 || toFolderId == 0)
        {
            return [];
        }

        var tenantId = _tenantManager.GetCurrentTenantId();
        var folderDao = daoFactory.GetFolderDao<int>();
        var trashId = await globalFolder.GetFolderTrashAsync(daoFactory);

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var strategy = filesDbContext.Database.CreateExecutionStrategy();

        List<DbFile> movedFiles = null;
        IReadOnlyCollection<int> metadataInheritedIds = [];

        await strategy.ExecuteAsync(async () =>
        {
            await using var context = await _dbContextFactory.CreateDbContextAsync();
            await using var tx = await context.Database.BeginTransactionAsync();

            var rows = await context.DbFilesByIdsAsync(tenantId, ids).ToListAsync();
            var parents = (fromParentIds ?? rows.Select(r => r.ParentId)).Distinct().ToList();

            movedFiles = rows.Where(r => parents.Contains(r.ParentId)).ToList();

            await context.UpdateFilesFolderIdAsync(tenantId, ids, parents, toFolderId);

            if (toFolderId != trashId && await metadataTemplatesCache.HasTemplatesAsync())
            {
                // the same stamping the single-file move does: the batch is the regular path inside a room,
                // so without it the moved files would never inherit the cascade of the destination
                metadataInheritedIds = await context.ApplyMetadataCascadeLinksAsync(tenantId, movedFiles.Select(f => f.Id).Distinct().ToList(), FileEntryType.File, toFolderId, _authContext.CurrentAccount.ID);
            }

            await tx.CommitAsync();
        });

        var movedIds = movedFiles.Select(f => f.Id).Distinct().ToList();

        if (movedIds.Count == 0)
        {
            return movedIds;
        }

        if (metadataInheritedIds.Count > 0)
        {
            await metadataIndexHelper.IndexEntriesAsync(FileEntryType.File, metadataInheritedIds);
        }

        // the rows are already moved: the follow-ups below are best-effort each,
        // and a failed source update must not distort the destination totals
        var currentVersions = movedFiles.Where(f => f.CurrentVersion).ToList();

        foreach (var parentGroup in movedFiles.GroupBy(f => f.ParentId).Where(g => g.Key != toFolderId))
        {
            var count = parentGroup.Select(f => f.Id).Distinct().Count();
            var size = parentGroup.Where(f => f.CurrentVersion).Sum(f => f.ContentLength);

            try
            {
                await filesDbContext.ChangeFilesCountAsync(tenantId, parentGroup.Key, -count);
            }
            catch (Exception e)
            {
                logger.ErrorWithException(e);
            }

            try
            {
                await folderDao.ChangeTreeFolderSizeAsync(parentGroup.Key, -size);
            }
            catch (Exception e)
            {
                logger.ErrorWithException(e);
            }
        }

        try
        {
            await filesDbContext.ChangeFilesCountAsync(tenantId, toFolderId, movedIds.Count);
        }
        catch (Exception e)
        {
            logger.ErrorWithException(e);
        }

        try
        {
            await folderDao.ChangeTreeFolderSizeAsync(toFolderId, currentVersions.Sum(f => f.ContentLength));
        }
        catch (Exception e)
        {
            logger.ErrorWithException(e);
        }

        foreach (var movedId in movedIds)
        {
            await PublishFileEventAsync(new FileIndexIntegrationEvent(_authContext.CurrentAccount.ID, tenantId)
            {
                FileId = movedId,
                Action = FileIndexAction.UpdateFolders
            }, movedId);
        }

        return movedIds;
    }

    public async Task<IEnumerable<string>> GetExistingTitlesAsync(int parentId, IEnumerable<string> titles)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.ConflictTitlesAsync(tenantId, parentId, titles.Distinct().ToList()).ToListAsync();
    }

    public async Task<string> MoveFileAsync(int fileId, string toFolderId, bool deleteLinks = false)
    {
        var toSelector = selectorFactory.GetSelector(toFolderId);

        var moved = await crossDao.PerformCrossDaoFileCopyAsync(
            fileId, this, r => r,
            toFolderId, toSelector.GetFileDao(toFolderId), toSelector.ConvertId,
            true);

        return moved.Id;
    }

    public async Task<File<TTo>> CopyFileAsync<TTo>(int fileId, TTo toFolderId)
    {
        if (toFolderId is int tId)
        {
            return await CopyFileAsync(fileId, tId) as File<TTo>;
        }

        if (toFolderId is string tsId)
        {
            return await CopyFileAsync(fileId, tsId) as File<TTo>;
        }

        throw new NotImplementedException();
    }

    public async Task<File<TTo>> CopyFileAsync<TTo>(File<int> file, TTo toFolderId)
    {
        ArgumentNullException.ThrowIfNull(file);

        if (toFolderId is int tId)
        {
            return await CopyFileAsync(file, tId) as File<TTo>;
        }

        return await CopyFileAsync(file.Id, toFolderId);
    }

    private async Task<File<int>> CopyFileAsync(File<int> file, int toFolderId)
    {
        var fileState = await fileHelper.GetFileState(file);

        file.SetFileState(fileState);

        const FileStatus flagsToRemove = FileStatus.IsEditing | FileStatus.IsEditingAlone | FileStatus.IsConverting;

        var copy = _serviceProvider.GetService<File<int>>();
        copy.FileStatus = file.FileStatus & ~flagsToRemove;
        copy.EditingBy = file.EditingBy;
        copy.ParentId = toFolderId;
        copy.Title = file.Title;
        copy.ConvertedType = file.ConvertedType;
        copy.Comment = FilesCommonResource.CommentCopy;
        copy.Encrypted = file.Encrypted;
        copy.Category = file.Category;
        copy.ThumbnailStatus = file.ThumbnailStatus == Thumbnail.Created ? Thumbnail.Creating : Thumbnail.Waiting;

        await using (var stream = await GetFileStreamAsync(file))
        {
            copy.ContentLength = stream.CanSeek ? stream.Length : file.ContentLength;
            // the first free title of the folder, chosen where the row is written
            copy = await SaveFileAsync(copy, stream, true, true, null, false, null, freeTitle: true);
        }

        // the copy is saved: what follows completes it, and a failure of it is logged and leaves the copy to the caller,
        // who would otherwise not know of a file it has to announce or take back
        try
        {
            if (await daoFactory.GetMetadataDao<int>().CopyMetadataAsync(file.Id, copy.Id, FileEntryType.File))
            {
                await metadataIndexHelper.IndexEntriesAsync(FileEntryType.File, [copy.Id]);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.WarningCopyMetadataOfCopy(file.Id, copy.Id, e);
        }

        if (file.ThumbnailStatus != Thumbnail.Created)
        {
            return copy;
        }

        // Waiting: the thumbnails of the copy are made again from its content
        var thumbnailStatus = Thumbnail.Waiting;

        try
        {
            var tenantId = _tenantManager.GetCurrentTenantId();
            var dataStore = await storageFactory.GetStorageAsync(tenantId, FileConstant.StorageModule, (IQuotaController)null);

            foreach (var size in thumbnailSettings.Sizes)
            {
                await dataStore.CopyAsync(string.Empty,
                                     GetUniqThumbnailPath(file, size.Width, size.Height),
                                     string.Empty,
                                     GetUniqThumbnailPath(copy, size.Width, size.Height));
            }

            thumbnailStatus = Thumbnail.Created;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.WarningCopyThumbnailsOfCopy(file.Id, copy.Id, e);
        }

        try
        {
            await SetThumbnailStatusAsync(copy, thumbnailStatus);
            copy.ThumbnailStatus = thumbnailStatus;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // the stored copy keeps the Creating status it was saved with, as it did on the base when this step threw
            logger.WarningCopyThumbnailsOfCopy(file.Id, copy.Id, e);
        }

        return copy;
    }

    /// <summary>
    /// Publishes an event of a file whose change is already stored. The change stands whatever the bus answers: a
    /// failure is logged and the caller goes on. A bus that stays down fails every file of a large move, so a failure
    /// is logged with its exception once per <see cref="PublishFailureLogInterval"/> for the portal and the kind of
    /// event, and the others of that interval at the Debug level. The mark lives in the memory cache, so the limit holds
    /// per process.
    /// </summary>
    private async Task PublishFileEventAsync(IntegrationEvent @event, int fileId)
    {
        try
        {
            await eventBus.PublishAsync(@event);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            var eventType = @event.GetType().Name;

            if (await IsFirstPublishFailureOfIntervalAsync(eventType))
            {
                logger.WarningPublishFileEvent(eventType, fileId, e);
            }
            else
            {
                logger.DebugPublishFileEventAgain(eventType, fileId);
            }
        }
    }

    /// <summary>How often a failure to publish the events of one kind is logged with its exception while it lasts.</summary>
    public static readonly TimeSpan PublishFailureLogInterval = TimeSpan.FromMinutes(5);

    public static string GetPublishFailureLogCacheKey(int tenantId, string eventType)
    {
        return $"{tenantId}filedaopublishfailure{eventType}";
    }

    private async ValueTask<bool> IsFirstPublishFailureOfIntervalAsync(string eventType)
    {
        IFusionCache cache;

        try
        {
            cache = _serviceProvider.GetRequiredService<IFusionCacheProvider>().GetMemoryCache();
        }
        catch (Exception)
        {
            // the mark only throttles the log: without it the failure is logged
            return true;
        }

        return await IsFirstOfIntervalAsync(cache, GetPublishFailureLogCacheKey(_tenantManager.GetCurrentTenantId(), eventType), PublishFailureLogInterval);
    }

    /// <summary>
    /// Whether this is the first time the key is met within <paramref name="interval"/>: the first call answers yes and
    /// marks the key for the interval. A cache that throws answers yes, since the mark only throttles a log.
    /// </summary>
    public static async ValueTask<bool> IsFirstOfIntervalAsync(IFusionCache cache, string key, TimeSpan interval)
    {
        try
        {
            if ((await cache.TryGetAsync<bool>(key)).HasValue)
            {
                return false;
            }

            await cache.SetAsync(key, true, options => options.SetDuration(interval));
        }
        catch (Exception)
        {
            // the mark only throttles the log: without it the failure is logged
        }

        return true;
    }

    public async Task<File<int>> CopyFileAsync(int fileId, int toFolderId)
    {
        var file = await GetFileAsync(fileId);
        if (file != null)
        {
            return await CopyFileAsync(file, toFolderId);
        }

        return null;
    }

    public async Task<File<string>> CopyFileAsync(int fileId, string toFolderId)
    {
        var toSelector = selectorFactory.GetSelector(toFolderId);

        var moved = await crossDao.PerformCrossDaoFileCopyAsync(
            fileId, this, r => r,
            toFolderId, toSelector.GetFileDao(toFolderId), toSelector.ConvertId,
            false);

        return moved;
    }

    public async Task<int> FileRenameAsync(File<int> file, string newTitle)
    {
        newTitle = Global.ReplaceInvalidCharsAndTruncate(newTitle);

        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var toUpdate = await filesDbContext.DbFileAsync(tenantId, file.Id);

        toUpdate.Title = newTitle;
        toUpdate.ModifiedOn = DateTime.UtcNow;
        toUpdate.ModifiedBy = _authContext.CurrentAccount.ID;
        filesDbContext.Update(toUpdate);

        await filesDbContext.SaveChangesAsync();

        await PublishFileEventAsync(new FileIndexIntegrationEvent(_authContext.CurrentAccount.ID, tenantId)
        {
            FileId = file.Id,
            Action = FileIndexAction.UpdateInfo
        }, file.Id);

        if (!Path.HasExtension(file.Title))
        {
            var storage = await storageFactory.GetStorageAsync(tenantId, FileConstant.StorageModule);
            await storage.MoveAsync(GetUniqFilePath(file), "", GetUniqFilePath(file, "content" + FileUtility.GetFileExtension(newTitle)));
        }

        return file.Id;
    }

    public async Task<string> UpdateCommentAsync(int fileId, int fileVersion, string comment)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        comment ??= string.Empty;
        comment = comment[..Math.Min(comment.Length, 255)];

        await filesDbContext.UpdateDbFilesCommentAsync(tenantId, fileId, fileVersion, comment);

        return comment;
    }

    public async Task CompleteVersionAsync(int fileId, int fileVersion)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        await filesDbContext.UpdateDbFilesVersionGroupAsync(tenantId, fileId, fileVersion);
    }

    public async Task ContinueVersionAsync(int fileId, int fileVersion)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var versionGroup = await filesDbContext.VersionGroupAsync(tenantId, fileId, fileVersion);

        await filesDbContext.UpdateVersionGroupAsync(tenantId, fileId, fileVersion, versionGroup);
    }

    public bool UseTrashForRemove(File<int> file)
    {
        if (file.Encrypted && file.RootFolderType == FolderType.VirtualRooms)
        {
            return false;
        }

        return file.RootFolderType != FolderType.TRASH && file.RootFolderType != FolderType.Privacy;
    }

    public string GetUniqFileDirectory(int fileId)
    {
        if (fileId == 0)
        {
            throw new ArgumentNullException(nameof(fileId));
        }

        var folderId = (fileId / 1000 + 1) * 1000;

        return $"{FolderPathPart}{folderId}/{FilePathPart}{fileId}";
    }

    public string GetUniqFilePath(File<int> file)
    {
        return file != null
                   ? GetUniqFilePath(file, "content" + FileUtility.GetFileExtension(file.PureTitle))
                   : null;
    }

    public string GetUniqFilePath(File<int> file, string fileTitle)
    {
        return file != null
                   ? $"{GetUniqFileVersionPath(file.Id, file.Version)}/{fileTitle}"
                   : null;
    }

    public string GetUniqFileVersionPath(int fileId, int version)
    {
        return fileId != 0
                   ? string.Format("{0}/v{1}", GetUniqFileDirectory(fileId), version)
                   : null;
    }

    private async Task UpdateUsedFileSpace(IFolderDao<int> folderDao, Folder<int> fromFolder, Folder<int> toFolder, File<int> file)
    {
        await folderDao.ChangeTreeFolderSizeAsync(toFolder.Id, file.ContentLength);
        await folderDao.ChangeTreeFolderSizeAsync(fromFolder.Id, -1 * file.ContentLength);
    }
    public static bool TryGetFileId(string path, out int fileId)
    {
        fileId = 0;

        ArgumentException.ThrowIfNullOrEmpty(path);

        var match = _pattern.Match(path);

        return match.Success && match.Groups.TryGetValue(FileIdGroupName, out var group) && int.TryParse(group.Value, out fileId);
    }

    public async Task SaveFormRoleMapping(int formId, IEnumerable<FormRole> formRoles)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        if (formRoles == null || !formRoles.Any())
        {
            await filesDbContext.DeleteFormRoleMappingsAsync(tenantId, formId);
            return;
        }
        var sequence = 0;
        foreach (var formRole in formRoles)
        {
            sequence++;
            var roleDb = new DbFilesFormRoleMapping
            {
                TenantId = tenantId,
                FormId = formId,
                UserId = formRole.UserId,
                RoomId = formRole.RoomId,
                RoleName = formRole.RoleName,
                RoleColor = formRole.RoleColor,
                Sequence = sequence,
                Submitted = formRole.Submitted

            };
            await filesDbContext.FilesFormRoleMapping.AddOrUpdateAsync(roleDb);
        }

        await filesDbContext.SaveChangesAsync();
    }

    public virtual async Task<(int, List<FormRole>)> GetUserFormRoles(int formId, Guid userId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var currentStep = await filesDbContext.DbFormRoleExistsAsync(tenantId, formId) ? await filesDbContext.DbFormRoleCurrentStepAsync(tenantId, formId) : -1;
        var roles = await GetFormUserRoles(formId, userId).ToListAsync();
        return (currentStep, roles);
    }
    public virtual async IAsyncEnumerable<FormRole> GetFormUserRoles(int formId, Guid userId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        await foreach (var r in filesDbContext.DbFormUserRolesQueryAsync(tenantId, formId, userId))
        {
            yield return r;
        }
    }

    public async IAsyncEnumerable<FormRole> GetUserFormRolesInRoom(int roomId, Guid userId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        await foreach (var r in filesDbContext.DbUserFormRolesInRoomQueryAsync(tenantId, roomId, userId))
        {
            yield return r;
        }
    }
    public virtual async IAsyncEnumerable<FormRole> GetFormRoles(int formId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        await foreach (var r in filesDbContext.DbFormRolesAsync(tenantId, formId))
        {
            yield return r;
        }
    }
    // Not precompiled on purpose: ExecuteUpdate does not translate inside EF.CompileAsyncQuery
    public async Task MarkFormRoleOpenedAsync(int formId, FormRole role)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var context = await _dbContextFactory.CreateDbContextAsync();
        await context.FilesFormRoleMapping
            .Where(r => r.TenantId == tenantId && r.FormId == formId && r.RoleName == role.RoleName && r.UserId == role.UserId
                && r.OpenedAt == DateTime.MinValue)
            .ExecuteUpdateAsync(setters => setters.SetProperty(r => r.OpenedAt, role.OpenedAt));
    }

    // Not precompiled on purpose: ExecuteUpdate does not translate inside EF.CompileAsyncQuery
    public async Task SubmitFormRoleAsync(int formId, FormRole role)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var context = await _dbContextFactory.CreateDbContextAsync();
        var updated = await context.FilesFormRoleMapping
            .Where(r => r.TenantId == tenantId && r.FormId == formId && r.RoleName == role.RoleName && r.UserId == role.UserId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(r => r.Submitted, true)
                .SetProperty(r => r.SubmissionDate, role.SubmissionDate));
        if (updated == 0)
        {
            throw new InvalidOperationException("The form role no longer exists");
        }
    }

    public async Task DeleteFormRolesAsync(int formId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var toDeleteRoles = await filesDbContext.DbFilesFormRoleMappingForDeleteAsync(tenantId, formId).ToListAsync();

        if (toDeleteRoles.Count != 0)
        {
            filesDbContext.RemoveRange(toDeleteRoles);
            await filesDbContext.SaveChangesAsync();
        }
    }

    public async Task<int> UpdateCategoryAsync(int fileId, int fileVersion, int category, ForcesaveType forcesave = ForcesaveType.None)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        await filesDbContext.UpdateDbFilesCategoryForcesaveAsync(tenantId, fileId, fileVersion, category, forcesave);

        return category;
    }

    #region chunking

    public async Task<ChunkedUploadSession<int>> CreateUploadSessionAsync(File<int> file, long contentLength)
    {
        return await chunkedUploadSessionHolder.CreateUploadSessionAsync(file, contentLength);
    }

    public async Task<File<int>> UploadChunkAsync(ChunkedUploadSession<int> uploadSession, Stream stream, long chunkLength, int? chunkNumber = null)
    {
        if (!uploadSession.UseChunks)
        {
            if (uploadSession.BytesTotal == 0)
            {
                uploadSession.BytesTotal = chunkLength;
            }

            if (uploadSession.BytesTotal >= chunkLength)
            {
                uploadSession.File = await SaveFileAsync(await GetFileForCommitAsync(uploadSession), stream);
            }

            return uploadSession.File;
        }

        if (!chunkNumber.HasValue)
        {
            int.TryParse(uploadSession.GetItemOrDefault<string>("ChunksUploaded"), out var number);
            number++;
            uploadSession.Items["ChunksUploaded"] = number.ToString();
            chunkNumber = number;
        }
        await chunkedUploadSessionHolder.UploadChunkAsync(uploadSession, stream, chunkLength, chunkNumber.Value);

        return uploadSession.File;
    }

    public async Task<File<int>> FinalizeUploadSessionAsync(ChunkedUploadSession<int> uploadSession)
    {
        await chunkedUploadSessionHolder.FinalizeUploadSessionAsync(uploadSession);

        var file = await GetFileForCommitAsync(uploadSession);
        await SaveFileAsync(file, null, uploadSession.CheckQuota, true, uploadSession);

        return file;
    }

    public async Task AbortUploadSessionAsync(ChunkedUploadSession<int> uploadSession)
    {
        await chunkedUploadSessionHolder.AbortUploadSessionAsync(uploadSession);
    }

    private async Task<File<int>> GetFileForCommitAsync(ChunkedUploadSession<int> uploadSession)
    {
        if (uploadSession.File.Id != 0)
        {
            var file = await GetFileAsync(uploadSession.File.Id);
            if (!uploadSession.KeepVersion)
            {
                file.Version++;
                file.VersionGroup++;
            }
            file.ContentLength = uploadSession.BytesTotal;
            file.Category = uploadSession.File.Category;
            file.ConvertedType = null;
            file.Comment = FilesCommonResource.CommentUpload;
            file.Encrypted = uploadSession.Encrypted;
            file.ThumbnailStatus = Thumbnail.Waiting;
            //file.Order = uploadSession.Order;
            return file;
        }

        var result = _serviceProvider.GetService<File<int>>();
        result.ParentId = uploadSession.File.ParentId;
        result.Title = uploadSession.File.Title;
        result.ContentLength = uploadSession.BytesTotal;
        result.Comment = FilesCommonResource.CommentUpload;
        result.Encrypted = uploadSession.Encrypted;
        result.CreateOn = uploadSession.File.CreateOn;
        result.Category = uploadSession.File.Category;
        result.VectorizationStatus = uploadSession.File.VectorizationStatus;

        return result;
    }

    #endregion

    #region Only in TMFileDao

    public async Task ReassignFilesAsync(Guid oldOwnerId, Guid newOwnerId, IEnumerable<int> exceptFolderIds)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var except = await filesDbContext.AiProjectIdsAsync(tenantId).ToListAsync();
        except.AddRange(exceptFolderIds ?? []);

        if (except.Count == 0)
        {
            await filesDbContext.ReassignFilesByCreateByAsync(tenantId, oldOwnerId, newOwnerId);
        }
        else
        {
            await filesDbContext.ReassignFilesPartiallyAsync(tenantId, oldOwnerId, newOwnerId, except);
        }
    }

    public async Task ReassignFilesAsync(Guid newOwnerId, IEnumerable<int> fileIds)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        await filesDbContext.ReassignFilesAsync(tenantId, newOwnerId, fileIds);
    }

    public IAsyncEnumerable<File<int>> GetFilesAsync(IEnumerable<int> parentIds, FilterType filterType, bool subjectGroup, Guid subjectID, string searchText, string[] extension, bool searchInContent)
    {
        if (parentIds == null || !parentIds.Any() || filterType == FilterType.FoldersOnly)
        {
            return AsyncEnumerable.Empty<File<int>>();
        }

        return InternalGetFilesAsync(parentIds, filterType, subjectGroup, subjectID, searchText, extension, searchInContent);
    }

    public async Task ReassignRoomsFilesAsync(Guid fromOwner)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var except = await filesDbContext.AiProjectIdsAsync(tenantId).ToListAsync();
        var items = await filesDbContext.GetRoomsFilesReassignInfoAsync(tenantId, fromOwner, except).ToListAsync();

        foreach (var group in items.GroupBy(x => x.RoomOwnerId))
        {
            await filesDbContext.ReassignSpecificFilesAsync(tenantId, group.Select(f => f.FileId), group.Key);
        }
    }

    private async IAsyncEnumerable<File<int>> InternalGetFilesAsync(IEnumerable<int> parentIds, FilterType filterType, bool subjectGroup, Guid subjectID, string searchText, string[] extension,
        bool searchInContent)
    {
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var q = GetFileQuery(filesDbContext, r => r.CurrentVersion)
            .Join(filesDbContext.Tree, a => a.ParentId, t => t.FolderId, (file, tree) => new { file, tree })
            .Where(r => parentIds.Contains(r.tree.ParentId))
            .Select(r => r.file);

        var searchByText = !string.IsNullOrEmpty(searchText);
        var searchByExtension = !extension.IsNullOrEmpty();

        if (searchByText || searchByExtension)
        {
            var func = GetFuncForSearch(null, null, filterType, subjectGroup, subjectID, searchText, extension, searchInContent);

            var (success, searchIds) = await factoryIndexer.TrySelectIdsAsync(s => func(s));

            if (success)
            {
                q = q.Where(r => searchIds.Contains(r.Id));
            }
            else
            {
                if (searchByText)
                {
                    q = BuildSearch(q, searchText, SearchType.Any);
                }

                if (searchByExtension)
                {
                    q = BuildSearch(q, extension, SearchType.End);
                }
            }
        }

        if (subjectID != Guid.Empty)
        {
            if (subjectGroup)
            {
                var users = (await _userManager.GetUsersByGroupAsync(subjectID)).Select(u => u.Id).ToArray();
                q = q.Where(r => users.Contains(r.CreateBy));
            }
            else
            {
                q = q.Where(r => r.CreateBy == subjectID);
            }
        }

        switch (filterType)
        {
            case FilterType.DocumentsOnly:
            case FilterType.ImagesOnly:
            case FilterType.PresentationsOnly:
            case FilterType.SpreadsheetsOnly:
            case FilterType.ArchiveOnly:
            case FilterType.MediaOnly:
            case FilterType.DiagramsOnly:
            case FilterType.PdfForm:
            case FilterType.Pdf:
                q = q.Where(r => r.Category == (int)filterType);
                break;
            case FilterType.ByExtension:
                if (!string.IsNullOrEmpty(searchText))
                {
                    q = BuildSearch(q, searchText, SearchType.End);
                }
                break;
        }

        await foreach (var e in FromQuery(filesDbContext, q).AsAsyncEnumerable())
        {
            yield return mapper.MapDbFileQueryToDbFileInternal(e);
        }
    }

    public async IAsyncEnumerable<File<int>> SearchAsync(string searchText, bool bunch = false)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var (success, ids) = await factoryIndexer.TrySelectIdsAsync(s => s.MatchAll(searchText));
        if (success)
        {
            var files = filesDbContext.DbFileQueriesByFileIdsAsync(tenantId, ids)
                .Select(mapper.MapDbFileQueryToDbFileInternal)
                .Where(
                    f =>
                    bunch
                        ? f.RootFolderType == FolderType.BUNCH
                        : f.RootFolderType is FolderType.USER or FolderType.COMMON);
            await foreach (var file in files)
            {
                yield return file;
            }
        }
        else
        {
            var files = filesDbContext.DbFileQueriesByTextAsync(tenantId, GetSearchText(searchText))
                .Select(mapper.MapDbFileQueryToDbFileInternal)
                .Where(f =>
                       bunch
                            ? f.RootFolderType == FolderType.BUNCH
                            : f.RootFolderType is FolderType.USER or FolderType.COMMON);
            await foreach (var file in files)
            {
                yield return file;
            }
        }
    }

    public async Task<bool> IsExistOnStorageAsync(File<int> file)
    {
        return await (await globalStore.GetStoreAsync()).IsFileAsync(string.Empty, GetUniqFilePath(file));
    }

    private const string DiffTitle = "diff.zip";

    public async Task SaveEditHistoryAsync(File<int> file, string changes, Stream differenceStream)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentException.ThrowIfNullOrEmpty(changes);
        ArgumentNullException.ThrowIfNull(differenceStream);

        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        await filesDbContext.UpdateChangesAsync(tenantId, file.Id, file.Version, changes.Trim());

        await (await globalStore.GetStoreAsync()).SaveAsync(string.Empty, GetUniqFilePath(file, DiffTitle), differenceStream, DiffTitle);
    }

    public async IAsyncEnumerable<EditHistory> GetEditHistoryAsync(DocumentServiceHelper documentServiceHelper, int fileId, int fileVersion = 0)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        await foreach (var r in filesDbContext.DbFilesByVersionAndWithoutForcesaveAsync(tenantId, fileId, fileVersion))
        {
            var item = _serviceProvider.GetService<EditHistory>();

            item.ID = r.Id;
            item.Version = r.Version;
            item.VersionGroup = r.VersionGroup;
            item.ModifiedOn = _tenantUtil.DateTimeFromUtc(r.ModifiedOn);
            item.ModifiedBy = r.ModifiedBy;
            item.ChangesString = r.Changes;
            item.Key = await documentServiceHelper.GetDocKeyAsync(item.ID, item.Version, _tenantUtil.DateTimeFromUtc(r.CreateOn));

            yield return item;
        }
    }

    public async Task<Stream> GetDifferenceStreamAsync(File<int> file)
    {
        return await (await globalStore.GetStoreAsync()).GetReadStreamAsync(string.Empty, GetUniqFilePath(file, DiffTitle), 0);
    }

    public async Task<bool> ContainChangesAsync(int fileId, int fileVersion)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.DbFileAnyAsync(tenantId, fileId, fileVersion);
    }

    private const string ThumbnailTitle = "thumb";


    public async Task SetThumbnailStatusAsync(File<int> file, Thumbnail status)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        await filesDbContext.UpdateThumbnailStatusAsync(tenantId, file.Id, file.Version, status);
    }

    public async Task SetVectorizationStatusAsync(int fileId, VectorizationStatus status,  Func<Task> action = null)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        if (action == null)
        {
            await filesDbContext.UpdateVectorizationStatusAsync(tenantId, fileId, status);
            return;
        }

        var strategy = filesDbContext.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            await using var context = await _dbContextFactory.CreateDbContextAsync();
            await using var tr = await context.Database.BeginTransactionAsync();

            await filesDbContext.UpdateVectorizationStatusAsync(tenantId, fileId, status);
            await action();

            await tr.CommitAsync();
        });
    }

    public async Task<bool> IsVectorizationDeletedAsync(int fileId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.IsVectorizationDeletedAsync(tenantId, fileId);
    }

    public async Task DeleteVectorizationIfDeletedAsync(int fileId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        await filesDbContext.DeleteVectorizationIfDeletedAsync(tenantId, fileId);
    }

    public async Task SetFileKey(int fileId, IEnumerable<FileKeyData> keys)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        var createOn = _tenantUtil.DateTimeNow();

        var entities = keys.Select(key => new DbFileKeys
        {
            TenantId = tenantId,
            FileId = fileId,
            UserId = key.UserId,
            CreateOn = createOn,
            PublicKeyId = key.PublicKeyId,
            PrivateKeyEnc = key.PrivateKeyEnc
        }).ToList();

        var userIds = entities.Select(x => x.UserId).ToList();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var strategy = filesDbContext.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            await using var context = await _dbContextFactory.CreateDbContextAsync();
            await using var tx = await context.Database.BeginTransactionAsync();

            await context.DeleteFileKeysAsync(tenantId, fileId, userIds);
            await context.DbFileKeys.AddRangeAsync(entities);
            await context.SaveChangesAsync();

            await tx.CommitAsync();
        });
    }

    public async Task<List<FileKeys>> GetFileKeys(int fileId, Guid userId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.DbFileKeys
            .Where(r =>
                r.TenantId == tenantId &&
                r.FileId == fileId &&
                r.UserId == userId)
            .Project()
            .ToListAsync();
    }

    public async Task<List<Guid>> DeleteFileKeysAsync(IEnumerable<int> fileIds, IEnumerable<Guid> userIds)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var holders = await filesDbContext.FileKeyHoldersAsync(tenantId, fileIds, userIds).ToListAsync();
        if (holders.Count > 0)
        {
            await filesDbContext.DeleteFileKeysOfUsersAsync(tenantId, fileIds, holders);
        }

        return holders;
    }

    /// <summary>
    /// Removes the keys the users hold for the files of a room, at any depth, and returns the users who held one when it
    /// looked: a removal that runs at the same moment may have taken a holder's rows first.
    /// </summary>
    public async Task<List<Guid>> DeleteFileKeysInRoomAsync(int roomId, IEnumerable<Guid> userIds)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var holders = await filesDbContext.FileKeyHoldersInRoomAsync(tenantId, roomId, userIds).ToListAsync();
        if (holders.Count > 0)
        {
            await filesDbContext.DeleteFileKeysOfUsersInRoomAsync(tenantId, roomId, holders);
        }

        return holders;
    }

    public async Task<int> DeleteFileKeysAsync(Guid userId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.DeleteAllFileKeysOfUserAsync(tenantId, userId);
    }

    public async Task<List<FileKeys>> GetFileKeysAsync(IEnumerable<int> fileIds, Guid userId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.FileKeysOfUserAsync(tenantId, fileIds, userId).Select(r => r.Map()).ToListAsync();
    }

    public async Task<bool> AddFileKeyIfAbsentAsync(int fileId, FileKeyData key)
    {
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        filesDbContext.DbFileKeys.Add(new DbFileKeys
        {
            TenantId = _tenantManager.GetCurrentTenantId(),
            FileId = fileId,
            UserId = key.UserId,
            CreateOn = _tenantUtil.DateTimeNow(),
            PublicKeyId = key.PublicKeyId,
            PrivateKeyEnc = key.PrivateKeyEnc
        });

        try
        {
            await filesDbContext.SaveChangesAsync();

            return true;
        }
        catch (DbUpdateException e) when (MetadataDao.IsDuplicateKey(e))
        {
            // The key of the table is the portal, the file and the recipient: the row is there, written once.
            return false;
        }
    }

    public async Task<List<FileKeys>> GetFileKeyRecipientsAsync(int fileId)
    {
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.FileKeyRecipientsAsync(_tenantManager.GetCurrentTenantId(), fileId).ToListAsync();
    }

    public async Task<List<FileKeys>> GetFileKeysOfRecipientsAsync(int fileId, IEnumerable<Guid> userIds)
    {
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.FileKeysOfRecipientsAsync(_tenantManager.GetCurrentTenantId(), fileId, userIds).Select(r => r.Map()).ToListAsync();
    }

    public async Task<List<FileKeys>> GetFileKeysOfRecipientsAsync(IReadOnlyCollection<int> fileIds, IEnumerable<Guid> userIds)
    {
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.FileKeysOfRecipientsInFilesAsync(_tenantManager.GetCurrentTenantId(), fileIds, userIds).Select(r => r.Map()).ToListAsync();
    }

    public async Task<List<Guid>> AddFileKeysIfAbsentAsync(int fileId, IReadOnlyCollection<FileKeyData> keys)
    {
        if (keys.Count == 0)
        {
            return [];
        }

        var tenantId = _tenantManager.GetCurrentTenantId();
        var createOn = _tenantUtil.DateTimeNow();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var strategy = filesDbContext.Database.CreateExecutionStrategy();

        // One transaction of its own, rolled back on a duplicate: no row of the batch stays, whatever the provider does
        // with the rows it inserted before the duplicate.
        var stored = await strategy.ExecuteAsync(async () =>
        {
            await using var context = await _dbContextFactory.CreateDbContextAsync();
            await using var tx = await context.Database.BeginTransactionAsync();

            context.DbFileKeys.AddRange(keys.Select(key => new DbFileKeys
            {
                TenantId = tenantId,
                FileId = fileId,
                UserId = key.UserId,
                CreateOn = createOn,
                PublicKeyId = key.PublicKeyId,
                PrivateKeyEnc = key.PrivateKeyEnc
            }));

            try
            {
                await context.SaveChangesAsync();
                await tx.CommitAsync();

                return true;
            }
            catch (DbUpdateException e) when (MetadataDao.IsDuplicateKey(e))
            {
                await tx.RollbackAsync();

                return false;
            }
        });

        if (stored)
        {
            return [];
        }

        // A row appeared since the caller looked; the batch was rolled back, so each key is tried on its own.

        var kept = new List<Guid>();
        foreach (var key in keys)
        {
            if (!await AddFileKeyIfAbsentAsync(fileId, key))
            {
                kept.Add(key.UserId);
            }
        }

        return kept;
    }

    public async Task<bool> ReplaceFileKeyUnlessCurrentAsync(int fileId, FileKeyData key, IReadOnlyCollection<Guid> currentKeyIds, IReadOnlyCollection<string> formerSenders)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        var entity = new DbFileKeys
        {
            TenantId = tenantId,
            FileId = fileId,
            UserId = key.UserId,
            CreateOn = _tenantUtil.DateTimeNow(),
            PublicKeyId = key.PublicKeyId,
            PrivateKeyEnc = key.PrivateKeyEnc
        };

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var strategy = filesDbContext.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            await using var context = await _dbContextFactory.CreateDbContextAsync();
            await using var tx = await context.Database.BeginTransactionAsync();

            // A key made for a current pair stays, so the insert below meets it as a duplicate: two writes at once store
            // one key, and the other is told it was kept.
            await context.DeleteFileKeyUnlessUnderAsync(tenantId, fileId, key.UserId, currentKeyIds, formerSenders);
            context.DbFileKeys.Add(entity);
            try
            {
                await context.SaveChangesAsync();
                await tx.CommitAsync();

                return true;
            }
            catch (DbUpdateException e) when (MetadataDao.IsDuplicateKey(e))
            {
                await tx.RollbackAsync();

                return false;
            }
        });
    }

    public async Task<List<int>> GetFilesWithoutKeyOfAsync(int roomId, Guid holderId, Guid recipientId, int afterFileId, int count)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.FilesWithoutKeyOfAsync(tenantId, roomId, holderId, recipientId, afterFileId, count).ToListAsync();
    }

    public async Task<bool> HasFileKeysAsync(Guid recipientId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.HasFileKeysAsync(tenantId, recipientId);
    }

    public async Task<(int Total, List<RecoveryKeyRoomCoverage> Rooms)> GetPrivateRoomsCoveragePageAsync(Guid recipientId, Guid formerRecipientId, DateTime? verifiedOn, int afterRoomId, int count)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var rooms = await filesDbContext.PrivateRoomsCoveragePageAsync(tenantId, recipientId, formerRecipientId, UncheckedFrom(verifiedOn), false, afterRoomId, 0, count).ToListAsync();

        return (await filesDbContext.PrivateRoomsCountAsync(tenantId), rooms);
    }

    public async Task<(RecoveryKeyCoverageTotals Totals, List<RecoveryKeyRoomCoverage> Rooms)> GetUncoveredRoomsPageAsync(Guid recipientId, Guid formerRecipientId, DateTime? verifiedOn, int startIndex, int count)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        var uncheckedFrom = UncheckedFrom(verifiedOn);
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var rooms = await filesDbContext.PrivateRoomsCoveragePageAsync(tenantId, recipientId, formerRecipientId, uncheckedFrom, true, 0, startIndex, count).ToListAsync();

        return (await filesDbContext.PrivateRoomsCoverageTotalsAsync(tenantId, recipientId, formerRecipientId, uncheckedFrom) ?? new RecoveryKeyCoverageTotals(0, 0, 0, 0), rooms);
    }

    /// <summary>
    /// The first stored date of a file key that <paramref name="verifiedOn"/> does not cover, in the portal's time as the
    /// dates are kept. MySQL keeps them to the second, so a key of the second of the verification counts as unchecked.
    /// </summary>
    private DateTime UncheckedFrom(DateTime? verifiedOn)
    {
        if (verifiedOn is not { } utc)
        {
            return DateTime.MinValue;
        }

        var local = _tenantUtil.DateTimeFromUtc(utc);

        return local.AddTicks(-(local.Ticks % TimeSpan.TicksPerSecond));
    }

    public async Task<List<RecoveryRoom>> GetRecoveryRoomsAsync(Guid userId, IEnumerable<Guid> keyIds, IReadOnlyCollection<string> formerSenders, Guid recoveryKeyId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.RecoveryRoomsAsync(tenantId, userId, keyIds, formerSenders, recoveryKeyId).ToListAsync();
    }

    public async Task<List<int>> GetRecoveryFilesAsync(int roomId, Guid userId, IEnumerable<Guid> keyIds, IReadOnlyCollection<string> formerSenders, Guid recoveryKeyId, int afterFileId, int count)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.RecoveryFilesAsync(tenantId, roomId, userId, keyIds, formerSenders, recoveryKeyId, afterFileId, count).ToListAsync();
    }

    /// <summary>
    /// The users who hold file keys whose text names one of <paramref name="formerSenders"/> (see
    /// <see cref="RecoveryKeyManager.SenderTextOf"/>), each with the number of such encrypted files of private rooms,
    /// active or archived; in no order, whatever the state of the account.
    /// </summary>
    public async Task<List<IssuedKeysHolder>> GetIssuedKeysHoldersAsync(IReadOnlyCollection<string> formerSenders)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.IssuedKeysHoldersAsync(tenantId, formerSenders).ToListAsync();
    }

    public async Task<List<int>> GetFilesWithoutCurrentKeyAsync(int roomId, Guid userId, IEnumerable<Guid> keyIds, bool anyKey)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.FilesWithoutCurrentKeyAsync(tenantId, roomId, userId, keyIds, anyKey).ToListAsync();
    }

    public async Task<List<RecoveryWrap>> GetRecoveryWrapsAsync(int roomId, Guid userId, IEnumerable<Guid> keyIds, IReadOnlyCollection<string> formerSenders, Guid recoveryKeyId, IEnumerable<int> fileIds)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.RecoveryWrapsAsync(tenantId, roomId, userId, keyIds, formerSenders, recoveryKeyId, fileIds).ToListAsync();
    }

    /// <summary>
    /// The wraps of the recovery key <paramref name="recoveryKeyId"/> in the room after a file id, ascending; with
    /// <paramref name="exceptKeyId"/> without the files that have a wrap for that key.
    /// </summary>
    public async Task<List<RecoveryWrap>> GetRoomRecoveryWrapsAsync(int roomId, Guid recoveryKeyId, int afterFileId, int count, Guid exceptKeyId = default)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.RoomRecoveryWrapsAsync(tenantId, roomId, recoveryKeyId, exceptKeyId, afterFileId, count).ToListAsync();
    }

    /// <summary>
    /// Those of the files that are encrypted current files of the room with a wrap of <paramref name="recoveryKeyId"/>,
    /// ascending; <paramref name="exceptKeyId"/> as in <see cref="GetRoomRecoveryWrapsAsync"/>.
    /// </summary>
    public async Task<List<int>> GetRoomWrappedFilesAsync(int roomId, Guid recoveryKeyId, IEnumerable<int> fileIds, Guid exceptKeyId = default)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.RoomWrappedFilesAsync(tenantId, roomId, recoveryKeyId, exceptKeyId, fileIds).ToListAsync();
    }

    public async Task<List<RecoveryTarget>> GetRecoveryTargetsAsync(int roomId, Guid userId, IEnumerable<Guid> keyIds, IReadOnlyCollection<string> formerSenders, Guid recoveryKeyId, IEnumerable<int> fileIds)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.RecoveryTargetsAsync(tenantId, roomId, userId, keyIds, formerSenders, recoveryKeyId, fileIds).ToListAsync();
    }

    public async IAsyncEnumerable<int> GetFileIdsWithKeyAsync(IEnumerable<int> fileIds, Guid userId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        await foreach (var fileId in filesDbContext.FileIdsWithKeyAsync(tenantId, fileIds, userId))
        {
            yield return fileId;
        }
    }

    public string GetUniqThumbnailPath(File<int> file, uint width, uint height)
    {
        var thumbnailName = GetThumbnailName(width, height);

        return GetUniqFilePath(file, thumbnailName);
    }

    public async Task<Stream> GetThumbnailAsync(int fileId, uint width, uint height)
    {
        var file = await GetFileAsync(fileId);
        return await GetThumbnailAsync(file, width, height);
    }

    public async Task<Stream> GetThumbnailAsync(File<int> file, uint width, uint height)
    {
        var thumnailName = GetThumbnailName(width, height);
        var path = GetUniqFilePath(file, thumnailName);
        var storage = await globalStore.GetStoreAsync();
        var isFile = await storage.IsFileAsync(string.Empty, path);

        if (!isFile)
        {
            throw new FileNotFoundException();
        }

        return await storage.GetReadStreamAsync(string.Empty, path, 0);
    }

    public async IAsyncEnumerable<File<int>> GetFilesByTagAsync(Guid tagOwner,
        IEnumerable<TagType> tagType,
        FilterType filterType,
        bool subjectGroup,
        Guid subjectId,
        string searchText,
        string[] extension,
        bool searchInContent,
        bool excludeSubject,
        Location? location,
        int trashId,
        List<FolderType> folderType,
        OrderBy orderBy,
        int offset,
        int count,
        MetadataFilter metadataFilter = null)
    {
        if (filterType == FilterType.FoldersOnly)
        {
            yield break;
        }

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var q = GetFilesByTagQuery(filesDbContext, tagOwner, tagType, location, trashId, folderType);

        q = await GetFilesQueryWithFilters(q, filterType, subjectGroup, subjectId, searchText, extension, searchInContent, excludeSubject);
        q = await ApplyMetadataFilterAsync(q, filesDbContext, metadataFilter);

        q = orderBy == null
            ? q
            : orderBy.SortedBy switch
            {
                SortedByType.Author => orderBy.IsAsc ? q.OrderBy(r => r.Entry.CreateBy) : q.OrderByDescending(r => r.Entry.CreateBy),
                SortedByType.Size => orderBy.IsAsc ? q.OrderBy(r => r.Entry.ContentLength) : q.OrderByDescending(r => r.Entry.ContentLength),
                SortedByType.AZ => orderBy.IsAsc
                    ? q.OrderBy(r => Convert.ToInt32(DbFunctionsExtension.SubstringIndex(r.Entry.Title, '.', 1)))
                        .ThenBy(r => r.Entry.Title)
                    : q.OrderByDescending(r => Convert.ToInt32(DbFunctionsExtension.SubstringIndex(r.Entry.Title, '.', 1)))
                        .ThenByDescending(r => r.Entry.Title),
                SortedByType.DateAndTime => orderBy.IsAsc ? q.OrderBy(r => r.Entry.ModifiedOn) : q.OrderByDescending(r => r.Entry.ModifiedOn),
                SortedByType.DateAndTimeCreation => orderBy.IsAsc ? q.OrderBy(r => r.Entry.CreateOn) : q.OrderByDescending(r => r.Entry.CreateOn),
                SortedByType.Type => orderBy.IsAsc
                    ? q.OrderBy(r => DbFunctionsExtension.SubstringIndex(r.Entry.Title, '.', -1))
                    : q.OrderByDescending(r => DbFunctionsExtension.SubstringIndex(r.Entry.Title, '.', -1)),
                SortedByType.LastOpened => orderBy.IsAsc ? q.OrderBy(r => r.LastOpened) : q.OrderByDescending(r => r.LastOpened),
                _ => q.OrderBy(r => r.Entry.Title)
            };

        if (offset > 0)
        {
            q = q.Skip(offset);
        }

        if (count > 0)
        {
            q = q.Take(count);
        }

        await foreach (var file in FromQuery(filesDbContext, q).AsAsyncEnumerable())
        {
            yield return mapper.MapDbFileQueryToDbFileInternal(file);
        }
    }

    public async Task<long> GetTransferredBytesCountAsync(ChunkedUploadSession<int> uploadSession)
    {
        var chunks = await chunkedUploadSessionHolder.GetChunksAsync(uploadSession);

        return chunks.Sum(c => c.Value?.Length ?? 0);
    }

    private string GetThumbnailName(uint width, uint height)
    {
        return $"{ThumbnailTitle}.{width}x{height}.{global.ThumbnailExtension}";
    }

    public virtual async Task<EntryProperties<int>> GetProperties(int fileId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var data = await filesDbContext.DataAsync(tenantId, fileId.ToString());
        return data != null ? EntryProperties<int>.Deserialize(data, logger) : null;
    }

    public async Task<Dictionary<int, EntryProperties<int>>> GetPropertiesAsync(IEnumerable<int> filesIds)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var properties = await filesDbContext.FilesPropertiesAsync(tenantId, filesIds.Select(f => f.ToString())).ToListAsync();

        var propertiesMap = new Dictionary<int, EntryProperties<int>>(properties.Count);
        foreach (var property in properties)
        {
            if (int.TryParse(property.EntryId, out var id))
            {
                propertiesMap.TryAdd(id, EntryProperties<int>.Deserialize(property.Data, logger));
            }
        }

        return propertiesMap;
    }

    public async Task SaveProperties(int fileId, EntryProperties<int> entryProperties)
    {
        string data;

        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        if (entryProperties == null || string.IsNullOrEmpty(data = EntryProperties<int>.Serialize(entryProperties, logger)))
        {
            await filesDbContext.DeleteFilesPropertiesAsync(tenantId, fileId.ToString());
            return;
        }

        await filesDbContext.AddOrUpdateAsync(r => r.FilesProperties, new DbFilesProperties { TenantId = tenantId, EntryId = fileId.ToString(), Data = data });
        await filesDbContext.SaveChangesAsync();
    }

    public async Task<int> SetCustomOrder(int fileId, int parentFolderId, int order = 0)
    {
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        return await SetCustomOrder(filesDbContext, fileId, parentFolderId, order);
    }

    public async Task InitCustomOrder(Dictionary<int, int> fileIds, int parentFolderId)
    {
        await InitCustomOrder(fileIds, parentFolderId, FileEntryType.File);
    }

    private async Task<int> SetCustomOrder(FilesDbContext filesDbContext, int fileId, int parentFolderId, int order = 0)
    {
        return await SetCustomOrder(filesDbContext, fileId, parentFolderId, FileEntryType.File, order);
    }

    private async Task DeleteCustomOrder(FilesDbContext filesDbContext, int fileId)
    {
        await DeleteCustomOrder(filesDbContext, fileId, FileEntryType.File);
    }

    #endregion

    private Func<Selector<DbFile>, Selector<DbFile>> GetFuncForSearch(int? parentId, OrderBy orderBy, FilterType filterType, bool subjectGroup, Guid subjectID, string searchText,
        string[] extensions, bool searchInContent, bool withSubfolders = false)
    {
        return s =>
        {
            Selector<DbFile> result = null;

            if (!string.IsNullOrEmpty(searchText))
            {
                result = searchInContent ? s.MatchAll(searchText) : s.Match(r => r.Title, searchText);
            }

            var nonEmptyExtensions = extensions?.Where(e => !string.IsNullOrEmpty(e)).ToArray();
            if (nonEmptyExtensions is { Length: > 0 })
            {
                var patterns = nonEmptyExtensions.Select(e => $"*{e}").ToArray();

                if (result != null)
                {
                    result.MatchAny(r => r.Title, patterns);
                }
                else
                {
                    result = s.MatchAny(r => r.Title, patterns);
                }
            }

            if (parentId != null)
            {
                if (withSubfolders)
                {
                    result.In(a => a.Folders.Select(r => r.ParentId), [parentId]);
                }
                else
                {
                    result.InAll(a => a.Folders.Select(r => r.ParentId), [parentId]);
                }
            }

            if (orderBy != null)
            {
                switch (orderBy.SortedBy)
                {
                    case SortedByType.Author:
                        result.Sort(r => r.CreateBy, orderBy.IsAsc);
                        break;
                    case SortedByType.Size:
                        result.Sort(r => r.ContentLength, orderBy.IsAsc);
                        break;
                    //case SortedByType.AZ:
                    //    result.Sort(r => r.Title, orderBy.IsAsc);
                    //    break;
                    case SortedByType.DateAndTime:
                        result.Sort(r => r.ModifiedOn, orderBy.IsAsc);
                        break;
                    case SortedByType.DateAndTimeCreation:
                        result.Sort(r => r.CreateOn, orderBy.IsAsc);
                        break;
                }
            }

            if (subjectID != Guid.Empty)
            {
                if (subjectGroup)
                {
                    var users = _userManager.GetUsersByGroupAsync(subjectID).Result.Select(u => u.Id).ToArray();
                    result.In(r => r.CreateBy, users);
                }
                else
                {
                    result.Where(r => r.CreateBy, subjectID);
                }
            }

            switch (filterType)
            {

                case FilterType.DocumentsOnly:
                case FilterType.ImagesOnly:
                case FilterType.PresentationsOnly:
                case FilterType.SpreadsheetsOnly:
                case FilterType.ArchiveOnly:
                case FilterType.MediaOnly:
                case FilterType.DiagramsOnly:
                    result.Where(r => r.Category, (int)filterType);
                    break;
            }

            return result;
        };
    }
    private Func<Selector<DbFormsItemDataSearch>, Selector<DbFormsItemDataSearch>> GetFuncForSearchInFormsData(int parentId, string searchText, FormsItemDto formsItemDto)
    {
        return s =>
        {
            s.Where(r => r.ParentId, parentId);
            s.Nested(a => a.FormsData, b => b.Term(c => c.FormsData.Select(r => r.Key), char.ToLower(formsItemDto.Key[0]) + formsItemDto.Key[1..]) && b.Term(c => c.FormsData.Select(r => r.Value), char.ToLower(searchText[0]) + searchText[1..]));

            return s;
        };
    }

    private IQueryable<DbFile> ApplyAdditionalFileFilters(
        IQueryable<DbFile> q,
        FilesDbContext filesDbContext,
        int parentId,
        FolderType parentType,
        AdditionalFilterOption additionalFilterOption)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        var currentUserId = securityContext.CurrentAccount.ID;
        var guestUserId = ASC.Core.Configuration.Constants.Guest.ID;
        var pdfCategories = new[] { (int)FilterType.PdfForm, (int)FilterType.Pdf };

        switch (additionalFilterOption)
        {
            case AdditionalFilterOption.MyFilesAndFolders:
                switch (parentType)
                {
                    case FolderType.FillingFormsRoom:
                    case FolderType.InProcessFormFolder:
                    case FolderType.ReadyFormFolder:
                        var folderQuery = filesDbContext.Folders
                            .Join(filesDbContext.Tree, f => f.Id, t => t.FolderId, (folder, tree) => new { folder, tree })
                            .Where(x => x.folder.TenantId == tenantId && x.tree.ParentId == parentId)
                            .Select(x => new
                            {
                                x.folder.Id,
                                IsSystemFolder = DocSpaceHelper.FormsFillingSystemFolders.Contains(x.folder.FolderType)
                            });

                        var systemFolderIds = folderQuery
                            .Where(x => x.IsSystemFolder)
                            .Select(x => x.Id);

                        var defaultFolderIds = folderQuery
                            .Where(x => !x.IsSystemFolder)
                            .Select(x => x.Id);

                        q = q.Where(file =>
                            (systemFolderIds.Contains(file.ParentId) &&
                             file.CreateBy == currentUserId &&
                             file.CreateBy != guestUserId) ||
                            defaultFolderIds.Contains(file.ParentId));

                        q = q.Where(file =>
                            filesDbContext.FilesProperties.Any(p =>
                                p.TenantId == tenantId &&
                                p.StartFilling == true &&
                                p.TenantId == file.TenantId &&
                                p.EntryId == file.Id.ToString()
                            ));
                        break;

                    default:
                        q = q.Where(file => file.CreateBy == currentUserId);
                        break;
                }
                break;

            case AdditionalFilterOption.FormsWithFillingRole:
                q = q.Where(file =>
                    pdfCategories.Contains(file.Category) &&
                    filesDbContext.FilesFormRoleMapping.Any(m =>
                        m.TenantId == tenantId &&
                        m.FormId == file.Id &&
                        m.UserId == currentUserId)
                );
                break;

            case AdditionalFilterOption.FfrStartedForms:
                q = q.Where(file =>
                    pdfCategories.Contains(file.Category) &&
                    filesDbContext.FilesProperties.Any(p =>
                        p.EntryId == file.Id.ToString() &&
                        p.TenantId == tenantId &&
                        p.StartFilling == true)
                );
                break;
        }

        return q;
    }

    private IQueryable<DbFileQuery> FromQuery(FilesDbContext filesDbContext, IQueryable<DbFile> dbFiles, bool attachVectorizationStatus = false)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        return dbFiles
            .Select(r => new DbFileQuery
            {
                File = r,
                Root = (from f in filesDbContext.Folders
                        where f.Id ==
                        (from t in filesDbContext.Tree
                         where t.FolderId == r.ParentId
                         orderby t.Level descending
                         select t.ParentId
                         ).FirstOrDefault()
                        where f.TenantId == tenantId
                        select f
                          ).FirstOrDefault(),
                Order = (
                    from f in filesDbContext.FileOrder
                    where (
                        from rs in filesDbContext.RoomSettings
                        where rs.TenantId == tenantId && rs.RoomId ==
                            (from t in filesDbContext.Tree
                             where t.FolderId == r.ParentId
                             orderby t.Level descending
                             select t.ParentId
                            ).Skip(1).FirstOrDefault()
                        select rs.Indexing).FirstOrDefault() && f.EntryId == r.Id && f.TenantId == tenantId && f.EntryType == FileEntryType.File
                    select f.Order
                ).FirstOrDefault(),
                VectorizationStatus = attachVectorizationStatus
                    ? filesDbContext.FileVectorization
                        .FirstOrDefault(x => x.TenantId == tenantId && x.FileId == r.Id && x.DeletedOn == null).Status
                    : null
            });
    }

    private IQueryable<DbFileQuery> FromQuery(FilesDbContext filesDbContext, IQueryable<FileByTagQuery> dbFilesByTag)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        return dbFilesByTag
            .Select(r => new DbFileQuery
            {
                File = r.Entry,
                Root = (from f in filesDbContext.Folders
                        where f.Id ==
                              (from t in filesDbContext.Tree
                                  where t.FolderId == r.Entry.ParentId
                                  orderby t.Level descending
                                  select t.ParentId
                              ).FirstOrDefault()
                        where f.TenantId == tenantId
                        select f
                    ).FirstOrDefault(),
                SharedRecord = r.Security,
                LastOpened = r.LastOpened,
                OriginRoom = r.OriginRoom,
                Origin = r.Origin
            });
    }

    private IQueryable<DbFileQuery> FromQueryWithShared(FilesDbContext filesDbContext, IQueryable<DbFile> dbFiles, bool attachVectorizationStatus = false)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        return dbFiles
            .Select(r => new DbFileQuery
            {
                File = r,
                Root = (from f in filesDbContext.Folders
                        where f.Id ==
                              (from t in filesDbContext.Tree
                                  where t.FolderId == r.ParentId
                                  orderby t.Level descending
                                  select t.ParentId
                              ).FirstOrDefault()
                        where f.TenantId == tenantId
                        select f
                    ).FirstOrDefault(),
                UserShared = filesDbContext.Security.Where(x =>
                    x.TenantId == tenantId &&
                    x.InternalEntryId == r.Id && x.EntryType == FileEntryType.File)
                    .Select(s => new UserShareInfo { SubjectType = s.SubjectType, Internal = s.Options.Internal }).ToList(),
                ParentShared = filesDbContext.Security.Any(x =>
                    x.TenantId == tenantId &&
                    (x.SubjectType == SubjectType.ExternalLink || x.SubjectType == SubjectType.PrimaryExternalLink) &&
                    x.EntryType == FileEntryType.Folder &&
                    filesDbContext.Tree.Any(t => t.FolderId == r.ParentId && t.ParentId == x.InternalEntryId)),
                Order = (
                    from f in filesDbContext.FileOrder
                    where (
                        from rs in filesDbContext.RoomSettings
                        where rs.TenantId == tenantId && rs.RoomId ==
                            (from t in filesDbContext.Tree
                             where t.FolderId == r.ParentId
                             orderby t.Level descending
                             select t.ParentId
                            ).Skip(1).FirstOrDefault()
                        select rs.Indexing).FirstOrDefault() && f.EntryId == r.Id && f.TenantId == tenantId && f.EntryType == FileEntryType.File
                    select f.Order
                ).FirstOrDefault(),
                VectorizationStatus = attachVectorizationStatus
                    ? filesDbContext.FileVectorization
                        .FirstOrDefault(x => x.TenantId == tenantId && x.FileId == r.Id && x.DeletedOn == null).Status
                    : null
            });
    }

    private readonly ConcurrentDictionary<int, bool> _currentTenantStore = new();

    protected internal async Task<DbFile> InitDocumentAsync(DbFile dbFile, int? tenantId = null)
    {
        dbFile.Document = new Document
        {
            Data = Convert.ToBase64String(Encoding.UTF8.GetBytes(""))
        };

        if (!await factoryIndexer.CanIndexByContentAsync(dbFile))
        {
            return dbFile;
        }

        var file = _serviceProvider.GetService<File<int>>();
        file.Id = dbFile.Id;
        file.Title = dbFile.Title;
        file.Version = dbFile.Version;
        file.ContentLength = dbFile.ContentLength;


        if (file.ContentLength > settings.MaxFileSize)
        {
            return dbFile;
        }


        if (tenantId.HasValue)
        {
            if (!_currentTenantStore.TryGetValue(tenantId.Value, out var result))
            {
                result = await (await globalStore.GetStoreAsync(tenantId.Value)).IsDirectoryAsync(string.Empty, string.Empty);
                _currentTenantStore.TryAdd(tenantId.Value, result);
            }

            if (!result)
            {
                return dbFile;
            }
        }

        try
        {
            await using var stream = await GetFileStreamForTenantAsync(file, tenantId);

            if (stream == null)
            {
                return dbFile;
            }

            var capacity = stream.CanSeek ? stream.Length : file.ContentLength;
            using var ms = new MemoryStream(capacity > 0 ? (int)capacity : 0);
            await stream.CopyToAsync(ms);
            dbFile.Document = new Document
            {
                Data = Convert.ToBase64String(ms.GetBuffer(), 0, (int)ms.Length)
            };
        }
        catch (FileNotFoundException)
        {
        }

        return dbFile;
    }

    public async Task<List<File<int>>> GetTreeFilesPageAsync(int folderId, int afterId, int count, IReadOnlyCollection<FolderType> excludedFolderTypes)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        var userId = _authContext.CurrentAccount.ID;

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.TreeFilesPageAsync(tenantId, userId, folderId, afterId, excludedFolderTypes, count)
            .Select(mapper.MapDbFileQueryToDbFileInternal)
            .ToListAsync();
    }

    private async Task<IQueryable<DbFile>> GetFilesQueryWithFilters(
        int parentId,
        OrderBy orderBy,
        FilterType filterType,
        bool subjectGroup,
        Guid subjectID,
        string searchText,
        bool searchInContent,
        bool withSubfolders,
        bool excludeSubject,
        int roomId,
        string[] extension,
        FilesDbContext filesDbContext,
        FormsItemDto formsItemDto,
        List<FolderType> folderType = null,
        MetadataFilter metadataFilter = null)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        var currentUserId = _authContext.CurrentAccount.ID;
        var q = GetFileQuery(filesDbContext, r => r.ParentId == parentId && r.CurrentVersion);

        q = q.Where(r => !filesDbContext.Security.Any(x => x.TenantId == tenantId && x.InternalEntryId == r.Id && x.EntryType == FileEntryType.File && x.Share == FileShare.Restrict && x.Subject == currentUserId));

        var searchByText = !string.IsNullOrEmpty(searchText);
        var searchByExtension = !extension.IsNullOrEmpty();
        var searchByMetadata = metadataFilter is { IsEmpty: false };

        if (withSubfolders && (searchByText || searchByExtension || searchByMetadata || filterType != FilterType.None || subjectID != Guid.Empty))
        {
            q = GetFileQuery(filesDbContext, r => r.CurrentVersion)
                .Join(filesDbContext.Tree, r => r.ParentId, a => a.FolderId, (file, tree) => new { file, tree })
                .Where(r => r.tree.ParentId == parentId)
                .Select(r => r.file);
        }

        if (searchByText || searchByExtension)
        {
            var func = GetFuncForSearch(parentId, null, filterType, subjectGroup, subjectID, searchText, extension, searchInContent);

            Expression<Func<Selector<DbFile>, Selector<DbFile>>> expression = s => func(s);

            var (success, searchIds) = await factoryIndexer.TrySelectIdsAsync(expression);

            if (searchInContent && formsItemDto != null)
            {
                var funcForSearchInFormsData = GetFuncForSearchInFormsData(parentId, searchText, formsItemDto);
                Expression<Func<Selector<DbFormsItemDataSearch>, Selector<DbFormsItemDataSearch>>> expressionSearchText = s => funcForSearchInFormsData(s);

                (success, var resultForm) = await factoryIndexerFormData.TrySelectIdsAsync(expressionSearchText);
                if (success)
                {
                    searchIds = searchIds.Intersect(resultForm).ToList();
                }
            }

            if (success)
            {
                if (searchByText)
                {
                    // the string metadata values take part in the general text search: the files matched by them are
                    // united with the files matched by their own fields
                    q = await MetadataSearchQuery.ApplyTextSearchAsync(q, filesDbContext, tenantId, FileEntryType.File, factoryIndexerFileMetadata, searchIds, searchText, GetSearchText(searchText),
                        await metadataTemplatesCache.HasTemplatesAsync(), metadataFilter?.IncludeHiddenTemplates ?? false, r => r.Id);
                }
                else
                {
                    q = q.Where(r => searchIds.Contains(r.Id));
                }

                if (searchByText && searchByExtension)
                {
                    // the extension lives in the index selector only, and the metadata ids united above were not
                    // selected by it: the extension is applied again in SQL so the union cannot bypass it
                    q = BuildSearch(q, extension, SearchType.End);
                }
            }
            else
            {
                if (searchByText)
                {
                    if (await metadataTemplatesCache.HasTemplatesAsync())
                    {
                        var lowerText = GetSearchText(searchText);
                        var globalTextIds = MetadataSearchQuery.TemplateTextEntryIds(filesDbContext, tenantId, FileEntryType.File, lowerText, metadataFilter?.IncludeHiddenTemplates ?? false);

                        q = q.Where(f => f.Title.ToLower().Contains(lowerText) || globalTextIds.Contains(f.Id));
                    }
                    else
                    {
                        q = BuildSearch(q, searchText, SearchType.Any);
                    }
                }

                if (searchByExtension)
                {
                    q = BuildSearch(q, extension, SearchType.End);
                }
            }
        }

        q = await ApplyMetadataFilterAsync(q, filesDbContext, metadataFilter);

        q = orderBy == null
            ? q
            : orderBy.SortedBy switch
            {
                SortedByType.Author => orderBy.IsAsc ? q.OrderBy(r => r.CreateBy) : q.OrderByDescending(r => r.CreateBy),
                SortedByType.Size => orderBy.IsAsc ? q.OrderBy(r => r.ContentLength) : q.OrderByDescending(r => r.ContentLength),
                SortedByType.AZ => orderBy.IsAsc
                    ? q.OrderBy(r => Convert.ToInt32(DbFunctionsExtension.SubstringIndex(r.Title, '.', 1)))
                        .ThenBy(r => r.Title)
                    : q.OrderByDescending(r => Convert.ToInt32(DbFunctionsExtension.SubstringIndex(r.Title, '.', 1)))
                        .ThenByDescending(r => r.Title),
                SortedByType.DateAndTime => orderBy.IsAsc ? q.OrderBy(r => r.ModifiedOn) : q.OrderByDescending(r => r.ModifiedOn),
                SortedByType.DateAndTimeCreation => orderBy.IsAsc ? q.OrderBy(r => r.CreateOn) : q.OrderByDescending(r => r.CreateOn),
                SortedByType.Type => orderBy.IsAsc
                    ? q.OrderBy(r => DbFunctionsExtension.SubstringIndex(r.Title, '.', -1))
                    : q.OrderByDescending(r => DbFunctionsExtension.SubstringIndex(r.Title, '.', -1)),
                SortedByType.CustomOrder => q.Join(filesDbContext.FileOrder, a => a.Id, b => b.EntryId, (file, order) => new { file, order })
                    .Where(r => r.order.EntryType == FileEntryType.File && r.order.TenantId == tenantId)
                    .OrderBy(r => r.order.Order)
                    .Select(r => r.file),
                _ => q.OrderBy(r => r.Title)
            };

        if (subjectID != Guid.Empty)
        {
            if (subjectGroup)
            {
                var users = (await _userManager.GetUsersByGroupAsync(subjectID)).Select(u => u.Id).ToArray();
                q = q.Where(r => users.Contains(r.CreateBy));
            }
            else
            {
                q = excludeSubject ? q.Where(r => r.CreateBy != subjectID) : q.Where(r => r.CreateBy == subjectID);
            }
        }

        switch (filterType)
        {
            case FilterType.DocumentsOnly:
            case FilterType.ImagesOnly:
            case FilterType.PresentationsOnly:
            case FilterType.SpreadsheetsOnly:
            case FilterType.ArchiveOnly:
            case FilterType.MediaOnly:
            case FilterType.DiagramsOnly:
            case FilterType.PdfForm:
            case FilterType.Pdf:
                q = q.Where(r => r.Category == (int)filterType);
                break;
            case FilterType.ByExtension:
                if (!string.IsNullOrEmpty(searchText))
                {
                    q = BuildSearch(q, searchText, SearchType.End);
                }
                break;
        }

        if (roomId != 0)
        {
            q = q.Join(filesDbContext.TagLink.Join(filesDbContext.Tag, l => l.TagId, t => t.Id, (l, t) => new
            {
                t.TenantId,
                t.Type,
                t.Name,
                l.EntryId,
                l.EntryType
            }), f => f.Id.ToString(), t => t.EntryId, (file, tag) => new { file, tag })
                .Where(r => r.tag.Type == TagType.Origin && r.tag.EntryType == FileEntryType.File &&
                            filesDbContext.Folders
                                .Any(f => f.TenantId == tenantId && f.Id ==
                                    filesDbContext.Tree
                                        .Where(t => t.FolderId == Convert.ToInt32(r.tag.Name) && t.ParentId == roomId)
                                        .OrderByDescending(t => t.Level)
                                        .Select(t => t.ParentId)
                                        .FirstOrDefault()))
                .Select(r => r.file);
        }

        if (folderType is { Count: > 0 })
        {
            q = q.Join(filesDbContext.TagLink.Join(filesDbContext.Tag, l => l.TagId, t => t.Id, (l, t) => new
                {
                    t.TenantId, t.Type, t.Name, l.EntryId, l.EntryType
                }), f => f.Id.ToString(), t => t.EntryId, (file, tag) => new { file, tag })
                .Where(r => r.tag.Type == TagType.Origin && r.tag.EntryType == FileEntryType.File &&
                            filesDbContext.Tree.Any(t => t.FolderId == Convert.ToInt32(r.tag.Name) &&
                                                         filesDbContext.Folders.Any(f =>
                                                             f.Id == t.ParentId && f.TenantId == tenantId && folderType.Contains(f.FolderType))))
                .Select(r => r.file);
        }

        return q;
    }

    private async Task<IQueryable<T>> GetFilesQueryWithFilters<T>(IQueryable<T> q, FilterType filterType, bool subjectGroup, Guid subjectId, string searchText,
        string[] extension, bool searchInContent, bool excludeSubject)
        where T : IQueryResult<DbFile>
    {
        var searchByText = !string.IsNullOrEmpty(searchText);
        var searchByExtension = !extension.IsNullOrEmpty();

        if (searchByText || searchByExtension)
        {
            var func = GetFuncForSearch(null, null, filterType, subjectGroup, subjectId, searchText, extension, searchInContent);

            Expression<Func<Selector<DbFile>, Selector<DbFile>>> expression = s => func(s);

            var (success, searchIds) = await factoryIndexer.TrySelectIdsAsync(expression);

            if (success)
            {
                q = q.Where(r => searchIds.Contains(r.Entry.Id));
            }
            else
            {
                if (searchByText)
                {
                    q = BuildSearch<T, DbFile>(q, searchText, SearchType.Any);
                }

                if (searchByExtension)
                {
                    q = BuildSearch<T, DbFile>(q, extension, SearchType.End);
                }
            }
        }

        if (subjectId != Guid.Empty)
        {
            if (subjectGroup)
            {
                var users = (await _userManager.GetUsersByGroupAsync(subjectId)).Select(u => u.Id).ToArray();
                q = q.Where(r => users.Contains(r.Entry.CreateBy));
            }
            else
            {
                q = excludeSubject ? q.Where(r => r.Entry.CreateBy != subjectId) : q.Where(r => r.Entry.CreateBy == subjectId);
            }
        }

        switch (filterType)
        {

            case FilterType.DocumentsOnly:
            case FilterType.ImagesOnly:
            case FilterType.PresentationsOnly:
            case FilterType.SpreadsheetsOnly:
            case FilterType.ArchiveOnly:
            case FilterType.MediaOnly:
            case FilterType.DiagramsOnly:
            case FilterType.Pdf:
            case FilterType.PdfForm:
                q = q.Where(r => r.Entry.Category == (int)filterType);
                break;
            case FilterType.ByExtension:
                if (!string.IsNullOrEmpty(searchText))
                {
                    q = BuildSearch<T, DbFile>(q, searchText, SearchType.End);
                }
                break;
        }

        return q;
    }

    /// <summary>
    /// Narrows a file query by the structured metadata filter, see <see cref="MetadataSearchQuery.ApplyFilterAsync{TRow, TDoc}"/>:
    /// the index is asked tenant-wide and the id list is intersected with the query, which is already limited to the
    /// folder, the section tags or the share records.
    /// </summary>
    private Task<IQueryable<DbFile>> ApplyMetadataFilterAsync(IQueryable<DbFile> q, FilesDbContext filesDbContext, MetadataFilter metadataFilter)
    {
        return MetadataSearchQuery.ApplyFilterAsync(q, filesDbContext, _tenantManager.GetCurrentTenantId(), FileEntryType.File, factoryIndexerFileMetadata, metadataFilter, r => r.Id);
    }

    /// <summary>
    /// The same narrowing for the projections that carry the file as <see cref="IQueryResult{T}.Entry"/> (the tag listings).
    /// </summary>
    private Task<IQueryable<T>> ApplyMetadataFilterAsync<T>(IQueryable<T> q, FilesDbContext filesDbContext, MetadataFilter metadataFilter)
        where T : IQueryResult<DbFile>
    {
        return MetadataSearchQuery.ApplyFilterAsync(q, filesDbContext, _tenantManager.GetCurrentTenantId(), FileEntryType.File, factoryIndexerFileMetadata, metadataFilter, r => r.Entry.Id);
    }

    private IQueryable<FileByTagQuery> GetFilesByTagQuery(FilesDbContext filesDbContext, Guid tagOwner, IEnumerable<TagType> tagType, Location? location, int? trashId, List<FolderType> folderType)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        var initQuery = filesDbContext.Tag
            .Where(x => x.TenantId == tenantId && x.Owner == tagOwner && tagType.Contains(x.Type))
            .Join(filesDbContext.TagLink, t => t.Id, l => l.TagId, (t, l) => new { t, l })
            .Where(x => x.l.TenantId == tenantId && x.l.EntryType == FileEntryType.File)
            .Join(filesDbContext.Files,
                x => Convert.ToInt32(x.l.EntryId),
                f => f.Id,
                (x, f) => new { f, x.l, x.t })
            .Where(x => x.f.CurrentVersion && x.f.TenantId == tenantId);

        if (trashId != 0)
        {
            initQuery = initQuery.Where(r => !filesDbContext.Tree.Any(a => a.FolderId == r.f.ParentId && a.ParentId == trashId));
        }

        if (folderType is { Count: > 0 })
        {
            initQuery = initQuery.Where(r => filesDbContext.Tree.Any(a => a.FolderId == r.f.ParentId &&
                filesDbContext.Folders.Any(f => f.Id == a.ParentId && f.TenantId == tenantId && folderType.Contains(f.FolderType))));
        }

        var query = initQuery.Select(x => new FileByTagQuery
        {
            Entry = x.f,
            Tag = x.t.Type,
            LastOpened = x.l.CreateOn,
            Security = filesDbContext.Security
                .FirstOrDefault(s => s.TenantId == tenantId &&
                                     s.EntryType == FileEntryType.File &&
                                     s.InternalEntryId == x.f.Id &&
                                     s.Subject.ToString() == x.t.Name),
            OriginRoom = x.t.Type != TagType.RecentByLink ?
                filesDbContext.Folders
                .Where(f => f.TenantId == tenantId && f.FolderType != FolderType.VirtualRooms)
                .Join(filesDbContext.Tree, f => new { f.Id, x.f.ParentId }, t => new { Id = t.ParentId, ParentId = t.FolderId }, (folder, tree) => new { folder, tree })
                .OrderByDescending(t => t.tree.Level)
                .Select(t => new DbFolder { Id = t.folder.Id, Title = t.folder.Title })
                .FirstOrDefault() :
                null,
            Origin = x.t.Type != TagType.RecentByLink ?
                filesDbContext.Folders
                    .Where(f => f.TenantId == tenantId && f.FolderType != FolderType.VirtualRooms)
                    .Join(filesDbContext.Tree, f => new { f.Id, x.f.ParentId }, t => new { Id = t.FolderId, ParentId = t.FolderId }, (folder, tree) => new { folder, tree })
                    .OrderByDescending(t => t.tree.Level)
                    .Select(t => new DbFolder { Id = t.folder.Id, Title = t.folder.Title })
                    .FirstOrDefault() :
                null
        });

        if (tagType.Any(r => r is TagType.RecentByLink or TagType.Recent or TagType.Favorite))
        {
            var documentsTagType = tagType.Contains(TagType.Favorite) ? TagType.Favorite : TagType.Recent;

            query = location switch
            {
                Location.Documents =>
                    query.Where(x => x.Tag == documentsTagType &&
                       filesDbContext.Folders
                        .Where(f => f.TenantId == tenantId && f.FolderType == FolderType.USER)
                        .Join(filesDbContext.Tree, f => new { f.Id, x.Entry.ParentId }, t => new { Id = t.ParentId, ParentId = t.FolderId }, (folder, tree) => new { folder, tree })
                        .Any()),
                Location.Room =>
                    query.Where(x => x.Tag == documentsTagType &&
                         filesDbContext.Folders
                         .Where(f => f.TenantId == tenantId && (f.FolderType == FolderType.CustomRoom || f.FolderType == FolderType.EditingRoom || f.FolderType == FolderType.FillingFormsRoom || f.FolderType == FolderType.PublicRoom || f.FolderType == FolderType.VirtualDataRoom || f.FolderType == FolderType.InstructionsRoom || f.FolderType == FolderType.KnowledgeRoom))
                         .Join(filesDbContext.Tree, f => new { f.Id, x.Entry.ParentId }, t => new { Id = t.ParentId, ParentId = t.FolderId }, (folder, tree) => new { folder, tree })
                         .Any()),
                Location.Link => query.Where(x =>
                    x.Tag == TagType.RecentByLink && x.Security.Share != FileShare.Restrict && (x.Security.Options.ExpirationDate.Year == 1 || x.Security.Options.ExpirationDate > DateTime.UtcNow) &&
                    !filesDbContext.Folders
                        .Where(f => f.TenantId == tenantId && f.FolderType == FolderType.TRASH)
                        .Join(filesDbContext.Tree, f => new { f.Id, x.Entry.ParentId }, t => new { Id = t.ParentId, ParentId = t.FolderId }, (folder, tree) => new { folder, tree })
                        .Any()),
                _ => documentsTagType == TagType.Favorite ? query : query.Where(x =>
                    (x.Tag == TagType.Recent || x.Tag == TagType.RecentByLink && x.Security.Share != FileShare.Restrict && (x.Security.Options.ExpirationDate.Year == 1 || x.Security.Options.ExpirationDate > DateTime.UtcNow)) &&
                        !filesDbContext.Folders
                        .Where(f => f.TenantId == tenantId && f.FolderType == FolderType.TRASH)
                        .Join(filesDbContext.Tree, f => new { f.Id, x.Entry.ParentId }, t => new { Id = t.ParentId, ParentId = t.FolderId }, (folder, tree) => new { folder, tree })
                        .Any())
            };
        }

        return query;
    }

    private IQueryable<DbFile> GetSharedFilesQuery(int parentId, FilesDbContext filesDbContext)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        var q = GetFileQuery(filesDbContext, file => file.CurrentVersion)
                .Join(filesDbContext.Tree, file => file.ParentId, tree => tree.FolderId, (file, tree) => new { file, tree })
                .Where(r => r.tree.ParentId == parentId)
                .Join(filesDbContext.Security, r => r.file.Id, security => security.InternalEntryId, (r, security) => new { r.file, security })
                .Where(r => r.security.TenantId == tenantId
                    && r.security.EntryType == FileEntryType.File
                    && (r.security.SubjectType == SubjectType.ExternalLink
                        || r.security.SubjectType == SubjectType.PrimaryExternalLink
                        || r.security.SubjectType == SubjectType.User
                        || r.security.SubjectType == SubjectType.Group))
                .Select(r => r.file);

        return q;
    }

    /// <summary>
    /// Writes the skill of a file into the index and answers the one it replaces. A name another skill of the room
    /// carries is refused, unless the file keeps the name it already had: a room that got two skills of one name
    /// before the check existed can still have either of them edited.
    /// </summary>
    private static async Task<DbFilesSkill> SaveSkillAsync(FilesDbContext filesDbContext, int tenantId, int roomId, int fileId, SkillFrontmatter skill, bool checkName = true)
    {
        var previousSkill = await filesDbContext.SkillAsync(tenantId, fileId);

        if (checkName && previousSkill?.Name != skill.Name)
        {
            await EnsureSkillNameFreeAsync(filesDbContext, tenantId, roomId, fileId, skill.Name);
        }

        await filesDbContext.AddOrUpdateAsync(
            x => x.Skills,
            new DbFilesSkill
            {
                TenantId = tenantId,
                FileId = fileId,
                Name = skill.Name,
                Description = skill.Description
            });

        return previousSkill;
    }

    private async Task RestoreSkillAsync(int tenantId, int fileId, DbFilesSkill previousSkill)
    {
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        if (previousSkill == null)
        {
            await filesDbContext.DeleteSkillAsync(tenantId, fileId);

            return;
        }

        await filesDbContext.AddOrUpdateAsync(x => x.Skills, previousSkill);
        await filesDbContext.SaveChangesAsync();
    }

    private async Task<(SkillFrontmatter Skill, Stream Stream)> ReadSkillAsync(File<int> file, Stream fileStream, ChunkedUploadSession<int> uploadSession)
    {
        ReadOnlyMemory<byte> head = default;
        if (fileStream != null)
        {
            (head, fileStream) = await PrefixedStream.ReadHeadAsync(fileStream, SkillFrontmatter.MaxHeadLength);
        }
        else if (uploadSession is { TempPath: not null })
        {
            var store = await globalStore.GetStoreAsync();

            await using var tStream = await store.GetReadStreamAsync(FileConstant.StorageDomainTmp, uploadSession.TempPath, 0, SkillFrontmatter.MaxHeadLength);
            (head, _) = await PrefixedStream.ReadHeadAsync(tStream, SkillFrontmatter.MaxHeadLength);
        }

        return (ParseSkill(file.Title, head.Span), fileStream);
    }

    private async Task<SkillFrontmatter> ReadSkillAsync(File<int> file, string title)
    {
        await using var stream = await GetFileStreamAsync(file, 0, SkillFrontmatter.MaxHeadLength);
        var (head, _) = await PrefixedStream.ReadHeadAsync(stream, SkillFrontmatter.MaxHeadLength);

        return ParseSkill(title, head.Span);
    }

    private static SkillFrontmatter ParseSkill(string title, ReadOnlySpan<byte> head)
    {
        if (!SkillFrontmatter.IsSkillFile(title))
        {
            throw new ArgumentException(FilesCommonResource.ErrorMessage_InstructionsRoomMarkdownOnly);
        }

        var error = SkillFrontmatter.TryParse(head, out var skill);

        return error switch
        {
            SkillFrontmatterError.None => skill,
            SkillFrontmatterError.InvalidName => throw new ArgumentException(FilesCommonResource.ErrorMessage_SkillNameInvalid),
            SkillFrontmatterError.InvalidDescription => throw new ArgumentException(FilesCommonResource.ErrorMessage_SkillDescriptionInvalid),
            _ => throw new ArgumentException(FilesCommonResource.ErrorMessage_SkillFrontmatterMissing)
        };
    }

    /// <summary>
    /// The lock a save of a file works under. A save that counts the skills of a room takes the lock of all such saves.
    /// A save of an existing file takes the lock of that file, so two saves of one file still go one after the other.
    /// A new file takes none: its id was given to this save alone.
    /// </summary>
    private async Task<IDistributedLockHandle> TakeSaveLockAsync(int tenantId, int fileId, bool withSkill)
    {
        if (withSkill)
        {
            return await _distributedLockProvider.TryAcquireFairLockAsync(LockKey);
        }

        return fileId == 0 ? null : await _distributedLockProvider.TryAcquireFairLockAsync(GetFileLockKey(tenantId, fileId));
    }

    internal static string GetFileLockKey(int tenantId, int fileId)
    {
        return $"file_{tenantId}_{fileId}";
    }

    private static async Task EnsureSkillsLimitAsync(FilesDbContext filesDbContext, int tenantId, int roomId)
    {
        if (await filesDbContext.SkillsCountAsync(tenantId, roomId) >= Skill.MaxPerRoom)
        {
            throw new ArgumentException(string.Format(FilesCommonResource.ErrorMessage_InstructionsRoomSkillsLimit, Skill.MaxPerRoom));
        }
    }

    private static async Task EnsureSkillNameFreeAsync(FilesDbContext filesDbContext, int tenantId, int roomId, int fileId, string name)
    {
        if (await filesDbContext.SkillNameTakenAsync(tenantId, roomId, fileId, name))
        {
            throw new ArgumentException(string.Format(FilesCommonResource.ErrorMessage_SkillNameTaken, name));
        }
    }

    private void ValidateKnowledgeRoomFile(File<int> file)
    {
        if (!vectorizationGlobalSettings.IsSupportedContentExtraction(file.Title))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_NotSupportedFormat);
        }

        if (file.ContentLength > vectorizationGlobalSettings.MaxContentLength)
        {
            throw FileSizeComment.GetFileSizeException(vectorizationGlobalSettings.MaxContentLength);
        }
    }
}

public class DbFileQuery
{
    public DbFile File { get; init; }
    public DbFolder Root { get; set; }
    public bool ParentShared { get; set; }
    public int Order { get; set; }

    public List<UserShareInfo> UserShared { get; set; }
    public DbFolder Origin { get; set; }
    public DbFolder OriginRoom { get; set; }
    public DbFilesSecurity SharedRecord { get; set; }
    public DateTime? LastOpened { get; set; }
    public VectorizationStatus? VectorizationStatus { get; set; }
}

public class FileByTagQuery : IQueryResult<DbFile>
{
    public DbFile Entry { get; set; }
    public TagType Tag { get; set; }

    public DbFolder Origin { get; set; }
    public DbFolder OriginRoom { get; set; }
    public DateTime? LastOpened { get; set; }
    public DbFilesSecurity Security { get; set; }
}

public class DbFileQueryWithSecurity
{
    public DbFileQuery DbFileQuery { get; init; }
    public DbFilesSecurity Security { get; init; }
}

public record FileReassignInfo
{
    public int FileId { get; init; }
    public Guid RoomOwnerId { get; init; }
}

[Scope(typeof(ICacheFileDao<int>))]
internal class CacheFileDao(ILogger<FileDao> logger,
        FactoryIndexerFile factoryIndexer,
        FactoryIndexerForm factoryIndexerFormData,
        FactoryIndexerFileMetadata factoryIndexerFileMetadata,
        MetadataIndexHelper metadataIndexHelper,
        MetadataTemplatesCache metadataTemplatesCache,
        UserManager userManager,
        FileUtility fileUtility,
        IDbContextFactory<FilesDbContext> dbContextManager,
        TenantManager tenantManager,
        TenantUtil tenantUtil,
        SetupInfo setupInfo,
        MaxTotalSizeStatistic maxTotalSizeStatistic,
        SettingsManager settingsManager,
        AuthContext authContext,
        IServiceProvider serviceProvider,
        GlobalStore globalStore,
        GlobalFolder globalFolder,
        Global global,
        IDaoFactory daoFactory,
        ChunkedUploadSessionHolder chunkedUploadSessionHolder,
        SelectorFactory selectorFactory,
        CrossDao crossDao,
        Settings settings,
        FileMapper mapper,
        ThumbnailSettings thumbnailSettings,
        IQuotaService quotaService,
        EmailValidationKeyProvider emailValidationKeyProvider,
        StorageFactory storageFactory,
        TenantQuotaController tenantQuotaController,
        IDistributedLockProvider distributedLockProvider,
        FileIdAllocator fileIdAllocator,
        SocketManager socketManager,
        SecurityContext securityContext,
        TempStream tempStream,
        FileChecker fileChecker,
        FileHelper fileHelper,
        EntryManager entryManager,
        FileSharing fileSharing,
        FilesMessageService filesMessageService,
        QuotaSocketManager quotaSocketManager,
        CustomQuota customQuota,
        IEventBus eventBus,
        VectorizationGlobalSettings vectorizationGlobalSettings,
        DisplayUserSettingsHelper displayUserSettingsHelper)
    : FileDao(
        logger,
        factoryIndexer,
        factoryIndexerFormData,
        factoryIndexerFileMetadata,
        metadataIndexHelper,
        metadataTemplatesCache,
        userManager,
        fileUtility,
        dbContextManager,
        tenantManager,
        tenantUtil,
        setupInfo,
        maxTotalSizeStatistic,
        settingsManager,
        authContext,
        serviceProvider,
        globalStore,
        globalFolder,
        global,
        daoFactory,
        chunkedUploadSessionHolder,
        selectorFactory,
        crossDao,
        settings,
        mapper,
        thumbnailSettings,
        quotaService,
        emailValidationKeyProvider,
        storageFactory,
        tenantQuotaController,
        distributedLockProvider,
        fileIdAllocator,
        socketManager,
        securityContext,
        tempStream,
        fileChecker,
        fileHelper,
        entryManager,
        fileSharing,
        filesMessageService,
        quotaSocketManager,
        customQuota,
        eventBus,
        vectorizationGlobalSettings,
        displayUserSettingsHelper), ICacheFileDao<int>
{

    private readonly ConcurrentDictionary<int, IEnumerable<FormRole>> _cache = new();
    public override async IAsyncEnumerable<FormRole> GetFormRoles(int formId)
    {
        if (!_cache.TryGetValue(formId, out var result))
        {
            result = await base.GetFormRoles(formId).ToListAsync();
            _cache.TryAdd(formId, result);
        }

        foreach (var folder in result)
        {
            yield return folder;
        }
    }
    private readonly ConcurrentDictionary<(int, Guid), (int, List<FormRole>)> _cacheUserRoles = new();
    public override async Task<(int, List<FormRole>)> GetUserFormRoles(int formId, Guid userId)
    {
        if (!_cacheUserRoles.TryGetValue((formId, userId), out var result))
        {
            result = await base.GetUserFormRoles(formId, userId);
            _cacheUserRoles.TryAdd((formId, userId), result);
        }

        return result;
    }

    private readonly ConcurrentDictionary<(int, Guid), IEnumerable<FormRole>> _cacheFormUserRoles = new();
    public override async IAsyncEnumerable<FormRole> GetFormUserRoles(int formId, Guid userId)
    {
        if (!_cacheFormUserRoles.TryGetValue((formId, userId), out var result))
        {
            result = await base.GetFormUserRoles(formId, userId).ToListAsync();
            _cacheFormUserRoles.TryAdd((formId, userId), result);
        }

        foreach (var role in result)
        {
            yield return role;
        }
    }

    private readonly ConcurrentDictionary<int, EntryProperties<int>> _cacheFileProperties = new();
    public override async Task<EntryProperties<int>> GetProperties(int fileId)
    {
        if (!_cacheFileProperties.TryGetValue(fileId, out var result))
        {
            result = await base.GetProperties(fileId);
            _cacheFileProperties.TryAdd(fileId, result);
        }

        return result;
    }

    private readonly ConcurrentDictionary<int, File<int>> _cacheFile = new();
    public new async Task<File<int>> GetFileAsync(int fileId)
    {
        if (!_cacheFile.TryGetValue(fileId, out var result))
        {
            result = await base.GetFileAsync(fileId);
            _cacheFile.TryAdd(fileId, result);
        }

        return result;
    }

}
