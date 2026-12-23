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


namespace ASC.Web.Files.Services.WCFService;

[Scope]
public class FileStorageService //: IFileStorageService
(
    Global global,
    GlobalStore globalStore,
    GlobalFolderHelper globalFolderHelper,
    FilesSettingsHelper filesSettingsHelper,
    AuthContext authContext,
    UserManager userManager,
    FileUtility fileUtility,
    FilesLinkUtility filesLinkUtility,
    BaseCommonLinkUtility baseCommonLinkUtility,
    DisplayUserSettingsHelper displayUserSettingsHelper,
    ILoggerFactory loggerFactory,
    PathProvider pathProvider,
    FileSecurity fileSecurity,
    SocketManager socketManager,
    IDaoFactory daoFactory,
    FileMarker fileMarker,
    FileHelper fileHelper,
    BreadCrumbsManager breadCrumbsManager,
    LockerManager lockerManager,
    EntryManager entryManager,
    FilesMessageService filesMessageService,
    DocumentServiceTrackerHelper documentServiceTrackerHelper,
    DocuSignToken docuSignToken,
    DocuSignHelper docuSignHelper,
    FileConverter fileConverter,
    DocumentServiceHelper documentServiceHelper,
    ThirdpartyConfiguration thirdpartyConfiguration,
    DocumentServiceConnector documentServiceConnector,
    FileSharing fileSharing,
    NotifyClient notifyClient,
    IUrlShortener urlShortener,
    IServiceProvider serviceProvider,
    FileSharingAceHelper fileSharingAceHelper,
    ConsumerFactory consumerFactory,
    EncryptionKeyPairDtoHelper encryptionKeyPairHelper,
    SettingsManager settingsManager,
    TenantManager tenantManager,
    FileTrackerHelper fileTracker,
    IEventBus eventBus,
    EntryStatusManager entryStatusManager,
    OFormRequestManager oFormRequestManager,
    ThumbnailSettings thumbnailSettings,
    CountRoomChecker countRoomChecker,
    CountAIAgentChecker countAIAgentChecker,
    InvitationService invitationService,
    StudioNotifyService studioNotifyService,
    TenantQuotaFeatureStatHelper tenantQuotaFeatureStatHelper,
    QuotaSocketManager quotaSocketManager,
    ExternalShare externalShare,
    TenantUtil tenantUtil,
    RoomLogoManager roomLogoManager,
    CoreBaseSettings coreBaseSettings,
    IDistributedLockProvider distributedLockProvider,
    IHttpClientFactory clientFactory,
    TempStream tempStream,
    MentionWrapperCreator mentionWrapperCreator,
    SecurityContext securityContext,
    FileUtilityConfiguration fileUtilityConfiguration,
    FileChecker fileChecker,
    CommonLinkUtility commonLinkUtility,
    ShortUrl shortUrl,
    IDbContextFactory<UrlShortenerDbContext> dbContextFactory,
    WatermarkManager watermarkManager,
    CustomTagsService customTagsService,
    ICacheNotify<ClearMyFolderItem> notifyMyFolder,
    FormRoleDtoHelper formRoleDtoHelper,
    WebhookManager webhookManager,
    FileSharingHelper fileSharingHelper,
    FormFillingReportCreator formFillingReportCreator,
    ExportToXLSX exportToXLSX,
    ExternalDbSyncService externalDbSyncService,
    EncryptionLoginProvider encryptionLoginProvider,
    DocumentServiceEncryptionChecker documentServiceEncryptionChecker,
    AiAccessibility aiAccessibility,
    DocumentServiceLicense documentServiceLicense,
    PrivateRoomsGate privateRoomsGate,
    ShareLinkKeyDao shareLinkKeyDao,
    RecoveryKeyManager recoveryKeyManager)
{
    private readonly ILogger _logger = loggerFactory.CreateLogger("ASC.Files");

    private static readonly FrozenDictionary<SubjectType, FrozenDictionary<EventType, MessageAction>> _roomMessageActions =
        new Dictionary<SubjectType, FrozenDictionary<EventType, MessageAction>>
        {
            {
                SubjectType.InvitationLink, new Dictionary<EventType, MessageAction>
                {
                    { EventType.Create, MessageAction.RoomInvitationLinkCreated },
                    { EventType.Update, MessageAction.RoomInvitationLinkUpdated },
                    { EventType.Remove, MessageAction.RoomInvitationLinkDeleted }
                }.ToFrozenDictionary()
            },
            {
                SubjectType.ExternalLink, new Dictionary<EventType, MessageAction>
                {
                    { EventType.Create, MessageAction.RoomExternalLinkCreated },
                    { EventType.Update, MessageAction.RoomExternalLinkUpdated },
                    { EventType.Remove, MessageAction.RoomExternalLinkDeleted }
                }.ToFrozenDictionary()
            }
        }.ToFrozenDictionary();

    private static readonly FrozenDictionary<SubjectType, FrozenDictionary<EventType, MessageAction>> _fileMessageActions =
        new Dictionary<SubjectType, FrozenDictionary<EventType, MessageAction>>
        {
            {
                SubjectType.ExternalLink, new Dictionary<EventType, MessageAction>
                {
                    { EventType.Create, MessageAction.FileExternalLinkCreated },
                    { EventType.Update, MessageAction.FileExternalLinkUpdated },
                    { EventType.Remove, MessageAction.FileExternalLinkDeleted }
                }.ToFrozenDictionary()
            }
        }.ToFrozenDictionary();

    private static readonly FrozenDictionary<SubjectType, FrozenDictionary<EventType, MessageAction>> _folderMessageActions =
        new Dictionary<SubjectType, FrozenDictionary<EventType, MessageAction>>
        {
            {
                SubjectType.ExternalLink, new Dictionary<EventType, MessageAction>
                {
                    { EventType.Create, MessageAction.FolderExternalLinkCreated },
                    { EventType.Update, MessageAction.FolderExternalLinkUpdated },
                    { EventType.Remove, MessageAction.FolderExternalLinkDeleted }
                }.ToFrozenDictionary()
            }
        }.ToFrozenDictionary();


    public async Task<Folder<T>> GetFolderAsync<T>(T folderId)
    {
        var folderDao = daoFactory.GetFolderDao<T>();
        var tagDao = daoFactory.GetTagDao<T>();
        var folder = await folderDao.GetFolderAsync(folderId);

        if (folder == null)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        await privateRoomsGate.ThrowIfHiddenAsync(folder);

        if (!await fileSecurity.CanReadAsync(folder))
        {
            if (!securityContext.CurrentAccount.IsAuthenticated)
            {
                throw new AuthenticationException();
            }
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_ReadFolder);
        }

        var tag = await tagDao.GetNewTagsAsync(authContext.CurrentAccount.ID, folder).FirstOrDefaultAsync();
        if (tag != null)
        {
            folder.NewForMe = tag.Count;
        }

        await DetermineParentRoomType(folder);

        var tags = await tagDao.GetTagsAsync(folder.Id, FileEntryType.Folder, null, authContext.CurrentAccount.ID).ToListAsync();
        folder.Pinned = tags.Any(r => r.Type == TagType.Pin);
        folder.IsFavorite = tags.Any(r => r.Type == TagType.Favorite);
        folder.Tags = await tagDao.GetTagsAsync(folder.Id, FileEntryType.Folder, TagType.Custom).ToListAsync();

        return folder;
    }

    /// <summary>
    /// On [AllowAnonymous] endpoints a caller with neither a session nor an external-link key is an
    /// unauthenticated stranger and must get 401, not the 403/404 the domain layer would produce.
    /// A link holder (Request-Token header or ?share= key) passes.
    /// </summary>
    private async Task DemandAuthenticatedOrLinkAsync()
    {
        if (!authContext.IsAuthenticated && await externalShare.GetLinkIdAsync() == Guid.Empty)
        {
            throw new AuthenticationException();
        }
    }

    /// <summary>
    /// Reads a room the way opening it does: the caller sees the room and everything that was new
    /// in it up to this moment stops being new for them. The clearing is deliberately synchronous
    /// so that the very next read of the room news already reflects the visit.
    /// </summary>
    public async Task<Folder<T>> GetRoomInfoAsync<T>(T roomId)
    {
        var room = await GetFolderAsync(roomId);

        await fileMarker.RemoveMarkAsNewAsync(room);

        room.NewForMe = 0;

        return room;
    }

    public async Task<IEnumerable<FileEntry>> GetFoldersAsync<T>(T parentId)
    {
        var folderDao = daoFactory.GetFolderDao<T>();
        IEnumerable<FileEntry> entries;

        try
        {
            var parent = await folderDao.GetFolderAsync(parentId);

            Folder<T> parentRoom = null;

            if (parent == null)
            {
                throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
            }

            if (parent.RootFolderType is FolderType.VirtualRooms or FolderType.AiHub)
            {
                parentRoom = !parent.IsRoom && !DocSpaceHelper.IsRoomsSectionRoot(parent.FolderType) ? await folderDao.GetFirstParentTypeFromFileEntryAsync(parent) : parent;
            }

            if (!await fileSecurity.CanReadAsync(parent))
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_ViewFolder);
            }

            (entries, _) = await entryManager.GetEntriesAsync(parent, parentRoom, 0, -1, [FilterType.FoldersOnly], false, Guid.Empty, Guid.Empty, string.Empty, [], false, false, new OrderBy(SortedByType.AZ, true));
        }
        catch (Exception e)
        {
            throw GenerateException(e);
        }

        return entries;
    }

    public async Task<DataWrapper<T>> GetFolderItemsAsync<T>(
        T parentId,
        int from,
        int count,
        IEnumerable<FilterType> filterTypes,
        bool subjectGroup,
        Guid? subject,
        Guid sharedBy,
        string searchText,
        string[] extension,
        bool searchInContent,
        bool withSubfolders,
        OrderBy orderBy,
        SearchArea searchArea = SearchArea.Active,
        T roomId = default,
        bool withoutTags = false,
        IEnumerable<string> tagNames = null,
        bool excludeSubject = false,
        ProviderFilter provider = ProviderFilter.None,
        Guid? subjectOwnerId = null,
        ApplyFilterOption applyFilterOption = ApplyFilterOption.All,
        QuotaFilter quotaFilter = QuotaFilter.All,
        StorageFilter storageFilter = StorageFilter.None,
        FormsItemDto formsItemDto = null,
        Location? location = null,
        int? groupId = null,
        RoomPrivacyFilter privacyFilter = RoomPrivacyFilter.None,
        List<FolderType> folderType = null,
        bool withAiFolder = false,
        MetadataFilter metadataFilter = null,
        bool aiHubRootProjects = false)
    {
        var subjectId = subject ?? Guid.Empty;
        var subjectOwnerIdGuid = subjectOwnerId ?? Guid.Empty;

        var folderDao = daoFactory.GetCacheFolderDao<T>();

        Folder<T> parent = null;
        Folder<T> parentRoom = null;

        ArgumentOutOfRangeException.ThrowIfLessThan(from, 0);

        try
        {
            parent = await folderDao.GetFolderAsync(parentId);

            if (parent == null)
            {
                throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
            }

            // A third-party storage that could not deliver the folder gives a placeholder with Error set.
            if (parent != null && !string.IsNullOrEmpty(parent.Error))
            {
                throw ThirdPartyFolderUnavailable(new HttpRequestException(parent.Error));
            }

            if (parent == null)
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_FolderNotFound);
            }

            if (parent.RootFolderType is FolderType.VirtualRooms or FolderType.AiHub)
            {
                parentRoom = !parent.IsRoom && !DocSpaceHelper.IsRoomsSectionRoot(parent.FolderType) && !parent.ProviderEntry ? await GetListedFolderRoomAsync(folderDao, parent) : parent;

                parent.ParentRoomType = parentRoom.FolderType;
                parent.ParentRoomCreatedBy = parentRoom.CreateBy;
            }

            if (parent.RootFolderType == FolderType.RoomTemplates)
            {
                parentRoom = !parent.IsRoom && parent.FolderType != FolderType.RoomTemplates && !parent.ProviderEntry ? await GetListedFolderRoomAsync(folderDao, parent) : parent;

                parent.ParentRoomType = parentRoom.FolderType;
                parent.ParentRoomCreatedBy = parentRoom.CreateBy;
            }

            if (parent.FolderType == FolderType.AiRoom)
            {
                withSubfolders = false;

                parent = searchArea switch
                {
                    SearchArea.Knowledge => await folderDao.GetFoldersAsync(parent.Id, FolderType.Knowledge)
                        .FirstOrDefaultAsync(),
                    SearchArea.ResultStorage => await folderDao.GetFoldersAsync(parent.Id, FolderType.ChatOutputs)
                        .FirstOrDefaultAsync(),
                    _ => parent
                };

                parentId = parent.Id;
            }
        }
        catch (Exception e)
        {
            if (parent is { ProviderEntry: true } && !IsOwnRefusal(e))
            {
                throw GenerateException(ThirdPartyFolderUnavailable(e));
            }

            throw GenerateException(e);
        }

        if (folderDao is ICacheFolderDao<T> && parent is { ProviderEntry: false })
        {
            // The path of the listed folder is built below from the chain of its parents, and the access check asks
            // for the chain of its parent, which is the beginning of that chain. Read here, before both, the chain
            // is kept by the folder cache of a request for the folder and for each ancestor in it (ParentChainMemoTests).
            await folderDao.GetParentFoldersAsync(parent.Id).LastOrDefaultAsync();
        }

        await privateRoomsGate.ThrowIfHiddenAsync(parent, parentRoom);

        if (!await fileSecurity.CanReadAsync(parent))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_ViewFolder);
        }

        if (parent.RootFolderType == FolderType.TRASH && !Equals(parent.Id, await globalFolderHelper.FolderTrashAsync))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_ViewTrashItem);
        }

        if (parent.FolderType is FolderType.FormFillingFolderDone or FolderType.FormFillingFolderInProgress)
        {
            if (parent.ShareRecord is { Share: FileShare.FillForms })
            {
                subjectId = authContext.CurrentAccount.ID;
            }
        }

        if (orderBy == null)
        {
            orderBy = await filesSettingsHelper.GetDefaultOrder();
        }
        else if (orderBy.SortedBy != SortedByType.CustomOrder)
        {
            // The stored order is the order of one room with indexing, not a preference for the folders that have none:
            // it is not remembered as the sort of the user's later listings.
            await filesSettingsHelper.SetDefaultOrder(orderBy);
        }

        // The share root is the only folder of type SHARE, so the type check is the same test as comparing ids,
        // minus the side effect: the FolderShareAsync getter creates the root when it is missing, which made every
        // first listing in a tenant pay for a folder insert under a distributed lock.
        if (parent.FolderType == FolderType.SHARE && orderBy.SortedBy == SortedByType.DateAndTime)
        {
            orderBy.SortedBy = SortedByType.New;
        }

        searchArea = parent.FolderType switch
        {
            FolderType.Archive => SearchArea.Archive,
            // Virtual Rooms and Form Filling Rooms templates share the same physical RoomTemplates root,
            // so the requested FormTemplates area must be preserved to keep the split.
            FolderType.RoomTemplates => searchArea == SearchArea.FormTemplates ? SearchArea.FormTemplates : SearchArea.Templates,
            FolderType.AiAgents => SearchArea.AiAgents,
            FolderType.AiHub => SearchArea.AiHub,
            FolderType.Forms => SearchArea.Forms,
            FolderType.PrivateRooms => SearchArea.PrivateRooms,
            _ => searchArea
        };

        if (parent.FolderType is FolderType.Forms or FolderType.PrivateRooms)
        {
            // Forms and private rooms are virtual sections anchored on an empty folder: their rooms are resolved from the
            // VirtualRooms tree. Browsing it with subfolders would expand the whole VirtualRooms subtree
            // (including the container itself and other rooms' content), so it is kept as a flat room list.
            withSubfolders = false;
        }

        if (parent.FolderType == FolderType.RoomTemplates)
        {
            // The templates listing always goes through the "for me" branch, where the subfolders query is
            // built from shared entries only and loses the templates created by the current user (they are
            // visible through the CreateBy condition that exists only in the flat query). The section is a
            // flat list of templates anyway, so subfolder expansion is disabled.
            withSubfolders = false;
        }

        int total;
        IEnumerable<FileEntry> entries;

        try
        {
            (entries, total) = await entryManager.GetEntriesAsync(
                parent,
                parentRoom,
                from,
                count,
                filterTypes,
                subjectGroup,
                subjectId,
                sharedBy,
                searchText,
                extension,
                searchInContent,
                withSubfolders,
                orderBy,
                roomId,
                searchArea,
                withoutTags,
                tagNames,
                excludeSubject,
                provider,
                subjectOwnerIdGuid,
                applyFilterOption,
                quotaFilter,
                storageFilter,
                formsItemDto,
                location,
                groupId,
                privacyFilter,
                folderType,
                withAiFolder, metadataFilter, aiHubRootProjects);
        }
        catch (Exception e)
        {
            if (parent.ProviderEntry && !IsOwnRefusal(e))
            {
                throw GenerateException(ThirdPartyFolderUnavailable(e));
            }

            throw GenerateException(e);
        }

        var breadCrumbsTask = breadCrumbsManager.GetBreadCrumbsAsync(parentId, folderDao);
        var shareableTask = fileSharing.CanSetAccessAsync(parent);
        var newTask = fileMarker.GetRootFoldersIdMarkedAsNewAsync(parentId);
        var breadCrumbs = await breadCrumbsTask;

        if (parentRoom != null && breadCrumbs.Count >= 2)
        {
            if (breadCrumbs[0] is Folder<T> { FolderType: FolderType.VirtualRooms } && breadCrumbs[1] is Folder<T> { IsRoom: false })
            {
                breadCrumbs[0] = await folderDao.GetFolderAsync(await globalFolderHelper.GetFolderShareAsync<T>());
            }
        }

        parent.Shareable =
            parent.FolderType == FolderType.SHARE ||
            parent.RootFolderType == FolderType.Privacy ||
            await shareableTask;

        var entriesCountBeforeFilter = entries.Count();

        entries = await entries
            .ToAsyncEnumerable()
            .Where(async (x, _) =>
        {
            if (x.FileEntryType == FileEntryType.Folder)
            {
                return true;
            }

            if (x is File<string> f1)
            {
                return !await fileConverter.IsConverting(f1);
            }

            return x is File<int> f2 && !await fileConverter.IsConverting(f2);
        }).ToListAsync();

        total -= entriesCountBeforeFilter - entries.Count();

        if (parentRoom != null)
        {
            entries = entries.Select(r =>
            {
                r.ParentRoomType = parentRoom.FolderType;
                r.ParentRoomCreatedBy = parentRoom.CreateBy;
                return r;
            });
        }

        if (parent.FolderType == FolderType.Recent && searchArea == SearchArea.RecentByLinks)
        {
            parent.Title = FilesUCResource.Files;
        }

        var result = new DataWrapper<T>
        {
            Total = total,
            Entries = entries.ToList(),
            FolderPathParts =
            [
                ..breadCrumbs.Select(object (f) =>
                {
                    if (f.FileEntryType != FileEntryType.Folder)
                    {
                        return 0;
                    }

                    switch (f)
                    {
                        case Folder<string> f1:
                            return new { f1.Id, f1.Title, RoomType = DocSpaceHelper.MapToRoomType(f1.FolderType), f1.FolderType };
                        case Folder<int> f2:
                            {
                                var title = f2.FolderType is FolderType.Recent && searchArea == SearchArea.RecentByLinks
                                    ? FilesUCResource.Files
                                    : f2.Title;

                                return new { f2.Id, title, RoomType = DocSpaceHelper.MapToRoomType(f2.FolderType), f2.FolderType };
                            }
                    }

                    return 0;
                })
            ],
            FolderInfo = parent,
            New = await newTask,
            ParentRoom = parentRoom
        };

        // Reading a folder's content is the folder-level analogue of GetRoomInfoAsync: everything
        // that was new in it up to this moment stops being new for the caller, synchronously, so the
        // very next news read already reflects the visit. Section roots (Rooms, Archive, Recent, ...)
        // are only containers - opening them must not consume the per-room badges.
        if (parent.IsRoom || parent.FolderType is FolderType.DEFAULT or FolderType.Ai)
        {
            await fileMarker.RemoveMarkAsNewAsync(parent);
        }

        return result;
    }

    public async Task<List<FileEntry>> GetItemsAsync<TId>(IEnumerable<TId> filesId, IEnumerable<TId> foldersId, FilterType filter, bool subjectGroup, Guid? subjectId = null, string search = "")
    {
        subjectId ??= Guid.Empty;

        var entries = AsyncEnumerable.Empty<FileEntry<TId>>();

        var folderDao = daoFactory.GetFolderDao<TId>();
        var fileDao = daoFactory.GetFileDao<TId>();

        entries = entries.Concat(fileSecurity.FilterReadAsync(folderDao.GetFoldersAsync(foldersId)));
        entries = entries.Concat(fileSecurity.FilterReadAsync(fileDao.GetFilesAsync(filesId)));
        entries = entryManager.FilterEntries(entries, filter, subjectGroup, subjectId.Value, search, true);

        var result = new List<FileEntry>();
        var files = new List<File<TId>>();
        var folders = new List<Folder<TId>>();

        await foreach (var fileEntry in entries)
        {
            if (fileEntry is File<TId> file)
            {
                if (fileEntry.RootFolderType == FolderType.USER
                    && !Equals(fileEntry.RootCreateBy, authContext.CurrentAccount.ID)
                    && !await fileSecurity.CanReadAsync(await folderDao.GetFolderAsync(file.FolderIdDisplay)))
                {
                    file.FolderIdDisplay = await globalFolderHelper.GetFolderShareAsync<TId>();
                }

                if (!Equals(file.Id, default(TId)))
                {
                    files.Add(file);
                }
            }
            else if (fileEntry is Folder<TId> folder)
            {
                if (fileEntry.RootFolderType == FolderType.USER
                    && !Equals(fileEntry.RootCreateBy, authContext.CurrentAccount.ID)
                    && !await fileSecurity.CanReadAsync(await folderDao.GetFolderAsync(folder.FolderIdDisplay)))
                {
                    folder.FolderIdDisplay = await globalFolderHelper.GetFolderShareAsync<TId>();
                }

                if (!Equals(folder.Id, default(TId)))
                {
                    folders.Add(folder);
                }
            }

            result.Add(fileEntry);
        }

        await entryStatusManager.SetStatusAsync(files, folders);

        return result;
    }

    public async Task<Folder<T>> CreateFolderAsync<T>(T parentId, string title)
    {
        var folder = await InternalCreateFolderAsync(parentId, title);

        await socketManager.CreateFolderAsync(folder);

        var folderDao = daoFactory.GetFolderDao<T>();
        var room = await folderDao.GetParentFoldersAsync(folder.Id).FirstOrDefaultAsync(f => f.IsRoom);
        if (room != null && !DocSpaceHelper.FormsFillingSystemFolders.Contains(folder.FolderType))
        {
            var userIDs = (await fileSecurity.WhoCanReadAsync(room, true)).ToList();

            if (room.CreateBy != authContext.CurrentAccount.ID)
            {
                userIDs.Add(room.CreateBy);
            }

            await notifyClient.SendFolderCreatedInRoom(room, userIDs, folder, authContext.CurrentAccount.ID);
        }

        await filesMessageService.SendAsync(MessageAction.FolderCreated, folder, folder.Title);

        await webhookManager.PublishAsync(WebhookTrigger.FolderCreated, folder);

        return folder;
    }

    public async Task<Folder<int>> CreateRoomAsync(string title, RoomType roomType, bool privacy, bool? indexing, long? quota, RoomDataLifetime lifetime, bool? denyDownload, WatermarkRequestDto watermark, string color, string cover, IEnumerable<string> tags, LogoRequest logo, ChatSettings chatSettings = null,
        bool? sendFormToExternalDB = null,
        bool? saveFormAsXLSX = null,
        IDictionary<string, StringValues> headers = null)
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        var folderType = DocSpaceHelper.MapToFolderType(roomType);

        if (folderType.IsAiHubRoom() && (privacy || indexing.HasValue || lifetime != null || denyDownload.HasValue || watermark != null || chatSettings != null ||
                                          sendFormToExternalDB.HasValue || saveFormAsXLSX.HasValue))
        {
            throw new ArgumentException(FilesCommonResource.ErrorMessage_BadRequest, nameof(roomType));
        }

        if (folderType.IsAiHubRoom())
        {
            await CheckQuotaFeatureAsync<TenantAiAgentQuotaSettings>(quota);
        }
        else
        {
            await CheckQuotaFeatureAsync<TenantRoomQuotaSettings>(quota);
        }

        await CheckPublicRoomCreationAsync(folderType);
        await CheckKnowledgeRoomCreationAsync(folderType);
        await CheckAiProjectRoomCreationAsync(folderType);

        if (folderType.IsAiHubRoom())
        {
            var aiHubId = await globalFolderHelper.GetFolderAiHubAsync();

            return await CreateRoomAsync(async () =>
            {
                await using (await distributedLockProvider.TryAcquireFairLockAsync(LockKeyHelper.GetAIAgentsCountCheckKey(tenantId)))
                {
                    await countAIAgentChecker.CheckAppend();
                    return await InternalCreateFolderAsync(aiHubId, title, folderType, privacy, indexing, quota, lifetime, denyDownload, watermark, color, cover, tags, logo, chatSettings, sendFormToExternalDB, saveFormAsXLSX, headers);
                }
            }, headers);
        }

        var parentId = await globalFolderHelper.GetFolderVirtualRooms();

        return await CreateRoomAsync(async () =>
        {
            await using (await distributedLockProvider.TryAcquireFairLockAsync(LockKeyHelper.GetRoomsCountCheckKey(tenantId)))
            {
                await countRoomChecker.CheckAppend();
                return await InternalCreateFolderAsync(parentId, title, folderType, privacy, indexing, quota, lifetime, denyDownload, watermark, color, cover, tags, logo, chatSettings, sendFormToExternalDB, saveFormAsXLSX, headers);
            }
        }, headers);
    }

    public async Task<Folder<int>> CreateAiAgentAsync(string title, bool privacy, bool? indexing, long? quota, RoomDataLifetime lifetime, bool? denyDownload, WatermarkRequestDto watermark, string color, string cover, IEnumerable<string> tags, LogoRequest logo, ChatSettings chatSettings,
        bool? sendFormToExternalDB = null,
        bool? saveFormAsXLSX = null)
    {
        await CheckQuotaFeatureAsync<TenantRoomQuotaSettings>(quota);

        var tenantId = tenantManager.GetCurrentTenantId();
        var parentId = await globalFolderHelper.GetFolderAiAgentsAsync();

        return await CreateRoomAsync(async () =>
        {
            await using (await distributedLockProvider.TryAcquireFairLockAsync(LockKeyHelper.GetAIAgentsCountCheckKey(tenantId)))
            {
                await countAIAgentChecker.CheckAppend();
                return await InternalCreateFolderAsync(parentId, title, FolderType.AiRoom, privacy, indexing, quota, lifetime, denyDownload, watermark, color, cover, tags, logo, chatSettings, sendFormToExternalDB, saveFormAsXLSX);
            }
        });
    }

    /// <summary>The creator needs a key to wrap the keys of the files with, and the editors have to be able to open them.</summary>
    private async Task DemandPrivateRoomCanBeCreatedAsync()
    {
        await encryptionLoginProvider.ThrowIfKeysAreNotSetAsync(authContext.CurrentAccount.ID);

        if (!await documentServiceEncryptionChecker.IsSupportedAsync())
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_DocServiceEncryptionNotSupported);
        }
    }

    public async Task<Folder<string>> CreateThirdPartyRoomAsync(string title, RoomType roomType, string parentId, bool privacy, bool? indexing, bool createAsNewFolder, bool? denyDownload, string color, string cover, IEnumerable<string> tags, LogoRequest logo)
    {
        // A connected storage has nowhere to keep the keys of its files, and its string ids do not fit the wrapping of
        // those keys on the client, so nobody could ever open what is put into such a room.
        if (privacy)
        {
            throw new ArgumentException(FilesCommonResource.ErrorMessage_PrivateRoomOnThirdPartyNotSupported);
        }

        var tenantId = tenantManager.GetCurrentTenantId();

        var folderDao = daoFactory.GetFolderDao<string>();
        var providerDao = daoFactory.ProviderDao;

        var parent = await folderDao.GetFolderAsync(parentId);

        // An id that names no third-party folder - a plain internal folder id, or a well-formed but
        // unknown provider id - used to dereference null here and end the request as 500.
        if (parent == null)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        var providerInfo = await providerDao.GetProviderInfoAsync(parent.ProviderId);

        if (providerInfo == null)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        // Only the owner of the connection may turn it into a room, as only the owner may update it,
        // and only someone who may create rooms at all: the regular room creation demands the same right
        // on the Rooms root.
        if (providerInfo.Owner != authContext.CurrentAccount.ID)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        var roomsRoot = await daoFactory.GetFolderDao<int>().GetFolderAsync(await globalFolderHelper.FolderVirtualRoomsAsync);
        if (!await fileSecurity.CanCreateAsync(roomsRoot))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }

        if (providerInfo.RootFolderType != FolderType.VirtualRooms)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_InvalidProvider);
        }

        if (providerInfo.FolderId != null)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_ProviderAlreadyConnect);
        }

        var folderType = DocSpaceHelper.MapToFolderType(roomType);

        if (folderType.IsAiHubRoom())
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }

        await CheckPublicRoomCreationAsync(folderType);

        var room = await CreateRoomAsync(async () =>
        {
            await using (await distributedLockProvider.TryAcquireFairLockAsync(LockKeyHelper.GetRoomsCountCheckKey(tenantId)))
            {
                await countRoomChecker.CheckAppend();

                var folder = parent;

                if (createAsNewFolder)
                {
                    try
                    {
                        folder = await InternalCreateFolderAsync(parentId, title, folderType, false, indexing, denyDownload: denyDownload, color: color, cover: cover, names: tags, logo: logo);
                    }
                    // a full storage keeps its own reason instead of "this folder cannot be used":
                    // the folder is fine, the user only has to free space in the storage
                    catch (Exception ex) when (ex is not ThirdPartyStorageQuotaException)
                    {
                        // the user reads only that the folder cannot be used; the cause rides along as the inner
                        // exception, whose message the error handler logs (the response shows only this message)
                        throw new InvalidOperationException(FilesCommonResource.ErrorMessage_InvalidThirdPartyFolder, ex);
                    }
                }

                await providerDao.UpdateRoomProviderInfoAsync(new ProviderData
                {
                    Id = providerInfo.ProviderId,
                    Title = title,
                    FolderId = folder.Id,
                    FolderType = folderType,
                    Private = privacy,
                    Color = color,
                    Cover = cover
                });

                folder.SettingsCover = cover;
                folder.SettingsColor = color;
                folder.FolderType = folderType;
                folder.RootFolderType = FolderType.VirtualRooms;
                folder.FolderIdDisplay = IdConverter.Convert<string>(await globalFolderHelper.FolderVirtualRoomsAsync);

                return folder;
            }
        });

        return room;
    }

    /// <summary>
    /// Checks that the current user may turn <paramref name="roomId"/> into a template. Creating a
    /// template runs as a background operation, so this has to be called before the operation is
    /// queued — otherwise the caller gets a successful response for work that is bound to fail.
    /// </summary>
    public async Task<Folder<int>> CheckCanCreateRoomTemplateAsync(int roomId, long? quota = null)
    {
        var folderDao = daoFactory.GetFolderDao<int>();
        var room = await folderDao.GetFolderAsync(roomId);

        // A room that does not exist - or was deleted, and so no longer lives under "Rooms" - is
        // reported as missing. Answering "access denied" for it told the caller their permissions
        // were the problem and hid a plain typo in the id. An archived room is the other case: it is
        // still there and the caller can still see it, it just cannot be turned into a template, so
        // that stays a refusal.
        if (room is not { IsRoom: true })
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (room.FolderType.IsAiHubRoom() || room.SettingsPrivate)
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }

        if (room.RootId == await globalFolderHelper.FolderArchiveAsync)
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_ViewFolder);
        }

        if (room.RootId != await globalFolderHelper.FolderVirtualRoomsAsync)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (!await fileSecurity.CanEditRoomAsync(room))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_ViewFolder);
        }

        await CheckQuotaFeatureAsync(room, quota);

        return room;
    }

    /// <summary>
    /// Resolves <paramref name="templateId"/> to a room template, or reports it missing. The public
    /// settings endpoints address templates only: pointed at an ordinary room they used to answer as
    /// though that room were a template.
    /// </summary>
    public async Task<Folder<int>> CheckIsRoomTemplateAsync(int templateId)
    {
        var folderDao = daoFactory.GetFolderDao<int>();
        var template = await folderDao.GetFolderAsync(templateId);

        if (template is not { IsRoom: true } || template.RootId != await globalFolderHelper.FolderRoomTemplatesAsync)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        return template;
    }

    /// <summary>
    /// Checks that the current user may read <paramref name="templateId"/> and is allowed to create
    /// rooms at all. Same reason as <see cref="CheckCanCreateRoomTemplateAsync"/>: the work itself
    /// happens in the background.
    /// </summary>
    public async Task CheckCanCreateRoomFromTemplateAsync(int templateId, long? quota = null, bool? @private = null)
    {
        var folderDao = daoFactory.GetFolderDao<int>();
        var template = await folderDao.GetFolderAsync(templateId);

        // Missing template and inaccessible template are different answers - see
        // CheckCanCreateRoomTemplateAsync for why they were worth separating.
        if (template is not { IsRoom: true } || template.RootId != await globalFolderHelper.FolderRoomTemplatesAsync)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        // The files of a template are copied in the clear, which a private room must never hold.
        if (@private ?? template.SettingsPrivate)
        {
            throw new ArgumentException(FilesCommonResource.ErrorMessage_PrivateRoomFromTemplate);
        }

        if (!await fileSecurity.CanReadAsync(template))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_ViewFolder);
        }

        // Reading a template is not enough: the room still lands in the "Rooms" section, which a
        // User or a Guest may not create in.
        var roomsRoot = await folderDao.GetFolderAsync(await globalFolderHelper.FolderVirtualRoomsAsync);

        if (!await fileSecurity.CanCreateAsync(roomsRoot))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }

        await CheckQuotaFeatureAsync(template, quota);
    }

    /// <summary>
    /// A quota may only be requested while the matching per-entity quota feature is on. For the
    /// template operations the quota itself is applied at the end of the background job; the toggle
    /// is validated up front so the caller gets a synchronous refusal instead of an operation that
    /// fails after all the copying is done. The toggle is picked by the entity's own kind, so a
    /// room of the AI rooms section reaching this path is gated by the agent feature, not the room one.
    /// </summary>
    private async Task CheckQuotaFeatureAsync<T>(Folder<T> entity, long? quota)
    {
        if (entity.FolderType.IsAiHubRoom())
        {
            await CheckQuotaFeatureAsync<TenantAiAgentQuotaSettings>(quota);
        }
        else
        {
            await CheckQuotaFeatureAsync<TenantRoomQuotaSettings>(quota);
        }
    }

    private async Task CheckQuotaFeatureAsync<TSettings>(long? quota) where TSettings : TenantEntityQuotaSettings, ISettings<TSettings>
    {
        if (!quota.HasValue)
        {
            return;
        }

        var quotaSettings = await settingsManager.LoadAsync<TSettings>();
        if (!quotaSettings.EnableQuota)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }
    }

    public async Task<Folder<int>> CreateRoomTemplateAsync(int roomId, string title, IEnumerable<string> tags, LogoRequest logo, string cover, string color)
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        var parentId = await globalFolderHelper.FolderRoomTemplatesAsync;
        var room = await CheckCanCreateRoomTemplateAsync(roomId);

        WatermarkRequestDto watermarkRequestDto = null;
        if (room.SettingsWatermark != null)
        {
            watermarkRequestDto = new WatermarkRequestDto
            {
                Text = room.SettingsWatermark.Text,
                Additions = room.SettingsWatermark.Additions,
                Rotate = room.SettingsWatermark.Rotate,
                ImageUrl = room.SettingsWatermark.ImageUrl,
                ImageScale = room.SettingsWatermark.ImageScale,
                ImageHeight = room.SettingsWatermark.ImageHeight,
                ImageWidth = room.SettingsWatermark.ImageWidth
            };
        }

        return await CreateRoomAsync(async () =>
        {
            await using (await distributedLockProvider.TryAcquireFairLockAsync(LockKeyHelper.GetRoomsCountCheckKey(tenantId)))
            {
                return await InternalCreateFolderAsync(parentId, title, room.FolderType, room.SettingsPrivate, room.SettingsIndexing, room.SettingsQuota, room.SettingsLifetime, room.SettingsDenyDownload, watermarkRequestDto, color, cover, tags, logo);
            }
        });
    }

    public async Task<Folder<int>> CreateRoomFromTemplateAsync(int templateId,
        string title,
        IEnumerable<string> tags,
        LogoRequest logo,
        string cover,
        string color,
        bool? indexing,
        bool? denyDownload,
        RoomLifetime lifetime,
        WatermarkRequest watermark,
        bool? @private)
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        var parentId = await globalFolderHelper.FolderVirtualRoomsAsync;
        var folderDao = daoFactory.GetFolderDao<int>();

        await CheckCanCreateRoomFromTemplateAsync(templateId, @private: @private);

        var template = await folderDao.GetFolderAsync(templateId);

        await CheckPublicRoomCreationAsync(template.FolderType);

        if (template.FolderType.IsAiHubRoom())
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }

        WatermarkRequestDto watermarkDto = null;
        if (watermark != null)
        {
            watermarkDto = new WatermarkRequestDto
            {
                Text = watermark.Text,
                Additions = watermark.Additions,
                Rotate = watermark.Rotate,
                ImageUrl = watermark.ImageUrl,
                ImageScale = watermark.ImageScale,
                ImageHeight = watermark.ImageHeight,
                ImageWidth = watermark.ImageWidth
            };
        }

        RoomDataLifetime lifeTimeSetting = null;
        if (lifetime != null)
        {
            lifeTimeSetting = new RoomDataLifetime
            {
                DeletePermanently = lifetime.DeletePermanently,
                Enabled = lifetime.Enabled,
                Period = lifetime.Period,
                Value = lifetime.Value,
                StartDate = DateTime.UtcNow
            };
        }

        var settingIndex = indexing ?? template.SettingsIndexing;
        var settingDenyDownload = denyDownload ?? template.SettingsDenyDownload;
        var settingPrivate = @private ?? template.SettingsPrivate;

        // Every other setting falls back to the template's own value; the tags did not, so a caller
        // who named none got a room with an empty tag list instead of the template's tags.
        if (tags == null || !tags.Any())
        {
            tags = await daoFactory.GetTagDao<int>()
                .GetTagsAsync(template.Id, FileEntryType.Folder, TagType.Custom)
                .Select(t => t.Name)
                .ToListAsync();
        }

        return await CreateRoomAsync(async () =>
        {
            await using (await distributedLockProvider.TryAcquireFairLockAsync(LockKeyHelper.GetRoomsCountCheckKey(tenantId)))
            {
                await countRoomChecker.CheckAppend();
                return await InternalCreateFolderAsync(parentId, title, template.FolderType, settingPrivate, settingIndex, template.SettingsQuota, lifeTimeSetting, settingDenyDownload, watermarkDto, color, cover, tags, logo);
            }
        });
    }

    /// <summary>
    /// Takes the room the factory saved, then makes its default external link and announces it. An announcement made
    /// here that fails (an audit record, the webhook, the socket event) is logged and the room is still returned: a
    /// caller that undoes its own work has to know of the room it would leave behind. The default external link is not
    /// an announcement: a failure to make it reaches the caller, and the room stays saved. The audit records written
    /// here carry <paramref name="headers"/>, or those of the current request when it is null; a record the factory
    /// writes (the tags of the room) carries the headers the factory is given.
    /// </summary>
    private async Task<Folder<T>> CreateRoomAsync<T>(Func<Task<Folder<T>>> folderFactory, IDictionary<string, StringValues> headers = null)
    {
        ArgumentNullException.ThrowIfNull(folderFactory);

        var folder = await folderFactory();
        if (folder == null)
        {
            return null;
        }

        async Task AnnounceAsync(Func<Task> announcement)
        {
            try
            {
                await announcement();
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                _logger.WarningCanNotAnnounceCreatedRoom(folder.Id.ToString(), e);
            }
        }

        Task SendAuditAsync(MessageAction action, params string[] description)
        {
            return AnnounceAsync(() => headers == null
                ? filesMessageService.SendAsync(action, folder, description)
                : filesMessageService.SendAsync(action, folder, headers, description));
        }

        await SendAuditAsync(folder.FolderType.RoomCreatedAction(), folder.Title);

        await AnnounceAsync(() => webhookManager.PublishAsync(folder.FolderType.RoomCreatedWebhook(), folder));

        // createIfNotExist: false — a missing room-templates root cannot be the parent of anything
        if (folder.ParentId is int parent && parent == await globalFolderHelper.GetFolderRoomTemplatesAsync(false))
        {
        }
        else
        {
            switch (folder.FolderType)
            {
                case FolderType.PublicRoom:
                    await SetExternalLinkAsync(folder, Guid.NewGuid(), FileShare.Read, FilesCommonResource.DefaultExternalLinkTitle, primary: true);
                    break;
                case FolderType.FillingFormsRoom:
                    var fillFormLinkInternal = await filesSettingsHelper.GetDefaultShareLinkInternal();
                    await SetExternalLinkAsync(folder, Guid.NewGuid(), FileShare.FillForms, FilesCommonResource.FillOutExternalLinkTitle, primary: true, requiredAuth: fillFormLinkInternal);
                    break;
            }
        }

        await AnnounceAsync(() => socketManager.CreateFolderAsync(folder));

        if (folder.ProviderEntry)
        {
            return folder;
        }

        if (folder.SettingsIndexing)
        {
            await SendAuditAsync(MessageAction.RoomIndexingEnabled);
        }

        if (folder.SettingsDenyDownload)
        {
            await SendAuditAsync(MessageAction.RoomDenyDownloadEnabled, folder.Title);
        }

        if (folder.SettingsLifetime != null)
        {
            await SendAuditAsync(
                MessageAction.RoomLifeTimeSet,
                folder.SettingsLifetime.Value.ToString(),
                folder.SettingsLifetime.Period.ToStringFast(),
                folder.SettingsLifetime.DeletePermanently.ToString());
        }

        if (folder.SettingsWatermark != null)
        {
            await SendAuditAsync(MessageAction.RoomWatermarkSet, folder.Title);
        }

        return folder;
    }

    private async Task<Folder<T>> InternalCreateFolderAsync<T>(
        T parentId,
        string title,
        FolderType folderType = FolderType.DEFAULT,
        bool privacy = false,
        bool? indexing = false,
        long? quota = TenantEntityQuotaSettings.DefaultQuotaValue,
        RoomDataLifetime lifetime = null,
        bool? denyDownload = false,
        WatermarkRequestDto watermark = null,
        string color = null,
        string cover = null,
        IEnumerable<string> names = null,
        LogoRequest logo = null,
        ChatSettings chatSettings = null,
        bool? sendFormToExternalDB = null,
        bool? saveFormAsXLSX = null,
        IDictionary<string, StringValues> headers = null)
    {
        title = title?.Trim();

        ArgumentException.ThrowIfNullOrEmpty(title);
        ArgumentNullException.ThrowIfNull(parentId);

        var folderDao = daoFactory.GetFolderDao<T>();

        var parent = await folderDao.GetFolderAsync(parentId);
        var isRoom = folderType.IsRoom();

        if (parent == null)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (parent.FolderType == FolderType.RoomTemplates)
        {
            if (!await fileSecurity.CanCreateFromAsync(parent))
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_Create);
            }
        }
        else
        {
            if (!await fileSecurity.CanCreateAsync(parent))
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_Create);
            }
        }

        if (parent.RootFolderType == FolderType.Archive)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_UpdateArchivedRoom);
        }

        if (parent.FolderType == FolderType.Archive)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        if (!isRoom && parent.FolderType is FolderType.VirtualRooms or FolderType.AiAgents or FolderType.AiProjectRoom or FolderType.AiHub or FolderType.Forms or FolderType.PrivateRooms or FolderType.Knowledge or FolderType.KnowledgeRoom or FolderType.InstructionsRoom)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }

        if (isRoom && (parent.FolderType == FolderType.AiHub) != folderType.IsAiHubRoom())
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }

        if (isRoom && privacy)
        {
            // A Public and a Form filling room make an external link of their own, and an AI agent is used by people
            // who hold no key: nobody could open what such a room keeps. Refused before anything is saved.
            if (folderType is FolderType.PublicRoom or FolderType.FillingFormsRoom or FolderType.AiRoom)
            {
                throw new ArgumentException(FilesCommonResource.ErrorMessage_PrivateRoomTypeNotSupported);
            }

            await privateRoomsGate.DemandEnabledAsync();
            await DemandPrivateRoomCanBeCreatedAsync();

            // Indexing and a watermark need the content in the clear, which the server does not have,
            // and a lifetime would have it delete encrypted files on its own.
            if (indexing == true || lifetime is { Enabled: not false } || watermark is { Enabled: not false })
            {
                throw new ArgumentException(FilesCommonResource.ErrorMessage_BadRequest);
            }
        }

        var tenantId = tenantManager.GetCurrentTenantId();

        var tenantSpaceQuota = await tenantManager.GetTenantQuotaAsync(tenantId);
        var maxTotalSize = tenantSpaceQuota?.MaxTotalSize ?? -1;

        if (maxTotalSize < quota)
        {
            throw new InvalidOperationException(Resource.RoomQuotaGreaterPortalError);
        }

        try
        {
            var newFolder = serviceProvider.GetService<Folder<T>>();
            newFolder.Title = title;
            newFolder.ParentId = parent.Id;
            newFolder.FolderType = folderType;
            newFolder.SettingsPrivate = parent.SettingsPrivate ? parent.SettingsPrivate : privacy;
            newFolder.SettingsColor = string.IsNullOrEmpty(color) ? roomLogoManager.GetRandomColour() : color;

            if (indexing.HasValue)
            {
                newFolder.SettingsIndexing = indexing.Value;
            }

            if (denyDownload.HasValue)
            {
                newFolder.SettingsDenyDownload = denyDownload.Value;
            }

            if (quota.HasValue)
            {
                newFolder.SettingsQuota = quota.Value;
            }

            if (sendFormToExternalDB.HasValue)
            {
                newFolder.SettingsSendFormToExternalDB = sendFormToExternalDB.Value;
            }

            if (chatSettings != null)
            {
                newFolder.ChatSettings = new ChatSettings
                {
                    Prompt = chatSettings.Prompt
                };
            }

            newFolder.SettingsLifetime = lifetime;
            _ = RoomLogoManager.ColorChanged(color, newFolder);
            _ = await RoomLogoManager.CoverChanged(cover, newFolder);

            if (folderType == FolderType.FillingFormsRoom)
            {
                newFolder.SettingsSaveFormAsXLSX = saveFormAsXLSX ?? true;
            }

            T folderId;

            if (folderType == FolderType.AiRoom)
            {
                var knowledge = serviceProvider.GetService<Folder<T>>();
                knowledge.Title = FilesCommonResource.KnowledgeFolder;
                knowledge.FolderType = FolderType.Knowledge;

                var resultStorage = serviceProvider.GetService<Folder<T>>();
                resultStorage.Title = FilesCommonResource.ChatOutputsFolder;
                resultStorage.FolderType = FolderType.ChatOutputs;

                folderId = await folderDao.SaveFolderAsync(newFolder, [knowledge, resultStorage]);
            }
            else
            {
                folderId = await folderDao.SaveFolderAsync(newFolder);
            }

            if (watermark != null)
            {
                try
                {
                    await watermarkManager.SetWatermarkAsync(newFolder, watermark);
                }
                catch (Exception)
                {
                }
            }


            var folder = await folderDao.GetFolderAsync(folderId);

            if (logo != null)
            {
                await roomLogoManager.SaveLogo(logo.TmpFile, logo.X, logo.Y, logo.Width, logo.Height, folder, folderDao);
            }

            var tagDao = daoFactory.GetTagDao<T>();

            if (names != null)
            {
                var tagsInfos = await tagDao.GetTagsInfoAsync(names, TagType.Custom).ToListAsync();
                var notFoundTags = names?.Where(x => tagsInfos.All(r => r.Name != x));

                if (notFoundTags != null)
                {
                    foreach (var tagInfo in notFoundTags)
                    {
                        tagsInfos.Add(await customTagsService.CreateTagAsync(tagInfo));
                    }
                }

                if (tagsInfos.Count != 0)
                {
                    var tags = tagsInfos.Select(tagInfo => Tag.Custom(Guid.Empty, folder, tagInfo.Name));

                    await tagDao.SaveTagsAsync(tags);

                    var tagNames = string.Join(',', tags.Select(x => x.Name));

                    try
                    {
                        await (headers == null
                            ? filesMessageService.SendAsync(MessageAction.AddedRoomTags, folder, folder.Title, tagNames)
                            : filesMessageService.SendAsync(MessageAction.AddedRoomTags, folder, headers, folder.Title, tagNames));
                    }
                    catch (Exception e) when (e is not OperationCanceledException)
                    {
                        // the folder and its tags are saved: a failed audit record does not undo them
                        _logger.WarningCanNotAnnounceCreatedRoom(folder.Id.ToString(), e);
                    }
                }
            }

            if (!isRoom)
            {
                return folder;
            }

            if (folder.Id.Equals(folder.RootId))
            {
                return null;
            }

            try
            {
                var (name, value) = await tenantQuotaFeatureStatHelper.GetStatAsync<CountRoomFeature, int>();
                await quotaSocketManager.ChangeQuotaUsedValueAsync(name, value);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // the room is saved: the counter shown to open clients is refreshed by their next read
                _logger.WarningCanNotAnnounceCreatedRoom(folder.Id.ToString(), e);
            }

            return folder;
        }
        catch (Exception e)
        {
            throw GenerateException(e);
        }
    }

    /// <summary>
    /// The folder whose Markdown files are the AI chat skills of a room: the root of an Instructions room.
    /// Any other room has no skills folder and is answered as not found.
    /// </summary>
    public async Task<Folder<int>> GetRoomSkillsFolderAsync(int roomId)
    {
        var folderDao = daoFactory.GetFolderDao<int>();
        var room = await folderDao.GetFolderAsync(roomId);

        if (room is not { IsRoom: true, FolderType: FolderType.InstructionsRoom })
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (!await fileSecurity.CanReadAsync(room))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_ReadFolder);
        }

        return room;
    }

    public async Task<Folder<T>> FolderQuotaChangeAsync<T>(T folderId, long quota)
    {
        var tenantId = tenantManager.GetCurrentTenantId();

        var tenantSpaceQuota = await tenantManager.GetTenantQuotaAsync(tenantId);
        var maxTotalSize = tenantSpaceQuota?.MaxTotalSize ?? -1;

        if (maxTotalSize < quota)
        {
            throw new InvalidOperationException(Resource.RoomQuotaGreaterPortalError);
        }

        if (coreBaseSettings.Standalone)
        {
            var tenantQuotaSetting = await settingsManager.LoadAsync<TenantQuotaSettings>();
            if (tenantQuotaSetting.EnableQuota)
            {
                if (tenantQuotaSetting.Quota < quota)
                {
                    throw new InvalidOperationException(Resource.RoomQuotaGreaterPortalError);
                }
            }
        }

        var folderDao = daoFactory.GetFolderDao<T>();
        var folder = await folderDao.GetFolderAsync(folderId);
        if (folder is null)
        {
            return null;
        }

        var isRoom = folder.IsRoom;

        // The per-entity quota is a portal feature: refuse to set or reset one while it is off.
        // Each entity kind has its own toggle (same classification as CheckCustomQuotaAsync).
        TenantEntityQuotaSettings entityQuotaSettings = folder.FolderType.IsAiHubRoom()
            ? await settingsManager.LoadAsync<TenantAiAgentQuotaSettings>()
            : isRoom
                ? await settingsManager.LoadAsync<TenantRoomQuotaSettings>()
                : await settingsManager.LoadAsync<TenantUserQuotaSettings>();

        if (!entityQuotaSettings.EnableQuota)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        if (maxTotalSize < quota)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }
        var canEdit = isRoom ? folder.RootFolderType != FolderType.Archive && await fileSecurity.CanEditRoomAsync(folder)
            : await fileSecurity.CanRenameAsync(folder);

        if (!canEdit)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        if (folder.RootFolderType == FolderType.TRASH)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_ViewTrashItem);
        }

        if (folder.RootFolderType == FolderType.Archive)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_UpdateArchivedRoom);
        }

        var folderAccess = folder.Access;

        if (folder.SettingsQuota != quota)
        {
            var newFolderID = await folderDao.ChangeFolderQuotaAsync(folder, quota);
            folder = await folderDao.GetFolderAsync(newFolderID);
            folder.Access = folderAccess;
        }

        await socketManager.UpdateFolderAsync(folder);

        await webhookManager.PublishAsync(isRoom ? folder.FolderType.RoomUpdatedWebhook() : WebhookTrigger.FolderUpdated, folder);

        return folder;
    }

    public async Task<Folder<T>> UpdateRoomAsync<T>(T folderId, UpdateRoomRequest updateData)
    {
        var tenantId = tenantManager.GetCurrentTenantId();

        var tenantSpaceQuota = await tenantManager.GetTenantQuotaAsync(tenantId);
        var maxTotalSize = tenantSpaceQuota?.MaxTotalSize ?? -1;

        if (updateData.Quota != null && maxTotalSize < updateData.Quota)
        {
            throw new InvalidOperationException(Resource.RoomQuotaGreaterPortalError);
        }

        if (coreBaseSettings.Standalone)
        {
            var tenantQuotaSetting = await settingsManager.LoadAsync<TenantQuotaSettings>();
            if (tenantQuotaSetting.EnableQuota)
            {
                if (tenantQuotaSetting.Quota < updateData.Quota)
                {
                    throw new InvalidOperationException(Resource.RoomQuotaGreaterPortalError);
                }
            }
        }

        var tagDao = daoFactory.GetTagDao<T>();
        var folderDao = daoFactory.GetFolderDao<T>();

        var folder = await folderDao.GetFolderAsync(folderId);

        // Missing room, same as in SetPinnedStatusAsync: 404, not the 403 the mapping of
        // InvalidOperationException produced.
        if (folder == null)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        var isRoom = folder.IsRoom;
        var canEdit = folder.RootFolderType != FolderType.Archive && await fileSecurity.CanEditRoomAsync(folder);

        if (!canEdit)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_EditRoom);
        }

        switch (folder.RootFolderType)
        {
            case FolderType.TRASH:
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_ViewTrashItem);
            case FolderType.Archive:
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_UpdateArchivedRoom);
        }

        // Chat settings belong to an AI room and to no other kind: the field is part of that room's
        // DTO and absent everywhere else. Accepting it for any other room answered 200 and dropped it
        // silently, so the caller believed it had configured a chat that does not exist.
        // ArgumentException is what the middleware maps to 400; BadHttpRequestException is not in
        // that table and would surface as 500.
        if (updateData.ChatSettings != null && folder.FolderType != FolderType.AiRoom)
        {
            throw new ArgumentException(FilesCommonResource.ErrorMessage_BadRequest, nameof(updateData));
        }

        if (folder.FolderType.IsAiHubRoom() && (updateData.Indexing.HasValue || updateData.DenyDownload.HasValue || updateData.Lifetime != null || updateData.Watermark != null ||
                                                 updateData.SendFormToExternalDB.HasValue || updateData.SaveFormAsXLSX.HasValue))
        {
            throw new ArgumentException(FilesCommonResource.ErrorMessage_BadRequest, nameof(updateData));
        }

        // The same settings the creation of a private room refuses. Turning them off stays possible.
        if (folder.SettingsPrivate &&
            ((updateData.Indexing == true && !folder.SettingsIndexing) || updateData.Lifetime is { Enabled: not false } || updateData.Watermark is { Enabled: not false }))
        {
            throw new ArgumentException(FilesCommonResource.ErrorMessage_BadRequest, nameof(updateData));
        }

        var folderAccess = folder.Access;

        updateData.Title = updateData.Title?.Trim();

        var titleChanged = !string.Equals(folder.Title, updateData.Title, StringComparison.Ordinal) &&
                                !string.IsNullOrEmpty(updateData.Title);

        var quotaChanged = folder.SettingsQuota != updateData.Quota && updateData.Quota != null;
        var indexingChanged = updateData.Indexing.HasValue && folder.SettingsIndexing != updateData.Indexing;
        var denyDownloadChanged = updateData.DenyDownload.HasValue && folder.SettingsDenyDownload != updateData.DenyDownload;
        var lifetimeChanged = updateData.Lifetime != null;
        var watermarkChanged = updateData.Watermark != null;
        var colorChanged = updateData.Color != null && folder.SettingsColor != updateData.Color;
        var coverChanged = updateData.Cover != null && folder.SettingsCover != updateData.Cover;
        var chatSettingsChanged = updateData.ChatSettings != null;
        var sendFormToExternalDBChanged = updateData.SendFormToExternalDB.HasValue && folder.SettingsSendFormToExternalDB != updateData.SendFormToExternalDB;
        var saveFormAsXLSXChanged = updateData.SaveFormAsXLSX.HasValue && folder.SettingsSaveFormAsXLSX != updateData.SaveFormAsXLSX;

        if (titleChanged || quotaChanged || indexingChanged || denyDownloadChanged || lifetimeChanged || watermarkChanged || colorChanged || coverChanged || chatSettingsChanged || sendFormToExternalDBChanged || saveFormAsXLSXChanged)
        {
            var oldTitle = folder.Title;
            WatermarkSettings watermark = null;
            RoomDataLifetime lifetime = null;

            if (watermarkChanged)
            {
                watermark = updateData.Watermark.Map();
                watermark.ImageUrl = await watermarkManager.GetWatermarkImageUrlAsync(folder, watermark.ImageUrl);
            }

            if (lifetimeChanged)
            {
                lifetime = updateData.Lifetime.Map();
                lifetime.StartDate = DateTime.UtcNow;
            }

            var newFolderId = await folderDao.UpdateFolderAsync(
                folder,
                titleChanged ? updateData.Title : folder.Title,
                quotaChanged ? (long)updateData.Quota : folder.SettingsQuota,
                indexingChanged ? updateData.Indexing.Value : folder.SettingsIndexing,
                denyDownloadChanged ? updateData.DenyDownload.Value : folder.SettingsDenyDownload,
                lifetimeChanged ? lifetime : folder.SettingsLifetime,
                watermarkChanged ? updateData.Watermark.Enabled.HasValue && !updateData.Watermark.Enabled.Value ? null : watermark : folder.SettingsWatermark,
                colorChanged ? updateData.Color : folder.SettingsColor,
                coverChanged ? updateData.Cover : folder.SettingsCover,
                chatSettingsChanged ? updateData.ChatSettings : null,
                sendFormToExternalDBChanged ? updateData.SendFormToExternalDB.Value : folder.SettingsSendFormToExternalDB,
                saveFormAsXLSXChanged ? updateData.SaveFormAsXLSX.Value : folder.SettingsSaveFormAsXLSX);

            folder = await folderDao.GetFolderAsync(newFolderId);

            folder.Access = folderAccess;

            if (isRoom)
            {
                if (watermarkChanged)
                {
                    if (updateData.Watermark.Enabled.HasValue && !updateData.Watermark.Enabled.Value)
                    {
                        await filesMessageService.SendAsync(MessageAction.RoomWatermarkDisabled, folder, folder.Title);
                    }
                    else
                    {
                        await filesMessageService.SendAsync(MessageAction.RoomWatermarkSet, folder, folder.Title);
                    }
                }

                if (indexingChanged)
                {
                    if (updateData.Indexing.Value)
                    {
                        await ReOrderAsync(folder.Id, true, true);
                        await filesMessageService.SendAsync(MessageAction.RoomIndexingEnabled, folder);
                    }
                    else
                    {
                        await filesMessageService.SendAsync(MessageAction.RoomIndexingDisabled, folder);
                    }
                }

                if (denyDownloadChanged)
                {
                    await filesMessageService.SendAsync(updateData.DenyDownload.Value
                            ? MessageAction.RoomDenyDownloadEnabled
                            : MessageAction.RoomDenyDownloadDisabled,
                        folder, folder.Title);
                }

                if ((colorChanged || coverChanged) && !folder.SettingsHasLogo)
                {
                    await filesMessageService.SendAsync(MessageAction.RoomCoverChanged, folder, folder.Title);
                }

                if (lifetimeChanged)
                {
                    if (updateData.Lifetime.Enabled.HasValue && !updateData.Lifetime.Enabled.Value)
                    {
                        await filesMessageService.SendAsync(MessageAction.RoomLifeTimeDisabled, folder);
                    }
                    else
                    {
                        await filesMessageService.SendAsync(MessageAction.RoomLifeTimeSet, folder, lifetime.Value.ToString(), lifetime.Period.ToStringFast(),
                            lifetime.DeletePermanently.ToString());
                    }
                }

            }

            if (titleChanged)
            {
                if (isRoom)
                {
                    await filesMessageService.SendAsync(
                        folder.FolderType.RoomRenamedAction(),
                        oldTitle,
                        folder,
                        folder.Title);
                }
                else
                {
                    await filesMessageService.SendAsync(MessageAction.FolderRenamed, folder, folder.Title);
                }
            }

            if (isRoom && quotaChanged)
            {
                if (updateData.Quota >= 0)
                {
                    filesMessageService.Send(folder.FolderType.IsAiHubRoom() ? MessageAction.CustomQuotaPerAiAgentChanged : MessageAction.CustomQuotaPerRoomChanged, updateData.Quota.ToString(), [folder.Title]);
                }
                else if (updateData.Quota == -1)
                {
                    filesMessageService.Send(folder.FolderType.IsAiHubRoom() ? MessageAction.CustomQuotaPerAiAgentDisabled : MessageAction.CustomQuotaPerRoomDisabled, folder.Title);
                }
                else
                {
                    TenantEntityQuotaSettings quotaSettings = folder.FolderType.IsAiHubRoom()
                        ? await settingsManager.LoadAsync<TenantAiAgentQuotaSettings>()
                        : await settingsManager.LoadAsync<TenantRoomQuotaSettings>();
                    filesMessageService.Send(folder.FolderType.IsAiHubRoom() ? MessageAction.CustomQuotaPerAiAgentDefault : MessageAction.CustomQuotaPerRoomDefault, quotaSettings.DefaultQuota.ToString(), [folder.Title]);
                }
            }
        }

        if (updateData.Logo != null)
        {
            await roomLogoManager.SaveLogo(updateData.Logo.TmpFile, updateData.Logo.X, updateData.Logo.Y, updateData.Logo.Width, updateData.Logo.Height, folder, folderDao);
        }

        if (updateData.Tags != null)
        {
            var currentTags = await tagDao.GetTagsAsync(folder.Id, FileEntryType.Folder, TagType.Custom).ToListAsync();
            var tagsInfos = new List<TagInfo>();

            if (updateData.Tags.Any())
            {
                tagsInfos = await tagDao.GetTagsInfoAsync(updateData.Tags, TagType.Custom).ToListAsync();
                var notFoundTags = updateData.Tags.Where(x => tagsInfos.All(r => r.Name != x));

                foreach (var tagInfo in notFoundTags)
                {
                    tagsInfos.Add(await customTagsService.CreateTagAsync(tagInfo));
                }

                if (tagsInfos.Count != 0)
                {
                    var tags = tagsInfos.Select(tagInfo => Tag.Custom(Guid.Empty, folder, tagInfo.Name));

                    await tagDao.SaveTagsAsync(tags);

                    var addedTags = tags.Select(t => t.Name).Except(currentTags.Select(t => t.Name)).ToList();
                    if (addedTags.Count > 0)
                    {
                        await filesMessageService.SendAsync(MessageAction.AddedRoomTags, folder, folder.Title, string.Join(',', addedTags));
                    }
                }
            }

            var toDelete = currentTags.Where(r => tagsInfos.All(b => b.Name != r.Name)).ToList();
            await tagDao.RemoveTagsAsync(folder, toDelete.Select(t => t.Id).ToList());

            if (toDelete.Count > 0)
            {
                await filesMessageService.SendAsync(MessageAction.DeletedRoomTags, folder, folder.Title, string.Join(',', toDelete.Select(t => t.Name)));
            }
        }

        var newTags = tagDao.GetNewTagsAsync(authContext.CurrentAccount.ID, folder);
        var tag = await newTags.FirstOrDefaultAsync();
        if (tag != null)
        {
            folder.NewForMe = tag.Count;
        }

        if (folder.RootFolderType == FolderType.USER
            && !Equals(folder.RootCreateBy, authContext.CurrentAccount.ID)
            && !await fileSecurity.CanReadAsync(await folderDao.GetFolderAsync(folder.ParentId)))
        {
            folder.FolderIdDisplay = await globalFolderHelper.GetFolderShareAsync<T>();
        }

        await entryStatusManager.SetIsFavoriteFolderAsync(folder);

        await socketManager.UpdateFolderAsync(folder);

        await webhookManager.PublishAsync(isRoom ? folder.FolderType.RoomUpdatedWebhook() : WebhookTrigger.FolderUpdated, folder);

        return folder;
    }

    public async Task<Folder<T>> FolderRenameAsync<T>(T folderId, string title)
    {
        var tagDao = daoFactory.GetTagDao<T>();
        var folderDao = daoFactory.GetFolderDao<T>();
        var folder = await folderDao.GetFolderAsync(folderId);
        if (folder == null)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        var canEdit = folder.IsRoom
            ? folder.RootFolderType != FolderType.Archive && await fileSecurity.CanEditRoomAsync(folder)
            : await fileSecurity.CanRenameAsync(folder);

        if (!canEdit)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_RenameFolder);
        }

        if (await userManager.IsGuestAsync(authContext.CurrentAccount.ID))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_RenameFolder);
        }

        if (folder.RootFolderType == FolderType.TRASH)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_ViewTrashItem);
        }

        if (folder.RootFolderType == FolderType.Archive)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_UpdateArchivedRoom);
        }

        var folderAccess = folder.Access;
        var renamedFolder = folder;

        if (!string.Equals(folder.Title, title, StringComparison.Ordinal))
        {
            var oldTitle = folder.Title;
            T newFolderId = default;

            if (folder.MutableId)
            {
                await socketManager.DeleteFolder(folder, action: async () =>
                {
                    newFolderId = await folderDao.RenameFolderAsync(folder, title);
                });
            }
            else
            {
                newFolderId = await folderDao.RenameFolderAsync(folder, title);
            }

            renamedFolder = await folderDao.GetFolderAsync(newFolderId);
            renamedFolder.Access = folderAccess;

            if (renamedFolder.IsRoom)
            {
                await filesMessageService.SendAsync(
                    folder.FolderType.RoomRenamedAction(),
                    oldTitle,
                    renamedFolder,
                    renamedFolder.Title);

                await webhookManager.PublishAsync(renamedFolder.FolderType.RoomUpdatedWebhook(), renamedFolder);
            }
            else
            {
                await filesMessageService.SendAsync(MessageAction.FolderRenamed, renamedFolder, renamedFolder.Title, oldTitle);

                await webhookManager.PublishAsync(WebhookTrigger.FolderUpdated, renamedFolder);
            }

            //if (!folder.ProviderEntry)
            //{
            //    FoldersIndexer.IndexAsync(FoldersWrapper.GetFolderWrapper(ServiceProvider, folder));
            //}
        }

        var newTags = tagDao.GetNewTagsAsync(authContext.CurrentAccount.ID, renamedFolder);
        var tag = await newTags.FirstOrDefaultAsync();
        if (tag != null)
        {
            renamedFolder.NewForMe = tag.Count;
        }

        if (renamedFolder.RootFolderType == FolderType.USER
            && !Equals(renamedFolder.RootCreateBy, authContext.CurrentAccount.ID)
            && !await fileSecurity.CanReadAsync(await folderDao.GetFolderAsync(renamedFolder.ParentId)))
        {
            renamedFolder.FolderIdDisplay = await globalFolderHelper.GetFolderShareAsync<T>();
        }

        await entryStatusManager.SetIsFavoriteFolderAsync(renamedFolder);

        if (renamedFolder.MutableId)
        {
            await socketManager.CreateFolderAsync(renamedFolder);
        }
        else
        {
            await socketManager.UpdateFolderAsync(renamedFolder);
        }

        return renamedFolder;
    }

    public async Task<File<T>> GetFileAsync<T>(T fileId, int version)
    {
        var fileDao = daoFactory.GetFileDao<T>();
        await fileDao.InvalidateCacheAsync(fileId);

        var file = version > 0
            ? await fileDao.GetFileAsync(fileId, version)
            : await fileDao.GetFileAsync(fileId);
        if (file == null)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        await privateRoomsGate.ThrowIfHiddenAsync(file);

        if (!await fileSecurity.CanReadAsync(file))
        {
            await DemandAuthenticatedOrLinkAsync();
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_ReadFile);
        }

        await entryStatusManager.SetFileStatusAsync(file);
        await entryManager.SetOriginsForRecentFileAsync(file);

        var parent = await daoFactory.GetFolderDao<T>().GetFolderAsync(file.ParentId);

        if (file.RootFolderType == FolderType.USER &&
            !Equals(file.RootCreateBy, authContext.CurrentAccount.ID) &&
            !await fileSecurity.CanReadAsync(parent))
        {
            file.FolderIdDisplay = await globalFolderHelper.GetFolderShareAsync<T>();
        }

        await DetermineParentRoomType(file);

        var fileType = FileUtility.GetFileTypeByFileName(file.Title);

        if (fileType == FileType.Pdf && parent?.FolderType == FolderType.FillingFormsRoom)
        {
            var ace = await fileSharing.GetPureSharesAsync(parent, new List<Guid> { authContext.CurrentAccount.ID }).FirstOrDefaultAsync();
            if (ace is { Access: FileShare.FillForms })
            {
                // Properties saved without form filling data (FormFilling null) mean "not started" too, as FileSecurity
                // reads them; dereferenced, they were a NullReferenceException (500).
                var properties = await daoFactory.GetFileDao<T>().GetProperties(file.Id);
                if (properties?.FormFilling?.StartFilling != true)
                {
                    return null;
                }
            }
        }

        return file;
    }

    public async ValueTask<File<T>> CreateNewFileAsync<T, TTemplate>(
        FileModel<T, TTemplate> fileWrapper,
        bool enableExternalExt = false,
        bool ignoreTemplates = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileWrapper.Title);
        ArgumentNullException.ThrowIfNull(fileWrapper.ParentId);

        var fileDao = daoFactory.GetFileDao<T>();
        var folderDao = daoFactory.GetFolderDao<T>();

        Folder<T> folder = null;
        if (!EqualityComparer<T>.Default.Equals(fileWrapper.ParentId, default))
        {
            folder = await folderDao.GetFolderAsync(fileWrapper.ParentId);
            var canCreate = await fileSecurity.CanCreateAsync(folder) &&
                            folder.FolderType != FolderType.VirtualRooms &&
                            folder.FolderType != FolderType.AiAgents &&
                            folder.FolderType != FolderType.AiProjectRoom &&
                            folder.FolderType != FolderType.AiHub &&
                            folder.FolderType != FolderType.RoomTemplates &&
                            folder.FolderType != FolderType.DefaultTemplates &&
                            folder.FolderType != FolderType.Archive &&
                            folder.FolderType != FolderType.Forms &&
                            folder.FolderType != FolderType.PrivateRooms &&
                            folder.FolderType != FolderType.KnowledgeRoom;

            if (!canCreate)
            {
                throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
            }
        }

        folder ??= await folderDao.GetFolderAsync(await globalFolderHelper.GetFolderMyAsync<T>());

        // No folder id and no My documents (a guest has none): the folder was dereferenced as null, a 500. Not found, as the
        // uploads into My documents (FileUploader) answer the same guest.
        if (folder == null)
        {
            throw new DirectoryNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        var file = serviceProvider.GetService<File<T>>();
        file.ParentId = folder.Id;
        file.Comment = FilesCommonResource.CommentCreate;

        if (string.IsNullOrEmpty(fileWrapper.Title))
        {
            fileWrapper.Title = UserControlsCommonResource.NewDocument + ".docx";
        }

        var title = fileWrapper.Title;
        var fileExt = FileUtility.GetFileExtension(title);

        // A genuinely unknown extension (report.xyz) and the keep-list (report.md) are created
        // verbatim: rewriting them to .docx renames the file behind the caller's back.
        var keepAsIs = !string.IsNullOrEmpty(fileExt) &&
                       (FileUtility.GetFileTypeByExtention(fileExt) == FileType.Unknown ||
                        FileUtility.ExtsKeepOnCreate.Contains(fileExt));

        if (!enableExternalExt && !keepAsIs && fileExt != fileUtility.MasterFormExtension)
        {
            fileExt = fileUtility.GetInternalExtension(title);
            if (!fileUtility.InternalExtension.ContainsValue(fileExt))
            {
                fileExt = fileUtility.InternalExtension[FileType.Document];
                file.Title = title + fileExt;
            }
            else
            {
                file.Title = FileUtility.ReplaceFileExtension(title, fileExt);
            }
        }
        else
        {
            file.Title = FileUtility.ReplaceFileExtension(title, fileExt);
        }

        if (fileWrapper.FormId != 0)
        {
            await using var stream = await oFormRequestManager.Get(fileWrapper.FormId, fileExt);
            file.ContentLength = stream.Length;

            if (FileUtility.GetFileTypeByExtention(fileExt) == FileType.Pdf)
            {
                var (cloneStreamForCheck, cloneStreamForSave) = await GetCloneMemoryStreams(stream);
                try
                {
                    file.Category = await fileChecker.CheckExtendedPDFstream(cloneStreamForCheck) ? (int)FilterType.PdfForm : (int)FilterType.Pdf;
                    file = await fileDao.SaveFileAsync(file, cloneStreamForSave);
                }
                finally
                {
                    await cloneStreamForCheck.DisposeAsync();
                    await cloneStreamForSave.DisposeAsync();
                }
            }
            else
            {
                file = await fileDao.SaveFileAsync(file, stream);
            }
        }
        else if (EqualityComparer<TTemplate>.Default.Equals(fileWrapper.TemplateId, default))
        {
            var culture = (await userManager.GetUsersAsync(authContext.CurrentAccount.ID)).GetCulture();
            var storeTemplate = await globalStore.GetStoreTemplateAsync();
            var docTemplate = await globalStore.GetNewDocTemplate(serviceProvider, storeTemplate, fileExt, culture, ignoreTemplates);

            try
            {
                file.ThumbnailStatus = Thumbnail.Creating;

                // No template exists for keep-as-is extensions: the file is created empty.
                if (!enableExternalExt && docTemplate != null)
                {
                    await using var stream = await docTemplate.GetStreamAsync();
                    file.ContentLength = docTemplate.FileSize;

                    if (FileUtility.GetFileTypeByExtention(fileExt) == FileType.Pdf)
                    {
                        var (cloneStreamForCheck, cloneStreamForSave) = await GetCloneMemoryStreams(stream);
                        try
                        {
                            file.Category = await fileChecker.CheckExtendedPDFstream(cloneStreamForCheck) ? (int)FilterType.PdfForm : (int)FilterType.Pdf;
                            file = await fileDao.SaveFileAsync(file, cloneStreamForSave, folder);
                        }
                        finally
                        {
                            await cloneStreamForCheck.DisposeAsync();
                            await cloneStreamForSave.DisposeAsync();
                        }
                    }
                    else
                    {
                        file = await fileDao.SaveFileAsync(file, stream, folder);
                    }
                }
                else
                {
                    file = await fileDao.SaveFileAsync(file, null, folder);
                }

                var counter = 0;

                if (!string.IsNullOrWhiteSpace(docTemplate?.ThumbnailPath))
                {
                    foreach (var size in thumbnailSettings.Sizes)
                    {
                        var pathThumb = $"{docTemplate.ThumbnailPath}{fileExt.Trim('.')}.{size.Width}x{size.Height}.{global.ThumbnailExtension}";

                        if (!await storeTemplate.IsFileAsync("", pathThumb))
                        {
                            break;
                        }

                        await using (var streamThumb = await storeTemplate.GetReadStreamAsync("", pathThumb, 0))
                        {
                            await (await globalStore.GetStoreAsync()).SaveAsync(fileDao.GetUniqThumbnailPath(file, size.Width, size.Height), streamThumb);
                        }

                        counter++;
                    }
                }

                if (thumbnailSettings.Sizes.Count() == counter)
                {
                    await fileDao.SetThumbnailStatusAsync(file, Thumbnail.Created);

                    file.ThumbnailStatus = Thumbnail.Created;
                }
                else
                {
                    await fileDao.SetThumbnailStatusAsync(file, Thumbnail.NotRequired);

                    file.ThumbnailStatus = Thumbnail.NotRequired;
                }
            }
            catch (Exception e)
            {
                throw GenerateException(e);
            }
        }
        else
        {
            var fileTemlateDao = daoFactory.GetFileDao<TTemplate>();
            var template = await fileTemlateDao.GetFileAsync(fileWrapper.TemplateId);

            if (template == null)
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_FileNotFound);
            }

            if (!await fileSecurity.CanReadAsync(template))
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_ReadFile);
            }

            file.ThumbnailStatus = template.ThumbnailStatus == Thumbnail.Created ? Thumbnail.Creating : Thumbnail.Waiting;

            try
            {
                await using (var stream = await fileTemlateDao.GetFileStreamAsync(template))
                {
                    file.ContentLength = template.ContentLength;

                    if (FileUtility.GetFileTypeByExtention(fileExt) == FileType.Pdf)
                    {
                        var (cloneStreamForCheck, cloneStreamForSave) = await GetCloneMemoryStreams(stream);
                        try
                        {
                            file.Category = await fileChecker.CheckExtendedPDFstream(cloneStreamForCheck) ? (int)FilterType.PdfForm : (int)FilterType.Pdf;
                            file = await fileDao.SaveFileAsync(file, cloneStreamForSave);
                        }
                        finally
                        {
                            await cloneStreamForCheck.DisposeAsync();
                            await cloneStreamForSave.DisposeAsync();
                        }
                    }
                    else
                    {
                        file = await fileDao.SaveFileAsync(file, stream);
                    }
                }

                if (template.ThumbnailStatus == Thumbnail.Created)
                {
                    foreach (var size in thumbnailSettings.Sizes)
                    {
                        await (await globalStore.GetStoreAsync()).CopyAsync(string.Empty,
                            fileTemlateDao.GetUniqThumbnailPath(template, size.Width, size.Height),
                            string.Empty,
                            fileDao.GetUniqThumbnailPath(file, size.Width, size.Height));
                    }

                    await fileDao.SetThumbnailStatusAsync(file, Thumbnail.Created);

                    file.ThumbnailStatus = Thumbnail.Created;
                }
            }
            catch (Exception e)
            {
                throw GenerateException(e);
            }
        }

        await filesMessageService.SendAsync(MessageAction.FileCreated, file, file.Title);

        await webhookManager.PublishAsync(WebhookTrigger.FileCreated, file);

        var room = await daoFactory.GetCacheFolderDao<T>().GetParentFoldersAsync(folder.Id).FirstOrDefaultAsync(f => f.IsRoom);

        if (file.IsPdf && (room?.FolderType == FolderType.VirtualDataRoom || room?.FolderType == FolderType.FillingFormsRoom))
        {
            var users = (await fileSharing.GetSharedInfoAsync(room))
                .Where(ace => ace is not { Access: FileShare.FillForms } && ace.Id != authContext.CurrentAccount.ID)
                .Select(ace => ace.Id)
                .ToList();
            if (users.Count != 0)
            {
                await fileMarker.MarkAsNewAsync(file, users);
            }
        }
        else
        {
            await fileMarker.MarkAsNewAsync(file);
        }

        await socketManager.CreateFileAsync(file);

        if (room != null && !DocSpaceHelper.FormsFillingSystemFolders.Contains(folder.FolderType))
        {
            var userIDs = (await fileSecurity.WhoCanReadAsync(room, true)).ToList();

            if (room.CreateBy != authContext.CurrentAccount.ID)
            {
                userIDs.Add(room.CreateBy);
            }

            await notifyClient.SendDocumentCreatedInRoom(room, userIDs, file, authContext.CurrentAccount.ID);
        }

        if (room is { FolderType: FolderType.PublicRoom })
        {
            // An anonymous public link starts read-only even for a form; raising it to Editing is a deliberate act
            await SetExternalLinkAsync(file, Guid.NewGuid(), FileShare.Read, title ?? FilesCommonResource.DefaultExternalLinkTitle, primary: true);
        }

        return file;
    }

    public async Task<KeyValuePair<bool, string>> TrackEditFileAsync<T>(T fileId, Guid tabId, string docKeyForTrack, bool isFinish = false)
    {
        if (!authContext.IsAuthenticated && await externalShare.GetLinkIdAsync() == Guid.Empty)
        {
            throw new AuthenticationException();
        }

        var (file, _) = await documentServiceHelper.GetCurFileInfoAsync(fileId, -1);

        if (docKeyForTrack != await documentServiceHelper.GetDocKeyAsync(fileId, -1, DateTime.MinValue) && docKeyForTrack != await documentServiceHelper.GetDocKeyAsync(file.Id, file.Version, file.ProviderEntry ? file.ModifiedOn : file.CreateOn))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        if (isFinish)
        {
            await fileTracker.RemoveAsync(fileId, tabId);
            await socketManager.StopEditAsync(fileId);
        }
        else
        {
            await entryManager.TrackEditingAsync(fileId, tabId, authContext.CurrentAccount.ID, tenantManager.GetCurrentTenant());
        }

        return new KeyValuePair<bool, string>(true, string.Empty);
    }

    public async Task<File<T>> SaveEditingAsync<T>(T fileId, string fileExtension, string fileUri, Stream stream, bool forceSave = false)
    {
        try
        {
            if (!forceSave && await fileTracker.IsEditingAloneAsync(fileId))
            {
                await fileTracker.RemoveAsync(fileId);
                await socketManager.StopEditAsync(fileId);
            }

            var file = await entryManager.SaveEditingAsync(fileId, fileExtension, fileUri, stream, forceSave: forceSave ? ForcesaveType.User : ForcesaveType.None, keepLink: true);

            if (file != null)
            {
                await filesMessageService.SendAsync(MessageAction.FileUpdated, file, file.Title);

                await webhookManager.PublishAsync(WebhookTrigger.FileUpdated, file);
            }

            return file;
        }
        catch (Exception e)
        {
            throw GenerateException(e);
        }
    }

    public async Task<File<T>> UpdateFileStreamAsync<T>(T fileId, Stream stream, string fileExtension, bool encrypted, bool forcesave)
    {
        try
        {
            if (!forcesave && await fileTracker.IsEditingAsync(fileId))
            {
                await fileTracker.RemoveAsync(fileId);
                await socketManager.StopEditAsync(fileId);
            }

            var file = await entryManager.SaveEditingAsync(fileId,
                fileExtension,
                null,
                stream,
                encrypted ? FilesCommonResource.CommentEncrypted : null,
                encrypted: encrypted,
                forceSave: forcesave ? ForcesaveType.User : ForcesaveType.None);

            if (file != null)
            {
                await filesMessageService.SendAsync(MessageAction.FileUpdated, file, file.Title);
                await socketManager.UpdateFileAsync(file);

                await webhookManager.PublishAsync(WebhookTrigger.FileUpdated, file);
            }

            return file;
        }
        catch (Exception e)
        {
            throw GenerateException(e);
        }
    }
    public async Task<File<T>> StartFillingAsync<T>(T fileId)
    {
        var fileDao = daoFactory.GetFileDao<T>();
        var folderDao = daoFactory.GetFolderDao<T>();
        var file = await fileDao.GetFileAsync(fileId);

        if (file == null)
        {
            throw new FileNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        // Every file is answered back as a FileDto, so a caller who cannot read it must not get one.
        if (!await fileSecurity.CanReadAsync(file))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_ReadFile);
        }

        // Filling hands the form to people who hold no key, and its result would be stored in the clear.
        if (file.Encrypted)
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_EditFile);
        }

        var folder = await folderDao.GetFolderAsync(file.ParentId);

        if (folder.FolderType == FolderType.FillingFormsRoom && FileUtility.GetFileTypeByFileName(file.Title) == FileType.Pdf)
        {
            // FillForms members must not start filling, and a caller with no membership at all may
            // do it only when they can manage the room (its owner or a portal admin).
            var ace = await fileSharing.GetPureSharesAsync(folder, new List<Guid> { authContext.CurrentAccount.ID }).FirstOrDefaultAsync();
            if (ace is { Access: FileShare.FillForms } ||
                (ace == null && !await global.IsDocSpaceAdministratorAsync && !await fileSecurity.CanEditRoomAsync(folder)))
            {
                throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_EditFile);
            }

            var properties = await fileDao.GetProperties(fileId) ?? new EntryProperties<T> { FormFilling = new FormFillingProperties<T>() };
            properties.FormFilling.RoomId = folder.Id;
            properties.FormFilling.Title = Path.GetFileNameWithoutExtension(file.Title);
            properties.FormFilling.StartFilling = true;
            properties.FormFilling.OriginalFormId = fileId;
            properties.FormFilling.StartedByUserId = authContext.CurrentAccount.ID;

            await formFillingReportCreator.SaveFormPropertiesAsync(fileId, properties);
            await socketManager.UpdateFileAsync(file);
        }

        return file;
    }

    public async Task<string> StartEditAsync<T>(T fileId, bool editingAlone = false)
    {
        try
        {
            if (editingAlone)
            {
                if (await fileTracker.IsEditingAsync(fileId))
                {
                    throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_EditFileTwice);
                }

                await entryManager.TrackEditingAsync(fileId, Guid.Empty, authContext.CurrentAccount.ID, tenantManager.GetCurrentTenant(), true);

                //without StartTrack, track via old scheme
                return await documentServiceHelper.GetDocKeyAsync(fileId, -1, DateTime.MinValue);
            }

            var fileOptions = await documentServiceHelper.GetParamsAsync(fileId, -1, true, true, false, true);

            var configuration = fileOptions.Configuration;
            if (!configuration.EditorConfig.ModeWrite || !(configuration.Document.Permissions.Edit || configuration.Document.Permissions.ModifyFilter || configuration.Document.Permissions.Review
                                                           || configuration.Document.Permissions.FillForms || configuration.Document.Permissions.Comment))
            {
                throw new InvalidOperationException(!string.IsNullOrEmpty(configuration.Error) ? configuration.Error : FilesCommonResource.ErrorMessage_SecurityException_EditFile);
            }

            var key = configuration.Document.Key;

            if (!await documentServiceTrackerHelper.StartTrackAsync(fileId.ToString(), key))
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_StartEditing);
            }

            return key;
        }
        catch (Exception)
        {
            await fileTracker.RemoveAsync(fileId);

            throw;
        }
    }

    public async Task<File<T>> FileRenameAsync<T>(T fileId, string title)
    {
        try
        {
            await DemandAuthenticatedOrLinkAsync();
            var file = await daoFactory.GetFileDao<T>().GetFileAsync(fileId);

            if (file == null)
            {
                throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
            }

            FileOptions<T> result = null;

            var oldTitle = file.Title;

            if (file.MutableId)
            {
                await socketManager.DeleteFileAsync(file, async () =>
                {
                    result = await entryManager.FileRenameAsync(file, title);
                });
            }
            else
            {
                result = await entryManager.FileRenameAsync(file, title);
            }

            file = result.File;

            if (result.Renamed)
            {
                //await entryManager.MarkAsRecent(file);

                // A rename is a change like any other: the file becomes new for everybody else who
                // can read it, and stops being new for whoever renamed it - the same pair of calls
                // the content-save path makes in EntryManager.
                await fileMarker.MarkAsNewAsync(file);
                await fileMarker.RemoveMarkAsNewAsync(file);

                await filesMessageService.SendAsync(MessageAction.FileRenamed, file, file.Title, oldTitle);

                await webhookManager.PublishAsync(WebhookTrigger.FileUpdated, file);

                //if (!file.ProviderEntry)
                //{
                //    FilesIndexer.UpdateAsync(FilesWrapper.GetFilesWrapper(ServiceProvider, file), true, r => r.Title);
                //}
            }

            if (file.RootFolderType == FolderType.USER
                && !Equals(file.RootCreateBy, authContext.CurrentAccount.ID))
            {
                var folderDao = daoFactory.GetFolderDao<T>();
                if (!await fileSecurity.CanReadAsync(await folderDao.GetFolderAsync(file.ParentId)))
                {
                    file.FolderIdDisplay = await globalFolderHelper.GetFolderShareAsync<T>();
                }
            }

            if (file.MutableId)
            {
                await socketManager.CreateFileAsync(file);
            }
            else
            {
                await socketManager.UpdateFileAsync(file);
            }

            return file;
        }
        catch (Exception ex)
        {
            throw GenerateException(ex);
        }
    }

    public async IAsyncEnumerable<File<T>> GetFileHistoryAsync<T>(T fileId)
    {
        var fileDao = daoFactory.GetFileDao<T>();
        var file = await fileDao.GetFileAsync(fileId);
        if (!await fileSecurity.CanReadHistoryAsync(file))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_ReadFile);
        }

        var history = await fileDao.GetFileHistoryAsync(fileId).ToListAsync();

        var t1 = entryStatusManager.SetFileStatusAsync(history);
        var t2 = entryStatusManager.SetFormInfoAsync(history);
        await Task.WhenAll(t1, t2);

        foreach (var r in history)
        {
            yield return r;
        }
    }

    public async Task<KeyValuePair<File<T>, IAsyncEnumerable<File<T>>>> UpdateToVersionAsync<T>(T fileId, int version)
    {
        var file = await entryManager.UpdateToVersionFileAsync(fileId, version);
        await filesMessageService.SendAsync(MessageAction.FileRestoreVersion, file, file.Title, version.ToString(CultureInfo.InvariantCulture));

        if (file.RootFolderType == FolderType.USER
            && !Equals(file.RootCreateBy, authContext.CurrentAccount.ID))
        {
            var folderDao = daoFactory.GetFolderDao<T>();
            if (!await fileSecurity.CanReadAsync(await folderDao.GetFolderAsync(file.ParentId)))
            {
                file.FolderIdDisplay = await globalFolderHelper.GetFolderShareAsync<T>();
            }
        }

        await socketManager.UpdateFileAsync(file);

        await webhookManager.PublishAsync(WebhookTrigger.FileUpdated, file);

        return new KeyValuePair<File<T>, IAsyncEnumerable<File<T>>>(file, GetFileHistoryAsync(fileId));
    }

    public async Task<string> UpdateCommentAsync<T>(T fileId, int version, string comment)
    {
        var fileDao = daoFactory.GetFileDao<T>();
        var file = await fileDao.GetFileAsync(fileId, version);
        if (file == null)
        {
            // A missing file and a missing version of an existing file are different failures:
            // the first is 404, the second a bad request. Collapsing both into one
            // InvalidOperationException reported a "file not found" message under a 403.
            if (await fileDao.GetFileAsync(fileId) == null)
            {
                throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
            }

            throw new ArgumentException(FilesCommonResource.ErrorMessage_BadRequest, nameof(version));
        }

        // The comment of a version of an encrypted file would be the one text about it stored in the clear; refused for
        // everybody, the room's owner too, and not only through the rights below.
        if (file.Encrypted || !await fileSecurity.CanEditHistoryAsync(file))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_EditFile);
        }

        if (await lockerManager.FileLockedForMeAsync(file.Id))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_LockedFile);
        }

        if (file.RootFolderType == FolderType.TRASH)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_ViewTrashItem);
        }

        comment = await fileDao.UpdateCommentAsync(fileId, version, comment);

        await filesMessageService.SendAsync(MessageAction.FileUpdatedRevisionComment, file, [file.Title, version.ToString(CultureInfo.InvariantCulture)]);

        await webhookManager.PublishAsync(WebhookTrigger.FileUpdated, file);

        return comment;
    }

    public async Task<KeyValuePair<File<T>, IAsyncEnumerable<File<T>>>> CompleteVersionAsync<T>(T fileId, int version, bool continueVersion)
    {
        var file = await entryManager.CompleteVersionFileAsync(fileId, version, continueVersion);

        await filesMessageService.SendAsync(
            continueVersion ? MessageAction.FileDeletedVersion : MessageAction.FileCreatedVersion,
            file,
            file.Title, version == 0 ? (file.Version - 1).ToString(CultureInfo.InvariantCulture) : version.ToString(CultureInfo.InvariantCulture));

        if (file.RootFolderType == FolderType.USER
            && !Equals(file.RootCreateBy, authContext.CurrentAccount.ID))
        {
            var folderDao = daoFactory.GetFolderDao<T>();
            if (!await fileSecurity.CanReadAsync(await folderDao.GetFolderAsync(file.ParentId)))
            {
                file.FolderIdDisplay = await globalFolderHelper.GetFolderShareAsync<T>();
            }
        }

        await socketManager.UpdateFileAsync(file);

        return new KeyValuePair<File<T>, IAsyncEnumerable<File<T>>>(file, GetFileHistoryAsync(fileId));
    }

    public async Task<File<T>> LockFileAsync<T>(T fileId, bool lockfile)
    {
        var tagDao = daoFactory.GetTagDao<T>();
        var fileDao = daoFactory.GetFileDao<T>();
        var file = await fileDao.GetFileAsync(fileId);

        if (file == null)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        if (!await fileSecurity.CanLockAsync(file))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_EditFile);
        }

        if (file.RootFolderType == FolderType.TRASH)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_ViewTrashItem);
        }

        var tagLocked = await tagDao.GetTagsAsync(file.Id, FileEntryType.File, TagType.Locked).FirstOrDefaultAsync();

        if (lockfile)
        {
            if (tagLocked == null)
            {
                tagLocked = new Tag("locked", TagType.Locked, authContext.CurrentAccount.ID).AddEntry(file);

                await tagDao.SaveTagsAsync(tagLocked);
            }

            var usersDrop = await fileTracker.GetAnonymousEditingSessionsAsync(file.Id);

            usersDrop.AddRange((await fileTracker.GetEditingByAsync(file.Id))
                .Where(uid => uid != authContext.CurrentAccount.ID)
                .Select(u => u.ToString()));

            if (usersDrop.Count > 0)
            {
                var docKey = await fileTracker.GetTrackerDocKey(file.Id);
                await documentServiceHelper.DropUserAsync(docKey, usersDrop, file.Id);
            }

            await filesMessageService.SendAsync(MessageAction.FileLocked, file, file.Title);
        }
        else
        {
            if (tagLocked != null)
            {
                await tagDao.RemoveTagsAsync(file, [tagLocked.Id]);

                await filesMessageService.SendAsync(MessageAction.FileUnlocked, file, file.Title);
            }

            if (!file.ProviderEntry)
            {
                await UpdateCommentAsync(file.Id, file.Version, FilesCommonResource.UnlockComment);
            }
        }

        await entryStatusManager.SetFileStatusAsync(file);

        if (file.RootFolderType == FolderType.USER
            && !Equals(file.RootCreateBy, authContext.CurrentAccount.ID))
        {
            var folderDao = daoFactory.GetFolderDao<T>();
            if (!await fileSecurity.CanReadAsync(await folderDao.GetFolderAsync(file.ParentId)))
            {
                file.FolderIdDisplay = await globalFolderHelper.GetFolderShareAsync<T>();
            }
        }

        await socketManager.UpdateFileAsync(file);

        await webhookManager.PublishAsync(WebhookTrigger.FileUpdated, file);

        return file;
    }

    public async Task<File<T>> SetCustomFilterTagAsync<T>(T fileId, bool enabled)
    {
        var fileDao = daoFactory.GetFileDao<T>();
        var file = await fileDao.GetFileAsync(fileId);

        file.NotFoundIfNull();

        if (!fileUtility.CanWebCustomFilterEditing(file.Title))
        {
            throw new ArgumentException();
        }

        if (!await fileSecurity.CanCustomFilterEditAsync(file))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        var tagDao = daoFactory.GetTagDao<T>();
        var tagCustomFilter = await tagDao.GetTagsAsync(file.Id, FileEntryType.File, TagType.CustomFilter).FirstOrDefaultAsync();

        if (tagCustomFilter != null)
        {
            if (tagCustomFilter.Owner != authContext.CurrentAccount.ID
                && file.Access != FileShare.RoomManager
                && !await userManager.IsDocSpaceAdminAsync(authContext.CurrentAccount.ID))
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_LockedFile);
            }
        }

        if (enabled)
        {
            if (tagCustomFilter == null)
            {
                tagCustomFilter = new Tag("customfilter", TagType.CustomFilter, authContext.CurrentAccount.ID).AddEntry(file);

                await tagDao.SaveTagsAsync(tagCustomFilter);

                var usersDrop = await fileTracker.GetAnonymousEditingSessionsAsync(file.Id);

                usersDrop.AddRange((await fileTracker.GetEditingByAsync(file.Id))
                    .Where(uid => uid != authContext.CurrentAccount.ID)
                    .Select(u => u.ToString()));

                if (usersDrop.Count > 0)
                {
                    var docKey = await fileTracker.GetTrackerDocKey(file.Id);
                    await documentServiceHelper.DropUserAsync(docKey, usersDrop, file.Id);
                }
            }

            await filesMessageService.SendAsync(MessageAction.FileCustomFilterEnabled, file, file.Title);
        }
        else
        {
            if (tagCustomFilter != null)
            {
                await tagDao.RemoveTagsAsync(file, [tagCustomFilter.Id]);
            }

            await filesMessageService.SendAsync(MessageAction.FileCustomFilterDisabled, file, file.Title);
        }

        await entryStatusManager.SetFileStatusAsync(file);

        await socketManager.UpdateFileAsync(file);

        return file;
    }

    public async IAsyncEnumerable<EditHistory> GetEditHistoryAsync<T>(T fileId)
    {
        var fileDao = daoFactory.GetFileDao<T>();
        var file = await fileDao.GetFileAsync(fileId);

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

        await foreach (var f in fileDao.GetEditHistoryAsync(documentServiceHelper, file.Id))
        {
            yield return f;
        }
    }


    public async IAsyncEnumerable<EditHistory> RestoreVersionAsync<T>(T fileId, int version, string url = null)
    {
        File<T> file;
        if (string.IsNullOrEmpty(url))
        {
            file = await entryManager.UpdateToVersionFileAsync(fileId, version);
        }
        else
        {
            var fileDao = daoFactory.GetFileDao<T>();
            // No such file or version was a NullReferenceException on fromFile, a 500. The restore without a url
            // answers the same condition with this exception (UpdateToVersionFileAsync), a 404.
            var fromFile = await fileDao.GetFileAsync(fileId, version)
                ?? throw new FileNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
            var modifiedOnString = fromFile.ModifiedOnString;
            file = await entryManager.SaveEditingAsync(fileId, null, url, null, string.Format(FilesCommonResource.CommentRevertChanges, modifiedOnString),
                failOnRefusedConnection: true);
        }

        await filesMessageService.SendAsync(MessageAction.FileRestoreVersion, file, file.Title, version.ToString(CultureInfo.InvariantCulture));

        await webhookManager.PublishAsync(WebhookTrigger.FileUpdated, file);

        await foreach (var f in daoFactory.GetFileDao<T>().GetEditHistoryAsync(documentServiceHelper, file.Id))
        {
            yield return f;
        }
    }

    public async Task<FileLinkDto> GetPresignedUriAsync<T>(T fileId)
    {
        var file = await GetFileAsync(fileId, -1);
        var result = new FileLinkDto { FileType = FileUtility.GetFileExtension(file.Title), Url = documentServiceConnector.ReplaceCommunityAddress(pathProvider.GetFileStreamUrl(file)) };

        // The document service reads the signed payload by its own field names (fileType, url), not by the JSON of the response
        result.Token = documentServiceHelper.GetSignature(new { fileType = result.FileType, url = result.Url });

        return result;
    }

    public async Task<File<T>> SetFileOrder<T>(T fileId, int order)
    {
        var fileDao = daoFactory.GetFileDao<T>();
        var file = await fileDao.GetFileAsync(fileId);
        file.NotFoundIfNull();
        if (!await fileSecurity.CanEditAsync(file))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        var newOrder = await fileDao.SetCustomOrder(fileId, file.ParentId, order);
        if (newOrder != 0 && newOrder != file.Order)
        {
            var oldOrder = file.Order;
            file.Order = order;
            await filesMessageService.SendAsync(MessageAction.FileIndexChanged, file, file.Title, oldOrder.ToString(), order.ToString());
            await webhookManager.PublishAsync(WebhookTrigger.FileUpdated, file);
        }

        return file;
    }

    public async IAsyncEnumerable<FileEntry<T>> SetOrderAsync<T>(List<OrdersItemRequestDto<T>> items)
    {
        var contextId = Guid.NewGuid().ToString();

        var folderDao = daoFactory.GetFolderDao<T>();
        var fileDao = daoFactory.GetFileDao<T>();

        var folders = await folderDao.GetFoldersAsync(items.Where(x => x.EntryType == FileEntryType.Folder).Select(x => x.EntryId))
            .ToDictionaryAsync(x => x.Id);

        var files = await fileDao.GetFilesAsync(items.Where(x => x.EntryType == FileEntryType.File).Select(x => x.EntryId))
            .ToDictionaryAsync(x => x.Id);

        foreach (var item in items)
        {
            FileEntry<T> entry = item.EntryType == FileEntryType.File ? files.Get(item.EntryId) : folders.Get(item.EntryId);
            entry.NotFoundIfNull();

            var (roomId, _, _) = await folderDao.GetParentRoomInfoFromFileEntryAsync(entry);
            var room = await daoFactory.GetCacheFolderDao<T>().GetFolderAsync(roomId);

            if (!await fileSecurity.CanEditRoomAsync(room))
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
            }

            switch (entry)
            {
                case File<T> file:
                    {
                        // SetCustomOrder returns the current order when it does not change, so an unchanged entry is
                        // told apart by comparing, as SetFileOrder does; the old value is taken before it is replaced
                        var oldOrder = file.Order;
                        var newOrder = await fileDao.SetCustomOrder(file.Id, file.ParentId, item.Order);
                        if (newOrder != 0 && newOrder != oldOrder)
                        {
                            entry.Order = item.Order;
                            await filesMessageService.SendAsync(MessageAction.FileIndexChanged, file, file.Title, oldOrder.ToString(), item.Order.ToString(), contextId);
                            await webhookManager.PublishAsync(WebhookTrigger.FileUpdated, file);
                        }

                        break;
                    }
                case Folder<T> folder:
                    {
                        var oldOrder = folder.Order;
                        var newOrder = await folderDao.SetCustomOrder(folder.Id, folder.ParentId, item.Order);
                        if (newOrder != 0 && newOrder != oldOrder)
                        {
                            entry.Order = item.Order;
                            await filesMessageService.SendAsync(MessageAction.FolderIndexChanged, folder, folder.Title, oldOrder.ToString(), item.Order.ToString(), contextId);
                            await webhookManager.PublishAsync(WebhookTrigger.FolderUpdated, folder);
                        }

                        break;
                    }
            }

            yield return entry;
        }
    }

    public async Task<Folder<T>> SetFolderOrder<T>(T folderId, int order)
    {
        var folderDao = daoFactory.GetFolderDao<T>();
        var folder = await folderDao.GetFolderAsync(folderId);
        folder.NotFoundIfNull();
        if (!await fileSecurity.CanEditAsync(folder))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        var newOrder = await folderDao.SetCustomOrder(folderId, folder.ParentId, order);

        if (newOrder != 0 && newOrder != folder.Order)
        {
            var oldOrder = folder.Order;
            folder.Order = order;
            await filesMessageService.SendAsync(MessageAction.FolderIndexChanged, folder, folder.Title, oldOrder.ToString(), order.ToString());

            await webhookManager.PublishAsync(WebhookTrigger.FolderUpdated, folder);
        }

        return folder;
    }

    public async Task<IEnumerable<KeyValuePair<DateTime, IEnumerable<KeyValuePair<FileEntry, IEnumerable<FileEntry>>>>>> GetNewRootFilesAsync(int rootId)
    {
        try
        {
            // Reading the news does not repair the counters. It used to: an empty list published a
            // mark-as-read over the whole section, which destroyed every tag written between the
            // read and the operation - and marking is asynchronous, so that window is hit routinely
            // by anything created moments earlier. A stale counter is a cosmetic defect; losing the
            // items behind it is not.
            var newFiles = await fileMarker.GetRootGroupedNewItemsAsync(rootId);

            return newFiles
                .OrderByDescending(x => x.Key)
                .Select(x =>
                    new KeyValuePair<DateTime, IEnumerable<KeyValuePair<FileEntry, IEnumerable<FileEntry>>>>(x.Key, x.Value
                        .OrderByDescending(y => y.Key.ModifiedOn)
                        .Select(y =>
                            new KeyValuePair<FileEntry, IEnumerable<FileEntry>>(y.Key, y.Value
                                .Where(y1 => y1.FileEntryType == FileEntryType.File)
                                .OrderByDescending(y1 => y1.ModifiedOn)))));
        }
        catch (Exception e)
        {
            throw GenerateException(e);
        }
    }

    public async Task<IEnumerable<KeyValuePair<DateTime, IEnumerable<FileEntry>>>> GetNewRoomFilesAsync<T>(Folder<T> folder)
    {
        try
        {
            // No counter repair here either - see GetNewRootFilesAsync.
            var newFiles = await fileMarker.MarkedItemsAsync(folder)
                .Where(x => folder.FolderType == FolderType.SHARE || x.FileEntryType == FileEntryType.File)
                .ToListAsync();

            return newFiles
                .GroupBy(x => x.ModifiedOn.Date)
                .OrderByDescending(x => x.Key)
                .Select(x =>
                    new KeyValuePair<DateTime, IEnumerable<FileEntry>>(
                        x.Key, x.OrderByDescending(y => y.ModifiedOn)));
        }
        catch (Exception e)
        {
            throw GenerateException(e);
        }
    }

    public async Task<List<FileEntry>> GetNewItemsAsync<T>(T folderId)
    {
        try
        {
            var folderDao = daoFactory.GetFolderDao<T>();
            var folder = await folderDao.GetFolderAsync(folderId);

            var result = await fileMarker.MarkedItemsAsync(folder).ToListAsync();

            result = [.. await entryManager.SortEntries<T>(result, new OrderBy(SortedByType.DateAndTime, false))];

            return result;
        }
        catch (Exception e)
        {
            throw GenerateException(e);
        }
    }

    public IAsyncEnumerable<ThirdPartyParams> GetThirdPartyAsync()
    {
        var providerDao = daoFactory.ProviderDao;
        if (providerDao == null)
        {
            return AsyncEnumerable.Empty<ThirdPartyParams>();
        }

        return InternalGetThirdPartyAsync(providerDao);
    }

    private async Task<(MemoryStream, MemoryStream)> GetCloneMemoryStreams(Stream stream)
    {
        await using var memoryStream = new MemoryStream();
        await stream.CopyToAsync(memoryStream);

        return (await tempStream.CloneMemoryStream(memoryStream, 300), await tempStream.CloneMemoryStream(memoryStream));
    }

    private static IAsyncEnumerable<ThirdPartyParams> InternalGetThirdPartyAsync(IProviderDao providerDao)
    {
        return providerDao.GetProvidersInfoAsync().Select(r => new ThirdPartyParams
        {
            CustomerTitle = r.CustomerTitle,
            Corporate = r.RootFolderType == FolderType.COMMON,
            RoomsStorage = r.RootFolderType is FolderType.VirtualRooms or FolderType.RoomTemplates or FolderType.Archive,
            ProviderId = r.ProviderId,
            ProviderKey = r.ProviderKey
        });
    }

    public async ValueTask<Folder<string>> GetBackupThirdPartyAsync()
    {
        var providerDao = daoFactory.ProviderDao;
        if (providerDao == null)
        {
            return null;
        }

        var providerInfo = await providerDao.GetProvidersInfoAsync(FolderType.ThirdpartyBackup).SingleOrDefaultAsync();

        if (providerInfo != null)
        {
            var folderDao = daoFactory.GetFolderDao<string>();
            var folder = await folderDao.GetFolderAsync(providerInfo.RootFolderId);
            if (!await fileSecurity.CanReadAsync(folder))
            {
                return null;
            }

            return folder;
        }

        return null;
    }


    public async ValueTask<Folder<string>> SaveThirdPartyAsync(ThirdPartyParams thirdPartyParams)
    {
        var providerDao = daoFactory.ProviderDao;

        if (providerDao == null)
        {
            return null;
        }

        var folderDaoInt = daoFactory.GetFolderDao<int>();
        var folderDao = daoFactory.GetFolderDao<string>();

        if (thirdPartyParams == null)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_BadRequest);
        }

        int folderId;
        FolderType folderType;

        if (thirdPartyParams.Corporate)
        {
            folderId = await globalFolderHelper.FolderCommonAsync;
            folderType = FolderType.COMMON;
        }
        else if (thirdPartyParams.RoomsStorage)
        {
            folderId = await globalFolderHelper.FolderVirtualRoomsAsync;
            folderType = FolderType.VirtualRooms;
        }
        else
        {
            folderId = await globalFolderHelper.FolderMyAsync;
            folderType = FolderType.USER;
        }

        var parentFolder = await folderDaoInt.GetFolderAsync(folderId);

        if (!await fileSecurity.CanCreateAsync(parentFolder))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }

        if (!await filesSettingsHelper.GetEnableThirdParty())
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }

        var currentFolderType = FolderType.USER;
        string previousTitle = null;
        int currentProviderId;

        MessageAction messageAction;
        if (thirdPartyParams.ProviderId == null)
        {
            if (!thirdpartyConfiguration.SupportInclusion(daoFactory) || !await filesSettingsHelper.GetEnableThirdParty())
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_Create);
            }

            thirdPartyParams.CustomerTitle = Global.ReplaceInvalidCharsAndTruncate(thirdPartyParams.CustomerTitle);

            if (string.IsNullOrEmpty(thirdPartyParams.CustomerTitle))
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_InvalidTitle);
            }

            try
            {
                currentProviderId = await providerDao.SaveProviderInfoAsync(thirdPartyParams.ProviderKey, thirdPartyParams.CustomerTitle, thirdPartyParams.AuthData, folderType);
                messageAction = MessageAction.ThirdPartyCreated;
            }
            catch (UnauthorizedAccessException e)
            {
                throw GenerateException(e, true);
            }
            catch (Exception e)
            {
                // A status already chosen (502 for a storage that could not be asked) is passed on as is: unwrapping it
                // would hand its cause, the connection error, to the caller as a 500.
                throw GenerateException(e is HttpException ? e : e.InnerException ?? e);
            }
        }
        else
        {
            currentProviderId = thirdPartyParams.ProviderId.Value;

            var currentProvider = await providerDao.GetProviderInfoAsync(currentProviderId);
            if (currentProvider.Owner != authContext.CurrentAccount.ID)
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
            }

            currentFolderType = currentProvider.RootFolderType;

            // An empty title keeps the current one; a non-empty one is cleaned the same way as on connect.
            thirdPartyParams.CustomerTitle = Global.ReplaceInvalidCharsAndTruncate(thirdPartyParams.CustomerTitle);
            previousTitle = currentProvider.CustomerTitle;

            switch (currentProvider.RootFolderType)
            {
                case FolderType.COMMON when !thirdPartyParams.Corporate:
                    {
                        var lostFolder = await folderDao.GetFolderAsync(currentProvider.RootFolderId);
                        await fileMarker.RemoveMarkAsNewForAllAsync(lostFolder);
                        break;
                    }
                case FolderType.VirtualRooms or FolderType.RoomTemplates or FolderType.Archive:
                    {
                        var updatedProvider = await providerDao.UpdateRoomProviderInfoAsync(new ProviderData
                        {
                            Id = currentProviderId,
                            Title = thirdPartyParams.CustomerTitle,
                            AuthData = thirdPartyParams.AuthData
                        });
                        currentProviderId = updatedProvider.ProviderId;
                        break;
                    }
                default:
                    currentProviderId = await providerDao.UpdateProviderInfoAsync(currentProviderId, thirdPartyParams.CustomerTitle, thirdPartyParams.AuthData, folderType);
                    break;
            }

            messageAction = MessageAction.ThirdPartyUpdated;
        }

        var provider = await providerDao.GetProviderInfoAsync(currentProviderId);
        await provider.InvalidateStorageAsync();

        var folderDao1 = daoFactory.GetFolderDao<string>();
        var folder = await folderDao1.GetFolderAsync(provider.RootFolderId);
        if (!await fileSecurity.CanReadAsync(folder))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_ViewFolder);
        }

        await filesMessageService.SendAsync(messageAction, parentFolder, folder.Id, provider.ProviderKey);

        if (previousTitle is not null && provider.CustomerTitle != previousTitle)
        {
            await socketManager.UpdateFolderAsync(folder);
        }

        if (thirdPartyParams.Corporate && currentFolderType != FolderType.COMMON)
        {
            await fileMarker.MarkAsNewAsync(folder);
        }

        return folder;
    }

    public async ValueTask<Folder<string>> SaveThirdPartyBackupAsync(ThirdPartyParams thirdPartyParams)
    {
        var providerDao = daoFactory.ProviderDao;

        if (providerDao == null)
        {
            return null;
        }

        if (thirdPartyParams == null)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_BadRequest);
        }

        if (!await filesSettingsHelper.GetEnableThirdParty())
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }

        var folderType = FolderType.ThirdpartyBackup;

        int curProviderId;

        MessageAction messageAction;

        var thirdparty = await GetBackupThirdPartyAsync();
        if (thirdparty == null)
        {
            if (!thirdpartyConfiguration.SupportInclusion(daoFactory) || !await filesSettingsHelper.GetEnableThirdParty())
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_Create);
            }

            thirdPartyParams.CustomerTitle = Global.ReplaceInvalidCharsAndTruncate(thirdPartyParams.CustomerTitle);
            if (string.IsNullOrEmpty(thirdPartyParams.CustomerTitle))
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_InvalidTitle);
            }

            try
            {
                curProviderId = await providerDao.SaveProviderInfoAsync(thirdPartyParams.ProviderKey, thirdPartyParams.CustomerTitle, thirdPartyParams.AuthData, folderType);
                messageAction = MessageAction.ThirdPartyCreated;
            }
            catch (UnauthorizedAccessException e)
            {
                throw GenerateException(e, true);
            }
            catch (Exception e)
            {
                // A status already chosen (502 for a storage that could not be asked) is passed on as is: unwrapping it
                // would hand its cause, the connection error, to the caller as a 500.
                throw GenerateException(e is HttpException ? e : e.InnerException ?? e);
            }
        }
        else
        {
            curProviderId = await providerDao.UpdateBackupProviderInfoAsync(thirdPartyParams.ProviderKey, thirdPartyParams.CustomerTitle, thirdPartyParams.AuthData);
            messageAction = MessageAction.ThirdPartyUpdated;
        }

        var provider = await providerDao.GetProviderInfoAsync(curProviderId);
        await provider.InvalidateStorageAsync();

        var folderDao1 = daoFactory.GetFolderDao<string>();
        var folder = await folderDao1.GetFolderAsync(provider.RootFolderId);

        filesMessageService.Send(messageAction, folder.Id, provider.ProviderKey);

        return folder;
    }

    public async ValueTask<IProviderInfo> DeleteThirdPartyAsync(string providerId)
    {
        var providerDao = daoFactory.ProviderDao;
        if (providerDao == null)
        {
            return null;
        }

        var curProviderId = Convert.ToInt32(providerId);
        var providerInfo = await providerDao.GetProviderInfoAsync(curProviderId);

        var folder = entryManager.GetFakeThirdpartyFolder(providerInfo);
        if (!await fileSecurity.CanDeleteAsync(folder))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_DeleteFolder);
        }

        // A connection a room stands on is the room itself: removing it here left an orphaned room behind,
        // without the notifications, webhook and audit entry of a room deletion. Such a room is deleted as a room,
        // and that deletion disconnects the storage.
        if (providerInfo.FolderId != null)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_ProviderUsedByRoom);
        }

        if (providerInfo.RootFolderType == FolderType.COMMON)
        {
            await fileMarker.RemoveMarkAsNewForAllAsync(folder);
        }

        await providerDao.RemoveProviderInfoAsync(folder.ProviderId);

        await filesMessageService.SendAsync(MessageAction.ThirdPartyDeleted, folder, folder.Id, providerInfo.ProviderKey);

        return providerInfo;
    }

    public async Task<bool> SaveDocuSignAsync(string code)
    {
        if (!authContext.IsAuthenticated || await userManager.IsGuestAsync(authContext.CurrentAccount.ID) || !await filesSettingsHelper.GetEnableThirdParty() || !thirdpartyConfiguration.SupportDocuSignInclusion)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }

        var token = consumerFactory.Get<DocuSignLoginProvider>().GetAccessToken(code);
        await docuSignHelper.ValidateTokenAsync(token);
        await docuSignToken.SaveTokenAsync(token);

        return true;
    }

    public async Task DeleteDocuSignAsync()
    {
        await docuSignToken.DeleteTokenAsync();
    }

    public async Task<string> SendDocuSignAsync<T>(T fileId, DocuSignData docuSignData)
    {
        try
        {
            if (await userManager.IsGuestAsync(authContext.CurrentAccount.ID) || !await filesSettingsHelper.GetEnableThirdParty() || !thirdpartyConfiguration.SupportDocuSignInclusion)
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_Create);
            }

            return await docuSignHelper.SendDocuSignAsync(fileId, docuSignData);
        }
        catch (Exception e)
        {
            throw GenerateException(e);
        }
    }


    #region MoveOrCopy

    public async Task<List<object>> MoveOrCopyDestFolderCheckAsync<T1>(IEnumerable<JsonElement> filesId, T1 destFolderId)
    {
        var (fileIntIds, fileStringIds) = FileOperationsManager.GetIds(filesId);

        var checkedFiles = new List<object>();

        var filesInts = await MoveOrCopyDestFolderCheckAsync(fileIntIds, destFolderId);

        foreach (var i in filesInts)
        {
            checkedFiles.Add(i);
        }

        var filesStrings = await MoveOrCopyDestFolderCheckAsync(fileStringIds, destFolderId);

        foreach (var i in filesStrings)
        {
            checkedFiles.Add(i);
        }

        return checkedFiles;
    }

    public async Task<(List<object>, List<object>)> MoveOrCopyFilesCheckAsync<T1>(IEnumerable<JsonElement> filesId, IEnumerable<JsonElement> foldersId, T1 destFolderId, bool content = false)
    {
        var (folderIntIds, folderStringIds) = FileOperationsManager.GetIds(foldersId);
        var (fileIntIds, fileStringIds) = FileOperationsManager.GetIds(filesId);

        if (content)
        {
            // the operation moves what the folders contain, not the folders (FileMoveCopyOperationsManager.Publish -> GetContent)
            await ExpandContentAsync(folderIntIds, fileIntIds);
            await ExpandContentAsync(folderStringIds, fileStringIds);
        }

        var checkedFiles = new List<object>();
        var checkedFolders = new List<object>();

        var (filesInts, folderInts) = await MoveOrCopyFilesCheckAsync(fileIntIds, folderIntIds, destFolderId);

        foreach (var i in filesInts)
        {
            checkedFiles.Add(i);
        }

        foreach (var i in folderInts)
        {
            checkedFolders.Add(i);
        }

        var (filesStrings, folderStrings) = await MoveOrCopyFilesCheckAsync(fileStringIds, folderStringIds, destFolderId);

        foreach (var i in filesStrings)
        {
            checkedFiles.Add(i);
        }

        foreach (var i in folderStrings)
        {
            checkedFolders.Add(i);
        }

        return (checkedFiles, checkedFolders);

        async Task ExpandContentAsync<TId>(List<TId> folderIds, List<TId> fileIds)
        {
            var folderDao = daoFactory.GetFolderDao<TId>();
            var fileDao = daoFactory.GetFileDao<TId>();

            // only a folder the caller can read is opened up
            var parents = await fileSecurity.FilterReadAsync(folderDao.GetFoldersAsync(folderIds)).Select(f => (TId)f.Id).ToListAsync();
            folderIds.Clear();

            foreach (var parentId in parents)
            {
                folderIds.AddRange(await folderDao.GetFoldersAsync(parentId).Select(r => r.Id).ToListAsync());
                fileIds.AddRange(await fileDao.GetFilesAsync(parentId).ToListAsync());
            }
        }
    }

    private async Task<List<TFrom>> MoveOrCopyDestFolderCheckAsync<TFrom, TTo>(IEnumerable<TFrom> filesId, TTo destFolderId)
    {
        var checkedFiles = new List<TFrom>();

        var destFolderDao = daoFactory.GetFolderDao<TTo>();
        var fileDao = daoFactory.GetFileDao<TFrom>();

        var toFolder = await destFolderDao.GetFolderAsync(destFolderId);

        if (toFolder == null)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (!await fileSecurity.CanCreateAsync(toFolder))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }

        // a section root holds rooms only: the operation refuses any file there (PermissionCheckStarter.CheckFilesPermissionsAsync)
        if (toFolder.FolderType is FolderType.VirtualRooms or FolderType.AiAgents or FolderType.Forms or FolderType.PrivateRooms && filesId.Any())
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_MoveFile);
        }

        var toRoom = toFolder;

        if (!toRoom.IsRoom)
        {
            var (roomId, _, _) = await destFolderDao.GetParentRoomInfoFromFileEntryAsync(toRoom);
            toRoom = await destFolderDao.GetFolderAsync(roomId);
        }

        if (toRoom is { FolderType: FolderType.FillingFormsRoom })
        {
            foreach (var id in filesId)
            {
                var file = await fileDao.GetFileAsync(id);

                // An unknown id was read as null here and the check ended as 500. It is not accepted, as an unknown
                // id is left out of the answer for any other destination.
                if (file == null)
                {
                    continue;
                }

                var fileType = FileUtility.GetFileTypeByFileName(file.Title);

                if (fileType == FileType.Pdf && await fileChecker.CheckExtendedPDF(file))
                {
                    checkedFiles.Add(id);
                }
            }
        }
        else
        {
            checkedFiles.AddRange(filesId);
        }

        return checkedFiles;
    }

    private async Task<(List<TFrom>, List<TFrom>)> MoveOrCopyFilesCheckAsync<TFrom, TTo>(IEnumerable<TFrom> filesId, IEnumerable<TFrom> foldersId, TTo destFolderId)
    {
        var checkedFiles = new List<TFrom>();
        var checkedFolders = new List<TFrom>();
        var folderDao = daoFactory.GetFolderDao<TFrom>();
        var fileDao = daoFactory.GetFileDao<TFrom>();
        var destFolderDao = daoFactory.GetFolderDao<TTo>();
        var destFileDao = daoFactory.GetFileDao<TTo>();

        var toFolder = await destFolderDao.GetFolderAsync(destFolderId);
        if (toFolder == null)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (!await fileSecurity.CanCreateAsync(toFolder))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }

        // the destinations the operation refuses (PermissionCheckStarter): a section root holds rooms only, so no file
        // goes there; a folder that is not a room goes neither there, nor into a knowledge folder or the archive; and a
        // room goes nowhere but the Rooms root and the archive
        if (toFolder.FolderType is FolderType.VirtualRooms or FolderType.AiAgents or FolderType.Forms or FolderType.PrivateRooms && filesId.Any())
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_MoveFile);
        }

        // only the folders the caller can read are looked at, so the answer tells nothing about the others
        var readableFolders = await fileSecurity.FilterReadAsync(folderDao.GetFoldersAsync(foldersId)).OfType<Folder<TFrom>>().ToListAsync();

        if ((toFolder.FolderType is FolderType.VirtualRooms or FolderType.AiAgents or FolderType.Forms or FolderType.PrivateRooms or FolderType.Knowledge
             || toFolder.RootFolderType == FolderType.Archive)
            && readableFolders.Any(f => !f.IsRoom))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_MoveFolder);
        }

        if (toFolder.FolderType is not (FolderType.VirtualRooms or FolderType.Archive) && readableFolders.Any(f => f.IsRoom))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_UnarchiveRoom);
        }

        foreach (var id in filesId)
        {
            var file = await fileDao.GetFileAsync(id);
            if (file is { Encrypted: false }
                && await destFileDao.IsExistAsync(file.Title, file.Category, toFolder.Id))
            {
                checkedFiles.Add(id);
            }
        }

        var folders = folderDao.GetFoldersAsync(foldersId);
        var foldersProject = folders.Where(folder => folder.FolderType == FolderType.BUNCH);
        var toSubfolders = destFolderDao.GetFoldersAsync(toFolder.Id);

        await foreach (var folderProject in foldersProject)
        {
            var toSub = await toSubfolders.FirstOrDefaultAsync(to => Equals(to.Title, folderProject.Title));
            if (toSub == null)
            {
                continue;
            }

            var filesPr = fileDao.GetFilesAsync(folderProject.Id).ToListAsync();
            var foldersTmp = folderDao.GetFoldersAsync(folderProject.Id);
            var foldersPr = foldersTmp.Select(d => d.Id).ToListAsync();

            var (cFiles, cFolders) = await MoveOrCopyFilesCheckAsync(await filesPr, await foldersPr, toSub.Id);
            checkedFiles.AddRange(cFiles);
            checkedFolders.AddRange(cFolders);
        }

        try
        {
            foreach (var pair in await folderDao.CanMoveOrCopyAsync(foldersId, toFolder.Id))
            {
                checkedFolders.Add(pair.Key);
            }
        }
        catch (Exception e)
        {
            throw GenerateException(e);
        }

        return (checkedFiles, checkedFolders);
    }

    #endregion


    public async Task<(List<int>, List<int>)> GetTrashContentAsync(List<FolderType> folderType = null)
    {
        var folderDao = daoFactory.GetFolderDao<int>();
        var fileDao = daoFactory.GetFileDao<int>();
        var trashId = await folderDao.GetFolderIDTrashAsync(true);

        if (folderType is not { Count: > 0 })
        {
            var allFoldersId = await folderDao.GetFoldersAsync(trashId).Select(f => f.Id).ToListAsync();
            var allFilesId = await fileDao.GetFilesAsync(trashId).ToListAsync();

            return (allFoldersId, allFilesId);
        }

        var foldersId = await folderDao.GetFoldersAsync(trashId, null, FilterType.None, false, Guid.Empty, string.Empty, folderType: folderType)
            .Select(f => f.Id)
            .ToListAsync();

        var filesId = await fileDao.GetFilesAsync(trashId, null, FilterType.None, false, Guid.Empty, string.Empty, null, false, folderType: folderType)
            .Select(f => f.Id)
            .ToListAsync();

        return (foldersId, filesId);
    }

    public async IAsyncEnumerable<FileOperationResult> CheckConversionAsync<T>(List<CheckConversionRequestDto<T>> filesInfoJson, bool sync = false)
    {
        if (filesInfoJson == null || filesInfoJson.Count == 0)
        {
            yield break;
        }

        var results = AsyncEnumerable.Empty<FileOperationResult>();
        var fileDao = daoFactory.GetFileDao<T>();
        var files = new List<KeyValuePair<File<T>, bool>>();
        foreach (var fileInfo in filesInfoJson)
        {
            var file = fileInfo.Version > 0
                ? await fileDao.GetFileAsync(fileInfo.FileId, fileInfo.Version)
                : await fileDao.GetFileAsync(fileInfo.FileId);

            if (file == null)
            {
                var newFile = serviceProvider.GetService<File<T>>();
                newFile.Id = fileInfo.FileId;
                newFile.Version = fileInfo.Version;

                files.Add(new KeyValuePair<File<T>, bool>(newFile, true));

                continue;
            }

            // Starting a conversion produces a new file, so it needs Convert rights (RoomManager or
            // ContentCreator in a room). Merely asking how a conversion is going does not - it used to
            // demand the same rights, which refused a member who may open and edit the very file.
            var allowed = fileInfo.StartConvert
                ? await fileSecurity.CanConvertAsync(file)
                : await fileSecurity.CanReadAsync(file);

            if (!allowed)
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_ReadFile);
            }

            if (fileInfo.StartConvert && fileConverter.MustConvert(file))
            {
                // a format that is neither an internal format nor among the conversions of this file's type used to be
                // queued and silently converted to the internal format; thrown outside the try, so that it is not
                // wrapped into a different error. The file's own format is not such a case: it was always converted to
                // the internal format, and still is
                if (!string.IsNullOrEmpty(fileInfo.OutputType)
                    && !file.ConvertedExtension.Trim('.').Equals(fileInfo.OutputType.Trim('.'), StringComparison.OrdinalIgnoreCase)
                    && !await fileConverter.EnableConvertAsync(file, fileInfo.OutputType, false))
                {
                    throw new ArgumentException(FilesCommonResource.ErrorMessage_NotSupportedFormat);
                }

                try
                {
                    if (sync)
                    {
                        results = results.Append(await fileConverter.ExecSynchronouslyAsync(file, !fileInfo.CreateNewIfExist, fileInfo.OutputType));
                    }
                    else
                    {
                        await fileConverter.ExecAsynchronouslyAsync(file, false, !fileInfo.CreateNewIfExist, fileInfo.Password, fileInfo.OutputType);
                    }
                }
                catch (Exception e)
                {
                    throw GenerateException(e);
                }
            }

            files.Add(new KeyValuePair<File<T>, bool>(file, false));
        }

        if (!sync)
        {
            results = fileConverter.GetStatusAsync(files);
        }

        await foreach (var res in results)
        {
            yield return res;
        }
    }

    public async Task<string> CheckFillFormDraftAsync<T>(T fileId, int version, bool editPossible, bool view)
    {
        await DemandAuthenticatedOrLinkAsync();
        var (file, configuration, _) = await documentServiceHelper.GetParamsAsync(fileId, version, editPossible, !view, true, editPossible);
        var properties = await daoFactory.GetFileDao<T>().GetProperties(file.Id);

        var linkId = await externalShare.GetLinkIdAsync();
        if (linkId != Guid.Empty)
        {
            configuration.Document.SharedLinkKey += externalShare.GetKey();
        }

        if (configuration.EditorConfig.ModeWrite
            && fileUtility.CanWebRestrictedEditing(file.Title)
            && await fileSecurity.CanFillFormsAsync(file)
            && !await fileSecurity.CanEditAsync(file)
            && properties != null && properties.FormFilling.StartFilling)
        {
            if (!await entryManager.LinkedForMeAsync(file))
            {
                await fileMarker.RemoveMarkAsNewAsync(file);

                Folder<T> folderIfNew;
                File<T> form;
                try
                {
                    (form, folderIfNew) = await entryManager.GetFillFormDraftAsync(file, file.ParentId);
                }
                catch (Exception ex)
                {
                    _logger.ErrorDocEditor(ex);
                    throw;
                }

                var comment = folderIfNew == null
                    ? string.Empty
                    : "#message/" + HttpUtility.UrlEncode(string.Format(FilesCommonResource.MessageFillFormDraftCreated, folderIfNew.Title));

                await socketManager.StopEditAsync(fileId);
                return filesLinkUtility.GetFileWebEditorUrl(form.Id) + comment;
            }

            if (!await entryManager.CheckFillFormDraftAsync(file))
            {
                var comment = "#message/" + HttpUtility.UrlEncode(FilesCommonResource.MessageFillFormDraftDiscard);

                return filesLinkUtility.GetFileWebEditorUrl(file.Id) + comment;
            }
        }

        return filesLinkUtility.GetFileWebEditorUrl(file.Id);
    }

    #region [Reassign|Delete] Data Manager

    public async Task DemandPermissionToReassignDataAsync(Guid userFromId, Guid userToId)
    {
        await DemandPermissionToDeletePersonalDataAsync(userFromId);

        //check exist userTo
        if (Equals(userToId, Constants.LostUser.Id))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_UserNotFound);
        }

        //check user can have personal data
        if (await userManager.IsGuestAsync(userToId))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }
    }

    private async Task DemandPermissionToDeletePersonalDataAsync(Guid userFromId)
    {
        var userFrom = await userManager.GetUsersAsync(userFromId);

        await DemandPermissionToDeletePersonalDataAsync(userFrom);
    }

    public async Task DemandPermissionToDeletePersonalDataAsync(UserInfo userFrom)
    {
        //check current user have access
        if (!await global.IsDocSpaceAdministratorAsync)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        //check exist userFrom
        if (Equals(userFrom, Constants.LostUser))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_UserNotFound);
        }
    }

    public async Task<List<T>> GetPersonalFolderIdsAsync<T>(Guid userId)
    {
        var result = new List<T>();

        var folderDao = daoFactory.GetFolderDao<T>();
        if (folderDao == null)
        {
            return result;
        }

        var folderIdMy = await folderDao.GetFolderIDUserAsync(false, userId);
        if (!Equals(folderIdMy, 0))
        {
            result.Add(folderIdMy);
        }

        var folderIdTrash = await folderDao.GetFolderIDTrashAsync(false, userId);
        if (!Equals(folderIdTrash, 0))
        {
            result.Add(folderIdTrash);
        }

        return result;
    }

    public async Task<FilesStatisticsResultDto> GetFilesUsedSpace()
    {
        var folderDao = daoFactory.GetFolderDao<int>();
        return await folderDao.GetFilesUsedSpace();
    }


    public async Task<bool> AnyRoomsAsync(Guid user)
    {
        var any = (await GetFolderItemsAsync(
                    await globalFolderHelper.GetFolderVirtualRooms(),
                    0,
                    -1,
                    new List<FilterType> { FilterType.FoldersOnly },
                    false,
                    user,
                    Guid.Empty,
                    "",
                    [],
                    false,
                    false,
                    null)).Entries.Count != 0;

        return any;
    }

    public async Task ChangeRoomsOwnerAsync(Guid user, Guid? reassign)
    {
        var entries = await GetEntriesAsync(await globalFolderHelper.GetFolderVirtualRooms());
        entries.AddRange(await GetEntriesAsync(await globalFolderHelper.GetFolderAiAgentsAsync()));
        var aiHubId = await globalFolderHelper.GetFolderAiHubAsync();

        var ids = entries.OfType<Folder<int>>().Select(f => f.Id);
        var thirdIds = entries.OfType<Folder<string>>().Select(f => f.Id);
        var aiHubRoomIds = await daoFactory.GetFolderDao<int>().GetFoldersAsync(aiHubId, null, FilterType.None, false, user, string.Empty)
            .Where(f => f.FolderType.IsAiHubRoom() && f.CreateBy == user)
            .Select(f => f.Id)
            .ToListAsync();

        await ChangeOwnerAsync(ids, [], reassign ?? securityContext.CurrentAccount.ID, FileShare.ContentCreator).ToListAsync();
        await ChangeOwnerAsync(thirdIds, [], reassign ?? securityContext.CurrentAccount.ID, FileShare.ContentCreator).ToListAsync();
        await ChangeOwnerAsync(aiHubRoomIds, [], reassign ?? securityContext.CurrentAccount.ID, FileShare.ContentCreator, checkAccess: false).ToListAsync();

        return;

        async Task<List<FileEntry>> GetEntriesAsync(int parentId)
        {
            return (await GetFolderItemsAsync(
                parentId,
                0,
                -1,
                [FilterType.FoldersOnly],
                false,
                user,
                Guid.Empty,
                "",
                [],
                false,
                false,
                null)).Entries;
        }
    }

    public async Task DowngradeRoomManagerRoleAsync(Guid user)
    {
        var securityDao = daoFactory.GetSecurityDao<string>();

        var shareRercords = await securityDao.GetSharesAsync([user])
            .Where(r => r.EntryType == FileEntryType.Folder && r.Share == FileShare.RoomManager)
            .ToListAsync();

        foreach (var shareRercord in shareRercords)
        {
            if (int.TryParse(shareRercord.EntryId, out var intEntryId))
            {
                await SetAccessAsync(intEntryId);
            }
            else
            {
                await SetAccessAsync(shareRercord.EntryId);
            }
        }

        async Task SetAccessAsync<T>(T entryId)
        {
            await SetAceObjectAsync(new AceCollection<T>
            {
                Files = [],
                Folders = [entryId],
                Aces =
                [
                    new AceWrapper { Access = FileShare.ContentCreator, Id = user }
                ]
            }, false, socket: false, beforeOwnerChange: true);
        }
    }

    public async Task<int> GetSharedEntriesCountAsync(Guid user)
    {
        var fileDao = daoFactory.GetFileDao<int>();
        var folderDao = daoFactory.GetFolderDao<int>();

        var my = await folderDao.GetFolderIDUserAsync(false, user);
        if (my == 0)
        {
            return 0;
        }

        var sharedFilesCount = await fileDao.GetSharedFilesCountAsync(my);
        var sharedFoldersCount = await folderDao.GetSharedFoldersCountAsync(my);

        return sharedFilesCount + sharedFoldersCount;
    }

    public async Task<List<FileEntry<int>>> GetSharedEntriesAsync(Guid user)
    {
        var fileDao = daoFactory.GetFileDao<int>();
        var folderDao = daoFactory.GetFolderDao<int>();

        var my = await folderDao.GetFolderIDUserAsync(false, user);
        if (my == 0)
        {
            return [];
        }

        var sharedFiles = await fileDao.GetSharedFilesAsync(my).ToListAsync();
        var sharedFolders = await folderDao.GetSharedFoldersAsync(my).ToListAsync();

        var result = new List<FileEntry<int>>();

        result.AddRange(sharedFiles);
        result.AddRange(sharedFolders);

        return result;
    }

    public async Task MoveSharedEntriesAsync(Guid user, Guid toUser)
    {
        var initUser = securityContext.CurrentAccount.ID;

        var fileDao = daoFactory.GetFileDao<int>();
        var folderDao = daoFactory.GetFolderDao<int>();
        var tagDao = daoFactory.GetTagDao<int>();

        var sharedEntries = await GetSharedEntriesAsync(user);
        if (sharedEntries.Count > 0)
        {
            await securityContext.AuthenticateMeWithoutCookieAsync(toUser);
            var userInfo = await userManager.GetUsersAsync(user, false);
            var destinationFolder = await CreateFolderAsync(await globalFolderHelper.FolderMyAsync, string.Format(FilesCommonResource.FolderNameForReassignedData, userInfo.FirstName, userInfo.LastName));

            var fileIds = new List<int>();
            var folderIds = new List<int>();

            foreach (var fileEntry in sharedEntries)
            {
                if (fileEntry is File<int> file)
                {
                    fileIds.Add(file.Id);
                    await socketManager.DeleteFileAsync(file, action: async () => await fileDao.MoveFileAsync(file.Id, destinationFolder.Id));
                    await socketManager.CreateFileAsync(file);
                }
                else if (fileEntry is Folder<int> folder)
                {
                    folderIds.Add(folder.Id);
                    await socketManager.DeleteFolder(folder, action: async () => await folderDao.MoveFolderAsync(folder.Id, destinationFolder.Id, null));
                    await socketManager.CreateFolderAsync(folder);
                }
            }

            var tags = await tagDao.GetTagsAsync(user, [TagType.Recent, TagType.Favorite], sharedEntries)
                .Select(r => r.Id)
                .ToListAsync();

            foreach (var entry in sharedEntries)
            {
                await tagDao.RemoveTagsAsync(entry, tags);
            }

            await fileDao.ReassignFilesAsync(toUser, fileIds);
            await folderDao.ReassignFoldersAsync(toUser, folderIds);
        }

        await securityContext.AuthenticateMeWithoutCookieAsync(initUser);
    }

    public async Task DeletePersonalDataAsync(Guid userFromId, bool checkPermission = false)
    {
        if (checkPermission)
        {
            await DemandPermissionToDeletePersonalDataAsync(userFromId);
        }

        var folderDao = daoFactory.GetFolderDao<int>();
        var fileDao = daoFactory.GetFileDao<int>();
        var linkDao = daoFactory.GetLinkDao<int>();

        if (folderDao == null || fileDao == null || linkDao == null)
        {
            return;
        }

        _logger.InformationDeletePersonalData(userFromId);

        await fileDao.DeleteFileKeysAsync(userFromId);

        var folderIdMy = await folderDao.GetFolderIDUserAsync(false, userFromId);
        var folderIdTrash = await folderDao.GetFolderIDTrashAsync(false, userFromId);

        if (!Equals(folderIdMy, 0))
        {
            var fileIdsFromMy = await fileDao.GetFilesAsync(folderIdMy).ToListAsync();
            var folderIdsFromMy = await folderDao.GetFoldersAsync(folderIdMy).ToListAsync();

            await DeleteFilesAsync(fileIdsFromMy, folderIdTrash);
            await DeleteFoldersAsync(folderIdsFromMy, folderIdTrash);

            await folderDao.DeleteFolderAsync(folderIdMy);
        }

        if (!Equals(folderIdTrash, 0))
        {
            var fileIdsFromTrash = await fileDao.GetFilesAsync(folderIdTrash).ToListAsync();
            var folderIdsFromTrash = await folderDao.GetFoldersAsync(folderIdTrash).ToListAsync();

            await DeleteFilesAsync(fileIdsFromTrash, folderIdTrash);
            await DeleteFoldersAsync(folderIdsFromTrash, folderIdTrash);

            await folderDao.DeleteFolderAsync(folderIdTrash);
        }

        await fileSecurity.RemoveSubjectAsync(userFromId, true);

        // Last, so that a failure of the pin or the list of recovery administrators does not keep the personal data.
        await recoveryKeyManager.DeletePinAsync(userFromId);
        try
        {
            await recoveryKeyManager.DropAdminAsync(userFromId);
        }
        catch (Exception e)
        {
            _logger.WarningRecoveryAdminNotDropped(userFromId, e);
        }
    }

    public async Task UpdatePersonalFolderModified(Guid userId, bool checkPermission = false)
    {
        if (checkPermission)
        {
            await DemandPermissionToDeletePersonalDataAsync(userId);
        }

        var folderDao = daoFactory.GetFolderDao<int>();

        var folderIdMy = await folderDao.GetFolderIDUserAsync(false, userId);
        if (folderIdMy == 0)
        {
            return;
        }

        var my = await folderDao.GetFolderAsync(folderIdMy);
        await folderDao.SaveFolderAsync(my);
    }

    public async Task DeletePersonalFolderAsync(Guid userId, bool checkPermission = false)
    {
        if (checkPermission)
        {
            await DemandPermissionToDeletePersonalDataAsync(userId);
        }

        var folderDao = daoFactory.GetFolderDao<int>();
        var fileDao = daoFactory.GetFileDao<int>();
        var linkDao = daoFactory.GetLinkDao<int>();

        if (folderDao == null || fileDao == null || linkDao == null)
        {
            return;
        }

        _logger.InformationDeletePersonalData(userId);

        var folderIdMy = await folderDao.GetFolderIDUserAsync(false, userId);
        var my = await folderDao.GetFolderAsync(folderIdMy);
        var folderIdTrash = await folderDao.GetFolderIDTrashAsync(false, userId);

        if (!Equals(folderIdMy, 0))
        {
            var fileIdsFromMy = await fileDao.GetFilesAsync(folderIdMy).ToListAsync();
            var folderIdsFromMy = await folderDao.GetFoldersAsync(folderIdMy).ToListAsync();

            await DeleteFilesAsync(fileIdsFromMy, folderIdTrash);
            await DeleteFoldersAsync(folderIdsFromMy, folderIdTrash);

            await socketManager.DeleteFolder(my, action: async () => await folderDao.DeleteFolderAsync(folderIdMy));

            var cacheKey = $"my/{tenantManager.GetCurrentTenantId()}/{userId}";
            await notifyMyFolder.PublishAsync(new ClearMyFolderItem { Key = cacheKey }, CacheNotifyAction.Remove);
        }
    }

    private async Task DeleteFilesAsync<T>(IEnumerable<T> fileIds, T folderIdTrash)
    {
        var folderDao = daoFactory.GetFolderDao<T>();
        var fileDao = daoFactory.GetFileDao<T>();
        var linkDao = daoFactory.GetLinkDao<T>();

        foreach (var fileId in fileIds)
        {
            var file = await fileDao.GetFileAsync(fileId);

            await fileMarker.RemoveMarkAsNewForAllAsync(file);

            await socketManager.DeleteFileAsync(file, action: async () => await fileDao.DeleteFileAsync(file.Id, file.GetFileQuotaOwner()));

            if (file.RootFolderType == FolderType.TRASH && !Equals(folderIdTrash, 0))
            {
                await folderDao.ChangeTreeFolderSizeAsync(folderIdTrash, -1 * file.ContentLength);
            }

            await linkDao.DeleteAllLinkAsync(file.Id);

            await fileDao.SaveProperties(file.Id, null);
        }
    }

    private async Task DeleteFoldersAsync<T>(IEnumerable<Folder<T>> folders, T folderIdTrash)
    {
        var folderDao = daoFactory.GetFolderDao<T>();
        var fileDao = daoFactory.GetFileDao<T>();

        foreach (var folder in folders)
        {
            await fileMarker.RemoveMarkAsNewForAllAsync(folder);

            var files = await fileDao.GetFilesAsync(folder.Id).ToListAsync();
            await DeleteFilesAsync(files, folderIdTrash);

            var subfolders = await folderDao.GetFoldersAsync(folder.Id).ToListAsync();
            await DeleteFoldersAsync(subfolders, folderIdTrash);

            if (await folderDao.IsEmptyAsync(folder.Id))
            {
                await socketManager.DeleteFolder(folder, action: async () => await folderDao.DeleteFolderAsync(folder.Id));
            }
        }
    }

    public async Task ReassignProvidersAsync(Guid userFromId, Guid userToId, bool checkPermission = false)
    {
        if (checkPermission)
        {
            await DemandPermissionToReassignDataAsync(userFromId, userToId);
        }

        var providerDao = daoFactory.ProviderDao;
        if (providerDao == null)
        {
            return;
        }

        //move thirdParty storage userFrom
        await foreach (var commonProviderInfo in providerDao.GetProvidersInfoAsync(userFromId))
        {
            _logger.InformationReassignProvider(commonProviderInfo.ProviderId, userFromId, userToId);
            await providerDao.UpdateProviderInfoAsync(commonProviderInfo.ProviderId, null, null, FolderType.DEFAULT, userToId);
        }
    }

    /// <summary>
    /// Gives the rooms of a user whose data is removed to another user and returns the private rooms it kept with the
    /// user, because nobody who could take them holds an encryption key.
    /// </summary>
    public async Task<List<int>> ReassignRoomsAsync(Guid userFromId, Guid userToId, bool checkPermission = false)
    {
        if (checkPermission)
        {
            await DemandPermissionToDeletePersonalDataAsync(userFromId);
        }

        if (daoFactory.GetFolderDao<int>() is not FolderDao folderDao)
        {
            return [];
        }

        var keptPrivateRoomIds = await ReassignPrivateRoomsAsync(userFromId, userToId);

        await folderDao.ReassignRoomsAsync(userFromId, userToId, keptPrivateRoomIds);

        return keptPrivateRoomIds;
    }

    /// <summary>
    /// A private room goes only to somebody who holds an encryption key, since nobody can open its files for anyone
    /// else: the preferred user, else the portal owner. When neither holds one, the room stays with its owner; the ids
    /// of those rooms are returned, so that the caller leaves them out of its own reassignment. A missing file key does
    /// not matter here: nobody may be left to issue it.
    /// </summary>
    public async Task<List<int>> ReassignPrivateRoomsAsync(Guid userFromId, Guid preferredUserToId)
    {
        if (daoFactory.GetFolderDao<int>() is not FolderDao folderDao)
        {
            return [];
        }

        var privateRoomIds = await folderDao.GetPrivateRoomIdsByOwnerAsync(userFromId);
        if (privateRoomIds.Count == 0)
        {
            return [];
        }

        if (await encryptionLoginProvider.HasKeysAsync(preferredUserToId))
        {
            // the caller's own reassignment moves them with the other rooms
            return [];
        }

        var ownerId = tenantManager.GetCurrentTenant().OwnerId;
        if (ownerId != userFromId && await encryptionLoginProvider.HasKeysAsync(ownerId))
        {
            await folderDao.ReassignFoldersAsync(ownerId, privateRoomIds);
            return [];
        }

        _logger.WarningPrivateRoomsKept(userFromId, privateRoomIds.Count);

        return privateRoomIds;
    }

    public async Task ReassignRoomsFoldersAsync(Guid userFromId, bool checkPermission = false)
    {
        if (checkPermission)
        {
            await DemandPermissionToDeletePersonalDataAsync(userFromId);
        }

        if (daoFactory.GetFolderDao<int>() is not FolderDao folderDao)
        {
            return;
        }

        await folderDao.ReassignRoomFoldersAsync(userFromId);

        var folderIdVirtualRooms = await folderDao.GetFolderIDVirtualRooms(false);
        var folderVirtualRooms = await folderDao.GetFolderAsync(folderIdVirtualRooms);

        await fileMarker.RemoveMarkAsNewAsync(folderVirtualRooms, userFromId);
    }

    public async Task ReassignFoldersAsync<T>(Guid userFromId, Guid userToId, IEnumerable<T> exceptFolderIds, bool checkPermission = false)
    {
        if (checkPermission)
        {
            await DemandPermissionToReassignDataAsync(userFromId, userToId);
        }

        var folderDao = daoFactory.GetFolderDao<T>();
        if (folderDao == null)
        {
            return;
        }

        _logger.InformationReassignFolders(userFromId, userToId);

        await folderDao.ReassignFoldersAsync(userFromId, userToId, exceptFolderIds);

        var folderIdVirtualRooms = await folderDao.GetFolderIDVirtualRooms(false);
        var folderVirtualRooms = await folderDao.GetFolderAsync(folderIdVirtualRooms);

        await fileMarker.RemoveMarkAsNewAsync(folderVirtualRooms, userFromId);
    }

    public async Task ReassignFilesAsync<T>(Guid userFromId, Guid userToId, IEnumerable<T> exceptFolderIds, bool checkPermission = false)
    {
        if (checkPermission)
        {
            await DemandPermissionToReassignDataAsync(userFromId, userToId);
        }

        var fileDao = daoFactory.GetFileDao<T>();
        if (fileDao == null)
        {
            return;
        }

        _logger.InformationReassignFiles(userFromId, userToId);

        await fileDao.ReassignFilesAsync(userFromId, userToId, exceptFolderIds);
    }

    public async Task ReassignRoomsFilesAsync(Guid userFromId, bool checkPermission = false)
    {
        if (checkPermission)
        {
            await DemandPermissionToDeletePersonalDataAsync(userFromId);
        }

        if (daoFactory.GetFileDao<int>() is not FileDao fileDao)
        {
            return;
        }

        await fileDao.ReassignRoomsFilesAsync(userFromId);
    }

    public async Task DeleteAiProjectThreadsAsync(Guid userId)
    {
        await fileSecurity.MarkAiProjectThreadsDeletedAsync(userId);
    }

    public async Task DeleteOwnedAiProjectThreadsAsync(Guid userId)
    {
        await fileSecurity.MarkOwnedAiProjectThreadsDeletedAsync(userId);
    }

    #endregion

    #region Favorites Manager

    public async Task<bool> ToggleFileFavoriteAsync<T>(T fileId, bool favorite)
    {
        if (favorite)
        {
            await AddToFavoritesAsync([], [fileId]);
        }
        else
        {
            await DeleteFavoritesAsync([], [fileId]);
        }

        return favorite;
    }

    public async ValueTask<List<FileEntry<T>>> AddToFavoritesAsync<T>(IEnumerable<T> foldersId, IEnumerable<T> filesId)
    {
        var tagDao = daoFactory.GetTagDao<T>();
        var fileDao = daoFactory.GetFileDao<T>();
        var folderDao = daoFactory.GetFolderDao<T>();

        var files = fileSecurity.FilterReadAsync(fileDao.GetFilesAsync(filesId).Where(file => !file.Encrypted)).ToListAsync();
        // A private room and its folders are skipped like an encrypted file: a favourite mark is a row about them that
        // lives outside the room.
        var cacheFolderDao = daoFactory.GetCacheFolderDao<T>();
        var folders = fileSecurity.FilterReadAsync(folderDao.GetFoldersAsync(foldersId)
                .Where(async (folder, _) => !await DocSpaceHelper.IsOrLocatedInPrivateRoomAsync(folder, cacheFolderDao)))
            .ToListAsync();

        List<FileEntry<T>> entries = [];

        foreach (var items in await Task.WhenAll(files.AsTask(), folders.AsTask()))
        {
            entries.AddRange(items);
        }

        var tags = entries.Select(entry => Tag.Favorite(authContext.CurrentAccount.ID, entry));

        await tagDao.SaveTagsAsync(tags);

        foreach (var entry in entries)
        {
            await socketManager.AddToFavoritesAsync(entry, [authContext.CurrentAccount.ID]);
            await filesMessageService.SendAsync(MessageAction.FileMarkedAsFavorite, entry, entry.Title);
        }

        return entries;
    }

    public async Task DeleteFavoritesAsync<T>(IEnumerable<T> foldersId, IEnumerable<T> filesId)
    {
        var tagDao = daoFactory.GetTagDao<T>();
        var fileDao = daoFactory.GetFileDao<T>();
        var folderDao = daoFactory.GetFolderDao<T>();

        var files = fileSecurity.FilterReadAsync(fileDao.GetFilesAsync(filesId)).ToListAsync();
        var folders = fileSecurity.FilterReadAsync(folderDao.GetFoldersAsync(foldersId)).ToListAsync();

        List<FileEntry<T>> entries = [];

        foreach (var items in await Task.WhenAll(files.AsTask(), folders.AsTask()))
        {
            entries.AddRange(items);
        }

        var tags = await tagDao.GetTagsAsync(authContext.CurrentAccount.ID, [TagType.Favorite], entries).ToListAsync();

        foreach (var entry in entries)
        {
            await tagDao.RemoveTagsAsync(entry, tags.Where(r => r.EntryType == entry.FileEntryType && Equals(r.EntryId, entry.Id)).Select(r => r.Id));
            await socketManager.RemoveFromFavoritesAsync(entry, [authContext.CurrentAccount.ID]);
            await filesMessageService.SendAsync(MessageAction.FileRemovedFromFavorite, entry, entry.Title);
        }
    }

    #endregion

    #region Templates Manager

    public async ValueTask<List<FileEntry<T>>> AddToTemplatesAsync<T>(IEnumerable<T> filesId)
    {
        if (await userManager.IsGuestAsync(authContext.CurrentAccount.ID))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        var tagDao = daoFactory.GetTagDao<T>();
        var fileDao = daoFactory.GetFileDao<T>();

        var files = await fileSecurity.FilterReadAsync(fileDao.GetFilesAsync(filesId))
            .Where(file => fileUtility.ExtsWebTemplate.Contains(FileUtility.GetFileExtension(file.Title), StringComparer.CurrentCultureIgnoreCase))
            .ToListAsync();

        var tags = files.Select(file => Tag.Template(authContext.CurrentAccount.ID, file));

        await tagDao.SaveTagsAsync(tags);

        return files;
    }

    public async Task DeleteTemplatesAsync<T>(IEnumerable<T> filesId)
    {
        if (await userManager.IsGuestAsync(authContext.CurrentAccount.ID))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        var tagDao = daoFactory.GetTagDao<T>();
        var fileDao = daoFactory.GetFileDao<T>();

        var files = await fileSecurity.FilterReadAsync(fileDao.GetFilesAsync(filesId)).ToListAsync();

        var tags = files.Select(file => Tag.Template(authContext.CurrentAccount.ID, file));

        await tagDao.RemoveTagsAsync(tags);
    }

    public async Task DeleteFromRecentAsync<T>(List<T> foldersIds, List<T> filesIds)
    {
        var fileDao = daoFactory.GetFileDao<T>();
        var folderDao = daoFactory.GetFolderDao<T>();
        var tagDao = daoFactory.GetTagDao<T>();

        var entries = new List<FileEntry<T>>(foldersIds.Count + filesIds.Count);

        var folders = folderDao.GetFoldersAsync(foldersIds).Cast<FileEntry<T>>().ToListAsync().AsTask();
        var files = fileDao.GetFilesAsync(filesIds).Cast<FileEntry<T>>().ToListAsync().AsTask();

        foreach (var items in await Task.WhenAll(folders, files))
        {
            entries.AddRange(items);
        }

        var tags = await tagDao.GetTagsAsync(authContext.CurrentAccount.ID, [TagType.Recent], entries).ToListAsync();
        var users = new[] { authContext.CurrentAccount.ID };
        var tasks = new List<Task>(entries.Count * 2);

        foreach (var e in entries)
        {
            tasks.Add(tagDao.RemoveTagsAsync(e, tags.Where(r => r.EntryType == e.FileEntryType && Equals(r.EntryId, e.Id)).Select(r => r.Id)));

            switch (e)
            {
                case File<T> file:
                    tasks.Add(socketManager.RemoveFromRecentAsync(file, users));
                    break;
                case Folder<T> folder:
                    tasks.Add(socketManager.DeleteFolder(folder, users: users));
                    break;
            }
        }

        await Task.WhenAll(tasks);
    }

    public async IAsyncEnumerable<FileEntry<T>> GetTemplatesAsync<T>(FilterType filter, int from, int count, bool subjectGroup, Guid? subjectId, string searchText, string[] extension,
        bool searchInContent)
    {
        subjectId ??= Guid.Empty;
        var folderDao = daoFactory.GetFolderDao<T>();
        var fileDao = daoFactory.GetFileDao<T>();

        var result = entryManager.GetTemplatesAsync(folderDao, fileDao, filter, subjectGroup, subjectId.Value, searchText, extension, searchInContent);

        await foreach (var r in result.Skip(from).Take(count))
        {
            yield return r;
        }
    }

    #endregion

    public async Task<bool> IsPublicAsync<T>(T entryId)
    {
        var entry = await GetEntryAsync(entryId, FileEntryType.Folder);
        return await fileSharing.IsPublicAsync(entry);
    }

    public async IAsyncEnumerable<AceWrapper> GetPureSharesAsync<T>(T entryId, FileEntryType entryType, ShareFilterType filterType, string text, int offset, int count)
    {
        var entry = await GetEntryAsync(entryId, entryType);

        await foreach (var ace in fileSharing.GetPureSharesAsync(entry, filterType, null, text, offset, count))
        {
            yield return ace;
        }
        //hack for the form-filling room. return a link to a file with the room key.
        if (entry is File<T> { IsPdf: true } file)
        {
            var parentRoom = await DocSpaceHelper.GetParentRoom(file, daoFactory.GetCacheFolderDao<T>());
            if (parentRoom?.FolderType != FolderType.FillingFormsRoom)
            {
                yield break;
            }
            var roomExternalLink = await fileSharing
                .GetPureSharesAsync(parentRoom, ShareFilterType.PrimaryExternalLink, null, null, 0, 1)
                .FirstOrDefaultAsync();

            if (roomExternalLink == null)
            {
                yield break;
            }
            var linkData = await externalShare.GetLinkDataAsync(file, roomExternalLink.Id);
            roomExternalLink.Link = await urlShortener.GetShortenLinkAsync(QueryHelpers.AddQueryString(linkData.Url, FilesLinkUtility.IsFile, "true"));

            yield return roomExternalLink;
        }
    }

    public async Task<int> GetPureSharesCountAsync<T>(T entryId, FileEntryType entryType, ShareFilterType filterType, string text)
    {
        var entry = await GetEntryAsync(entryId, entryType);

        return await fileSharing.GetPureSharesCountAsync(entry, filterType, text);
    }

    public async IAsyncEnumerable<AceWrapper> GetRoomSharedInfoAsync<T>(T roomId, IEnumerable<Guid> subjects)
    {
        var room = (await daoFactory.GetFolderDao<T>().GetFolderAsync(roomId)).NotFoundIfNull();

        await foreach (var ace in GetRoomSharedInfoAsync(room, subjects))
        {
            yield return ace;
        }
    }

    /// <summary>
    /// The same for a room the caller has just read. After a change of the access read the room anew: what the
    /// caller may see of the list is decided on the room as it was read.
    /// </summary>
    public IAsyncEnumerable<AceWrapper> GetRoomSharedInfoAsync<T>(Folder<T> room, IEnumerable<Guid> subjects)
    {
        return fileSharing.GetPureSharesAsync(room, subjects);
    }

    /// <summary>
    /// Answers with the primary external link of an entry, creating it when the entry has none. An explicitly
    /// revoked primary link is created again only when <c>recreateRevoked</c> is set: a read leaves it unset and
    /// reports the revoked link as missing instead of resurrecting it, an explicit create request sets it.
    /// </summary>
    public async Task<AceWrapper> GetPrimaryExternalLinkAsync<T>(
        T entryId,
        FileEntryType entryType,
        FileShare share = FileShare.Read,
        string title = null,
        DateTime expirationDate = default,
        bool denyDownload = false,
        bool? requiredAuth = null,
        string password = null,
        bool allowUnlimitedDate = false,
        bool recreateRevoked = false,
        LinkKeyMaterial keyMaterial = null,
        bool? passwordRequired = null)
    {
        await DemandAuthenticatedOrLinkAsync();
        var fileDao = daoFactory.GetFileDao<T>();
        var folderDao = daoFactory.GetFolderDao<T>();

        FileEntry<T> entry = entryType == FileEntryType.File
            ? await fileDao.GetFileAsync(entryId)
            : await folderDao.GetFolderAsync(entryId);

        entry.NotFoundIfNull();

        //hack for the form-filling room. return a link to a file with the room key.
        if (share is FileShare.FillForms && entry is File<T>)
        {
            var parentRoom = await DocSpaceHelper.GetParentRoom(entry, daoFactory.GetCacheFolderDao<T>());
            if (parentRoom?.FolderType == FolderType.FillingFormsRoom)
            {
                var roomExternalLink = await fileSharing.GetPureSharesAsync(parentRoom, ShareFilterType.PrimaryExternalLink, null, null, 0, 1).FirstOrDefaultAsync();

                if (roomExternalLink != null)
                {
                    var linkData = await externalShare.GetLinkDataAsync(entry, roomExternalLink.Id);
                    roomExternalLink.Link = await urlShortener.GetShortenLinkAsync(QueryHelpers.AddQueryString(linkData.Url, FilesLinkUtility.IsFile, "true"));
                    return roomExternalLink;
                }
            }
        }

        var link = await fileSharing.GetPureSharesAsync(entry, ShareFilterType.PrimaryExternalLink, null, null, 0, 1).FirstOrDefaultAsync();
        if (link == null)
        {
            // An explicitly revoked primary link stays revoked for a read: it reports 404 instead of
            // silently resurrecting the link. Entries that never had one keep the lazy creation, and an
            // explicit create request makes a new link, which also clears the revocation mark.
            var revoked = !recreateRevoked && await daoFactory.GetTagDao<T>()
                .GetTagsAsync([TagType.PrimaryLinkRevoked], [entry])
                .AnyAsync();

            if (revoked)
            {
                throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
            }

            var requiredAuthResolved = await ResolveRequiredAuthAsync(entry, requiredAuth ?? false, applyDefault: !requiredAuth.HasValue);

            await DetermineParentRoomType(entry);

            // A link of a private item brings key material and reads only, so the PDF defaults below do not apply to it.
            share = keyMaterial != null ? share : entry switch
            {
                // Any PDF is fillable, so fill-oriented rooms start the link at FillForms.
                File<T> { IsPdf: true, RootFolderType: FolderType.VirtualRooms, ParentRoomType: FolderType.FillingFormsRoom or FolderType.VirtualDataRoom } => FileShare.FillForms,
                // A public room hands its link to anonymous visitors, so a PDF never starts above Read
                // there - not even a form. Raising it stays a deliberate act through the link settings.
                File<T> { IsPdf: true, ParentRoomType: FolderType.PublicRoom } => FileShare.Read,
                // Anywhere else the link opens the PDF for editing, so it can be filled in place.
                File<T> { IsPdf: true, RootFolderType: FolderType.USER } when share != FileShare.Editing && share != FileShare.FillForms => FileShare.Editing,
                File<T> { IsPdf: true, RootFolderType: not FolderType.USER } => FileShare.Editing,
                _ => share
            };

            // An item of a private room takes its links from those who manage the room's links.
            if (!await fileSharingHelper.CanSetLinkAsync(entry))
            {
                throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
            }

            return await SetExternalLinkAsync(
                entry,
                Guid.NewGuid(),
                share,
                title ?? FilesCommonResource.DefaultExternalLinkTitle,
                primary: true,
                expirationDate: expirationDate != default
                    ? expirationDate
                    : entry.RootFolderType == FolderType.USER && !allowUnlimitedDate
                        ? DateTime.UtcNow.Add(filesLinkUtility.DefaultLinkLifeTime)
                        : default,
                denyDownload: denyDownload,
                requiredAuth: requiredAuthResolved,
                password: password,
                keyMaterial: keyMaterial,
                passwordRequired: passwordRequired);
        }

        return link;
    }

    public async Task<List<AceProcessingResult<T>>> SetAceObjectAsync<T>(AceCollection<T> aceCollection, bool notify, string culture = null, bool socket = true, bool beforeOwnerChange = false)
    {
        List<AceProcessingResult<T>> results = [];
        var fileDao = daoFactory.GetFileDao<T>();
        var folderDao = daoFactory.GetFolderDao<T>();

        var entries = await fileDao.GetFilesAsync(aceCollection.Files).Select(FileEntry<T> (file) => file).ToListAsync();
        entries.AddRange(await folderDao.GetFoldersAsync(aceCollection.Folders).ToListAsync());

        foreach (var entry in entries)
        {
            try
            {
                var resultSetAceObject = await fileSharingAceHelper.SetAceObjectAsync(aceCollection.Aces, entry, notify, aceCollection.Message, culture, socket, beforeOwnerChange);
                results.Add(resultSetAceObject);

                if (!resultSetAceObject.Changed)
                {
                    continue;
                }

                foreach (var (eventType, pastRecord, ace, _) in resultSetAceObject.ProcessedItems)
                {
                    if (ace.IsLink)
                    {
                        continue;
                    }

                    switch (ace.SubjectType)
                    {
                        case SubjectType.User:
                            {
                                var user = !string.IsNullOrEmpty(ace.Email)
                                    ? await userManager.GetUserByEmailAsync(ace.Email)
                                    : await userManager.GetUsersAsync(ace.Id);

                                var name = user.DisplayUserName(false, displayUserSettingsHelper);

                                if (entry is Folder<T> { IsRoom: true } folder)
                                {
                                    switch (eventType)
                                    {
                                        case EventType.Create:
                                            if (beforeOwnerChange)
                                            {
                                                break;
                                            }
                                            await filesMessageService.SendAsync(MessageAction.RoomCreateUser, entry, user.Id, ace.Access, null, true, name);
                                            if (notify)
                                            {
                                                await notifyClient.SendInvitedToRoom(folder, user);
                                            }
                                            break;
                                        case EventType.Remove:
                                            if (beforeOwnerChange)
                                            {
                                                break;
                                            }
                                            await filesMessageService.SendAsync(MessageAction.RoomRemoveUser, entry, user.Id, name);
                                            break;
                                        case EventType.Update:
                                            await filesMessageService.SendAsync(MessageAction.RoomUpdateAccessForUser, entry, user.Id, ace.Access, pastRecord.Share, true, name);
                                            if (notify)
                                            {
                                                await notifyClient.SendRoomUpdateAccessForUser(folder, user, ace.Access);

                                                var role = FileShareExtensions.GetAccessString(ace.Access, true, folder.FolderType == FolderType.AiRoom);
                                                var url = commonLinkUtility.GetFullAbsolutePath($"rooms/shared/{folder.Id}");
                                                await studioNotifyService.SendMsgUserRoleChangedAsync(user, folder.UniqID, folder.SettingsPrivate ? null : folder.Title, url, ace.Access.ToStringFast(), role, folder.FolderType == FolderType.AiRoom);
                                            }
                                            break;
                                    }
                                }
                                else
                                {
                                    switch (entry)
                                    {
                                        case File<T> file:
                                            await socketManager.UpdateFileAsync(file);
                                            break;
                                        case Folder<T> f:
                                            await socketManager.UpdateFolderAsync(f);
                                            break;
                                    }

                                    await filesMessageService.SendAsync(
                                        entry.FileEntryType == FileEntryType.Folder ? MessageAction.FolderUpdatedAccessFor : MessageAction.FileUpdatedAccessFor, entry,
                                        entry.Title, name, FileShareExtensions.GetAccessString(ace.Access));
                                }

                                break;
                            }
                        case SubjectType.Group:
                            {
                                var group = await userManager.GetGroupInfoAsync(ace.Id);
                                var isSystem = await userManager.IsSystemGroup(group.ID);
                                if (entry is Folder<T> { IsRoom: true } folder)
                                {
                                    var isAgent = folder.FolderType == FolderType.AiRoom;

                                    switch (eventType)
                                    {
                                        case EventType.Create:
                                            await filesMessageService.SendAsync(MessageAction.RoomGroupAdded, entry, group.Name, FileShareExtensions.GetAccessString(ace.Access, true, folder.FolderType == FolderType.AiRoom), group.ID.ToString(), isSystem.ToString(CultureInfo.InvariantCulture));
                                            break;
                                        case EventType.Remove:
                                            await filesMessageService.SendAsync(MessageAction.RoomGroupRemove, entry, group.Name, group.ID.ToString(), isSystem.ToString(CultureInfo.InvariantCulture));
                                            break;
                                        case EventType.Update:
                                            await filesMessageService.SendAsync(MessageAction.RoomUpdateAccessForGroup, entry, group.Name,
                                                FileShareExtensions.GetAccessString(ace.Access, true, isAgent), group.ID.ToString(),
                                                FileShareExtensions.GetAccessString(pastRecord.Share, true, isAgent), isSystem.ToString(CultureInfo.InvariantCulture));
                                            break;
                                    }
                                }
                                else
                                {
                                    await filesMessageService.SendAsync(
                                        entry.FileEntryType == FileEntryType.Folder ? MessageAction.FolderUpdatedAccessFor : MessageAction.FileUpdatedAccessFor, entry,
                                        entry.Title, group.Name, FileShareExtensions.GetAccessString(ace.Access));
                                }

                                break;
                            }
                    }
                }
            }
            catch (Exception e)
            {
                throw GenerateException(e);
            }
        }

        return results;
    }

    public async Task RemoveAceAsync<T>(List<T> filesId, List<T> foldersId)
    {
        if (!authContext.IsAuthenticated)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        var fileDao = daoFactory.GetFileDao<T>();
        var folderDao = daoFactory.GetFolderDao<T>();

        await foreach (var entry in fileDao.GetFilesAsync(filesId))
        {
            await RemoveSharesAsync(entry);
            await filesMessageService.SendAsync(MessageAction.FileRemovedFromList, entry, entry.Title);
        }

        await foreach (var entry in folderDao.GetFoldersAsync(foldersId))
        {
            await RemoveSharesAsync(entry);
            await filesMessageService.SendAsync(MessageAction.FolderRemovedFromList, entry, entry.Title);
        }

        return;

        async Task RemoveSharesAsync(FileEntry<T> entry)
        {
            // Revoking someone else's rights requires the same permission as granting them;
            // a portal admin may always clean up, except in a private room, which answers to its members alone.
            var inPrivateRoom = entry is Folder<T> { IsRoom: true, SettingsPrivate: true } || await DocSpaceHelper.LocatedInPrivateRoomAsync(entry, daoFactory.GetCacheFolderDao<T>());

            if (await fileSharingHelper.CanSetAccessAsync(entry) || (!inPrivateRoom && await global.IsDocSpaceAdministratorAsync))
            {
                // The entry owner's record stays: revoking it would delete the entry from its owner's list.
                var ownerId = entry.RootFolderType == FolderType.USER ? entry.RootCreateBy : entry.CreateBy;

                var records = await fileSecurity
                    .GetPureSharesAsync(entry, ShareFilterType.UserOrGroup, null, null)
                    .Where(r => r.Subject != ownerId)
                    .ToListAsync();

                var subjects = records.Select(r => r.Subject).ToList();

                // The keys go before the access does, so that nobody is out of the room while still holding them;
                // the caller's own keys go with RemoveAceAsync below.
                if (entry is Folder<T> { IsRoom: true, SettingsPrivate: true } privateRoom)
                {
                    await fileSharingAceHelper.RevokeFileKeysAsync(privateRoom, subjects.Where(s => s != authContext.CurrentAccount.ID).ToList());
                }

                foreach (var record in records)
                {
                    if (record.SubjectType == SubjectType.User && entry is Folder<T> { FolderType: FolderType.AiProjectRoom, Id: int projectId })
                    {
                        await fileSecurity.RemoveAiProjectMemberAsync(record.Subject, projectId);
                    }
                    else
                    {
                        await fileSecurity.ShareAsync(entry.Id, entry.FileEntryType, record.Subject, FileShare.None);
                    }
                }

                // keep the caller's own list-cleanup semantics (favorites / recent / new-marks)
                await fileSharingAceHelper.RemoveAceAsync(entry);
                return;
            }

            // Anyone who can read the entry (a directly shared member or a visitor through an
            // external link) may take it out of their own list; a stranger has nothing to remove.
            if (!await fileSecurity.CanReadAsync(entry))
            {
                throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
            }

            await fileSharingAceHelper.RemoveAceAsync(entry);
        }
    }

    public async Task<List<MentionWrapper>> GetInfoUsersAsync(List<Guid> userIds)
    {
        if (!authContext.IsAuthenticated)
        {
            return null;
        }

        var users = new List<MentionWrapper>();

        foreach (var uid in userIds)
        {
            var user = await userManager.GetUsersAsync(uid);
            if (user.Id.Equals(Constants.LostUser.Id))
            {
                continue;
            }

            users.Add(await mentionWrapperCreator.CreateMentionWrapperAsync(user));
        }

        return users;
    }

    public async Task<AceWrapper> SetInvitationLinkAsync<T>(T roomId, Guid linkId, string title, FileShare share, DateTime expirationDate, int? maxUseCount)
    {
        var room = (await daoFactory.GetFolderDao<T>().GetFolderAsync(roomId)).NotFoundIfNull();

        var currentUseCount = 0;
        if (maxUseCount.HasValue)
        {
            var link = (await fileSecurity.GetSharesAsync(room, [linkId])).FirstOrDefault();
            if (link?.Options != null)
            {
                currentUseCount = link.Options.CurrentUseCount;
                if (maxUseCount.Value < currentUseCount)
                {
                    throw new ArgumentException(null, nameof(maxUseCount));
                }
            }
        }

        var options = new FileShareOptions
        {
            Title = !string.IsNullOrEmpty(title)
                ? title
                : FilesCommonResource.DefaultInvitationLinkTitle,
            MaxUseCount = maxUseCount,
            CurrentUseCount = currentUseCount
        };

        var expirationDateUtc = tenantUtil.DateTimeToUtc(expirationDate);
        if (expirationDateUtc != DateTime.MinValue)
        {
            if (expirationDateUtc < DateTime.UtcNow || expirationDateUtc > DateTime.UtcNow.AddYears(FilesLinkUtility.MaxLinkLifeTimeInYears))
            {
                throw new ArgumentException(null, nameof(expirationDate));
            }

            options.ExpirationDate = expirationDateUtc;
        }

        var result = await SetAceLinkAsync(room, SubjectType.InvitationLink, linkId, share, options);

        // SetAceObjectAsync sets nothing for a repeat with the same settings, and skips a link whose id is the id of
        // the room's creator, or of a removed or terminated account. Reading the result made both a
        // NullReferenceException, a 500. A repeat answers with the link it left as it was. An id that names an account,
        // not a link, is the caller's input: 400, instead of the record of that account as a link.
        if (result == null)
        {
            var stored = await fileSharing.GetPureSharesAsync(room, [linkId]).FirstOrDefaultAsync();

            if (stored is not { SubjectType: SubjectType.InvitationLink })
            {
                throw new ArgumentException("The link ID is the ID of an account, not of a link", nameof(linkId));
            }

            return stored;
        }

        await filesMessageService.SendAsync(_roomMessageActions[SubjectType.InvitationLink][result.EventType], room, result.Ace.Id, result.Ace.FileShareOptions?.Title,
            FileShareExtensions.GetAccessString(result.Ace.Access, true, room.FolderType == FolderType.AiRoom));

        return await fileSharing.GetPureSharesAsync(room, [result.Ace.Id]).FirstOrDefaultAsync();
    }

    public async Task<File<T>> SaveAsPdf<T>(T fileId, T folderId, string title)
    {
        try
        {
            var fileDao = daoFactory.GetFileDao<T>();
            var folderDao = daoFactory.GetFolderDao<T>();

            var file = await fileDao.GetFileAsync(fileId);
            file.NotFoundIfNull();
            if (!await fileSecurity.CanReadAsync(file))
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
            }

            var folder = await folderDao.GetFolderAsync(folderId);
            folder.NotFoundIfNull();
            if (!await fileSecurity.CanCreateAsync(folder))
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
            }

            var fileUri = pathProvider.GetFileStreamUrl(file);
            var fileExtension = file.ConvertedExtension;
            var docKey = await documentServiceHelper.GetDocKeyAsync(file);

            fileUri = documentServiceConnector.ReplaceCommunityAddress(fileUri);

            var (_, convertedDocumentUri, _) = await documentServiceConnector.GetConvertedUriAsync(fileUri, fileExtension, "pdf", docKey, null, CultureInfo.CurrentUICulture.Name, null, null, null, false, false);

            var pdfFile = serviceProvider.GetService<File<T>>();
            pdfFile.Title = !string.IsNullOrEmpty(title) ? $"{title}.pdf" : FileUtility.ReplaceFileExtension(file.Title, "pdf");
            pdfFile.ParentId = folder.Id;
            pdfFile.Comment = FilesCommonResource.CommentCreate;

            using var request = new HttpRequestMessage(HttpMethod.Get, convertedDocumentUri);

#pragma warning disable CA2000 // HttpClient is short-lived and disposed by runtime
            var httpClient = clientFactory.CreateClient();
#pragma warning restore CA2000

            // The converted copy is fetched from the address the document service gave. A send that failed was a plain
            // exception, a 500, and an answer with an error was saved as the PDF; both are failures of the document
            // service, a 502, as for the conversion itself. No token is passed, so a cancelled send is the client's timeout.
            HttpResponseMessage sent;
            try
            {
                sent = await httpClient.SendAsync(request);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                throw new CustomHttpException(HttpStatusCode.BadGateway, FilesCommonResource.ErrorMessage_DocServiceException, e);
            }

            using var response = sent;
            if (!response.IsSuccessStatusCode)
            {
                throw new CustomHttpException(HttpStatusCode.BadGateway, $"{FilesCommonResource.ErrorMessage_DocServiceException} {response.StatusCode}");
            }

            await using var fileStream = await response.Content.ReadAsStreamAsync();
            File<T> result;

            if (fileStream.CanSeek)
            {
                pdfFile.ContentLength = fileStream.Length;
                result = await fileDao.SaveFileAsync(pdfFile, fileStream);
            }
            else
            {
                var (buffered, isNew) = await tempStream.TryGetBufferedAsync(fileStream);
                try
                {
                    pdfFile.ContentLength = buffered.Length;
                    result = await fileDao.SaveFileAsync(pdfFile, buffered);
                }
                finally
                {
                    if (isNew)
                    {
                        await buffered.DisposeAsync();
                    }
                }
            }

            if (result != null)
            {
                await filesMessageService.SendAsync(MessageAction.FileCreated, result, result.Title);
                await fileMarker.MarkAsNewAsync(result);
                await socketManager.CreateFileAsync(result);
                await webhookManager.PublishAsync(WebhookTrigger.FileCreated, result);
            }

            return result;
        }
        catch (Exception e)
        {
            throw GenerateException(e);
        }
    }

    public async Task<AceWrapper> SetExternalLinkAsync<T>(T entryId, FileEntryType entryType, Guid linkId, string title, FileShare share, DateTime expirationDate = default,
        string password = null, bool denyDownload = false, bool requiredAuth = false, bool primary = false, LinkKeyMaterial keyMaterial = null, bool? passwordRequired = null)
    {
        FileEntry<T> entry = entryType == FileEntryType.File
            ? await daoFactory.GetFileDao<T>().GetFileAsync(entryId)
            : await daoFactory.GetFolderDao<T>().GetFolderAsync(entryId);

        if (entry != null)
        {
            if (share is FileShare.None)
            {
                await CheckPrimaryLinkRevokeAsync(entry, linkId);
            }
            else
            {
                requiredAuth = await ResolveRequiredAuthAsync(entry, requiredAuth, linkId == Guid.Empty);
            }
        }

        //hack for the form-filling room. return a link to a file with the room key.
        if (entry is File<T> { IsPdf: true })
        {
            var parentRoom = await DocSpaceHelper.GetParentRoom(entry, daoFactory.GetCacheFolderDao<T>());
            if (parentRoom?.FolderType == FolderType.FillingFormsRoom && share is FileShare.FillForms or FileShare.None)
            {
                var roomExternalLink = await SetExternalLinkAsync(parentRoom.NotFoundIfNull(), linkId, share, title, expirationDate, password, denyDownload, primary, requiredAuth, keyMaterial, passwordRequired);
                var linkData = await externalShare.GetLinkDataAsync(entry, roomExternalLink.Id);
                roomExternalLink.Link = await urlShortener.GetShortenLinkAsync(QueryHelpers.AddQueryString(linkData.Url, FilesLinkUtility.IsFile, "true"));
                return roomExternalLink;
            }
        }

        return await SetExternalLinkAsync(entry.NotFoundIfNull(), linkId, share, title, expirationDate, password, denyDownload, primary, requiredAuth, keyMaterial, passwordRequired);
    }

    public async Task<FileReferenceDto> GetReferenceDataAsync<T>(string fileId, string portalName, T sourceFileId, string path, string link)
    {
        File<T> file = null;
        var fileDao = daoFactory.GetFileDao<T>();
        // A fileKey that is no id of the source file's type - not a number, beyond the int range, the id of a
        // third-party file - names no file of this lookup, so it does not resolve here, as a key of another portal
        // does not; the lookup goes on by path and link. Convert.ChangeType threw for it, and a 500 came back.
        if (portalName == tenantManager.GetCurrentTenantId().ToString() && TryParseFileKey(fileId, out T fileKey))
        {
            file = await fileDao.GetFileAsync(fileKey);
        }

        if (file == null && !string.IsNullOrEmpty(path) && string.IsNullOrEmpty(link))
        {
            var source = await fileDao.GetFileAsync(sourceFileId);

            if (source == null)
            {
                return new FileReferenceDto { Error = FilesCommonResource.ErrorMessage_FileNotFound };
            }

            if (!await fileSecurity.CanReadAsync(source))
            {
                throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_ReadFile);
            }

            var folderDao = daoFactory.GetFolderDao<T>();
            var folder = await folderDao.GetFolderAsync(source.ParentId);
            if (!await fileSecurity.CanReadAsync(folder))
            {
                throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_ReadFolder);
            }

            var list = fileDao.GetFilesAsync(folder.Id, new OrderBy(SortedByType.AZ, true), FilterType.FilesOnly, false, Guid.Empty, path, null, false);
            file = await list.FirstOrDefaultAsync(fileItem => fileItem.Title == path);
        }

        if (file == null && !string.IsNullOrEmpty(link))
        {
            if (!link.StartsWith(baseCommonLinkUtility.GetFullAbsolutePath(filesLinkUtility.FilesBaseAbsolutePath)))
            {
                return new FileReferenceDto { Url = link };
            }

            var start = commonLinkUtility.ServerRootPath + "/s/";
            if (link.StartsWith(start))
            {
                await using var context = await dbContextFactory.CreateDbContextAsync();
                var decode = shortUrl.Decode(link[start.Length..]);
                var sl = await context.ShortLinks.FindAsync(decode);
                if (sl != null)
                {
                    link = sl.Link;
                }
            }

            var url = new UriBuilder(link);
            var id = HttpUtility.ParseQueryString(url.Query)[FilesLinkUtility.FileId];
            if (!string.IsNullOrEmpty(id))
            {
                if (int.TryParse(id, out var resultId))
                {
                    var dao = daoFactory.GetFileDao<int>();
                    file = await dao.GetFileAsync(resultId) as File<T>;
                }
                else
                {
                    var dao = daoFactory.GetFileDao<string>();
                    file = await dao.GetFileAsync(id) as File<T>;
                }
            }
        }

        if (file == null)
        {
            return new FileReferenceDto { Error = FilesCommonResource.ErrorMessage_FileNotFound };
        }

        if (!await fileSecurity.CanReadAsync(file))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_ReadFile);
        }

        // A reference is resolved by the document server, which sees nothing but ciphertext here.
        if (file.Encrypted || await DocSpaceHelper.LocatedInPrivateRoomAsync(file, daoFactory.GetCacheFolderDao<T>()))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_ReadFile);
        }

        var fileStable = file;
        if (file.Forcesave != ForcesaveType.None)
        {
            fileStable = await fileDao.GetFileStableAsync(file.Id, file.Version);
        }

        var docKey = await documentServiceHelper.GetDocKeyAsync(fileStable);

        var fileReference = new FileReferenceDto
        {
            Path = file.Title,
            ReferenceData = new FileReferenceDataDto { FileKey = file.Id.ToString(), InstanceId = tenantManager.GetCurrentTenantId().ToString() },
            Url = documentServiceConnector.ReplaceCommunityAddress(pathProvider.GetFileStreamUrl(file, lastVersion: true)),
            FileType = file.ConvertedExtension.Trim('.'),
            Key = docKey,
            Link = baseCommonLinkUtility.GetFullAbsolutePath(filesLinkUtility.GetFileWebEditorUrl(file.Id))
        };
        fileReference.Token = documentServiceHelper.GetSignature(fileReference);
        return fileReference;
    }

    private static bool TryParseFileKey<T>(string fileKey, out T id)
    {
        if (typeof(T) == typeof(int))
        {
            // NumberStyles.Integer: what Convert.ChangeType accepted before keeps resolving.
            var parsed = int.TryParse(fileKey, NumberStyles.Integer, CultureInfo.InvariantCulture, out var intId);
            id = (T)(object)intId;
            return parsed;
        }

        id = (T)(object)fileKey;
        return fileKey is not null;
    }

    public async Task<bool> ShouldPreventUserDeletion<T>(Folder<T> room, Guid userId)
    {
        if (room.FolderType != FolderType.VirtualDataRoom)
        {
            return false;
        }

        var fileDao = daoFactory.GetFileDao<T>();
        return await fileDao.GetUserFormRolesInRoom(room.Id, userId).AnyAsync();
    }

    public async Task<List<MentionWrapper>> SharedUsersAsync<T>(T fileId)
    {
        var fileDao = daoFactory.GetFileDao<T>();

        FileEntry<T> file = await fileDao.GetFileAsync(fileId);

        if (file == null)
        {
            // InvalidOperationException is mapped to 403 by the middleware, which blamed the
            // caller's permissions for an id that resolves to nothing.
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        if (!await fileSecurity.CanReadAsync(file))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_ReadFile);
        }

        var usersIdWithAccess = await WhoCanRead(file);
        var links = await fileSecurity.GetPureSharesAsync(file, ShareFilterType.Link, null, null)
            .Select(x => x.Subject).ToHashSetAsync();

        // A guest is not a portal member: the only identity they may learn from a file they were
        // invited to is the identity of that file's owner.
        if (await userManager.IsGuestAsync(authContext.CurrentAccount.ID))
        {
            var ownerId = file.RootFolderType == FolderType.USER ? file.RootCreateBy : file.CreateBy;
            usersIdWithAccess = usersIdWithAccess.Where(id => id == ownerId || id == authContext.CurrentAccount.ID).ToList();
        }

        var users = usersIdWithAccess
            .Where(id => !id.Equals(authContext.CurrentAccount.ID) && !links.Contains(id))
            .Select(userManager.GetUsers);

        var result = await users
            .Where(u => u.Status != EmployeeStatus.Terminated)
            .ToAsyncEnumerable()
            .Select(async (UserInfo u, CancellationToken _) => await mentionWrapperCreator.CreateMentionWrapperAsync(u))
            .OrderBy(u => u.User, UserInfoComparer.Default)
            .ToListAsync();

        return result;
    }

    private async Task<List<Guid>> WhoCanRead<T>(FileEntry<T> entry)
    {
        var whoCanReadTask = (await fileSecurity.WhoCanReadAsync(entry, true)).ToList();

        if (!await DocSpaceHelper.InAiProjectAsync(entry, daoFactory.GetCacheFolderDao<T>()))
        {
            whoCanReadTask.AddRange((await userManager.GetUsersByGroupAsync(Constants.GroupAdmin.ID))
                .Select(x => x.Id));

            whoCanReadTask.Add(tenantManager.GetCurrentTenant().OwnerId);
        }

        var userIds = whoCanReadTask
            .Concat([entry.CreateBy])
            .Distinct()
            .ToList();

        return userIds;
    }

    public async Task<Folder<T>> SetPinnedStatusAsync<T>(T folderId, bool pin)
    {
        var folderDao = daoFactory.GetFolderDao<T>();

        var room = await folderDao.GetFolderAsync(folderId);

        // A room nobody has is missing, not forbidden: InvalidOperationException is mapped to 403 by
        // the middleware, which blamed the caller's permissions for an id that resolves to nothing.
        if (room == null)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (!await fileSecurity.CanPinAsync(room))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorrMessage_PinRoom);
        }

        var userId = authContext.CurrentAccount.ID;

        var tagDao = daoFactory.GetTagDao<T>();
        var tag = Tag.Pin(userId, room);

        if (pin)
        {
            await using (await distributedLockProvider.TryAcquireFairLockAsync($"pin_{userId}"))
            {
                var tags = await tagDao.GetTagsAsync(userId, default, TagType.Pin).ToListAsync();

                var internalIds = tags.Select(x => x.EntryId).OfType<int>();
                var internalFolders = await daoFactory.GetFolderDao<int>().GetFoldersAsync(internalIds).ToListAsync();

                var agentTagsCount = internalFolders.Count(x => x.IsAgent);
                var aiHubTagsCount = internalFolders.Count(x => x.RootFolderType == FolderType.AiHub);
                var roomTagsCount = tags.Count - agentTagsCount - aiHubTagsCount;

                var tagsCount = room.IsAgent
                    ? agentTagsCount
                    : room.RootFolderType == FolderType.AiHub ? aiHubTagsCount : roomTagsCount;

                if (tagsCount >= fileUtilityConfiguration.MaxPinnedRooms)
                {
                    throw new InvalidOperationException(FilesCommonResource.ErrorrMessage_PinRoom);
                }

                await tagDao.SaveTagsAsync(tag);
            }
        }
        else
        {
            var tags = await tagDao.GetTagsAsync(userId, [TagType.Pin], [room]).ToListAsync();
            await tagDao.RemoveTagsAsync(room, tags.Select(r => r.Id));
        }

        room.Pinned = pin;

        await socketManager.UpdateFolderAsync(room);

        return room;
    }

    public async Task<Folder<T>> SetRoomSettingsAsync<T>(T folderId, bool? indexing, bool? denyDownload)
    {
        var folderDao = daoFactory.GetFolderDao<T>();
        var room = await folderDao.GetFolderAsync(folderId);

        if (room == null)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (!await fileSecurity.CanEditAsync(room))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        if (!room.IsRoom)
        {
            return room;
        }

        if (indexing.HasValue && room.SettingsIndexing != indexing)
        {
            if (indexing.Value)
            {
                await ReOrderAsync(room.Id, true, true);
            }

            room.SettingsIndexing = indexing.Value;
            await folderDao.SaveFolderAsync(room);

            await filesMessageService.SendAsync(indexing.Value
                ? MessageAction.RoomIndexingEnabled
                : MessageAction.RoomIndexingDisabled, room);
        }

        if (denyDownload.HasValue && room.SettingsDenyDownload != denyDownload)
        {
            room.SettingsDenyDownload = denyDownload.Value;
            await folderDao.SaveFolderAsync(room);

            await filesMessageService.SendAsync(denyDownload.Value
                ? MessageAction.RoomDenyDownloadEnabled
                : MessageAction.RoomDenyDownloadDisabled, room, room.Title);
        }

        return room;
    }

    public async Task<Folder<T>> SetRoomLifetimeSettingsAsync<T>(T folderId, RoomDataLifetime lifetime)
    {
        var folderDao = daoFactory.GetFolderDao<T>();
        var room = await folderDao.GetFolderAsync(folderId);

        if (room == null)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (!await fileSecurity.CanEditAsync(room))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        if (!room.IsRoom)
        {
            return room;
        }

        if (Equals(room.SettingsLifetime, lifetime))
        {
            return room;
        }

        room.SettingsLifetime = lifetime;
        await folderDao.SaveFolderAsync(room);

        if (lifetime != null)
        {
            await filesMessageService.SendAsync(MessageAction.RoomLifeTimeSet, room, lifetime.Value.ToString(), lifetime.Period.ToStringFast(),
                lifetime.DeletePermanently.ToString());
        }
        else
        {
            await filesMessageService.SendAsync(MessageAction.RoomLifeTimeDisabled, room);
        }

        return room;
    }

    public async Task<Folder<T>> ReOrderAsync<T>(T folderId, bool subfolders = false, bool init = false)
    {
        var folderDao = daoFactory.GetFolderDao<T>();
        var fileDao = daoFactory.GetFileDao<T>();

        var room = await folderDao.GetFolderAsync(folderId);

        // Missing room, same as in SetPinnedStatusAsync: 404, not the 403 the mapping of
        // InvalidOperationException produced.
        if (room == null)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (!await fileSecurity.CanEditRoomAsync(room))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        var orderBy = init ? new OrderBy(SortedByType.DateAndTime, false) : new OrderBy(SortedByType.CustomOrder, true);
        var folders = folderDao.GetFoldersAsync(folderId, orderBy, FilterType.None, false, Guid.Empty, null);
        var files = fileDao.GetFilesAsync(folderId, orderBy, FilterType.None, false, Guid.Empty, null, null, false);

        var entries = await files.Concat(folders.Cast<FileEntry>())
            .OrderBy(r => r.Order)
            .ToListAsync();

        Dictionary<T, int> fileIds = new();
        Dictionary<T, int> folderIds = new();

        for (var i = 1; i <= entries.Count; i++)
        {
            var entry = entries[i - 1];
            if (entry.Order != i)
            {
                switch (entry)
                {
                    case File<T> file:
                        fileIds.Add(file.Id, i);
                        break;
                    case Folder<T> folder:
                        folderIds.Add(folder.Id, i);
                        break;
                }
            }
        }

        if (fileIds.Count != 0)
        {
            await fileDao.InitCustomOrder(fileIds, folderId);
        }

        if (folderIds.Count != 0)
        {
            await folderDao.InitCustomOrder(folderIds, folderId);
        }

        if (subfolders)
        {
            foreach (var t in folderIds)
            {
                await ReOrderAsync(t.Key, true, init);
            }
        }

        return room;
    }

    public async Task<List<AceShortDto>> SendEditorNotifyAsync<T>(T fileId, MentionMessageRequest mentionMessage)
    {
        ArgumentNullException.ThrowIfNull(mentionMessage?.Emails);

        if (!authContext.IsAuthenticated)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        var fileDao = daoFactory.GetFileDao<T>();
        var file = await fileDao.GetFileAsync(fileId);

        if (file == null)
        {
            throw new FileNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        var canComment = await fileSecurity.CanCommentAsync(file);

        if (!canComment)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_EditFile);
        }

        var showSharingSettings = false;
        bool? canShare = null;
        if (file.Encrypted)
        {
            canShare = false;
            showSharingSettings = true;
        }


        var recipients = new List<Guid>();
        foreach (var email in mentionMessage.Emails)
        {
            canShare ??= await fileSharing.CanSetAccessAsync(file);

            var recipient = await userManager.GetUserByEmailAsync(email);
            if (recipient == null || recipient.Id == Constants.LostUser.Id)
            {
                showSharingSettings = canShare.Value;
                continue;
            }

            recipients.Add(recipient.Id);
        }

        var fileLink = filesLinkUtility.GetFileWebEditorUrl(file.Id);
        if (mentionMessage.ActionLink != null)
        {
            fileLink += "&" + FilesLinkUtility.Anchor + "=" + HttpUtility.UrlEncode(ActionLinkConfig.Serialize(mentionMessage.ActionLink.Map()));
        }

        var message = (mentionMessage.Message ?? "").Trim();
        const int maxMessageLength = 200;
        if (message.Length > maxMessageLength)
        {
            message = message[..maxMessageLength] + "...";
        }

        try
        {
            await notifyClient.SendEditorMentions(file, fileLink, recipients, message);
        }
        catch (Exception ex)
        {
            _logger.ErrorWithException(ex);
        }

        // The body used to be filled in only when `showSharingSettings` was set, which happens for an
        // encrypted file or an e-mail that resolves to nobody. Every ordinary mention therefore
        // answered 200 with nothing in it, so the caller could not tell what access the people it had
        // just mentioned actually have. Answer with one entry per mentioned recipient - including the
        // ones who have no access at all, which is exactly what the caller needs to know before it
        // decides whether to share.
        var aces = await fileSharing.GetSharedInfoAsync(file);
        var result = new List<AceShortDto>();

        foreach (var recipientId in recipients)
        {
            var ace = aces.FirstOrDefault(a => a.Id == recipientId && a.SubjectType == SubjectType.User);
            var recipient = await userManager.GetUsersAsync(recipientId);

            // Plain access names (AceStatusEnum_*), not room roles (RoleEnum_*): this is the mention
            // dialog in the editor, and "no access" only has a name in the plain set - RoleEnum_Restrict
            // does not exist, so the room format would answer null for exactly the case the caller
            // most needs to see.
            result.Add(new AceShortDto(
                ace?.SubjectName ?? recipient.DisplayUserName(displayUserSettingsHelper),
                FileShareExtensions.GetAccessString(ace?.Access ?? FileShare.Restrict, false),
                false));
        }

        return result;
    }

    /// <summary>
    /// The file keys issued to the caller for a file the caller reads; never the rows of anybody else.
    /// </summary>
    public async Task<List<FileKeys>> GetOwnFileKeysAsync<T>(T fileId)
    {
        var fileDao = daoFactory.GetFileDao<T>();
        var file = await fileDao.GetFileAsync(fileId);

        if (file == null)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        if (!await fileSecurity.CanReadAsync(file))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        return await fileDao.GetFileKeys(fileId, authContext.CurrentAccount.ID) ?? [];
    }

    /// <summary>
    /// Deletes the file key the caller holds for an encrypted file of a private room; nobody else's. 404 for no such file,
    /// 403 when the caller cannot read it, then 400 for a file that is not an encrypted file of a private room, 403
    /// when its room is archived and the refusal of <see cref="RecoveryKeyManager.DeleteOwnFileKeyAsync"/>: what kind of
    /// file it is is told only to a caller who reads it. Nothing is recorded: the row is the caller's own.
    /// </summary>
    public async Task DeleteOwnFileKeyAsync(int fileId)
    {
        var fileDao = daoFactory.GetFileDao<int>();
        var file = await fileDao.GetFileAsync(fileId);

        if (file == null)
        {
            throw new FileNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        if (!await fileSecurity.CanReadAsync(file))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        var room = file.Encrypted ? await DocSpaceHelper.GetParentRoom(file, daoFactory.GetCacheFolderDao<int>()) : null;
        if (room is not { SettingsPrivate: true })
        {
            throw new ArgumentException(FilesCommonResource.ErrorMessage_PrivateRoomOnly);
        }

        // In an archived room a member cannot issue the key again, so the caller's own one stays.
        if (room.RootFolderType == FolderType.Archive)
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        if (await recoveryKeyManager.DeleteOwnFileKeyAsync(fileId))
        {
            await AnnounceRoomFileKeysAsync(room.Id);
        }
    }

    /// <summary>
    /// Adds <paramref name="userId"/> to the private room <paramref name="roomId"/> with <paramref name="access"/> for a
    /// recovery administrator, who need not be a member or hold the right to share the room. After the checks of the key
    /// and the room: 400 when the user names no active account (a group included), 422 for a guest, 400 when the room
    /// offers the user's type no such role or it is <see cref="FileShare.None"/>, 409 when the user owns the room or has
    /// a record in it. The access write keeps its own checks; a user without a personal key is refused by it. It sends
    /// the socket event of the new member and no invitation letter. An addition is recorded as
    /// <see cref="MessageAction.RoomUserAddedByOrganization"/> in the call, and the owner of the room gets a letter.
    /// </summary>
    public async Task AddRecoveryRoomMemberAsync(int roomId, Guid userId, FileShare access)
    {
        await recoveryKeyManager.DemandRecoveryKeyAsync();
        var room = await recoveryKeyManager.DemandRecoveryRoomAsync(roomId, allowArchived: false);

        var user = await userManager.GetUsersAsync(userId);
        if (user.Id != userId || userId == Guid.Empty || user.Removed || user.Status != EmployeeStatus.Active)
        {
            throw new ArgumentException(FilesCommonResource.ErrorMessage_UserNotFound, nameof(userId));
        }

        var userType = await userManager.GetUserTypeAsync(user);
        if (userType == EmployeeType.Guest)
        {
            throw new CustomHttpException(HttpStatusCode.UnprocessableEntity, "A guest cannot be added to a private room by the organization");
        }

        if (access == FileShare.None
            || !FileSecurity.AvailableUserAccesses.TryGetValue(userType, out var userAccesses) || !userAccesses.Contains(access)
            || !FileSecurity.IsAvailableAccess(access, SubjectType.User, room.FolderType))
        {
            throw new ArgumentException(FilesCommonResource.ErrorMessage_RoleNotAvailable, nameof(access));
        }

        await recoveryKeyManager.RunRoomLockedAsync(room.Id, async () =>
        {
            // read again under the lock: a call that held it may have added the user or assigned them the owner
            room = await recoveryKeyManager.DemandRecoveryRoomAsync(roomId, allowArchived: false);
            if (room.CreateBy == userId || await fileSecurity.GetPureSharesAsync(room, [userId]).AnyAsync())
            {
                throw new CustomHttpException(HttpStatusCode.Conflict, "The user is the owner of the room or already has a role in it");
            }

            bool changed;
            try
            {
                changed = (await fileSharingAceHelper.SetAceObjectAsync(
                    [new AceWrapper { Id = userId, SubjectType = SubjectType.User, Access = access }],
                    room, notify: false, message: null, waiveCallerRight: true)).Changed;
            }
            catch (Exception e)
            {
                if (!await IsStoredAsync(async () => await fileSecurity.GetPureSharesAsync(await daoFactory.GetFolderDao<int>().GetFolderAsync(roomId), [userId]).AnyAsync(r => r.Share == access)))
                {
                    throw;
                }

                _logger.WarningOrganizationChangeStored(roomId, e);
                changed = true;
            }

            // A record that appeared through another route in the meantime is no addition by the organization.
            if (!changed)
            {
                throw new CustomHttpException(HttpStatusCode.Conflict, "The user is the owner of the room or already has a role in it");
            }

            return true;
        }, async () =>
        {
            try
            {
                if (await filesMessageService.SendStoredAsync(MessageAction.RoomUserAddedByOrganization, room, userId, access, user.DisplayUserName(false, displayUserSettingsHelper)) == null)
                {
                    _logger.ErrorOrganizationMemberNotRecorded(room.Id, null);
                }
            }
            catch (Exception e)
            {
                _logger.ErrorOrganizationMemberNotRecorded(room.Id, e);
            }

            try
            {
                await notifyClient.SendRoomUserAddedByOrganizationAsync(room, user, authContext.CurrentAccount.ID);
            }
            catch (Exception e)
            {
                _logger.WarningOrganizationMemberLetterNotQueued(room.Id, e);
            }
        });
    }

    /// <summary>
    /// Whether a change of a room that failed is in the store all the same, since a step after the write can fail it. A read
    /// that fails too answers no, so the caller keeps the first failure.
    /// </summary>
    private static async Task<bool> IsStoredAsync(Func<Task<bool>> read)
    {
        try
        {
            return await read();
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Puts the access records of <paramref name="subjects"/> in a room back as <paramref name="records"/> holds them, when
    /// its new owner was not stored: the change of the owner writes the records first. A failure is logged, so the caller
    /// throws the first one.
    /// </summary>
    private async Task RestoreRecordsAsync(int roomId, List<Guid> subjects, List<FileShareRecord<int>> records)
    {
        try
        {
            foreach (var subject in subjects)
            {
                var record = records.Find(r => r.Subject == subject);
                await fileSecurity.ShareAsync(roomId, FileEntryType.Folder, subject, record?.Share ?? FileShare.None, record?.SubjectType ?? SubjectType.User, record?.Options, record?.Owner);
            }
        }
        catch (Exception e)
        {
            _logger.WarningOrganizationRecordsNotRestored(roomId, e);
        }
    }

    /// <summary>
    /// Makes <paramref name="userId"/> the owner of a private room for a recovery administrator, whatever the state of the
    /// present owner's account, after the checks of <see cref="RecoveryKeyManager.DemandRecoveryKeyAsync"/> and
    /// <see cref="RecoveryKeyManager.DemandRecoveryRoomAsync"/>, in this order: a user with no
    /// record in the room or no active account (400), a guest or a user (403), no personal key (403), a file of the room
    /// with a wrap whose key the user holds for no current key pair (409). The present owner is taken again, and nothing
    /// is changed, recorded or sent. The change is <see cref="ChangeOwnerAsync{T}"/>
    /// without its checks of the caller, which records <see cref="MessageAction.RoomChangeOwner"/>; the former owner,
    /// read before it, is named in <see cref="MessageAction.RecoveryKeyRoomOwnerAssigned"/> and gets a letter, and the
    /// clients that show the room are told. One call per room at a time.
    /// </summary>
    public async Task AssignRecoveryRoomOwnerAsync(int roomId, Guid userId)
    {
        var key = await recoveryKeyManager.DemandRecoveryKeyAsync();
        await recoveryKeyManager.DemandRecoveryRoomAsync(roomId);

        Folder<int> room = null;
        UserInfo user = null;
        var formerOwnerId = Guid.Empty;
        await recoveryKeyManager.RunRoomLockedAsync(roomId, async () =>
        {
            // read again under the lock: a call that held it may have assigned an owner
            room = await recoveryKeyManager.DemandRecoveryRoomAsync(roomId);
            formerOwnerId = room.CreateBy;

            user = await userManager.GetUsersAsync(userId);
            var active = user.Id == userId && userId != Guid.Empty && user.Status == EmployeeStatus.Active;
            if (active && userId == formerOwnerId)
            {
                return false;
            }

            var records = await fileSecurity.GetPureSharesAsync(room, [userId, formerOwnerId]).ToListAsync();
            if (!active || !records.Exists(r => r.Subject == userId && r.Share is not (FileShare.Restrict or FileShare.None)))
            {
                throw new ArgumentException(FilesCommonResource.ErrorMessage_UserNotFound, nameof(userId));
            }

            if (await userManager.IsGuestAsync(user) || await userManager.IsUserAsync(user))
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_ChangeOwner);
            }

            await encryptionLoginProvider.ThrowIfKeysAreNotSetAsync(userId);

            if (await recoveryKeyManager.HasRecoverableFilesAsync(room.Id, userId, key))
            {
                throw new CustomHttpException(HttpStatusCode.Conflict, "The user holds no key of a file of the room that has a wrap");
            }

            try
            {
                await ChangeOwnerAsync([room.Id], [], userId, checkAccess: false, allowArchived: true).ToListAsync();
            }
            catch (Exception e)
            {
                if (!await IsStoredAsync(async () => (await daoFactory.GetFolderDao<int>().GetFolderAsync(roomId)).CreateBy == userId))
                {
                    await RestoreRecordsAsync(roomId, [userId, formerOwnerId], records);
                    throw;
                }

                _logger.WarningOrganizationChangeStored(roomId, e);
            }

            return true;
        }, async () =>
        {
            await recoveryKeyManager.RecordRoomOwnerAssignedAsync(room.Id, formerOwnerId, userId);

            try
            {
                await notifyClient.SendRoomOwnerReplacedByOrganizationAsync(room, formerOwnerId, user, authContext.CurrentAccount.ID);
            }
            catch (Exception e)
            {
                _logger.WarningOrganizationOwnerLetterNotQueued(room.Id, e);
            }

            try
            {
                // read again: the room above is the one from before the change
                await socketManager.UpdateFolderAsync(await daoFactory.GetFolderDao<int>().GetFolderAsync(room.Id));
            }
            catch (Exception e)
            {
                _logger.WarningOrganizationOwnerNotAnnounced(room.Id, e);
            }
        });
    }

    /// <summary>
    /// The file keys issued to the caller for each file of <paramref name="fileIds"/>, in the order given. The files, the
    /// read check and the rows are loaded once for the whole list. A file that does not exist or that the caller cannot
    /// read gets, instead of keys, the refusal <see cref="GetOwnFileKeysAsync{T}(T)"/> answers for it: 403 with its text.
    /// A read file comes with the address of its content that the information about the file names.
    /// </summary>
    public async Task<List<OwnFileKeysOfFile>> GetOwnFileKeysOfFilesAsync(IReadOnlyCollection<int> fileIds)
    {
        var fileDao = daoFactory.GetFileDao<int>();
        var files = await fileDao.GetFilesAsync(fileIds).Cast<FileEntry<int>>().ToListAsync();
        var readable = await fileSecurity.FilterReadAsync(files.ToAsyncEnumerable()).ToDictionaryAsync(f => f.Id);
        var found = files.Select(f => f.Id).ToHashSet();
        var keys = readable.Count == 0 ? [] : await fileDao.GetFileKeysAsync(readable.Keys, authContext.CurrentAccount.ID);
        var keysByFile = keys.ToLookup(k => k.FileId);
        var viewUrls = new Dictionary<int, string>();
        foreach (var (id, file) in readable)
        {
            var shareKey = file.ShareRecord is { IsShareKeyLink: true } record ? await externalShare.CreateShareKeyAsync(record.Subject) : null;
            viewUrls[id] = externalShare.GetUrlWithShare(commonLinkUtility.GetFullAbsolutePath(filesLinkUtility.GetFileDownloadUrl(id)), shareKey);
        }

        return
        [
            .. fileIds.Select(id => !found.Contains(id) ? new OwnFileKeysOfFile(id, null, (int)HttpStatusCode.Forbidden, FilesCommonResource.ErrorMessage_FileNotFound)
                : !readable.ContainsKey(id) ? new OwnFileKeysOfFile(id, null, (int)HttpStatusCode.Forbidden, FilesCommonResource.ErrorMessage_SecurityException)
                : new OwnFileKeysOfFile(id, keysByFile[id].ToList(), null, null, viewUrls[id]))
        ];
    }

    public async Task<List<EncryptionKeyDto>> GetEncryptionAccessAsync<T>(T fileId)
    {
        var fileKeyPair = await encryptionKeyPairHelper.GetKeyPairAsync(fileId);

        return [.. fileKeyPair];
    }


    /// <summary>
    /// Stores the file keys of the recipients who can read the file. One who cannot, say because they were
    /// removed while another device was uploading with their key, must not cost everybody else theirs, so
    /// such a recipient is skipped and reported back.
    /// </summary>
    public async Task<FileKeysWriteResult> SetEncryptionInfoAsync<T>(T fileId, IEnumerable<FileKeyData> keys)
    {
        return await SetEncryptionInfoAsync(fileId, keys, await ReadRecoveryKeyAsync());
    }

    /// <summary>
    /// The recovery key read from the store (<see cref="RecoveryKeyManager.ReadAsync"/>), its failure a
    /// <see cref="FileKeysStoreException"/>.
    /// </summary>
    public Task<RecoveryKeySettings> ReadRecoveryKeyAsync() => FileKeysStoreException.RunAsync(recoveryKeyManager.ReadAsync);

    /// <summary>
    /// The same with the recovery key the caller read with <see cref="ReadRecoveryKeyAsync"/>. The wrap for the key is
    /// stored only while that key is still the current one.
    /// </summary>
    public async Task<FileKeysWriteResult> SetEncryptionInfoAsync<T>(T fileId, IEnumerable<FileKeyData> keys, RecoveryKeySettings recoveryKey)
    {
        // An id of a connected storage is read here first: a wrong one is the caller's mistake, and in the plan it would pass
        // for a failure of the store.
        if (fileId is not int)
        {
            await daoFactory.GetFileDao<T>().GetFileAsync(fileId);
        }

        var entries = keys.ToList();
        var plan = await PlanFileKeysWriteAsync([(fileId, PlannedRecipients(entries))], recoveryKey);

        return await SetEncryptionInfoAsync(fileId, entries, recoveryKey, plan, null, null);
    }

    /// <summary>
    /// The recipients of a write whose reads <see cref="PlanFileKeysWriteAsync"/> makes: none when the write is refused
    /// for a recipient named twice or a key of the wrong size, so such a write costs no read for each recipient and
    /// still gets the refusals of the file and its room first.
    /// </summary>
    public static List<Guid> PlannedRecipients(List<FileKeyData> entries)
    {
        return entries.DistinctBy(k => k.UserId).Count() != entries.Count || entries.Any(k => k.PrivateKeyEnc is not { Length: > 0 and <= MaxFileKeyLength })
            ? []
            : [.. entries.Select(k => k.UserId)];
    }

    /// <summary>
    /// One file of a write of several files, with what <see cref="PlanFileKeysWriteAsync"/> read for all of them, so
    /// that the call reads the store and asks the access checks once for its files instead of once for each. The room of
    /// a file whose keys changed is added to <paramref name="changedRooms"/> instead of being announced, so that the
    /// caller announces each room once after all its files. The wrap for the recovery key goes through
    /// <paramref name="wraps"/>, whose lock the caller holds for all its files; without it, under a lock of its own.
    /// </summary>
    public async Task<FileKeysWriteResult> SetEncryptionInfoAsync<T>(T fileId, List<FileKeyData> entries, RecoveryKeySettings recoveryKey,
        FileKeysWritePlan<T> plan, ISet<T> changedRooms, RecoveryKeyWraps wraps)
    {
        if (!plan.Files.TryGetValue(fileId, out var file))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        if (!plan.Readable.Contains(fileId))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        var parentRoom = plan.RoomOfFile.GetValueOrDefault(fileId);
        if (parentRoom is { SettingsPrivate: false })
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        if (parentRoom == null || !plan.RoomsTheCallerCreatesIn.Contains(parentRoom.Id))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        entries = [.. entries];

        // A recipient is named once, the recovery key too: which of two values would count is not the server's to pick.
        if (entries.DistinctBy(k => k.UserId).Count() != entries.Count)
        {
            throw new ArgumentException(null, "keys");
        }

        // Only the size of a member's value is checked: released clients write formats of their own.
        if (entries.Any(k => k.PrivateKeyEnc is not { Length: > 0 and <= MaxFileKeyLength }))
        {
            throw new ArgumentException(null, "privateKeyEnc");
        }

        // The recovery key is decided before the read check: it is no member and no link. Its wrap has a fixed format,
        // checked before anything is stored, for the other recipients too.
        // Only a file of the portal's own storage holds file keys; for any other the id is an unknown recipient.
        var recoveryEntry = HoldsRecoveryWrap(recoveryKey, file)
            ? entries.LastOrDefault(k => k.UserId == recoveryKey.Id)
            : null;
        if (recoveryEntry != null)
        {
            if (entries.Any(k => k.UserId == recoveryKey.Id && !RecoveryKeyManager.IsWrapOf(k.PrivateKeyEnc, authContext.CurrentAccount.ID)))
            {
                throw new ArgumentException(null, "privateKeyEnc");
            }

            // The key has no key pair of its own: the public key a wrap for it names is the key itself.
            if (entries.Any(k => k.UserId == recoveryKey.Id && k.PublicKeyId != recoveryKey.Id))
            {
                throw new ArgumentException(null, "publicKeyId");
            }

            entries.RemoveAll(k => k.UserId == recoveryKey.Id);
        }

        var coveringLinks = plan.CoveringLinks.GetValueOrDefault(fileId) ?? [];
        var accepted = new List<FileKeyData>();
        var skipped = new List<Guid>();

        foreach (var k in entries)
        {
            // A working link that covers the file is a recipient too: its wrap is a file-key row under the link id.
            if (plan.RecipientReads.Contains((fileId, k.UserId)) || coveringLinks.Contains(k.UserId))
            {
                accepted.Add(k);
            }
            else
            {
                skipped.Add(k.UserId);
            }
        }

        var fileDao = daoFactory.GetFileDao<T>();
        var refused = new List<Guid>();
        var stored = new List<Guid>();
        var wrapStoredAny = false;

        try
        {
            if (accepted.Count != 0)
            {
                await StoreAcceptedFileKeysAsync(fileDao, file, accepted, refused, plan, stored);
            }

            if (recoveryEntry == null)
            {
                return new FileKeysWriteResult(skipped, [], refused, null);
            }

            // Written once: a stored wrap stays as it is, and the other recipients keep what was stored for them. Under the
            // lock of the replacement: a key replaced since the read gets no wrap, and its id is skipped.
            Task<bool> StoreWrap() => fileDao.AddFileKeyIfAbsentAsync(fileId, recoveryEntry);
            var wrapStored = await FileKeysStoreException.RunAsync(() => wraps == null
                ? recoveryKeyManager.StoreWrapIfCurrentAsync(recoveryKey.Id, StoreWrap)
                : wraps.StoreAsync(recoveryKey.Id, StoreWrap));
            wrapStoredAny = wrapStored == true;

            return wrapStored switch
            {
                true => new FileKeysWriteResult(skipped, [], refused, recoveryKey.Id),
                false => new FileKeysWriteResult(skipped, [recoveryKey.Id], refused, null),
                null => new FileKeysWriteResult([.. skipped, recoveryKey.Id], [], refused, null)
            };
        }
        finally
        {
            // Also when a later step failed: the keys stored before it are announced.
            if (wrapStoredAny || stored.Count != 0)
            {
                if (changedRooms != null)
                {
                    changedRooms.Add(parentRoom.Id);
                }
                else
                {
                    await AnnounceRoomFileKeysAsync(parentRoom.Id);
                }
            }
        }
    }

    /// <summary>Whether a write may hold a wrap for the recovery key: an active key and a file of the portal's own storage.</summary>
    private static bool HoldsRecoveryWrap<T>(RecoveryKeySettings recoveryKey, File<T> file)
    {
        return recoveryKey is { State: RecoveryKeyState.Active } && file is File<int>;
    }

    /// <summary>
    /// Reads what a write of file keys decides on, for all its files at once: the files, the caller's read check, the room
    /// of each file (one read per parent folder) and the caller's right to write in it, each recipient's read check (one
    /// batched check for all of them), the working links of each room, the stored keys of the recipients, whether the
    /// caller manages each room where another recipient's key is stored, and the key sets of the recipients whose key is
    /// stored. A failure of the store is a <see cref="FileKeysStoreException"/>. The plan holds no refusal: each file is
    /// refused or written by <see cref="SetEncryptionInfoAsync{T}(T, List{FileKeyData}, RecoveryKeySettings, FileKeysWritePlan{T}, ISet{T}, RecoveryKeyWraps)"/>.
    /// </summary>
    public Task<FileKeysWritePlan<T>> PlanFileKeysWriteAsync<T>(IReadOnlyCollection<(T FileId, List<Guid> RecipientIds)> items, RecoveryKeySettings recoveryKey)
    {
        return FileKeysStoreException.RunAsync(async () =>
        {
            var plan = new FileKeysWritePlan<T>();
            var callerId = authContext.CurrentAccount.ID;
            var fileDao = daoFactory.GetFileDao<T>();
            var folderDao = daoFactory.GetCacheFolderDao<T>();

            var files = await fileDao.GetFilesAsync(items.Select(i => i.FileId).Distinct().ToList()).ToListAsync();
            foreach (var file in files)
            {
                plan.Files[file.Id] = file;
            }

            plan.Readable = await fileSecurity.FilterReadAsync(files.Cast<FileEntry<T>>().ToAsyncEnumerable()).Select(f => f.Id).ToHashSetAsync();

            // The folders above each file, read once per parent folder: the room is the first of them, and a link set on any
            // of them covers the file.
            var chains = new Dictionary<T, List<Folder<T>>>();
            foreach (var parentId in files.Where(f => plan.Readable.Contains(f.Id)).Select(f => f.ParentId).Distinct())
            {
                chains[parentId] = await folderDao.GetParentFoldersAsync(parentId).ToListAsync();
            }

            var rooms = new Dictionary<T, Folder<T>>();
            foreach (var file in files.Where(f => plan.Readable.Contains(f.Id)))
            {
                if (chains[file.ParentId].FirstOrDefault(f => f.IsRoom) is { } room)
                {
                    plan.RoomOfFile[file.Id] = room;
                    rooms.TryAdd(room.Id, room);
                }
            }

            foreach (var room in rooms.Values.Where(r => r.SettingsPrivate))
            {
                if (await fileSecurity.CanCreateAsync(room))
                {
                    plan.RoomsTheCallerCreatesIn.Add(room.Id);
                }
            }

            var writable = files.Where(f => plan.RoomOfFile.TryGetValue(f.Id, out var room) && plan.RoomsTheCallerCreatesIn.Contains(room.Id)).ToList();
            var recipientsOf = items.GroupBy(i => i.FileId).ToDictionary(g => g.Key, g => g.SelectMany(i => i.RecipientIds).ToHashSet());
            var pairs = writable
                .SelectMany(f => recipientsOf[f.Id]
                    .Where(id => !HoldsRecoveryWrap(recoveryKey, f) || id != recoveryKey.Id)
                    .Select(id => (File: f, UserId: id)))
                .ToList();

            plan.RecipientReads = await fileSecurity.FilterReadersAsync(pairs);

            await PlanCoveringLinksAsync(plan, writable, chains);

            List<FileKeys> stored = [];
            if (pairs.Count != 0)
            {
                stored = await fileDao.GetFileKeysOfRecipientsAsync(writable.Select(f => f.Id).ToList(), pairs.Select(p => p.UserId).Distinct());
            }

            // The query reads every named recipient in every named file: only the pairs of one item count.
            foreach (var key in stored)
            {
                var keyFileId = (T)(object)key.FileId;
                if (!recipientsOf.TryGetValue(keyFileId, out var recipients) || !recipients.Contains(key.UserId))
                {
                    continue;
                }

                if (!plan.StoredKeyIds.TryGetValue(keyFileId, out var byUser))
                {
                    byUser = plan.StoredKeyIds[keyFileId] = [];
                }

                byUser.TryAdd(key.UserId, key.PublicKeyId);
            }

            // Read only for a room where another recipient's key is stored: a write of first keys, an upload, does without it.
            var managed = writable.Where(f => plan.StoredKeyIds.TryGetValue(f.Id, out var byUser) && byUser.Keys.Any(id => id != callerId))
                .Select(f => plan.RoomOfFile[f.Id])
                .DistinctBy(r => r.Id);
            foreach (var room in managed)
            {
                if (await fileSharing.CanSetAccessAsync(room))
                {
                    plan.RoomsTheCallerManages.Add(room.Id);
                }
            }

            var keySetOwners = writable
                .Where(f => !plan.RoomsTheCallerManages.Contains(plan.RoomOfFile[f.Id].Id) && plan.StoredKeyIds.ContainsKey(f.Id))
                .SelectMany(f => plan.StoredKeyIds[f.Id].Keys.Where(id => id != callerId && !(plan.CoveringLinks.GetValueOrDefault(f.Id)?.Contains(id) ?? false)))
                .Distinct()
                .ToList();
            if (keySetOwners.Count != 0)
            {
                foreach (var (userId, keys) in await encryptionLoginProvider.GetKeysAsync(keySetOwners))
                {
                    plan.KeySets[userId] = keys == null ? null : EncryptionKeyPairDtoHelper.TryParseKeyIds(keys, userId);
                }
            }

            return plan;
        });
    }

    /// <summary>
    /// The working links of each room of <paramref name="files"/> that cover a file: set on the file, on a folder above it
    /// or on the room; one read of the links per room.
    /// </summary>
    private async Task PlanCoveringLinksAsync<T>(FileKeysWritePlan<T> plan, List<File<T>> files, Dictionary<T, List<Folder<T>>> chains)
    {
        var linksOfRoom = new Dictionary<int, List<ShareLinkInRoom>>();
        foreach (var file in files)
        {
            if (file is not File<int> internalFile || plan.RoomOfFile[file.Id] is not Folder<int> internalRoom)
            {
                continue;
            }

            if (!linksOfRoom.TryGetValue(internalRoom.Id, out var links))
            {
                links = linksOfRoom[internalRoom.Id] = await shareLinkKeyDao.GetWorkingLinksInRoomAsync(internalRoom.Id);
            }

            if (links.Count == 0)
            {
                continue;
            }

            var folderIds = chains[file.ParentId].Cast<Folder<int>>().Select(f => f.Id).ToHashSet();
            plan.CoveringLinks[file.Id] = links.Where(l => l.Covers(internalFile.Id, folderIds)).Select(l => l.LinkId).ToHashSet();
        }
    }

    /// <summary>
    /// Tells the readers of a private room that file keys of its files changed; a failure is logged and changes nothing
    /// of the call.
    /// </summary>
    public async Task AnnounceRoomFileKeysAsync<T>(T roomId)
    {
        try
        {
            await socketManager.ChangeRoomFileKeysAsync(roomId);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _logger.WarningRoomFileKeysSocketFailed(roomId.ToString(), e);
        }
    }

    /// <summary>
    /// Runs a write of file keys through <see cref="FileKeysStoreException.RunAsync{TResult}"/>.
    /// </summary>
    private static async Task StoreFileKeysAsync(Func<Task> write)
    {
        await FileKeysStoreException.RunAsync(async () =>
        {
            await write();

            return true;
        });
    }

    /// <summary>
    /// Stores the accepted entries of a write and adds each recipient whose key was stored to <paramref name="stored"/> as
    /// soon as it is stored, so the caller sees them also when a later step fails. An entry for a recipient
    /// the file holds no key for is a first key, kept out when a key appeared meanwhile; an entry over a stored key
    /// replaces it as <see cref="FileKeyReplaceRule"/> allows. Each entry not stored goes to <paramref name="refused"/>.
    /// The stored ones are recorded as <see cref="MessageAction.FileKeysSet"/>, also when a later step fails.
    /// </summary>
    private async Task StoreAcceptedFileKeysAsync<T>(IFileDao<T> fileDao, File<T> file, List<FileKeyData> accepted, List<Guid> refused,
        FileKeysWritePlan<T> plan, List<Guid> stored)
    {
        var callerId = authContext.CurrentAccount.ID;
        var acceptedIds = accepted.Select(k => k.UserId).ToHashSet();
        var storedKeyIds = (plan.StoredKeyIds.GetValueOrDefault(file.Id) ?? []).Where(k => acceptedIds.Contains(k.Key)).ToDictionary(k => k.Key, k => k.Value);

        // Asked only where another recipient's key is stored: a write of first keys, an upload, does without it.
        var managesRoom = storedKeyIds.Keys.Any(id => id != callerId) && plan.RoomsTheCallerManages.Contains(plan.RoomOfFile[file.Id].Id);
        var currentKeyIds = managesRoom ? [] : plan.CurrentKeyIds(file.Id, accepted.Select(k => k.UserId).Where(id => id != callerId && storedKeyIds.ContainsKey(id)));

        var replacing = new List<FileKeyData>();
        var replacingFormer = new List<(FileKeyData Entry, List<Guid> CurrentKeyIds)>();
        var firstKeys = new List<FileKeyData>();

        foreach (var entry in accepted)
        {
            var replacesAnyway = entry.UserId == callerId || managesRoom;
            if (!storedKeyIds.TryGetValue(entry.UserId, out var storedKeyId))
            {
                (replacesAnyway ? replacing : firstKeys).Add(entry);
                continue;
            }

            if (replacesAnyway)
            {
                replacing.Add(entry);
            }
            else if (FileKeyReplaceRule.MayReplace(callerId, entry.UserId, storedKeyId, currentKeyIds[entry.UserId], managesRoom))
            {
                replacingFormer.Add((entry, currentKeyIds[entry.UserId]));
            }
            else
            {
                refused.Add(entry.UserId);
            }
        }

        try
        {
            if (replacing.Count != 0)
            {
                await StoreFileKeysAsync(() => fileDao.SetFileKey(file.Id, replacing));
                stored.AddRange(replacing.Select(k => k.UserId));
            }

            // A key over one made for a former pair is replaced only while the stored key is still such a one.
            foreach (var (entry, keyIds) in replacingFormer)
            {
                if (await FileKeysStoreException.RunAsync(() => fileDao.ReplaceFileKeyUnlessCurrentAsync(file.Id, entry, keyIds, [])))
                {
                    stored.Add(entry.UserId);
                }
                else
                {
                    refused.Add(entry.UserId);
                }
            }

            var kept = await FileKeysStoreException.RunAsync(() => fileDao.AddFileKeysIfAbsentAsync(file.Id, firstKeys));
            refused.AddRange(kept);
            stored.AddRange(firstKeys.Select(k => k.UserId).Except(kept));
        }
        finally
        {
            // Keys stored before a later step failed are recorded too.
            if (stored.Count != 0)
            {
                await filesMessageService.SendAsync(MessageAction.FileKeysSet, file, file.Title, string.Join(", ", stored));
            }
        }
    }

    /// <summary>The longest file key one entry of a write holds, in characters.</summary>
    public const int MaxFileKeyLength = 4096;

    /// <summary>The caller's own file keys of one file of a batch read, or the status and the text of its refusal instead.</summary>
    public record OwnFileKeysOfFile(int FileId, List<FileKeys> Keys, int? RefusalStatus, string Refusal, string ViewUrl = null);

    /// <summary>
    /// The outcome of issuing the keys of one file: who was skipped, whose key was kept because it is written once, whose
    /// stored key was kept, and the id of the recovery key when a wrap for it was stored.
    /// </summary>
    public record FileKeysWriteResult(List<Guid> SkippedUserIds, List<Guid> AlreadyWrittenUserIds, List<Guid> RefusedUserIds, Guid? StoredRecoveryKeyId);

    /// <summary>
    /// What a write of file keys read before it stores anything (<see cref="PlanFileKeysWriteAsync"/>). A file missing from
    /// <see cref="Files"/> does not exist; one missing from the other maps has nothing there.
    /// </summary>
    public sealed class FileKeysWritePlan<T>
    {
        public Dictionary<T, File<T>> Files { get; } = [];

        /// <summary>The files the caller reads.</summary>
        public HashSet<T> Readable { get; set; } = [];

        /// <summary>The room of each file the caller reads, for a file in a room.</summary>
        public Dictionary<T, Folder<T>> RoomOfFile { get; } = [];

        /// <summary>The private rooms the caller may write in.</summary>
        public HashSet<T> RoomsTheCallerCreatesIn { get; } = [];

        /// <summary>The rooms whose access the caller may change, read only where another recipient's key is stored.</summary>
        public HashSet<T> RoomsTheCallerManages { get; } = [];

        /// <summary>The pairs of a file and a recipient who reads it.</summary>
        public HashSet<(T FileId, Guid UserId)> RecipientReads { get; set; } = [];

        /// <summary>The working links that cover each file.</summary>
        public Dictionary<T, HashSet<Guid>> CoveringLinks { get; } = [];

        /// <summary>The key pair id each stored key of a recipient of a file names.</summary>
        public Dictionary<T, Dictionary<Guid, Guid>> StoredKeyIds { get; } = [];

        /// <summary>The ids of the key pairs each user holds now: none without a set, null for a set that cannot be read.</summary>
        public Dictionary<Guid, List<Guid>> KeySets { get; } = [];

        /// <summary>
        /// The ids of the key pairs each recipient holds now: for a link that covers the file its own id, for a user the ids
        /// of the user's key set, none without a set, and null for a set that cannot be read.
        /// </summary>
        public Dictionary<Guid, List<Guid>> CurrentKeyIds(T fileId, IEnumerable<Guid> recipientIds)
        {
            var links = CoveringLinks.GetValueOrDefault(fileId);

            return recipientIds.ToDictionary(id => id, id =>
                links != null && links.Contains(id) ? [id]
                : KeySets.TryGetValue(id, out var keyIds) ? keyIds
                : []);
        }
    }

    // demandFileKeys refuses a private room whose encrypted files the new owner could not open. The call that reassigns the
    // rooms of a user being deleted leaves it off: nobody is left there to issue the missing keys, and it must not stop the deletion.
    public async IAsyncEnumerable<FileEntry> ChangeOwnerAsync<T>(IEnumerable<T> foldersId, IEnumerable<T> filesId, Guid userId, FileShare newShare = FileShare.RoomManager, bool demandFileKeys = false, bool checkAccess = true, bool allowArchived = false)
    {
        var userInfo = await userManager.GetUsersAsync(userId);
        if (Equals(userInfo, Constants.LostUser) ||
            userInfo.Status != EmployeeStatus.Active ||
            await userManager.IsGuestAsync(userInfo) ||
            await userManager.IsUserAsync(userInfo))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_ChangeOwner);
        }

        var folderDao = daoFactory.GetFolderDao<T>();
        var folders = folderDao.GetFoldersAsync(foldersId);

        await foreach (var folder in folders)
        {
            if (folder.RootFolderType is not FolderType.COMMON and not FolderType.VirtualRooms and not FolderType.RoomTemplates and not FolderType.DefaultTemplates and not FolderType.AiAgents and not FolderType.AiHub
                && !(allowArchived && folder.RootFolderType == FolderType.Archive))
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
            }

            if (checkAccess && !await fileSecurity.CanChangeOwnerAsync(folder))
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
            }

            var isRoom = folder.IsRoom;

            if (folder.ProviderEntry && !isRoom)
            {
                continue;
            }

            if (isRoom && folder.SettingsPrivate)
            {
                await encryptionLoginProvider.ThrowIfKeysAreNotSetAsync(userId);

                if (demandFileKeys && folder.CreateBy != userId &&
                    (await DocSpaceHelper.GetEncryptedFilesWithoutKeyAsync(daoFactory.GetFileDao<T>(), folder.Id, userId)).Count != 0)
                {
                    throw new CustomHttpException(HttpStatusCode.Conflict, "The new owner holds no key for some encrypted files of the room");
                }
            }

            var newFolder = folder;
            if (folder.CreateBy != userInfo.Id)
            {
                var createBy = folder.CreateBy;

                await SetAceObjectAsync(new AceCollection<T>
                {
                    Files = [],
                    Folders = [folder.Id],
                    Aces =
                    [
                        new AceWrapper { Access = FileShare.None, Id = userInfo.Id },
                        new AceWrapper { Access = folder.FolderType == FolderType.AiProjectRoom ? FileShare.ContentCreator : newShare, Id = createBy }
                    ]
                }, false, socket: false, beforeOwnerChange: true);

                var folderAccess = folder.Access;

                newFolder.CreateBy = userInfo.Id;

                if (folder.ProviderEntry && isRoom)
                {
                    var providerDao = daoFactory.ProviderDao;
                    await providerDao.UpdateRoomProviderInfoAsync(new ProviderData { Id = folder.ProviderId, CreateBy = userInfo.Id });
                }
                else
                {
                    var newFolderId = await folderDao.SaveFolderAsync(newFolder);
                    newFolder = await folderDao.GetFolderAsync(newFolderId);
                    newFolder.Access = folderAccess;

                    await entryStatusManager.SetIsFavoriteFolderAsync(folder);
                }
                var createByInfo = await userManager.GetUsersAsync(createBy);
                await filesMessageService.SendAsync(MessageAction.RoomChangeOwner, newFolder, userInfo.Id.ToString(), userInfo.DisplayUserName(false, displayUserSettingsHelper), createByInfo.Id.ToString(), createByInfo.DisplayUserName(false, displayUserSettingsHelper));

                // only a room reaches this point: CanChangeOwnerAsync refuses a folder that is not one
                await webhookManager.PublishAsync(newFolder.FolderType.RoomUpdatedWebhook(), newFolder);
            }

            yield return newFolder;
        }

        var fileDao = daoFactory.GetFileDao<T>();
        var files = fileDao.GetFilesAsync(filesId);

        await foreach (var file in files)
        {
            if (!await fileSecurity.CanChangeOwnerAsync(file))
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
            }

            if (await lockerManager.FileLockedForMeAsync(file.Id))
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_LockedFile);
            }

            if (await fileTracker.IsEditingAsync(file.Id))
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_UpdateEditingFile);
            }

            if (file.RootFolderType != FolderType.COMMON)
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
            }

            if (file.ProviderEntry)
            {
                continue;
            }

            var newFile = file;
            if (file.CreateBy != userInfo.Id)
            {
                var fileState = await fileHelper.GetFileState(file);

                file.SetFileState(fileState);

                newFile = serviceProvider.GetService<File<T>>();
                newFile.Id = file.Id;
                newFile.Version = file.Version + 1;
                newFile.VersionGroup = file.VersionGroup + 1;
                newFile.Title = file.Title;
                newFile.FileStatus = file.FileStatus;
                newFile.EditingBy = file.EditingBy;
                newFile.ParentId = file.ParentId;
                newFile.CreateBy = userInfo.Id;
                newFile.CreateOn = file.CreateOn;
                newFile.ConvertedType = file.ConvertedType;
                newFile.Comment = FilesCommonResource.CommentChangeOwner;
                newFile.Encrypted = file.Encrypted;
                newFile.ThumbnailStatus = file.ThumbnailStatus == Thumbnail.Created ? Thumbnail.Creating : Thumbnail.Waiting;

                await using (var stream = await fileDao.GetFileStreamAsync(file))
                {
                    newFile.ContentLength = stream.CanSeek ? stream.Length : file.ContentLength;
                    newFile = await fileDao.SaveFileAsync(newFile, stream);
                }

                if (file.ThumbnailStatus == Thumbnail.Created)
                {
                    foreach (var size in thumbnailSettings.Sizes)
                    {
                        await (await globalStore.GetStoreAsync()).CopyAsync(string.Empty,
                            fileDao.GetUniqThumbnailPath(file, size.Width, size.Height),
                            string.Empty,
                            fileDao.GetUniqThumbnailPath(newFile, size.Width, size.Height));
                    }

                    await fileDao.SetThumbnailStatusAsync(newFile, Thumbnail.Created);

                    newFile.ThumbnailStatus = Thumbnail.Created;
                }

                await fileMarker.MarkAsNewAsync(newFile);

                await entryStatusManager.SetFileStatusAsync(newFile);

                await filesMessageService.SendAsync(MessageAction.FileChangeOwner, newFile, [
                    newFile.Title, userInfo.DisplayUserName(false, displayUserSettingsHelper)
                ]);

                await webhookManager.PublishAsync(WebhookTrigger.FileUpdated, newFile);
            }

            yield return newFile;
        }
    }

    public async Task<IEnumerable<JsonElement>> CreateThumbnailsAsync(List<JsonElement> fileIds)
    {
        if (!authContext.IsAuthenticated && await externalShare.GetLinkIdAsync() == Guid.Empty)
        {
            throw new AuthenticationException();
        }

        try
        {
            var (fileIntIds, _) = FileOperationsManager.GetIds(fileIds);

            await eventBus.PublishAsync(new ThumbnailRequestedIntegrationEvent(authContext.CurrentAccount.ID, tenantManager.GetCurrentTenantId()) { BaseUrl = baseCommonLinkUtility.GetFullAbsolutePath(""), FileIds = fileIntIds });
        }
        catch (Exception e)
        {
            _logger.ErrorCreateThumbnails(e);
        }

        return fileIds;
    }

    public async Task ResendEmailInvitationsAsync<T>(T id, IEnumerable<Guid> usersIds, bool resendAll)
    {
        if (!resendAll && (usersIds == null || !usersIds.Any()))
        {
            return;
        }

        var folderDao = daoFactory.GetFolderDao<T>();

        // The await has to close over the call before the null check: NotFoundIfNull is a generic
        // extension over any reference type, so applied to the Task it checked the Task for null -
        // never null - and let a missing room through to the access check, which then reported it as
        // 403 "not enough permission" instead of 404.
        var room = (await folderDao.GetFolderAsync(id)).NotFoundIfNull();

        if (!await fileSecurity.CanEditRoomAsync(room))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        if (room.RootId is int root && root == await globalFolderHelper.FolderRoomTemplatesAsync)
        {
            throw new ItemNotFoundException();
        }

        if (!resendAll)
        {
            await foreach (var ace in fileSharing.GetPureSharesAsync(room, usersIds))
            {
                var user = await userManager.GetUsersAsync(ace.Id);
                if (!await userManager.CanUserViewAnotherUserAsync(authContext.CurrentAccount.ID, user.Id))
                {
                    continue;
                }

                var inviteType = FileSecurity.GetTypeByShare(ace.Access);
                await using var acceptance = await studioNotifyService.TryAcceptEmailRoomInviteAsync(user.Email, room.UniqID, inviteType, room.FolderType == FolderType.AiRoom);
                if (!acceptance.Accepted)
                {
                    continue;
                }

                var link = invitationService.GetInvitationLink(user.Email, ace.Access, authContext.CurrentAccount.ID, room.Id.ToString());
                await studioNotifyService.SendEmailRoomInviteAsync(user.Email, room.UniqID, room.SettingsPrivate ? null : room.Title, await urlShortener.GetShortenLinkAsync(link), inviteType, room.FolderType == FolderType.AiRoom);
                acceptance.Complete();
                await filesMessageService.SendAsync(MessageAction.RoomInviteResend, room, user.Email, user.Id.ToString());
            }

            return;
        }

        const int margin = 1;
        const int packSize = 1000;
        var offset = 0;
        var finish = false;

        while (!finish)
        {
            var counter = 0;

            await foreach (var ace in fileSharing.GetPureSharesAsync(room, ShareFilterType.User, EmployeeActivationStatus.Pending, null, offset, packSize + margin))
            {
                counter++;

                if (counter > packSize)
                {
                    offset += packSize;
                    break;
                }

                var user = await userManager.GetUsersAsync(ace.Id);
                if (!await userManager.CanUserViewAnotherUserAsync(authContext.CurrentAccount.ID, user.Id))
                {
                    continue;
                }

                var inviteType = FileSecurity.GetTypeByShare(ace.Access);
                await using var acceptance = await studioNotifyService.TryAcceptEmailRoomInviteAsync(user.Email, room.UniqID, inviteType, room.FolderType == FolderType.AiRoom);
                if (!acceptance.Accepted)
                {
                    continue;
                }

                var link = invitationService.GetInvitationLink(user.Email, ace.Access, authContext.CurrentAccount.ID, id.ToString());
                var shortenLink = await urlShortener.GetShortenLinkAsync(link);

                await studioNotifyService.SendEmailRoomInviteAsync(user.Email, room.UniqID, room.SettingsPrivate ? null : room.Title, shortenLink, inviteType, room.FolderType == FolderType.AiRoom);
                acceptance.Complete();
                await filesMessageService.SendAsync(MessageAction.RoomInviteResend, room, user.Email, user.Id.ToString());
            }

            if (counter <= packSize)
            {
                finish = true;
            }
        }
    }

    public async Task<List<MentionWrapper>> ProtectUsersAsync<T>(T fileId)
    {
        if (!authContext.IsAuthenticated)
        {
            return null;
        }

        if (await userManager.IsGuestAsync(authContext.CurrentAccount.ID))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        var fileDao = daoFactory.GetFileDao<T>();
        var file = await fileDao.GetFileAsync(fileId);

        if (file == null)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        var users = new List<MentionWrapper>();
        if (file.RootFolderType == FolderType.BUNCH)
        {
            //todo: request project team
            return [.. users];
        }

        var acesForObject = await fileSharing.GetSharedInfoAsync(file);

        var usersInfo = new List<UserInfo>();
        foreach (var ace in acesForObject)
        {
            if (ace.Access == FileShare.Restrict)
            {
                continue;
            }

            if (ace.SubjectGroup)
            {
                usersInfo.AddRange(await userManager.GetUsersByGroupAsync(ace.Id));
            }
            else
            {
                usersInfo.Add(await userManager.GetUsersAsync(ace.Id));
            }
        }

        users = await usersInfo.Distinct()
            .Where(user => !user.Id.Equals(authContext.CurrentAccount.ID)
                           && !user.Id.Equals(Constants.LostUser.Id))
            .ToAsyncEnumerable()
            .Select(async (UserInfo user, CancellationToken _) => await mentionWrapperCreator.CreateMentionWrapperAsync(user))
            .ToListAsync();

        users = users
            .OrderBy(user => user.User, UserInfoComparer.Default)
            .ToList();

        return [.. users];
    }

    public async Task SaveFormRoleMapping<T>(T formId, IEnumerable<FormRole> roles)
    {
        var fileDao = daoFactory.GetFileDao<T>();
        var folderDao = daoFactory.GetFolderDao<T>();

        var form = await fileDao.GetFileAsync(formId);

        // The check comes before GetParentRoom: that read form.ParentId first, so an unknown formId was a
        // NullReferenceException - a 500 - instead of the refusal ManageFormFilling gives for the same form (403).
        await ValidateChangeRolesPermission(form);

        var currentRoom = await DocSpaceHelper.GetParentRoom(form, folderDao);

        if ((roles?.Any() == false && !await fileSecurity.CanResetFillingAsync(form, authContext.CurrentAccount.ID)) ||
            (roles?.Any() == true && !await fileSecurity.CanStartFillingAsync(form, authContext.CurrentAccount.ID)))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_EditFile);
        }

        await fileDao.SaveFormRoleMapping(formId, roles);

        var properties = await fileDao.GetProperties(formId) ?? new EntryProperties<T> { FormFilling = new FormFillingProperties<T>() };
        if (roles?.Any() == false)
        {
            await fileDao.SaveProperties(formId, null);
        }
        else
        {
            properties.FormFilling.StartFilling = true;
            properties.FormFilling.StartedByUserId = authContext.CurrentAccount.ID;
            await formFillingReportCreator.SaveFormPropertiesAsync(formId, properties);
            var user = await userManager.GetUsersAsync(authContext.CurrentAccount.ID);
            await filesMessageService.SendAsync(MessageAction.FormStartedToFill, form, MessageInitiator.DocsService, user?.DisplayUserName(false, displayUserSettingsHelper), form.Title);

            var currentUserId = authContext.CurrentAccount.ID;
            var recipients = roles
                .Where(role => role.UserId != currentUserId)
                .Select(role => role.UserId)
                .Distinct()
                .ToList();

            if (recipients.Count > 0)
            {
                await notifyClient.SendFormFillingEvent(currentRoom, form, recipients, typeof(FormStartedFillingNotifyAction), currentUserId);
            }

            var roleUserIds = roles.Where(r => r.UserId != currentUserId).Select(r => r.UserId);

            var aces = fileSecurity.GetPureSharesAsync(currentRoom, roleUserIds);

            var formFillers = await aces.Where(ace => ace is { Share: FileShare.FillForms }).Select(s => s.Subject).ToListAsync();

            if (formFillers.Count != 0)
            {
                if (!form.ParentId.Equals(currentRoom.Id))
                {
                    var parentFolders = await folderDao.GetParentFoldersAsync(form.ParentId).Where(f => !f.IsRoom).ToListAsync();
                    foreach (var folder in parentFolders)
                    {
                        await socketManager.CreateFolderAsync(folder, formFillers);
                    }
                }
                await socketManager.CreateFileAsync(form, formFillers);
            }

        }

        await socketManager.UpdateFileAsync(form);
    }
    public async IAsyncEnumerable<FormRoleDto> GetAllFormRoles<T>(T formId)
    {
        var fileDao = daoFactory.GetFileDao<T>();
        var form = await fileDao.GetFileAsync(formId);

        if (form == null)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
        }
        if (!await fileSecurity.CanReadAsync(form))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_ReadFile);
        }
        if (!form.IsPdf)
        {
            throw new InvalidOperationException();
        }
        var roles = await fileDao.GetFormRoles(formId).ToListAsync();
        var properties = await daoFactory.GetFileDao<T>().GetProperties(formId);
        var currentStep = roles.Where(r => !r.Submitted).Min(r => (int?)r.Sequence) ?? 0;


        foreach (var r in roles)
        {
            var role = await formRoleDtoHelper.Get(properties, r);
            if (!DateTime.MinValue.Equals(properties.FormFilling.FillingStopedDate) &&
                properties.FormFilling.FormFillingInterruption?.RoleName == role.RoleName)
            {
                role.RoleStatus = FormFillingStatus.Stoped;
            }
            else
            {
                role.RoleStatus = currentStep switch
                {
                    0 => FormFillingStatus.Complete,
                    _ when currentStep > role.Sequence => FormFillingStatus.Complete,
                    _ when currentStep < role.Sequence => FormFillingStatus.Draft,
                    _ when currentStep == role.Sequence && !role.Submitted && r.OpenedAt.Equals(DateTime.MinValue) => FormFillingStatus.YouTurn,
                    _ when currentStep == role.Sequence && !role.Submitted && !r.OpenedAt.Equals(DateTime.MinValue) => FormFillingStatus.InProgress,
                    _ => FormFillingStatus.Complete
                };
            }

            yield return role;
        }
    }
    public async Task ManageFormFilling<T>(T formId, FormFillingManageAction action)
    {
        var fileDao = daoFactory.GetFileDao<T>();
        var form = await fileDao.GetFileAsync(formId);
        await ValidateChangeRolesPermission(form);

        var room = await DocSpaceHelper.GetParentRoom(form, daoFactory.GetFolderDao<T>());

        // docs/fillForm checks the turn of a virtual data room form and saves it under this lock, so a stop waits for a
        // fill instead of landing between its check and its submission
        await using var fillLock = room?.FolderType == FolderType.VirtualDataRoom && form is File<int> fillableForm
            ? await FormOperationLock.AcquireAsync(distributedLockProvider, _logger, DocumentBuilderFormFiller.GetFillLockKey(fillableForm.Id))
            : null;

        var properties = await daoFactory.GetFileDao<T>().GetProperties(formId);

        // A form whose filling was never set up has no properties (outside a form-filling room they appear only with
        // the role mapping), and a form in a third-party storage never has any. The branches that read
        // properties.FormFilling failed on it with a NullReferenceException - a 500. There is no filling to resume,
        // stop or reopen there, so those branches refuse the action like the other refusals here (403). The branches
        // that never read it keep answering as before.
        FormFillingProperties<T> FormFilling() => properties?.FormFilling
            ?? throw new InvalidOperationException("The form filling has not been set up for this form");

        List<Guid> formFillersLosingTheForm = null;

        switch (action)
        {
            case FormFillingManageAction.Stop:
                if (!await fileSecurity.CanStopFillingAsync(form, authContext.CurrentAccount.ID))
                {
                    throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_EditFile);
                }
                if (room.FolderType == FolderType.VirtualDataRoom)
                {
                    var role = await fileDao.GetFormRoles(formId).Where(r => !r.Submitted).FirstOrDefaultAsync();
                    FormFilling().FillingStopedDate = DateTime.UtcNow;
                    FormFilling().FormFillingInterruption =
                        new FormFillingInterruption
                        {
                            UserId = authContext.CurrentAccount.ID,
                            RoleName = role?.RoleName
                        };

                    var allRoleUserIds = await fileDao.GetFormRoles(form.Id).Where(role => role.UserId != authContext.CurrentAccount.ID).Select(r => r.UserId).ToListAsync();
                    await notifyClient.SendFormFillingEvent(room, form, allRoleUserIds, typeof(StoppedFormFillingNotifyAction), authContext.CurrentAccount.ID);
                }
                if (room.FolderType == FolderType.FillingFormsRoom)
                {
                    FormFilling().StartFilling = false;
                    formFillersLosingTheForm = await GetFormFillersAsync(room);
                }

                var user = await userManager.GetUsersAsync(authContext.CurrentAccount.ID);
                await webhookManager.PublishAsync(WebhookTrigger.FormStopped, form);
                await filesMessageService.SendAsync(MessageAction.FormStopped, form, MessageInitiator.DocsService, user?.DisplayUserName(false, displayUserSettingsHelper), form.Title);

                break;

            case FormFillingManageAction.Resume:
                FormFilling().FillingStopedDate = DateTime.MinValue;
                FormFilling().FormFillingInterruption = null;
                break;

            case FormFillingManageAction.Start:
                if (!await fileSecurity.CanStartFillingAsync(form, authContext.CurrentAccount.ID))
                {
                    throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_EditFile);
                }
                if (room.FolderType == FolderType.FillingFormsRoom)
                {
                    if (FormFilling().OriginalFormVersion != 0
                        && FormFilling().OriginalFormVersion != form.Version)
                    {
                        await daoFactory.GetLinkDao<T>().DeleteAllLinkAsync(formId);
                        // New drafts copy this version, and a submission of a draft of another version is refused. A
                        // version saved by the editor sets it on save; any other, as one uploaded as a file, only here.
                        FormFilling().OriginalFormVersion = form.Version;
                        FormFilling().IsVersionChanged = true;
                    }

                    FormFilling().StartFilling = true;
                    FormFilling().StartedByUserId = authContext.CurrentAccount.ID;

                    var currentUser = await userManager.GetUsersAsync(authContext.CurrentAccount.ID);
                    await filesMessageService.SendAsync(MessageAction.FormStartedToFill, form, MessageInitiator.DocsService, currentUser?.DisplayUserName(false, displayUserSettingsHelper), form.Title);

                    var formFillers = await GetFormFillersAsync(room);

                    if (formFillers.Count != 0)
                    {
                        var folderDao = daoFactory.GetFolderDao<T>();
                        if (!form.ParentId.Equals(room.Id))
                        {
                            var parentFolders = await folderDao.GetParentFoldersAsync(form.ParentId).Where(f => !f.IsRoom).ToListAsync();
                            foreach (var folder in parentFolders)
                            {
                                await socketManager.CreateFolderAsync(folder, formFillers);
                            }
                        }
                        await socketManager.CreateFileAsync(form, formFillers);
                    }
                }

                break;

            case FormFillingManageAction.Edit:
                if (room.FolderType == FolderType.FillingFormsRoom)
                {
                    if (!await fileSecurity.CanEditAsync(form, authContext.CurrentAccount.ID))
                    {
                        throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_EditFile);
                    }

                    var wasFilling = FormFilling().StartFilling;

                    FormFilling().StartFilling = false;
                    FormFilling().OriginalFormVersion = form.Version;

                    if (wasFilling)
                    {
                        var editor = await userManager.GetUsersAsync(authContext.CurrentAccount.ID);
                        await webhookManager.PublishAsync(WebhookTrigger.FormStopped, form);
                        await filesMessageService.SendAsync(MessageAction.FormStopped, form, MessageInitiator.DocsService, editor?.DisplayUserName(false, displayUserSettingsHelper), form.Title);

                        formFillersLosingTheForm = await GetFormFillersAsync(room);
                    }
                }

                break;

            default:
                throw new InvalidOperationException();
        }

        await formFillingReportCreator.SaveFormPropertiesAsync(formId, properties);
        await socketManager.CreateFileAsync(form);

        if (action == FormFillingManageAction.Start && room.FolderType == FolderType.FillingFormsRoom
            && form is File<int> startedForm && properties is EntryProperties<int> startedProperties)
        {
            await formFillingReportCreator.RequestVersionCheckAsync(startedForm, startedProperties.FormFilling);
        }

        if (formFillersLosingTheForm is { Count: > 0 })
        {
            await socketManager.DeleteFileAsync(form, users: formFillersLosingTheForm);
        }
    }

    public async Task SetEditorFieldRenamesAsync(int formId, int openedVersion, long sequence, string sessionId, List<FormFieldKeyChangeRequest> renames)
    {
        // Validation checks the entries, not their presence: a null entry is a malformed request.
        if (renames.Exists(r => r == null))
        {
            throw new ArgumentException("An entry of renames is null", nameof(renames));
        }

        var form = await daoFactory.GetFileDao<int>().GetFileAsync(formId) ?? throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
        if (!await CanReportFormFieldChangesAsync(form))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_EditFile);
        }

        // Community Edition editors cannot tell the fields of the open form.
        if (await documentServiceLicense.IsFreeEditionAsync())
        {
            throw new InvalidOperationException();
        }

        await formFillingReportCreator.SetEditorFieldRenamesAsync(form.Id, openedVersion, sequence, authContext.CurrentAccount.ID, sessionId, renames.Select(r => r.Map()).ToList());
    }

    // The original PDF form of a form-filling room that the caller may edit: only its editor renames fields, and the
    // right to start the filling alone would let a user who cannot edit the form tie renames to someone else's save.
    public async Task<bool> CanReportFormFieldChangesAsync<T>(File<T> form)
    {
        if (!form.IsPdf || !await fileSecurity.CanEditAsync(form))
        {
            return false;
        }

        var room = await DocSpaceHelper.GetParentRoom(form, daoFactory.GetFolderDao<T>());
        if (room is not { FolderType: FolderType.FillingFormsRoom })
        {
            return false;
        }

        var formFilling = (await daoFactory.GetFileDao<T>().GetProperties(form.Id))?.FormFilling;

        return formFilling != null && EqualityComparer<T>.Default.Equals(formFilling.OriginalFormId, form.Id);
    }

    private async Task<List<Guid>> GetFormFillersAsync<T>(Folder<T> room)
    {
        var aces = await fileSharing.GetSharedInfoAsync(room);
        return aces.Where(ace => ace.Access == FileShare.FillForms).Select(ace => ace.Id).ToList();
    }

    public async Task<FormSubmissionsDto> GetSubmissionsByFormId(int formId)
    {
        var fileDao = daoFactory.GetFileDao<int>();
        var folderDao = daoFactory.GetFolderDao<int>();

        var form = await fileDao.GetFileAsync(formId);
        if (form == null)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        if (!form.IsPdf)
        {
            throw new InvalidOperationException();
        }

        if (!await fileSecurity.CanReadAsync(form))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_ReadFile);
        }

        var properties = await fileDao.GetProperties(form.Id);
        var formFilling = properties?.FormFilling;

        if (formFilling?.StartFilling != true || formFilling.OriginalFormId != form.Id)
        {
            throw new InvalidOperationException();
        }

        var resultsFileTask = fileDao.GetFileAsync(formFilling.ResultsFileID);
        var roomTask = DocSpaceHelper.GetParentRoom(form, folderDao);

        await Task.WhenAll(resultsFileTask, roomTask);

        var resultsFile = await resultsFileTask;
        var room = await roomTask;

        if (room == null)
        {
            throw new InvalidOperationException();
        }

        if (formFilling.RoomId == 0)
        {
            formFilling.RoomId = room.Id;
            await formFillingReportCreator.SaveFormPropertiesAsync(form.Id, properties);
        }
        else if (formFilling.RoomId != room.Id)
        {
            throw new InvalidOperationException();
        }

        var (metadata, submissions) = await formFillingReportCreator
            .GetFormSnapshotAsync(room.Id, form.Id, form.Version);

        return new FormSubmissionsDto
        {
            Metadata = metadata?.Select(r => r.Map()),
            Submissions = submissions.Cast<DbFormsItemDataSearch>().Select(r => r.MapToFormResultsDto())
        };
    }

    public async Task<RoomGroup> SaveRoomGroupAsync(RoomGroup roomGroup)
    {
        var roomGroupDao = daoFactory.GetRoomGroupDao<int>();
        var group = await roomGroupDao.SaveRoomGroupAsync(roomGroup);
        return group;
    }

    public async Task DeleteGroup(int groupId)
    {
        var roomGroupDao = daoFactory.GetRoomGroupDao<int>();
        var group = await roomGroupDao.GetGroupInfoAsync(groupId);

        if (group == null)
        {
            throw new ItemNotFoundException(Resource.ErrorGroupNotFound);
        }

        if (group.UserID != authContext.CurrentAccount.ID)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        await roomGroupDao.DeleteGroup(groupId);
    }

    public async Task<RoomGroup> GetGroupInfoAsync(int roomGroupId)
    {
        var group = await daoFactory.GetRoomGroupDao<int>().GetGroupInfoAsync(roomGroupId);
        if (group == null || group.UserID != authContext.CurrentAccount.ID)
        {
            throw new ItemNotFoundException(Resource.ErrorGroupNotFound);
        }
        return group;
    }

    /// <summary>
    /// Resolves the rooms a group operation refers to before anything is written: every id is
    /// classified as available, missing, inaccessible or belonging to the other section. When nothing
    /// at all could be resolved the operation is refused outright — 403 when at least one of the ids
    /// exists but the caller may not read it, 400 when the only thing wrong is that the rooms live in
    /// the other section, 404 when the ids simply do not exist — so that a rejected request never
    /// leaves a half-built group behind.
    /// </summary>
    public async Task<(List<int> InternalRooms, List<string> ThirdpartyRooms, bool AnyRejected)> ResolveGroupRoomsAsync(List<int> intIds, List<string> stringIds, SearchArea searchArea)
    {
        var internalResult = await ResolveRoomsAsync(intIds, searchArea);
        var thirdpartyResult = await ResolveRoomsAsync(stringIds, searchArea);

        var internalRooms = internalResult.Available;
        var thirdpartyRooms = thirdpartyResult.Available;

        var notFound = internalResult.NotFound + thirdpartyResult.NotFound;
        var denied = internalResult.Denied + thirdpartyResult.Denied;
        var wrongArea = internalResult.WrongArea + thirdpartyResult.WrongArea;

        if (internalRooms.Count == 0 && thirdpartyRooms.Count == 0)
        {
            if (denied > 0)
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_ViewFolder);
            }

            if (wrongArea > 0)
            {
                throw new ArgumentException(FilesCommonResource.ErrorMessage_BadRequest, nameof(searchArea));
            }

            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        return (internalRooms, thirdpartyRooms, notFound + denied + wrongArea > 0);
    }

    /// <summary>
    /// Resolves the rooms a removal refers to. A room that is already linked to the group can always
    /// be detached from it: the link is the caller's own data, and a room they lost access to - or
    /// that no longer exists at all - must not stay in their group forever. Ids that are not linked
    /// go through the usual resolution, so removing something that never existed is still refused.
    /// A removal never checks the room against the group's section: a room that ended up in the group
    /// before the sections were split must stay detachable.
    /// </summary>
    public async Task<(List<int> InternalRooms, List<string> ThirdpartyRooms, bool AnyRejected)> ResolveGroupRoomsForRemovalAsync(int groupId, List<int> intIds, List<string> stringIds)
    {
        var refs = await daoFactory.GetRoomGroupDao<int>().GetRoomsByGroupAsync(groupId).ToListAsync();

        var linkedInternal = refs.Where(r => r.InternalRoomId.HasValue).Select(r => r.InternalRoomId.Value).ToHashSet();
        var linkedThirdparty = refs.Where(r => r.ThirdpartyRoomId != null).Select(r => r.ThirdpartyRoomId).ToHashSet();

        var internalRooms = intIds.Where(linkedInternal.Contains).ToList();
        var thirdpartyRooms = stringIds.Where(linkedThirdparty.Contains).ToList();

        var unlinkedInt = intIds.Where(r => !linkedInternal.Contains(r)).ToList();
        var unlinkedString = stringIds.Where(r => !linkedThirdparty.Contains(r)).ToList();

        if (unlinkedInt.Count == 0 && unlinkedString.Count == 0)
        {
            return (internalRooms, thirdpartyRooms, false);
        }

        var (resolvedInt, resolvedString, anyRejected) = await ResolveGroupRoomsAsync(unlinkedInt, unlinkedString, SearchArea.Any);

        internalRooms.AddRange(resolvedInt);
        thirdpartyRooms.AddRange(resolvedString);

        return (internalRooms, thirdpartyRooms, anyRejected);
    }

    private async Task<(List<T> Available, int NotFound, int Denied, int WrongArea)> ResolveRoomsAsync<T>(List<T> roomIds, SearchArea searchArea)
    {
        var available = new List<T>();
        var notFound = 0;
        var denied = 0;
        var wrongArea = 0;

        if (roomIds.Count == 0)
        {
            return (available, notFound, denied, wrongArea);
        }

        var folderDao = daoFactory.GetFolderDao<T>();

        foreach (var roomId in roomIds)
        {
            var room = await folderDao.GetFolderAsync(roomId);

            if (room == null)
            {
                notFound++;
            }
            else if (!room.FolderType.IsRoom() || !await fileSecurity.CanReadAsync(room))
            {
                denied++;
            }
            // a room the caller can see, but of the other section: it is a bad request rather than a
            // permission problem, so it is counted apart from the denied ones
            else if (!searchArea.MatchesRoom(room))
            {
                wrongArea++;
            }
            else
            {
                available.Add(roomId);
            }
        }

        return (available, notFound, denied, wrongArea);
    }

    public IAsyncEnumerable<RoomGroup> GetGroupsAsync(SearchArea searchArea)
    {
        return daoFactory.GetRoomGroupDao<int>().GetGroupsAsync(searchArea.ToFolderType());
    }

    public async Task AddRoomToGroupAsync<T>(T roomId, int groupId)
    {
        await daoFactory.GetRoomGroupDao<T>().AddRoomToGroupAsync(roomId, groupId);
    }

    public async Task RemoveRoomFromGroupAsync<T>(T roomId, int groupId)
    {
        await daoFactory.GetRoomGroupDao<T>().RemoveRoomFromGroupAsync(roomId, groupId);
    }

    public async Task<RoomGroup> ChangeGroupIconAsync(int groupId, string icon)
    {
        var group = await GetGroupInfoAsync(groupId);

        if (icon != null)
        {
            await RoomLogoManager.ValidateRoomCover(icon);

            group.Icon = icon == "" ? null : icon;
            return await SaveRoomGroupAsync(group);
        }
        return group;
    }

    public async Task<(FormFillingReportTask Task, File<int> Form, bool IsNewFile)> GenerateXlsxAsync(int fileId)
    {
        var fileDao = daoFactory.GetFileDao<int>();
        var folderDao = daoFactory.GetFolderDao<int>();

        var file = await fileDao.GetFileAsync(fileId);
        if (file == null)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        var fileProperties = await fileDao.GetProperties(file.Id);

        File<int> form;
        EntryProperties<int> properties;

        var extension = FileUtility.GetFileExtension(file.Title);
        if (extension is ".xlsx" or ".csv")
        {
            var parentFolder = await folderDao.GetFolderAsync(file.ParentId);
            if (parentFolder?.FolderType != FolderType.FormFillingFolderDone)
            {
                throw new InvalidOperationException();
            }

            var originalFormId = fileProperties?.FormFilling?.OriginalFormId ?? 0;
            if (originalFormId == 0)
            {
                throw new InvalidOperationException();
            }

            form = await fileDao.GetFileAsync(originalFormId);
            if (form == null)
            {
                throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
            }

            properties = await fileDao.GetProperties(form.Id);
        }
        else
        {
            if (!file.IsPdf)
            {
                throw new InvalidOperationException();
            }

            form = file;
            properties = fileProperties;
        }

        if (!await fileSecurity.CanUpdateXlsxAsync(form))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_EditFile);
        }

        var formFilling = properties?.FormFilling;

        if (formFilling?.StartFilling != true || formFilling.OriginalFormId != form.Id)
        {
            throw new InvalidOperationException();
        }

        var resultsFileTask = fileDao.GetFileAsync(formFilling.ResultsFileID);
        var roomTask = DocSpaceHelper.GetParentRoom(form, folderDao);
        var resultFolderTask = folderDao.GetFolderAsync(formFilling.ResultsFolderId);

        await Task.WhenAll(resultsFileTask, roomTask, resultFolderTask);

        var resultsFile = await resultsFileTask;
        var room = await roomTask;
        var resultFolder = await resultFolderTask;

        if (room == null || room.FolderType != FolderType.FillingFormsRoom)
        {
            throw new InvalidOperationException();
        }

        if (formFilling.RoomId == 0)
        {
            formFilling.RoomId = room.Id;
            await formFillingReportCreator.SaveFormPropertiesAsync(form.Id, properties);
        }
        else if (formFilling.RoomId != room.Id)
        {
            throw new InvalidOperationException();
        }

        if (resultsFile != null && !await fileSecurity.CanReadAsync(resultsFile))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_ReadFile);
        }

        var isNewFile = await entryManager.EnsureFormFillingOutputAsync(form, room, resultsFile, resultFolder, properties, folderDao, fileDao);

        await formFillingReportCreator.MigrateFormVersionAsync(room.Id, form.Id, form.Version);
        var task = await exportToXLSX.UpdateXlsxReport(room.Id, form.Id, form.Version, isNewFile, recover: true);
        await formFillingReportCreator.SyncExternalDbAsync(room, form.Id, form.Version);

        return (task, form, isNewFile);
    }

    public async Task<(FormFillingReportTask Task, File<int> Form, bool IsNewFile)> GenerateXlsxByFolderAsync(int folderId)
    {
        var fileDao = daoFactory.GetFileDao<int>();
        var folderDao = daoFactory.GetFolderDao<int>();

        var resultFolder = await folderDao.GetFolderAsync(folderId);

        if (resultFolder == null)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (resultFolder.FolderType != FolderType.FormFillingFolderDone)
        {
            throw new InvalidOperationException();
        }

        var completedForm = await fileDao.GetFilesAsync(folderId, new OrderBy(SortedByType.DateAndTime, false), FilterType.PdfForm, false, Guid.Empty, null, null, false, count: 1)
            .FirstOrDefaultAsync();

        if (completedForm == null)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        var completedFormProperties = await fileDao.GetProperties(completedForm.Id);
        var originalFormId = completedFormProperties?.FormFilling?.OriginalFormId ?? 0;

        if (originalFormId == 0)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        var roomId = completedFormProperties.FormFilling.RoomId;

        var formTask = fileDao.GetFileAsync(originalFormId);
        var roomTask = folderDao.GetFolderAsync(roomId);

        await Task.WhenAll(formTask, roomTask);

        var form = await formTask;
        var room = await roomTask;

        if (form == null)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        if (room == null || room.FolderType != FolderType.FillingFormsRoom)
        {
            throw new InvalidOperationException();
        }

        if (!await fileSecurity.CanUpdateXlsxAsync(form))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_EditFile);
        }

        var properties = await fileDao.GetProperties(form.Id);
        var formFilling = properties?.FormFilling;

        if (formFilling?.StartFilling != true || formFilling.OriginalFormId != form.Id)
        {
            throw new InvalidOperationException();
        }

        var resultsFile = await fileDao.GetFileAsync(formFilling.ResultsFileID);

        var isNewFile = await entryManager.EnsureFormFillingOutputAsync(form, room, resultsFile, resultFolder, properties, folderDao, fileDao);

        await formFillingReportCreator.MigrateFormVersionAsync(room.Id, form.Id, form.Version);
        var task = await exportToXLSX.UpdateXlsxReport(room.Id, form.Id, form.Version, isNewFile, recover: true);
        await formFillingReportCreator.SyncExternalDbAsync(room, form.Id, form.Version);

        return (task, form, isNewFile);
    }

    public Task<FormFillingReportTask> GetXlsxTaskAsync(int formId)
    {
        return exportToXLSX.GetXlsxTaskAsync(formId);
    }

    public async Task<ExternalDbSyncTask> StartExternalDbSyncAsync(int roomId)
    {
        var folderDao = daoFactory.GetFolderDao<int>();
        var room = (await folderDao.GetFolderAsync(roomId)).NotFoundIfNull();

        if (room.FolderType != FolderType.FillingFormsRoom)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        if (!await fileSecurity.CanEditAsync(room))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        return await externalDbSyncService.StartSyncAsync(roomId)
            ?? throw new ArgumentException(FilesCommonResource.ErrorMessage_BadRequest);
    }

    public async Task<ExternalDbSyncTask> GetExternalDbSyncTaskAsync(int roomId)
    {
        var folderDao = daoFactory.GetFolderDao<int>();
        var room = (await folderDao.GetFolderAsync(roomId)).NotFoundIfNull();

        if (room.FolderType != FolderType.FillingFormsRoom)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        if (!await fileSecurity.CanEditAsync(room))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        return await externalDbSyncService.GetTaskAsync(roomId);
    }

    private async Task ValidateChangeRolesPermission<T>(File<T> form)
    {
        if (form == null)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_FileNotFound);
        }
        if (!form.IsPdf)
        {
            throw new InvalidOperationException();
        }


        var folderDao = daoFactory.GetFolderDao<T>();
        var currentRoom = await DocSpaceHelper.GetParentRoom(form, folderDao);

        if (currentRoom == null)
        {
            throw new InvalidOperationException();
        }
    }

    /// <summary>
    /// A third-party storage that cannot deliver a folder or its contents (unreachable, credentials rejected, an error of
    /// its API) is a failure of the upstream storage, so it is 502, as a failing document server is. A plain exception
    /// with this text was a 500. The cause stays inside. The storage is one a user connected, not a service behind the
    /// portal, so it is not logged as critical.
    /// </summary>
    private static UserAddressFailedException ThirdPartyFolderUnavailable(Exception inner)
    {
        return new UserAddressFailedException(FilesCommonResource.ErrorMessage_SharpBoxException, inner);
    }

    /// <summary>
    /// The refusals the module throws on purpose (the types <see cref="GenerateException{T}"/> logs as warnings, and the
    /// statuses already chosen) and the failures of the portal itself (a busy lock, the database, a defect). Under a
    /// third-party folder they keep their own status (400, 403, 404, 402, 502, 503, 500) instead of being reported as
    /// an unavailable storage.
    /// </summary>
    internal static bool IsOwnRefusal(Exception e)
    {
        return e is ItemNotFoundException or FileNotFoundException or DirectoryNotFoundException or SecurityException or ArgumentException
            or TenantQuotaException or ThirdPartyStorageQuotaException or InvalidOperationException or HttpException
            or DistributedLockException or System.Data.Common.DbException or NullReferenceException;
    }

    private Exception GenerateException<T>(T error, bool warning = false) where T : Exception
    {
        if (warning || error is ItemNotFoundException or SecurityException or ArgumentException or TenantQuotaException or ThirdPartyStorageQuotaException or InvalidOperationException)
        {
            _logger.Information(error.ToString());
        }
        else
        {
            _logger.ErrorFileStorageService(error);
        }

        if (error is ItemNotFoundException)
        {
            return !authContext.CurrentAccount.IsAuthenticated
                ? new SecurityException(FilesCommonResource.ErrorMessage_SecurityException)
                : error;
        }

        return error;
    }

    private async Task<AceWrapper> SetExternalLinkAsync<T>(FileEntry<T> entry, Guid linkId, FileShare share, string title, DateTime expirationDate = default,
        string password = null, bool denyDownload = false, bool primary = false, bool requiredAuth = false, LinkKeyMaterial keyMaterial = null, bool? passwordRequired = null)
    {
        var options = new FileShareOptions
        {
            Title = !string.IsNullOrEmpty(title) ? title : FilesCommonResource.DefaultExternalLinkTitle,
            DenyDownload = denyDownload,
            Internal = requiredAuth,
            PasswordRequired = passwordRequired
        };

        var expirationDateUtc = tenantUtil.DateTimeToUtc(expirationDate);
        if (expirationDateUtc != DateTime.MinValue && expirationDateUtc > DateTime.UtcNow)
        {
            if (expirationDateUtc > DateTime.UtcNow.AddYears(FilesLinkUtility.MaxLinkLifeTimeInYears))
            {
                throw new ArgumentException(null, nameof(expirationDate));
            }

            options.ExpirationDate = expirationDateUtc;
        }
        else if (expirationDateUtc != DateTime.MinValue && linkId != Guid.Empty)
        {
            // A date in the past leaves the stored date of the link as it is. A client that sends back the settings it
            // read sends the past date of an expired link, and treating it as "no date" would revive the link for good.
            var stored = await fileSecurity.GetPureSharesAsync(entry, [linkId]).FirstOrDefaultAsync();
            if (stored?.Options != null)
            {
                options.ExpirationDate = stored.Options.ExpirationDate;
            }
        }

        if (!string.IsNullOrEmpty(password))
        {
            options.Password = password;
        }

        var result = await SetAceLinkAsync(entry, primary ? SubjectType.PrimaryExternalLink : SubjectType.ExternalLink, linkId, share, options, keyMaterial);
        if (result == null)
        {
            return await fileSharing.GetPureSharesAsync(entry, [linkId]).FirstOrDefaultAsync();
        }

        var (eventType, previousRecord, ace, _) = result;

        linkId = ace.Id;

        var folder = entry as Folder<T>;
        var isRoom = folder is { IsRoom: true };
        var isAgent = folder is { FolderType: FolderType.AiRoom };

        var actions = folder == null ? _fileMessageActions : isRoom ? _roomMessageActions : _folderMessageActions;

        if (folder != null && !isRoom || entry is File<T>)
        {
            folder = await daoFactory.GetCacheFolderDao<T>().GetFirstParentTypeFromFileEntryAsync(entry);
        }

        if (eventType == EventType.Remove && ace.SubjectType == SubjectType.PrimaryExternalLink &&
            folder is { FolderType: FolderType.PublicRoom or FolderType.FillingFormsRoom })
        {
            linkId = Guid.NewGuid();

            // An anonymous public link starts read-only even for a form; raising it to Editing is a deliberate act
            var (defaultTitle, defaultAccess) = folder.FolderType switch
            {
                FolderType.PublicRoom => (FilesCommonResource.DefaultExternalLinkTitle, FileShare.Read),
                FolderType.FillingFormsRoom => (FilesCommonResource.FillOutExternalLinkTitle, FileShare.FillForms),
                _ => throw new InvalidOperationException()
            };

            var defaultInternal = folder.FolderType == FolderType.FillingFormsRoom && await filesSettingsHelper.GetDefaultShareLinkInternal();
            result = await SetAceLinkAsync(entry, SubjectType.PrimaryExternalLink, linkId, defaultAccess, new FileShareOptions { Title = defaultTitle, Internal = defaultInternal });

            await filesMessageService.SendAsync(MessageAction.RoomExternalLinkRevoked, entry, linkId.ToString(), ace.FileShareOptions?.Title,
                result.Ace.FileShareOptions?.Title);

            return await fileSharing.GetPureSharesAsync(entry, [linkId]).FirstOrDefaultAsync();
        }

        if (ace.SubjectType == SubjectType.PrimaryExternalLink)
        {
            // Entries whose primary link is not auto-recreated remember an explicit revocation, so
            // that a later read reports 404 instead of silently resurrecting the link.
            var tagDao = daoFactory.GetTagDao<T>();

            if (eventType == EventType.Remove)
            {
                await tagDao.SaveTagsAsync(Tag.PrimaryLinkRevoked(entry));
            }
            else
            {
                // The tag ROW is shared by every marked entry of the tenant (its key carries no
                // entry), so only this entry's LINK is removed - RemoveTagsAsync would drop the row
                // with all links and un-revoke everyone else.
                await tagDao.RemoveTagLinksAsync(entry.Id, entry.FileEntryType, TagType.PrimaryLinkRevoked);
            }
        }

        if (eventType is EventType.Update)
        {
            var previousTitle = previousRecord.Options?.Title != ace.FileShareOptions?.Title
                ? previousRecord.Options?.Title
                : null;

            if (!string.IsNullOrEmpty(previousTitle))
            {
                await filesMessageService.SendAsync(MessageAction.RoomExternalLinkRenamed, entry, ace.Id.ToString(), ace.FileShareOptions?.Title,
                    previousRecord.Options?.Title);
            }
        }

        if (eventType != EventType.Remove)
        {
            if (isRoom)
            {
                await filesMessageService.SendAsync(actions[SubjectType.ExternalLink][eventType], entry, ace.FileShareOptions?.Title,
                    FileShareExtensions.GetAccessString(ace.Access, isRoom, isAgent), ace.Id.ToString());
            }
            else
            {
                await filesMessageService.SendAsync(actions[SubjectType.ExternalLink][eventType], entry, entry.Title, ace.FileShareOptions?.Title,
                    FileShareExtensions.GetAccessString(ace.Access, isRoom, isAgent), ace.Id.ToString());
            }
        }
        else
        {
            if (isRoom)
            {
                await filesMessageService.SendAsync(actions[SubjectType.ExternalLink][eventType], entry, ace.FileShareOptions?.Title);
            }
            else
            {
                await filesMessageService.SendAsync(actions[SubjectType.ExternalLink][eventType], entry, entry.Title, ace.FileShareOptions?.Title);
            }
        }

        switch (entry)
        {
            case Folder<T> folderEntry:
                await socketManager.UpdateFolderAsync(folderEntry);
                break;
            case File<T> fileEntry:
                await socketManager.UpdateFileAsync(fileEntry);
                break;
        }

        return await fileSharing.GetPureSharesAsync(entry, [linkId]).FirstOrDefaultAsync();
    }

    private async Task<ProcessedItem<T>> SetAceLinkAsync<T>(FileEntry<T> entry, SubjectType subjectType, Guid linkId, FileShare share, FileShareOptions options,
        LinkKeyMaterial keyMaterial = null)
    {
        if (linkId == Guid.Empty)
        {
            linkId = Guid.NewGuid();
        }

        var aces = new List<AceWrapper> { new() { Access = share, Id = linkId, SubjectType = subjectType, FileShareOptions = options, KeyMaterial = keyMaterial } };

        try
        {
            var result = await fileSharingAceHelper.SetAceObjectAsync(aces, entry, false, null);
            if (!string.IsNullOrEmpty(result.Warning))
            {
                throw GenerateException(new InvalidOperationException(result.Warning));
            }

            return result.ProcessedItems.FirstOrDefault();
        }
        catch (Exception e)
        {
            throw GenerateException(e);
        }
    }

    private async Task<FileEntry<T>> GetEntryAsync<T>(T entryId, FileEntryType entryType)
    {
        FileEntry<T> entry = entryType == FileEntryType.Folder
            ? await daoFactory.GetFolderDao<T>().GetFolderAsync(entryId)
            : await daoFactory.GetFileDao<T>().GetFileAsync(entryId);

        return entry.NotFoundIfNull();
    }

    /// <summary>
    /// The room of a stored folder that is listed: the second folder from the root in the chain of the parents of the
    /// folder, as <see cref="IFolderDao{T}.GetFirstParentTypeFromFileEntryAsync"/> reads it, or null when the chain
    /// of the folder's parent is not that long. With the folder cache of the request the chain is the one the path
    /// and the access check of the listing ask for, so the room costs no query of its own.
    /// </summary>
    private static async Task<Folder<T>> GetListedFolderRoomAsync<T>(IFolderDao<T> folderDao, Folder<T> folder)
    {
        if (folderDao is not ICacheFolderDao<T>)
        {
            return await folderDao.GetFirstParentTypeFromFileEntryAsync(folder);
        }

        return GetRoomOfListedChain(await folderDao.GetParentFoldersAsync(folder.Id).ToListAsync());
    }

    /// <summary>
    /// The room in the chain of a listed folder, root first and the folder itself last: the second folder of the
    /// chain when the folder is below it, or null for the root and for a folder right under the root.
    /// </summary>
    internal static Folder<T> GetRoomOfListedChain<T>(List<Folder<T>> chain)
    {
        return chain.Count >= 3 ? chain[1] : null;
    }

    private async Task DetermineParentRoomType<T>(FileEntry<T> entry)
    {
        if (entry.RootFolderType is FolderType.VirtualRooms or FolderType.AiHub && entry.ParentRoomType == null)
        {
            var room = await daoFactory.GetCacheFolderDao<T>().GetParentFoldersAsync(entry.ParentId).FirstOrDefaultAsync(r => r.IsRoom);
            if (room != null)
            {
                entry.ParentRoomType = room.FolderType;
                entry.ParentRoomCreatedBy = room.CreateBy;
            }
        }
    }

    /// <summary>
    /// Resolves the effective <c>requiredAuth</c> value for an external link by applying
    /// the admin's global sharing restriction and the default sharing link type setting.
    /// </summary>
    /// <param name="entry">The file entry the link belongs to.</param>
    /// <param name="requiredAuth">The current value; when already <c>true</c>, it is returned unchanged.</param>
    /// <param name="applyDefault">
    /// When <c>true</c> and the entry is not a <see cref="FolderType.PublicRoom"/>,
    /// falls back to <see cref="FilesSettingsHelper.GetDefaultShareLinkInternal"/> if no restriction applies.
    /// Pass <c>false</c> for update operations where the caller sets the value explicitly.
    /// </param>
    private async Task<bool> ResolveRequiredAuthAsync<T>(FileEntry<T> entry, bool requiredAuth, bool applyDefault = true)
    {
        if (requiredAuth)
        {
            return true;
        }

        if (await externalShare.IsCreationRestrictedAsync(entry))
        {
            await DetermineParentRoomType(entry);

            if (entry is Folder<T> { FolderType: FolderType.PublicRoom } || entry.ParentRoomType == FolderType.PublicRoom)
            {
                throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
            }

            return true;
        }

        if (applyDefault)
        {
            await DetermineParentRoomType(entry);

            if (entry is not Folder<T> { FolderType: FolderType.PublicRoom } && entry.ParentRoomType != FolderType.PublicRoom)
            {
                return await filesSettingsHelper.GetDefaultShareLinkInternal();
            }
        }

        return false;
    }

    /// <summary>
    /// Throws <see cref="SecurityException"/> when an attempt is made to create a
    /// <see cref="FolderType.PublicRoom"/> while external link creation is restricted for the Rooms
    /// section. Such a room always gets a public primary link, so it must be rejected before anything
    /// is persisted — otherwise the restriction could be bypassed from any section that offers room
    /// creation (Rooms, Backup, room templates, third-party storage).
    /// </summary>
    private async Task CheckPublicRoomCreationAsync(FolderType folderType)
    {
        if (folderType != FolderType.PublicRoom)
        {
            return;
        }

        if (await externalShare.IsPublicRoomCreationRestrictedAsync())
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }
    }

    private async Task CheckKnowledgeRoomCreationAsync(FolderType folderType)
    {
        if (folderType != FolderType.KnowledgeRoom)
        {
            return;
        }

        if (!await aiAccessibility.IsVectorizationEnabledAsync())
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }
    }

    private async Task CheckAiProjectRoomCreationAsync(FolderType folderType)
    {
        if (folderType != FolderType.AiProjectRoom)
        {
            return;
        }

        var aiStatus = await aiAccessibility.GetStatusAsync();
        if (!aiStatus.Enabled)
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }
    }

    /// <summary>
    /// Throws <see cref="SecurityException"/> when an attempt is made to revoke the primary external link
    /// of a <see cref="FolderType.PublicRoom"/> or <see cref="FolderType.FillingFormsRoom"/> while external
    /// link creation is restricted by the admin. These room types must always have a primary link, so revoking
    /// it under the restriction would automatically trigger a new public link creation, bypassing the policy.
    /// </summary>
    private async Task CheckPrimaryLinkRevokeAsync<T>(FileEntry<T> entry, Guid linkId)
    {
        if (!await externalShare.IsCreationRestrictedAsync(entry))
        {
            return;
        }

        var existingLink = await fileSharing.GetPureSharesAsync(entry, [linkId]).FirstOrDefaultAsync();
        if (existingLink?.SubjectType is not SubjectType.PrimaryExternalLink)
        {
            return;
        }

        await DetermineParentRoomType(entry);

        if (entry is Folder<T> { FolderType: FolderType.PublicRoom } || entry.ParentRoomType is FolderType.PublicRoom)
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        if (entry is Folder<T> { FolderType: FolderType.FillingFormsRoom } || entry.ParentRoomType is FolderType.FillingFormsRoom)
        {
            if (!existingLink.FileShareOptions.Internal)
            {
                throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
            }
        }
    }
}

public class FileModel<T, TTempate>
{
    public T ParentId { get; init; }
    public string Title { get; set; }
    public TTempate TemplateId { get; init; }
    public int FormId { get; init; }
}
