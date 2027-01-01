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
public class LockerManager(AuthContext authContext, IDaoFactory daoFactory)
{
    public async Task<bool> FileLockedForMeAsync<T>(T fileId, Guid userId = default)
    {
        userId = userId == Guid.Empty ? authContext.CurrentAccount.ID : userId;
        var tagDao = daoFactory.GetTagDao<T>();
        var tagLock = await tagDao.GetTagsAsync(fileId, FileEntryType.File, TagType.Locked).FirstOrDefaultAsync();
        var lockedBy = tagLock?.Owner ?? Guid.Empty;

        return lockedBy != Guid.Empty && lockedBy != userId;
    }
}

[Scope]
public class CustomFilterManager(AuthContext authContext, IDaoFactory daoFactory, FileUtility fileUtility)
{
    public async Task<bool> CustomFilterEnabledForMeAsync<T>(File<T> file)
    {
        if (file.RootFolderType != FolderType.VirtualRooms || !fileUtility.CanWebCustomFilterEditing(file.Title))
        {
            return false;
        }

        var tagDao = daoFactory.GetTagDao<T>();
        var customFilterTag = await tagDao.GetTagsAsync(file.Id, FileEntryType.File, TagType.CustomFilter).FirstOrDefaultAsync();

        return customFilterTag != null && customFilterTag.Owner != authContext.CurrentAccount.ID;
    }
}

[Scope]
public class BreadCrumbsManager(
    IDaoFactory daoFactory,
    FileSecurity fileSecurity,
    GlobalFolderHelper globalFolderHelper,
    AuthContext authContext)
{
    public async Task<string> GetBreadCrumbsOrderAsync<T>(T folderId)
    {
        var folderDao = daoFactory.GetFolderDao<T>();

        var breadcrumbs = await GetBreadCrumbsAsync(folderId, folderDao);

        var result = breadcrumbs.Skip(2).Select(r => r.Order.ToString()).ToList();

        return result.Count != 0 ? result.Aggregate((first, second) => $"{first}.{second}") : null;
    }

    public async Task<List<FileEntry>> GetBreadCrumbsAsync<T>(T folderId)
    {
        var folderDao = daoFactory.GetCacheFolderDao<T>();

        return await GetBreadCrumbsAsync(folderId, folderDao);
    }

    public async Task<List<FileEntry>> GetBreadCrumbsAsync<T>(T folderId, IFolderDao<T> folderDao)
    {
        if (folderId == null)
        {
            return [];
        }

        List<FileEntry> breadCrumbs = [];
        var i = 0;
        var folderDaoInt = daoFactory.GetFolderDao<int>();
        var parents = folderDao.GetParentFoldersAsync(folderId);
        await foreach (var e in fileSecurity.CanReadAsync(parents.Where(f => f != null)))
        {
            if (e.Item2)
            {
                breadCrumbs.Add(e.Item1);
            }
            else if (i == 0 && e.Item1 is Folder<T> { FolderType: FolderType.USER } folder && folder.CreateBy != authContext.CurrentAccount.ID && authContext.IsAuthenticated)
            {
                breadCrumbs.Add(await folderDaoInt.GetFolderAsync(await globalFolderHelper.FolderShareAsync));
            }

            i++;
        }

        var firstVisible = breadCrumbs.ElementAtOrDefault(0) as Folder<T>;

        var rootId = 0;

        if (firstVisible is { ProviderMapped: true, RootFolderType: FolderType.VirtualRooms or FolderType.Archive })
        {
            if (authContext.IsAuthenticated)
            {
                rootId = firstVisible.RootFolderType == FolderType.VirtualRooms
                    ? await globalFolderHelper.FolderVirtualRoomsAsync
                    : await globalFolderHelper.FolderArchiveAsync;
            }

            breadCrumbs = breadCrumbs.SkipWhile(f => f is Folder<T> { IsRoom: false }).ToList();
        }

        if (rootId != 0)
        {
            breadCrumbs.Insert(0, await folderDaoInt.GetFolderAsync(rootId));
        }

        return breadCrumbs;
    }
}

[Scope]
public class EntryStatusManager(IDaoFactory daoFactory, AuthContext authContext, Global global, FileUtility fileUtility)
{
    private static readonly TagType[] _fileMarksOfAnyAccount = [TagType.Locked, TagType.CustomFilter];
    private static readonly TagType[] _fileMarksOfTheAccount = [TagType.Favorite];
    private static readonly TagType[] _fileMarksHeldByTheAccount = [TagType.New];

    public async Task SetFileStatusAsync<T>(File<T> file)
    {
        if (file == null || file.Id == null)
        {
            return;
        }

        await SetFileStatusAsync([file]);
    }

    public async Task SetFileStatusAsync<T>(List<File<T>> files)
    {
        if (files.Count == 0)
        {
            return;
        }

        var account = authContext.CurrentAccount.ID;
        var tagDao = daoFactory.GetTagDao<T>();

        // One read for the page instead of one per kind of mark: the lock and the custom filter whoever set them, the
        // favorite mark the account set, and the "new" mark that belongs to the account
        var marks = (await tagDao.GetMarksAsync(account, _fileMarksOfAnyAccount, _fileMarksOfTheAccount, _fileMarksHeldByTheAccount, files).ToListAsync()).ToLookup(r => r.EntryId);

        await ApplyFileMarksAsync(files, marks, account);
    }

    /// <summary>
    /// Sets the status of the files and the favorite mark of the folders of one page with one read of the tag DAO for
    /// both kinds of entries, where <see cref="SetFileStatusAsync{T}(List{File{T}})"/> and
    /// <see cref="SetIsFavoriteFoldersAsync{T}"/> make one read each.
    /// </summary>
    public async Task SetStatusAsync<T>(List<File<T>> files, List<Folder<T>> folders)
    {
        var account = authContext.CurrentAccount.ID;
        var toCheck = folders.Where(f => f.NeedsFavoriteCheck(account)).ToList();

        if (files.Count == 0 || toCheck.Count == 0)
        {
            // one kind of entries only: its own read, which asks for fewer kinds of marks
            await SetFileStatusAsync(files);
            await SetIsFavoriteFoldersAsync(toCheck);

            return;
        }

        var tagDao = daoFactory.GetTagDao<T>();

        // The favorite mark of a folder counts by the same rule as the one of a file: the account made the link. The
        // other kinds of marks this read returns for a folder (a "new" mark) are not shown by this method.
        var marks = await tagDao.GetMarksAsync(account, _fileMarksOfAnyAccount, _fileMarksOfTheAccount, _fileMarksHeldByTheAccount, [.. files, .. toCheck]).ToListAsync();

        await ApplyFileMarksAsync(files, marks.Where(r => r.EntryType == FileEntryType.File).ToLookup(r => r.EntryId), account);
        ApplyFavoriteMarks(toCheck, marks.Where(r => r.EntryType == FileEntryType.Folder && r.Type == TagType.Favorite).ToList(), account);
    }

    private async Task ApplyFileMarksAsync<T>(List<File<T>> files, ILookup<object, Tag> marks, Guid account)
    {
        foreach (var file in files)
        {
            Tag lockedTag = null;
            Tag customFilterTag = null;
            var isFavorite = false;

            foreach (var mark in marks[file.Id])
            {
                switch (mark.Type)
                {
                    case TagType.Locked:
                        lockedTag ??= mark;
                        break;
                    case TagType.CustomFilter:
                        customFilterTag ??= mark;
                        break;
                    case TagType.Favorite:
                        isFavorite = true;
                        break;
                    case TagType.New:
                        file.IsNew = true;
                        break;
                }
            }

            // the rights of the page ask who holds the lock too: they take it from here instead of reading the tag of each file
            file.LockOwner = lockedTag?.Owner;
            file.LockRead = true;

            if (lockedTag != null)
            {
                var lockedBy = lockedTag.Owner;
                file.Locked = lockedBy != Guid.Empty;
                file.LockedBy = lockedBy != Guid.Empty && lockedBy != account
                    ? await global.GetUserNameAsync(lockedBy)
                    : null;
            }

            file.IsFavorite = isFavorite;

            // a custom filter applies to a spreadsheet only: a tag left on a file that is no longer one is not shown
            if (customFilterTag != null && fileUtility.CanWebCustomFilterEditing(file.Title))
            {
                file.CustomFilterEnabled = true;
                file.CustomFilterEnabledBy = customFilterTag.Owner != account
                    ? await global.GetUserNameAsync(customFilterTag.Owner)
                    : null;
            }
        }
    }

    public async Task SetIsFavoriteFolderAsync<T>(Folder<T> folder)
    {
        if (folder == null || folder.Id == null)
        {
            return;
        }

        await SetIsFavoriteFoldersAsync([folder]);
    }

    public async Task SetIsFavoriteFoldersAsync<T>(List<Folder<T>> folders)
    {
        var account = authContext.CurrentAccount.ID;

        // a folder already looked up for this account keeps its answer: one that is not a favorite stays null and
        // would be asked again
        var toCheck = folders.Where(f => f.NeedsFavoriteCheck(account)).ToList();
        if (toCheck.Count == 0)
        {
            return;
        }

        var tagDao = daoFactory.GetTagDao<T>();

        var tagsFavorite = await tagDao.GetTagsAsync(account, [TagType.Favorite], toCheck).ToListAsync();

        ApplyFavoriteMarks(toCheck, tagsFavorite, account);
    }

    private static void ApplyFavoriteMarks<T>(List<Folder<T>> checkedFolders, List<Tag> favoriteMarks, Guid account)
    {
        foreach (var folder in checkedFolders)
        {
            folder.FavoriteCheckedFor = account;

            if (favoriteMarks.Exists(r => r.EntryId.Equals(folder.Id)))
            {
                folder.IsFavorite = true;
            }
        }
    }

    public async Task SetFormInfoAsync<T>(List<File<T>> files)
    {
        if (files.Count == 0)
        {
            return;
        }

        var pdfs = new List<File<T>>();

        // A spreadsheet in a room may hold the results of a form, which its properties say: the response of each one
        // asks for them (FileDtoHelper), so they are read here for the whole page.
        var sheets = new List<File<T>>();

        foreach (var file in files)
        {
            var extension = FileUtility.GetFileExtension(file.Title);
            var fileType = FileUtility.GetFileTypeByExtention(extension);

            if (fileType != FileType.Pdf)
            {
                if (extension is ".xlsx" or ".csv" && file.RootFolderType == FolderType.VirtualRooms && !file.ProviderEntry)
                {
                    sheets.Add(file);
                }

                continue;
            }

            if (!file.ProviderEntry)
            {
                pdfs.Add(file);
            }
            else
            {
                file.FormInfo = FormInfo<T>.Empty;
            }
        }

        if (pdfs.Count == 0 && sheets.Count == 0)
        {
            return;
        }

        var fileDao = daoFactory.GetFileDao<T>();

        var ids = pdfs.Select(f => f.Id).ToList();

        // one read of the properties for both kinds of files
        var entryPropertiesMap = await fileDao.GetPropertiesAsync([.. ids, .. sheets.Select(f => f.Id)]);

        foreach (var sheet in sheets)
        {
            sheet.PageProperties = entryPropertiesMap.GetValueOrDefault(sheet.Id);
            sheet.PagePropertiesRead = true;
        }

        if (pdfs.Count == 0)
        {
            return;
        }

        var linkedIdsMap = await daoFactory.GetLinkDao<T>().GetLinkedIdsAsync(ids);

        foreach (var pdf in pdfs)
        {
            pdf.FormInfo = new FormInfo<T>
            {
                LinkedId = linkedIdsMap.GetValueOrDefault(pdf.Id),
                Properties = entryPropertiesMap.GetValueOrDefault(pdf.Id)
            };
        }
    }
}

[Scope]
public class EntryManager(IDaoFactory daoFactory,
    FileSecurity fileSecurity,
    GlobalFolderHelper globalFolderHelper,
    PathProvider pathProvider,
    AuthContext authContext,
    FileMarker fileMarker,
    FileUtility fileUtility,
    GlobalStore globalStore,
    FilesSettingsHelper filesSettingsHelper,
    UserManager userManager,
    ILogger<EntryManager> logger,
    DocumentServiceHelper documentServiceHelper,
    ThirdpartyConfiguration thirdPartyConfiguration,
    DocumentServiceConnector documentServiceConnector,
    LockerManager lockerManager,
    SettingsManager settingsManager,
    IServiceProvider serviceProvider,
    FileHelper fileHelper,
    FileTrackerHelper fileTracker,
    EntryStatusManager entryStatusManager,
    IHttpClientFactory clientFactory,
    ThumbnailSettings thumbnailSettings,
    SocketManager socketManager,
    FilesMessageService filesMessageService,
    BaseCommonLinkUtility commonLinkUtility,
    SecurityContext securityContext,
    FormFillingReportCreator formFillingReportCreator,
    TenantUtil tenantUtil,
    IDistributedLockProvider distributedLockProvider,
    TempStream tempStream,
    FileSharing fileSharing,
    IQuotaService quotaService,
    TenantManager tenantManager,
    FileChecker fileChecker,
    IFusionCache hybridCache,
    NotifyClient notifyClient,
    ExternalShare externalShare,
    DisplayUserSettingsHelper displayUserSettingsHelper,
    WebhookManager webhookManager,
    AiProjectRoomDao aiProjectRoomDao)
{
    // How long the mark of a version being restored holds back another restore of the same file when it is not taken
    // off: the restore takes it off itself when it ends.
    private static readonly TimeSpan _updateMarkDuration = TimeSpan.FromMinutes(2);

    internal static string GetUpdateMarkCacheKey<T>(int tenantId, T fileId)
    {
        return string.Create(CultureInfo.InvariantCulture, $"filesUpdateList-{tenantId}-{fileId}");
    }

    /// <summary>
    /// Whether a restore of a version holds the mark of the file, in this process or in another: the mark is a shared
    /// value of the default cache.
    /// </summary>
    internal static async Task<bool> IsUpdateMarkedAsync(IFusionCache cache, string updateMarkKey)
    {
        return (await cache.TryGetSharedAsync<bool>(updateMarkKey)).HasValue;
    }

    internal static async Task MarkUpdateAsync(IFusionCache cache, string updateMarkKey)
    {
        await cache.SetSharedAsync(updateMarkKey, true, _updateMarkDuration);
    }

    internal static async Task UnmarkUpdateAsync(IFusionCache cache, string updateMarkKey)
    {
        await cache.RemoveSharedAsync(updateMarkKey);
    }

    /// <summary>
    /// Whether the list of files a listing is about to read can be their count, so that the count is not asked
    /// beside the list.
    /// </summary>
    /// <remarks>
    /// The count of the files and their list are the same query when neither gets a filter of its own and the list is
    /// not joined to a stored order. The folder's own counter of files tells in advance whether the page can be
    /// filled; a page that can be filled is not taken for the whole list.
    /// </remarks>
    internal static bool FilesListMayBeTheirCount(AdditionalFilterOption filesAdditionalFilter, bool applyFormStepFilter, SortedByType sortedBy, int filesCount, int filesOfParent)
    {
        var sameQuery = filesAdditionalFilter == AdditionalFilterOption.All && !applyFormStepFilter && sortedBy != SortedByType.CustomOrder;
        var pageMayBeFull = filesCount > 0 && filesOfParent >= filesCount;

        return sameQuery && filesCount != 0 && !pageMayBeFull;
    }

    /// <summary>
    /// Whether the list of files that was read holds every file: it starts at the first one and did not fill its page.
    /// </summary>
    internal static bool FilesListIsWhole(int filesOffset, int filesCount, int filesRead)
    {
        return filesOffset == 0 && (filesCount < 0 || filesRead < filesCount);
    }

    /// <summary>
    /// Whether the page of folders a listing has read is their count, so that the count is not asked: the page holds
    /// the last folder, and it is known where it starts.
    /// </summary>
    /// <remarks>
    /// The list of folders and their count are the same query unless the list is narrowed to the caller's own forms
    /// (it is then also cleared of repeats) or joined to a stored order. A page asked with no size holds the folders
    /// to the last one, a page of size 0 holds nothing, and a page that starts past the last folder is empty without
    /// saying how many folders there are.
    /// </remarks>
    internal static bool FoldersPageIsTheirCount(bool containingMyFiles, SortedByType sortedBy, int from, int count, int foldersRead)
    {
        var sameQuery = !containingMyFiles && sortedBy != SortedByType.CustomOrder;
        var holdsTheLast = count < 0 || (count > 0 && foldersRead < count);
        var startIsKnown = from == 0 || foldersRead > 0;

        return sameQuery && holdsTheLast && startIsKnown;
    }

    /// <summary>
    /// Whether the entries of a listed folder have a stored order (<c>files_order</c>). An entry gets one only while
    /// its room has indexing (<c>AbstractDao.SetCustomOrder</c>), so the answer is the indexing of the room.
    /// </summary>
    /// <remarks>
    /// The listing is given the room in the sections of live rooms and of templates only. For a folder of the archive
    /// the room is read here: an archived room keeps its indexing and the order of its entries.
    /// </remarks>
    private async Task<bool> HasStoredOrderAsync<T>(Folder<T> parent, Folder<T> room)
    {
        if (room == null && parent is { RootFolderType: FolderType.Archive, FolderType: not FolderType.Archive, ProviderEntry: false })
        {
            room = parent.IsRoom ? parent : await daoFactory.GetFolderDao<T>().GetFirstParentTypeFromFileEntryAsync(parent);
        }

        return room is { SettingsIndexing: true };
    }

    public async Task<(IEnumerable<FileEntry> Entries, int Total, List<KnowledgeWebsite> Websites)> GetEntriesAsync<T>(
        Folder<T> parent,
        Folder<T> room,
        int from,
        int count,
        IEnumerable<FilterType> filterTypes,
        bool subjectGroup,
        Guid subjectId,
        Guid sharedBy,
        string searchText,
        string[] extension,
        bool searchInContent,
        bool withSubfolders,
        OrderBy orderBy,
        T roomId = default,
        SearchArea searchArea = SearchArea.Active,
        bool withoutTags = false,
        IEnumerable<string> tagNames = null,
        bool excludeSubject = false,
        ProviderFilter provider = ProviderFilter.None,
        Guid subjectOwnerId = default,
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
        bool aiHubRootProjects = false,
        bool matchAllTags = false)
    {
        int total;
        var withShared = true;

        if (parent == null)
        {
            throw new ArgumentNullException(nameof(parent), FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (parent.ProviderEntry && !await filesSettingsHelper.GetEnableThirdParty())
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_ReadFolder);
        }

        if (parent.FolderType == FolderType.AiProjectRoom)
        {
            return ([], 0, null);
        }

        if (orderBy.SortedBy == SortedByType.CustomOrder && !await HasStoredOrderAsync(parent, room))
        {
            // By title, as SortEntries sorts by a type it does not know. The lists the DAOs join to the stored order
            // would be empty here, next to a total that counts every entry.
            orderBy = new OrderBy(SortedByType.AZ, orderBy.IsAsc);
        }

        var entries = new List<FileEntry>();
        var filterType = filterTypes?.FirstOrDefault() ?? FilterType.None;

        // A rooms list with a page size reads the tags and the favorite marks for the page it shows. The pins are read
        // with the list: the sort puts them on top. A sort by tags needs the tags of every room, and a list without a
        // page size shows every room, so both read the marks with the list.
        var roomMarksOfThePageLater = count > 0 && orderBy.SortedBy != SortedByType.Tags;
        var roomMarksOfThePagePending = false;

        // Set when the database cut the page of a rooms list: the entries are then the rooms that can stand on the
        // page, still to be sorted and cut below, and the total is the one the database counted.
        RoomsPage roomsPage = null;

        // Type check instead of comparing with FolderTrashAsync: that getter creates the user's trash root when it is
        // missing, so the first listing of every new user paid for a folder insert under a distributed lock here.
        searchInContent = searchInContent && filterType != FilterType.ByExtension && parent.FolderType != FolderType.TRASH;

        if (parent.FolderType == FolderType.TRASH)
        {
            withSubfolders = false;
        }

        var (foldersFilterType, foldersSearchText) = applyFilterOption != ApplyFilterOption.Files ? (filterType, searchText) : (FilterType.None, string.Empty);

        if (!extension.IsNullOrEmpty())
        {
            extension = extension.Select(e => e.Trim()).Select(e => e.StartsWith('.') ? e : $".{e}").ToArray();
        }

        var (filesFilterType, filesSearchText, fileExtension) = applyFilterOption != ApplyFilterOption.Folders ? (filterType, searchText, extension) : (FilterType.None, string.Empty, Array.Empty<string>());

        // these sections gather their entries from tags and shares inside queries that do not know the metadata filter:
        // the request is refused instead of coming back unfiltered with a 200. The rooms, the trash, the regular folders
        // and the "Shared with me", "Recent" and "Favorites" sections push the filter into their queries below
        if (metadataFilter is { IsEmpty: false } &&
            parent.FolderType is FolderType.Templates or FolderType.DefaultTemplates or FolderType.Privacy)
        {
            throw new ArgumentException(@"The metadata filter is not supported for this section", nameof(metadataFilter));
        }

        if (parent.FolderType == FolderType.SHARE)
        {
            //share
            var shared = await fileSecurity.GetSharesForMeAsync(filterType, subjectGroup, subjectId, sharedBy, searchText, extension, searchInContent, withSubfolders, metadataFilter).ToListAsync();

            entries.AddRange(shared);

            CalculateTotal();
        }
        else if (parent.FolderType == FolderType.Recent)
        {
            var fileDao = daoFactory.GetFileDao<T>();
            var userId = authContext.CurrentAccount.ID;
            var recentOrderBy = new OrderBy(SortedByType.LastOpened, false);

            // searchArea was accepted here and then ignored, so Recent answered the same list whatever
            // section was asked for. The DAO filters by "some ancestor has one of these folder types",
            // so the two sections are expressed as the room types on either side of the Forms split -
            // and FolderType.USER keeps the caller's own My Documents files in the Rooms-section view,
            // which is what Recent has always shown. Built from DocSpaceHelper.RoomTypes rather than
            // spelled out, so a room type added later lands on the right side by itself.
            //
            // Only when the caller named no folderType. An explicit folderType is the more specific
            // request and wins outright: the client selects the Forms section of Recent with
            // folderType=FillingFormsRoom and no searchArea at all, and on this endpoint searchArea
            // is not nullable, so "not sent" arrives as Active and must not be read as "the Rooms
            // section, therefore not forms".
            // Files are picked here by the type of their room, and a private room has no type of its own.
            if (searchArea == SearchArea.PrivateRooms)
            {
                throw new ArgumentException(FilesCommonResource.ErrorMessage_BadRequest, nameof(searchArea));
            }

            if (folderType is not { Count: > 0 })
            {
                folderType = searchArea switch
                {
                    SearchArea.Forms => [FolderType.FillingFormsRoom],
                    SearchArea.Active => [.. DocSpaceHelper.RoomTypes.Where(t => t != FolderType.FillingFormsRoom), FolderType.USER],
                    _ => folderType
                };
            }

            var providerFiles = await GetThirdPartyFilesByTagAsync<T>(userId, [TagType.Recent], filterType, subjectGroup, subjectId, searchText, extension, searchInContent, excludeSubject,
                location, 0, folderType, recentOrderBy, metadataFilter);

            if (providerFiles.Count == 0)
            {
                // The page used to be cut twice: once in SQL by (from, count) and again here by a
                // counter that doubled as the total. So `total` reported the size of the page rather
                // than of the selection, and a non-zero `from` produced an empty page, because the
                // counter restarted at 1 for a result set that had already been offset. Read the
                // selection and page it in memory, the way the provider branch below already does.
                var files = fileDao.GetFilesByTagAsync(userId, [TagType.Recent], filterType, subjectGroup, subjectId, searchText, extension, searchInContent, excludeSubject, location, 0,  folderType, recentOrderBy, 0, -1, metadataFilter);

                var readable = await fileSecurity.CanReadAsync(files).Where(r => r.Item2).Select(t => (FileEntry)t.Item1).ToListAsync();

                total = readable.Count;
                entries.AddRange(Paginate(readable, from, count));

                var listed = entries.OfType<File<T>>().ToList();

                await Task.WhenAll(entryStatusManager.SetFileStatusAsync(listed), entryStatusManager.SetFormInfoAsync(listed));

                return (entries, total, null);
            }

            var dbFiles = await fileSecurity.CanReadAsync(fileDao.GetFilesByTagAsync(userId, [TagType.Recent], filterType, subjectGroup, subjectId, searchText, extension, searchInContent,
                    excludeSubject, location, 0, folderType, recentOrderBy, 0, -1, metadataFilter))
                .Where(r => r.Item2).Select(t => (FileEntry)t.Item1).ToListAsync();

            var allFiles = dbFiles.Concat(providerFiles).ToList();
            total = allFiles.Count;

            entries.AddRange(Paginate(await SortEntries<T>(allFiles, recentOrderBy, false), from, count));

            await SetStatusAsync(entries);

            return (entries, total, null);
        }
        else if (parent.FolderType == FolderType.Favorites)
        {
            var folderDao = daoFactory.GetFolderDao<T>();
            var fileDao = daoFactory.GetFileDao<T>();
            var userId = authContext.CurrentAccount.ID;

            var trashId = await globalFolderHelper.FolderTrashAsync;

            var providerFolders = await GetThirdPartyFoldersByTagAsync<T>(userId, [TagType.Favorite], filterType, subjectGroup, subjectId, searchText, excludeSubject, location, trashId,
                folderType, orderBy, metadataFilter);
            var providerFiles = await GetThirdPartyFilesByTagAsync<T>(userId, [TagType.Favorite], filterType, subjectGroup, subjectId, searchText, extension, searchInContent, excludeSubject,
                location, trashId, folderType, orderBy, metadataFilter);

            // No branch for "no third-party entries": the path below already handles that case, and
            // handles it better. Paging the two DAO queries in SQL means the page and the total have
            // to be derived separately - two more unpaginated scans and a second full permission pass
            // per call - and the split offset between folders and files has to be maintained by hand.
            // Reading the readable selection once and slicing it serves both from one pass.

            // A private room or a folder of one is never a favourite, also when it was marked before that rule.
            var cacheFolderDao = daoFactory.GetCacheFolderDao<T>();
            var dbFolders = await fileSecurity.CanReadAsync(folderDao.GetFoldersByTagAsync(userId, [TagType.Favorite], filterType, subjectGroup, subjectId, searchText, excludeSubject,
                    location, trashId, folderType, orderBy, 0, -1, metadataFilter))
                .Where(r => r.Item2)
                .Where(async (r, _) => !await DocSpaceHelper.IsOrLocatedInPrivateRoomAsync(r.Item1, cacheFolderDao))
                .Select(t => (FileEntry)t.Item1).ToListAsync();

            var dbFiles = await fileSecurity.CanReadAsync(fileDao.GetFilesByTagAsync(userId, [TagType.Favorite], filterType, subjectGroup, subjectId, searchText, extension, searchInContent,
                    excludeSubject, location, trashId, folderType, orderBy, 0, -1, metadataFilter))
                .Where(r => r.Item2).Select(t => (FileEntry)t.Item1).ToListAsync();

            var sortedFolders = await SortEntries<T>(dbFolders.Concat(providerFolders).ToList(), orderBy, false);
            var sortedFiles = await SortEntries<T>(dbFiles.Concat(providerFiles).ToList(), orderBy, false);

            var favorites = sortedFolders.Concat(sortedFiles).ToList();
            total = favorites.Count;

            entries.AddRange(Paginate(favorites, from, count));

            await SetStatusAsync(entries);

            return (entries, total, null);
        }
        else if (parent.FolderType == FolderType.Templates)
        {
            var folderDao = daoFactory.GetFolderDao<T>();
            var fileDao = daoFactory.GetFileDao<T>();
            var files = await GetTemplatesAsync(folderDao, fileDao, filterType, subjectGroup, subjectId, searchText, extension, searchInContent).ToListAsync();
            entries.AddRange(files);

            CalculateTotal();
        }
        else if (parent.FolderType == FolderType.DefaultTemplates)
        {
            var fileDao = daoFactory.GetFileDao<T>();
            var files = await fileDao.GetFilesAsync(parent.Id, orderBy, filterType, subjectGroup, subjectId, searchText, extension, searchInContent, withSubfolders).ToListAsync();
            entries.AddRange(files);

            CalculateTotal();
        }
        else if (parent.FolderType == FolderType.Privacy)
        {
            var folderDao = daoFactory.GetFolderDao<T>();
            var fileDao = daoFactory.GetFileDao<T>();

            var folders = folderDao.GetFoldersAsync(parent.Id, orderBy, filterType, subjectGroup, subjectId, searchText, withSubfolders);
            var files = fileDao.GetFilesAsync(parent.Id, orderBy, filterType, subjectGroup, subjectId, searchText, extension, searchInContent, withSubfolders);
            //share
            var shared = fileSecurity.GetPrivacyForMeAsync(filterType, subjectGroup, subjectId, searchText, extension, searchInContent, withSubfolders);

            var task1 = fileSecurity.FilterReadAsync(folders).ToListAsync();
            var task2 = fileSecurity.FilterReadAsync(files).ToListAsync();
            var task3 = shared.ToListAsync();

            entries.AddRange(await task1);
            entries.AddRange(await task2);
            entries.AddRange(await task3);

            CalculateTotal();
        }
        else if (aiHubRootProjects && parent.FolderType == FolderType.AiHub && !parent.ProviderEntry)
        {
            entries = await fileSecurity.GetAiHubRootProjectsAsync();

            return (entries, entries.Count, null);
        }
        else if (parent.FolderType is FolderType.VirtualRooms or FolderType.Archive or FolderType.RoomTemplates or FolderType.AiAgents or FolderType.AiHub or FolderType.Forms or FolderType.PrivateRooms && !parent.ProviderEntry)
        {
            roomsPage = roomMarksOfThePageLater && !withSubfolders ? RoomsPage.For(orderBy, from, count) : null;
            entries = await fileSecurity.GetVirtualRoomsAsync(filterTypes, subjectId, searchText, searchInContent, withSubfolders, searchArea, withoutTags, tagNames, excludeSubject,
                provider, subjectOwnerId, quotaFilter, storageFilter, groupId, privacyFilter, withAiFolder, metadataFilter, parent as Folder<int>, roomMarksOfThePageLater, matchAllTags, roomsPage);
            roomMarksOfThePagePending = roomMarksOfThePageLater;

            if (roomsPage is { Applied: true })
            {
                // the entries are the rooms that can stand on the page: the counters are those of the whole list
                parent.FilesCount += roomsPage.FilesCount;
                parent.FoldersCount += roomsPage.FoldersCount;
            }
            else
            {
                roomsPage = null;
                CalculateTotal();
            }
        }
        else if (!parent.ProviderEntry)
        {
            var folderDao = daoFactory.GetFolderDao<T>();
            var fileDao = daoFactory.GetFileDao<T>();

            Task<int> allFoldersCountTask;
            Task<int> allFilesCountTask;
            List<KnowledgeWebsite> websites = null;
            var websitesTotal = 0;

            if (room is { FolderType: FolderType.VirtualDataRoom, SettingsIndexing: true })
            {
                orderBy.SortedBy = SortedByType.CustomOrder;
                var (parentFolderType, additionalOption) = parent.ShareRecord is { Share: FileShare.FillForms }
                    ? (parent.FolderType, AdditionalFilterOption.FormsWithFillingRole)
                    : (FolderType.DEFAULT, AdditionalFilterOption.All);

                if (parent.FolderType == FolderType.Knowledge)
                {
                    parentFolderType = FolderType.Knowledge;
                }

                allFoldersCountTask = folderDao.GetFoldersCountAsync(parent.Id, foldersFilterType, subjectGroup, subjectId, foldersSearchText, withSubfolders, excludeSubject, roomId, parentFolderType, additionalOption, metadataFilter: metadataFilter);
                allFilesCountTask = fileDao.GetFilesCountAsync(parent.Id, filesFilterType, subjectGroup, subjectId, filesSearchText, fileExtension, searchInContent, withSubfolders, excludeSubject, roomId, formsItemDto, parentFolderType, additionalOption, metadataFilter: metadataFilter);

                var folders = folderDao.GetFoldersAsync(parent.Id, orderBy, foldersFilterType, subjectGroup, subjectId, foldersSearchText, withSubfolders, excludeSubject, 0, -1, roomId, parentType: room.FolderType, containingForms: parent.ShareRecord is { Share: FileShare.FillForms }, metadataFilter: metadataFilter);
                var files = fileDao.GetFilesAsync(parent.Id, orderBy, filesFilterType, subjectGroup, subjectId, filesSearchText, fileExtension, searchInContent, withSubfolders, excludeSubject, 0, -1, roomId, withShared, formsItemDto: formsItemDto, applyFormStepFilter: parent.ShareRecord is { Share: FileShare.FillForms }, metadataFilter: metadataFilter);

                var temp = files.Concat(folders.Cast<FileEntry>())
                    .OrderBy(r => r.Order)
                    .Skip(from);

                if (count > 0)
                {
                    temp = temp.Take(count);
                }

                entries = await temp.ToListAsync();
            }
            else
            {
                var containingMyFiles = false;
                if (parent.FolderType is FolderType.ReadyFormFolder or FolderType.InProcessFormFolder or FolderType.FillingFormsRoom)
                {
                    if (parent.ShareRecord is { Share: FileShare.FillForms })
                    {
                        containingMyFiles = true;
                    }
                }

                if (parent.FolderType is FolderType.AiRoom)
                {
                    filesFilterType = FilterType.FoldersOnly;
                }

                // The folderType filter is resolved against Origin tags, which only exist on items moved to Trash.
                // Applying it to any other parent would silently empty the results, so it is ignored outside Trash.
                var trashFolderType = parent.FolderType == FolderType.TRASH ? folderType : null;

                if (parent is Folder<int> { FolderType: FolderType.KnowledgeRoom } knowledgeRoom)
                {
                    (websites, websitesTotal) = await GetKnowledgeWebsitesPageAsync(knowledgeRoom.Id, from, count, filterType, searchText, extension, subjectGroup,
                        subjectId, excludeSubject, metadataFilter, orderBy);
                    from = websites.Count > 0 ? 0 : Math.Max(from - websitesTotal, 0);
                    count -= websites.Count;
                }

                var foldersTask = folderDao.GetFoldersAsync(parent.Id, orderBy, foldersFilterType, subjectGroup, subjectId, foldersSearchText, withSubfolders,
                    excludeSubject, from, count, roomId, containingMyFiles, parent.FolderType, folderType: trashFolderType, metadataFilter: metadataFilter);

                var folders = await foldersTask.ToListAsync();

                if (containingMyFiles)
                {
                    folders = folders.GroupBy(folder => folder.Id).Select(f => f.First()).ToList();
                }

                var applyFormStepFilter = room is { FolderType: FolderType.VirtualDataRoom } && parent.ShareRecord is { Share: FileShare.FillForms };

                var applyFfrStartedFormsFilter = room is { FolderType: FolderType.FillingFormsRoom }
                    && parent.FolderType is FolderType.DEFAULT or FolderType.FillingFormsRoom
                    && parent.ShareRecord is { Share: FileShare.FillForms };

                var filesAdditionalFilter = applyFfrStartedFormsFilter
                    ? AdditionalFilterOption.FfrStartedForms
                    : containingMyFiles && withSubfolders
                        ? AdditionalFilterOption.MyFilesAndFolders
                        : AdditionalFilterOption.All;

                var filesCount = count - folders.Count;

                // The count is started here to run beside the list, as it always was, unless the list can be the count
                allFilesCountTask = FilesListMayBeTheirCount(filesAdditionalFilter, applyFormStepFilter, orderBy.SortedBy, filesCount, parent.FilesCount)
                    ? null
                    : CountFilesAsync();

                // a page that holds the last folder says how many there are; otherwise the count is asked
                allFoldersCountTask = FoldersPageIsTheirCount(containingMyFiles, orderBy.SortedBy, from, count, folders.Count)
                    ? Task.FromResult(from + folders.Count)
                    : folderDao.GetFoldersCountAsync(parent.Id, foldersFilterType, subjectGroup, subjectId, foldersSearchText, withSubfolders, excludeSubject, roomId,
                        containingMyFiles ? parent.FolderType : FolderType.DEFAULT,
                        containingMyFiles ? AdditionalFilterOption.MyFilesAndFolders : AdditionalFilterOption.All, folderType: trashFolderType, metadataFilter: metadataFilter);

                var filesOffset = Math.Max(folders.Count > 0 ? 0 : from - await allFoldersCountTask, 0);

                var filesParentType = room is { FolderType: FolderType.KnowledgeRoom } ? FolderType.KnowledgeRoom : parent.FolderType;
                var filesTask = fileDao.GetFilesAsync(parent.Id, orderBy, filesFilterType, subjectGroup, subjectId, filesSearchText, fileExtension, searchInContent, withSubfolders,
                    excludeSubject, filesOffset, filesCount, roomId, withShared, containingMyFiles && withSubfolders, filesParentType, formsItemDto,
                    applyFormStepFilter: applyFormStepFilter, applyFfrStartedFormsFilter: applyFfrStartedFormsFilter, folderType: trashFolderType, metadataFilter: metadataFilter);

                var files = await filesTask.ToListAsync();

                if (allFilesCountTask == null)
                {
                    // the counter of the folder said the page would not be filled; the list itself has the last word
                    allFilesCountTask = FilesListIsWhole(filesOffset, filesCount, files.Count)
                        ? Task.FromResult(files.Count)
                        : CountFilesAsync();
                }

                Task<int> CountFilesAsync()
                {
                    return fileDao.GetFilesCountAsync(parent.Id, filesFilterType, subjectGroup, subjectId, filesSearchText, fileExtension, searchInContent, withSubfolders, excludeSubject, roomId, formsItemDto,
                        applyFfrStartedFormsFilter ? FolderType.DEFAULT : containingMyFiles && withSubfolders ? parent.FolderType : FolderType.DEFAULT,
                        filesAdditionalFilter,
                        applyFormStepFilter: applyFormStepFilter, folderType: trashFolderType, metadataFilter: metadataFilter);
                }

                if (parent.FolderType == FolderType.FillingFormsRoom && securityContext.CurrentAccount.ID.Equals(ASC.Core.Configuration.Constants.Guest.ID))
                {
                    for (var i = folders.Count - 1; i >= 0; i--)
                    {
                        if (DocSpaceHelper.IsFormsFillingSystemFolder(folders[i].FolderType))
                        {
                            folders.Remove(folders[i]);
                        }
                    }
                }

                if (filterType == FilterType.PdfForm)
                {
                    for (var i = files.Count - 1; i >= 0; i--)
                    {
                        if (files[i].Category == (int)FilterType.None && !await fileChecker.CheckExtendedPDF(files[i]))
                        {
                            files.Remove(files[i]);
                        }
                        else
                        {
                            files[i].Category = (int)FilterType.PdfForm;
                        }
                    }
                }

                entries = new List<FileEntry>(folders.Count + files.Count);
                entries.AddRange(folders);
                entries.AddRange(files);
            }

            var filesToUpdate = entries.OfType<File<T>>().ToList();
            var foldersToUpdate = entries.OfType<Folder<T>>().ToList();
            var statusTask = entryStatusManager.SetStatusAsync(filesToUpdate, WithParent(foldersToUpdate, parent, filesToUpdate.Count > 0));
            var formInfoTask = entryStatusManager.SetFormInfoAsync(filesToUpdate);

            var tagsNewTask = fileMarker.SetTagsNewAsync(parent, foldersToUpdate);
            var originsTask = SetOriginsAsync(parent, entries);

            await Task.WhenAll(statusTask, tagsNewTask, originsTask, formInfoTask);

            total = websitesTotal + await allFoldersCountTask + await allFilesCountTask;

            return (entries, total, websites);
        }
        else if (metadataFilter is { IsEmpty: false })
        {
            // a provider based folder: the metadata values are stored for the internal entries only, so nothing inside it
            // can match the filter. The listing is empty instead of being returned unfiltered (the rule FileSecurity applies
            // to the provider based rooms), and the provider is not asked at all
        }
        else
        {
            var folders = daoFactory.GetFolderDao<T>().GetFoldersAsync(parent.Id, orderBy, foldersFilterType, subjectGroup, subjectId, foldersSearchText, withSubfolders, excludeSubject);
            var files = daoFactory.GetFileDao<T>().GetFilesAsync(parent.Id, orderBy, filesFilterType, subjectGroup, subjectId, filesSearchText, fileExtension, searchInContent, withSubfolders, excludeSubject, withShared: withShared);

            var task1 = fileSecurity.FilterReadAsync(folders).ToListAsync();
            var task2 = fileSecurity.FilterReadAsync(files).ToListAsync();

            if (filterType is FilterType.None or FilterType.FoldersOnly)
            {
                var folderList = GetThirdPartyFoldersAsync(parent, searchText);
                var thirdPartyFolder = FilterEntries(folderList, filterType, subjectGroup, subjectId, searchText, searchInContent);

                var task3 = thirdPartyFolder.ToListAsync();

                foreach (var items in await Task.WhenAll(task1.AsTask(), task2.AsTask()))
                {
                    entries.AddRange(items);
                }

                entries.AddRange(await task3);
            }
            else
            {
                foreach (var items in await Task.WhenAll(task1.AsTask(), task2.AsTask()))
                {
                    entries.AddRange(items);
                }
            }
        }

        total = roomsPage?.Total ?? entries.Count;

        IEnumerable<FileEntry> data = entries;

        if (orderBy.SortedBy != SortedByType.New)
        {
            if (parent.FolderType != FolderType.Recent)
            {
                // Only the entries up to the end of the requested page are needed in order: the limit lets each
                // group be sorted in part instead of whole, which matters for a long section read page by page.
                var limit = 0 < count && Math.Max(from, 0) <= int.MaxValue - count ? Math.Max(from, 0) + count : 0;
                data = await SortEntries<T>(data, orderBy, provider != ProviderFilter.Storage, limit);
            }

            if (0 < from)
            {
                data = data.Skip(from);
            }

            if (0 < count)
            {
                data = data.Take(count);
            }

            data = data.ToList();
        }


        await fileMarker.SetTagsNewAsync(parent, data);

        //sorting after marking
        if (orderBy.SortedBy == SortedByType.New)
        {
            data = await SortEntries<T>(data, orderBy, provider != ProviderFilter.Storage);

            if (0 < from)
            {
                data = data.Skip(from);
            }

            if (0 < count)
            {
                data = data.Take(count);
            }

            data = data.ToList();
        }

        if (roomMarksOfThePagePending)
        {
            await fileSecurity.SetRoomMarksOfThePageAsync(data, parent as Folder<int>);
        }

        var internalFiles = new List<File<int>>();
        var internalFolders = new List<Folder<int>>();
        var thirdPartyFiles = new List<File<string>>();
        var thirdPartyFolders = new List<Folder<string>>();

        foreach (var item in data.Where(r => r != null))
        {
            if (item.FileEntryType == FileEntryType.File)
            {
                if (item is File<int> internalFile)
                {
                    internalFiles.Add(internalFile);
                }
                else if (item is File<string> thirdPartyFile)
                {
                    thirdPartyFiles.Add(thirdPartyFile);
                }
            }
            else
            {
                if (item is Folder<int> internalFolder)
                {
                    internalFolders.Add(internalFolder);
                }
                else if (item is Folder<string> thirdPartyFolder)
                {
                    thirdPartyFolders.Add(thirdPartyFolder);
                }
            }
        }

        if (parent.ProviderEntry)
        {
            var securityDao = daoFactory.GetSecurityDao<string>();
            var thirdPartyData = thirdPartyFiles.Select(FileEntry<string> (r) => r).Concat(thirdPartyFolders).ToList();
            var records = await securityDao.GetPureShareRecordsAsync(thirdPartyData).Where(r=> r.IsLink).ToListAsync();

            foreach (var d in thirdPartyData)
            {
                d.Shared = records.Any(r => r.EntryId == d.Id && r.EntryType == d.FileEntryType);
            }
        }

        var t1 = entryStatusManager.SetStatusAsync(internalFiles, WithParent(internalFolders, parent as Folder<int>, internalFiles.Count > 0));
        var t3 = entryStatusManager.SetStatusAsync(thirdPartyFiles, WithParent(thirdPartyFolders, parent as Folder<string>, thirdPartyFiles.Count > 0));
        var t5 = entryStatusManager.SetFormInfoAsync(internalFiles);
        var t6 = entryStatusManager.SetFormInfoAsync(thirdPartyFiles);

        await Task.WhenAll(t1, t3, t5, t6);

        return (data, total, null);

        // The page shows the favorite mark of the listed folder too. It is looked up with the marks of its subfolders
        // or of its files, which are read anyway, and not by a read of its own; a folder with neither to look up is
        // left for the caller that shows it, since not every caller does.
        static List<Folder<TId>> WithParent<TId>(List<Folder<TId>> folders, Folder<TId> listed, bool withFiles)
        {
            return folders.Count == 0 && !withFiles || listed == null ? folders : [.. folders, listed];
        }

        void CalculateTotal()
        {
            foreach (var f in entries)
            {
                if (f is IFolder fold)
                {
                    parent.FilesCount += fold.FilesCount;
                    parent.FoldersCount += fold.FoldersCount + 1;
                }
                else
                {
                    parent.FilesCount += 1;
                }
            }
        }
    }

    /// <summary>
    /// Returns the websites of the Knowledge room that a page of its listing starting at <paramref name="from"/> shows in front
    /// of its files, and how many websites match the filters. A type filter, an extension and a metadata filter select files
    /// only and leave the websites out; the search text matches their address and title, whether or not it searches the content of
    /// the files; the subject selects them by their creator as it selects files, a group by the creators among its members. The websites are counted only when the page does not show where they end: a page that holds fewer than it
    /// asked for, or none although it starts at the first, gives their number itself. A <paramref name="count"/> of 0 reads
    /// none and counts them.
    /// </summary>
    private async Task<(List<KnowledgeWebsite> Websites, int Total)> GetKnowledgeWebsitesPageAsync(int roomId, int from, int count, FilterType filterType,
        string searchText, string[] extension, bool subjectGroup, Guid subjectId, bool excludeSubject, MetadataFilter metadataFilter, OrderBy orderBy)
    {
        if (filterType is not (FilterType.None or FilterType.ByUser) || !extension.IsNullOrEmpty() || metadataFilter is { IsEmpty: false })
        {
            return ([], 0);
        }

        var tenantId = tenantManager.GetCurrentTenantId();
        Guid[] creators = subjectId == Guid.Empty
            ? null
            : subjectGroup
                ? [.. (await userManager.GetUsersByGroupAsync(subjectId)).Select(u => u.Id)]
                : [subjectId];
        var excludeCreators = excludeSubject && !subjectGroup;

        var websites = await aiProjectRoomDao.GetKnowledgeWebsitesAsync(tenantId, roomId, searchText, creators, excludeCreators, orderBy, from, count);

        var pageShowsTheEnd = count != 0 && (websites.Count > 0 ? count < 0 || websites.Count < count : from == 0);
        var total = pageShowsTheEnd
            ? from + websites.Count
            : await aiProjectRoomDao.GetKnowledgeWebsitesTotalAsync(tenantId, roomId, searchText, creators, excludeCreators);

        return (websites, total);
    }

    /// <summary>
    /// Returns the readable third-party files marked with the specified tags. Entries of the rooms with a connected third-party storage
    /// are not stored in the database, so they have to be requested from the provider separately from the internal ones.
    /// The third-party entries never carry metadata, so with a metadata filter the providers are not asked at all.
    /// </summary>
    private async Task<List<FileEntry>> GetThirdPartyFilesByTagAsync<T>(Guid userId, IEnumerable<TagType> tagType, FilterType filterType, bool subjectGroup, Guid subjectId, string searchText,
        string[] extension, bool searchInContent, bool excludeSubject, Location? location, int trashId, List<FolderType> folderType, OrderBy orderBy, MetadataFilter metadataFilter)
    {
        if (typeof(T) == typeof(string) || metadataFilter is { IsEmpty: false } || !await filesSettingsHelper.GetEnableThirdParty())
        {
            return [];
        }

        var files = daoFactory.GetFileDao<string>()
            .GetFilesByTagAsync(userId, tagType, filterType, subjectGroup, subjectId, searchText, extension, searchInContent, excludeSubject, location, trashId, folderType, orderBy, 0, -1);

        return await fileSecurity.CanReadAsync(files).Where(r => r.Item2).Select(t => (FileEntry)t.Item1).ToListAsync();
    }

    /// <summary>
    /// Returns the readable third-party folders marked with the specified tags; none with a metadata filter, see <see cref="GetThirdPartyFilesByTagAsync{T}"/>.
    /// </summary>
    private async Task<List<FileEntry>> GetThirdPartyFoldersByTagAsync<T>(Guid userId, IEnumerable<TagType> tagType, FilterType filterType, bool subjectGroup, Guid subjectId, string searchText,
        bool excludeSubject, Location? location, int trashId, List<FolderType> folderType, OrderBy orderBy, MetadataFilter metadataFilter)
    {
        if (typeof(T) == typeof(string) || metadataFilter is { IsEmpty: false } || !await filesSettingsHelper.GetEnableThirdParty())
        {
            return [];
        }

        var folders = daoFactory.GetFolderDao<string>()
            .GetFoldersByTagAsync(userId, tagType, filterType, subjectGroup, subjectId, searchText, excludeSubject, location, trashId, folderType, orderBy, 0, -1);

        return await fileSecurity.CanReadAsync(folders).Where(r => r.Item2).Select(t => (FileEntry)t.Item1).ToListAsync();
    }

    /// <summary>
    /// Sets the status of the entries of a virtual folder, which holds the internal and the third-party entries at the same time,
    /// and reads what the responses of its forms and spreadsheets ask for, as the listing of a folder does.
    /// </summary>
    private async Task SetStatusAsync(List<FileEntry> entries)
    {
        List<File<int>> internalFiles = [.. entries.OfType<File<int>>()];
        List<File<string>> thirdPartyFiles = [.. entries.OfType<File<string>>()];

        await Task.WhenAll(
            entryStatusManager.SetStatusAsync<int>(internalFiles, [.. entries.OfType<Folder<int>>()]),
            entryStatusManager.SetStatusAsync<string>(thirdPartyFiles, [.. entries.OfType<Folder<string>>()]),
            entryStatusManager.SetFormInfoAsync(internalFiles),
            entryStatusManager.SetFormInfoAsync(thirdPartyFiles));
    }

    private static IEnumerable<FileEntry> Paginate(IEnumerable<FileEntry> entries, int from, int count)
    {
        if (from > 0)
        {
            entries = entries.Skip(from);
        }

        return count > 0 ? entries.Take(count) : entries;
    }

    public async IAsyncEnumerable<FileEntry<T>> GetTemplatesAsync<T>(IFolderDao<T> folderDao, IFileDao<T> fileDao, FilterType filter, bool subjectGroup, Guid subjectId, string searchText,
        string[] extension, bool searchInContent)
    {
        var tagDao = daoFactory.GetTagDao<T>();
        var tags = tagDao.GetTagsAsync(authContext.CurrentAccount.ID, default, TagType.Template);

        var fileIds = await tags.Where(tag => tag.EntryType == FileEntryType.File).Select(tag => (T)Convert.ChangeType(tag.EntryId, typeof(T))).ToArrayAsync();

        var filesAsync = fileDao.GetFilesFilteredAsync(fileIds, [], filter, subjectGroup, subjectId, searchText, extension, searchInContent);
        var files = fileSecurity.FilterReadAsync(filesAsync.Where(file => file.RootFolderType != FolderType.TRASH));

        await foreach (var file in files)
        {
            await CheckEntryAsync(folderDao, file);
            yield return file;
        }
    }

    public async IAsyncEnumerable<Folder<string>> GetThirdPartyFoldersAsync<T>(Folder<T> parent, string searchText = null)
    {
        if ((parent.Id.Equals(await globalFolderHelper.FolderMyAsync) || parent.Id.Equals(await globalFolderHelper.FolderCommonAsync))
            && thirdPartyConfiguration.SupportInclusion(daoFactory)
            && await filesSettingsHelper.GetEnableThirdParty())
        {
            var providerDao = daoFactory.ProviderDao;
            if (providerDao == null)
            {
                yield break;
            }

            var providers = providerDao.GetProvidersInfoAsync(parent.RootFolderType, searchText);
            var securityDao = daoFactory.GetSecurityDao<string>();

            await foreach (var e in providers)
            {
                var fake = GetFakeThirdpartyFolder(e, parent.Id.ToString());
                if (await fileSecurity.CanReadAsync(fake))
                {
                    var pureShareRecords = securityDao.GetPureShareRecordsAsync(fake);
                    var isShared = await pureShareRecords
                    //.Where(x => x.Owner == SecurityContext.CurrentAccount.ID)
                    .Where(x => fake.Id.Equals(x.EntryId))
                    .AnyAsync();

                    if (isShared)
                    {
                        fake.Shared = true;
                    }

                    yield return fake;
                }
            }
        }
    }



    public IAsyncEnumerable<FileEntry<T>> FilterEntries<T>(IAsyncEnumerable<FileEntry<T>> entries, FilterType filter, bool subjectGroup, Guid subjectId, string searchText, bool searchInContent)
    {
        if (entries == null)
        {
            return null;
        }

        if (subjectId != Guid.Empty)
        {
            entries = entries.Where(async (f, _) =>
                                    subjectGroup
                                        ? (await userManager.GetUsersByGroupAsync(subjectId)).Any(s => s.Id == f.CreateBy)
                                        : f.CreateBy == subjectId
                );
        }

        Func<FileEntry<T>, bool> where = null;

        switch (filter)
        {
            case FilterType.SpreadsheetsOnly:
            case FilterType.PresentationsOnly:
            case FilterType.ImagesOnly:
            case FilterType.DocumentsOnly:
            case FilterType.ArchiveOnly:
            case FilterType.FilesOnly:
            case FilterType.MediaOnly:
            case FilterType.DiagramsOnly:
            case FilterType.Pdf:
            case FilterType.PdfForm:
                where = f => f.FileEntryType == FileEntryType.File && (((File<T>)f).FilterType == filter || filter == FilterType.FilesOnly);
                break;
            case FilterType.FoldersOnly:
                where = f => f.FileEntryType == FileEntryType.Folder;
                break;
            case FilterType.ByExtension:
                var filterExt = (searchText ?? string.Empty).ToLower().Trim();
                where = f => !string.IsNullOrEmpty(filterExt) && f.FileEntryType == FileEntryType.File && FileUtility.GetFileExtension(f.Title).Equals(filterExt);
                break;
        }

        if (where != null)
        {
            entries = entries.Where(where);
        }

        searchText = (searchText ?? string.Empty).ToLower().Trim();

        if ((!searchInContent || filter == FilterType.ByExtension) && !string.IsNullOrEmpty(searchText))
        {
            entries = entries.Where(f => f.Title.Contains(searchText, StringComparison.InvariantCultureIgnoreCase));
        }

        return entries;
    }

    // limit: when above 0, the caller reads no more than this number of entries from the start of the result, and
    // each sorted group then holds only its first entries up to that number.
    public async Task<IEnumerable<FileEntry>> SortEntries<T>(IEnumerable<FileEntry> entries, OrderBy orderBy, bool pinOnTop = true, int limit = 0)
    {
        if (entries == null || !entries.Any())
        {
            return entries;
        }

        orderBy ??= await filesSettingsHelper.GetDefaultOrder();

        var c = orderBy.IsAsc ? 1 : -1;
        Comparison<FileEntry> sorter = orderBy.SortedBy switch
        {
            SortedByType.Type => (x, y) =>
            {
                var cmp = 0;
                if (x.FileEntryType == FileEntryType.File && y.FileEntryType == FileEntryType.File)
                {
                    cmp = c * FileUtility.GetFileExtension(x.Title).CompareTo(FileUtility.GetFileExtension(y.Title));
                }

                return cmp == 0 ? x.Title.EnumerableComparer(y.Title) : cmp;
            }
            ,
            SortedByType.RoomType => (x, y) =>
            {
                var cmp = 0;

                if (x is IFolder { IsRoom: true } x1 && y is IFolder { IsRoom: true } x2)
                {
                    cmp = c * Enum.GetName(x1.FolderType).EnumerableComparer(Enum.GetName(x2.FolderType));
                }

                return cmp == 0 ? x.Title.EnumerableComparer(y.Title) : cmp;
            }
            ,
            SortedByType.Tags => (x, y) =>
            {
                var cmp = 0;

                if (x is IFolder { IsRoom: true } x1 && y is IFolder { IsRoom: true } x2)
                {
                    cmp = c * x1.Tags.Count().CompareTo(x2.Tags.Count());
                }

                return cmp == 0 ? x.Title.EnumerableComparer(y.Title) : cmp;
            }
            ,
            SortedByType.Author => (x, y) =>
            {
                var cmp = c * string.Compare(x.CreateByString, y.CreateByString);

                return cmp == 0 ? x.Title.EnumerableComparer(y.Title) : cmp;
            }
            ,
            SortedByType.UsedSpace => (x, y) =>
            {
                var cmp = 0;
                if (x is Folder<T> { IsRoom: true, ProviderEntry: false } x1 &&
                    y is Folder<T> { IsRoom: true, ProviderEntry: false } y1)
                {
                    cmp = c * SortedCounter(x1).CompareTo(SortedCounter(y1));
                }

                return cmp == 0 ? x.Title.EnumerableComparer(y.Title) : cmp;
            }
            ,
            SortedByType.Size => (x, y) =>
            {
                var cmp = 0;
                if (x.FileEntryType == FileEntryType.File && y.FileEntryType == FileEntryType.File)
                {
                    cmp = c * GetContentLength(x).CompareTo(GetContentLength(y));
                }

                return cmp == 0 ? x.Title.EnumerableComparer(y.Title) : cmp;
            }
            ,
            SortedByType.LastOpened => (x, y) =>
            {
                var cmp = c * Nullable.Compare(GetLastOpened(x), GetLastOpened(y));

                return cmp == 0 ? x.Title.EnumerableComparer(y.Title) : cmp;
            }
            ,
            SortedByType.AZ => (x, y) => c * x.Title.EnumerableComparer(y.Title),
            SortedByType.DateAndTime => (x, y) =>
            {
                var cmp = c * DateTime.Compare(x.ModifiedOn, y.ModifiedOn);

                return cmp == 0 ? x.Title.EnumerableComparer(y.Title) : cmp;
            }
            ,
            SortedByType.DateAndTimeCreation => (x, y) =>
            {
                var cmp = c * DateTime.Compare(x.CreateOn, y.CreateOn);

                return cmp == 0 ? x.Title.EnumerableComparer(y.Title) : cmp;
            }
            ,
            SortedByType.New => (x, y) =>
            {
                var isNewSortResult = x.IsNew.CompareTo(y.IsNew);

                return c * (isNewSortResult == 0 ? DateTime.Compare(x.ModifiedOn, y.ModifiedOn) : isNewSortResult);
            }
            ,
            SortedByType.Room => (x, y) =>
            {
                var x1 = x.OriginRoomTitle;
                var x2 = y.OriginRoomTitle;

                if (x1 == null && x2 == null)
                {
                    return 0;
                }

                if (x1 == null)
                {
                    return c * 1;
                }

                if (x2 == null)
                {
                    return c * -1;
                }

                return c * x1.EnumerableComparer(x2);
            }
            ,
            _ => (x, y) => c * x.Title.EnumerableComparer(y.Title)
        };

        // The DAOs return rows in unspecified order, so a comparer that rates two entries equal
        // (e.g. titles differing only by case) would let the database decide the page boundary
        // and repeated paged reads could return different slices. Ids give a total order.
        var baseSorter = sorter;
        sorter = (x, y) =>
        {
            var cmp = baseSorter(x, y);
            return cmp != 0 ? cmp : string.CompareOrdinal(GetEntryIdKey(x), GetEntryIdKey(y));
        };

        var comparer = Comparer<FileEntry>.Create(sorter);

        if (orderBy.SortedBy != SortedByType.New)
        {
            var rooms = entries.Where(r => r.FileEntryType == FileEntryType.Folder && ((IFolder)r).IsRoom);

            if (pinOnTop)
            {
                var pinnedRooms = rooms.Where(r => ((IFolder)r).Pinned);
                var thirdpartyRooms = rooms.Where(r => r.ProviderEntry);

                if (orderBy.SortedBy == SortedByType.UsedSpace)
                {
                    rooms = rooms.Except(thirdpartyRooms).Except(pinnedRooms);
                }
                else
                {
                    rooms = rooms.Except(pinnedRooms);
                }

                var folders = orderBy.SortedBy == SortedByType.UsedSpace ?
                    entries.Where(r => r.FileEntryType == FileEntryType.Folder).Except(pinnedRooms).Except(thirdpartyRooms).Except(rooms) :
                    entries.Where(r => r.FileEntryType == FileEntryType.Folder).Except(pinnedRooms).Except(rooms);
                var files = entries.Where(r => r.FileEntryType == FileEntryType.File);
                pinnedRooms = OrderedPrefix(pinnedRooms, comparer, limit);
                rooms = OrderedPrefix(rooms, comparer, limit);
                folders = OrderedPrefix(folders, comparer, limit);
                files = OrderedPrefix(files, comparer, limit);

                if (orderBy.SortedBy == SortedByType.UsedSpace)
                {
                    return pinnedRooms.Concat(thirdpartyRooms).Concat(rooms).Concat(folders).Concat(files);
                }
                return pinnedRooms.Concat(rooms).Concat(folders).Concat(files);
            }
            else
            {
                var folders = entries.Where(r => r.FileEntryType == FileEntryType.Folder).Except(rooms);
                var files = entries.Where(r => r.FileEntryType == FileEntryType.File);

                rooms = OrderedPrefix(rooms, comparer, limit);
                folders = OrderedPrefix(folders, comparer, limit);
                files = OrderedPrefix(files, comparer, limit);

                return rooms.Concat(folders).Concat(files);
            }
        }

        return entries.OrderBy(r => r, comparer);
    }

    /// <summary>
    /// The entries in the comparer's order, all of them or, with a limit above 0, the first <paramref name="limit"/>.
    /// Take directly on the ordered sequence lets LINQ select the prefix without sorting the rest. The prefix is the
    /// one a full sort starts with, also where the comparer rates entries equal: the ordering is stable in both.
    /// </summary>
    internal static IEnumerable<FileEntry> OrderedPrefix(IEnumerable<FileEntry> entries, IComparer<FileEntry> comparer, int limit)
    {
        var ordered = entries.OrderBy(r => r, comparer);

        return limit > 0 ? ordered.Take(limit) : ordered;
    }

    private static string GetEntryIdKey(FileEntry entry)
    {
        return entry switch
        {
            FileEntry<int> internalEntry => internalEntry.Id.ToString(CultureInfo.InvariantCulture),
            FileEntry<string> thirdPartyEntry => thirdPartyEntry.Id,
            _ => entry.Title
        };
    }

    private static long SortedCounter<T>(Folder<T> room)
    {
        return room.FolderType == FolderType.AiProjectRoom ? 0 : room.Counter;
    }

    private static long GetContentLength(FileEntry entry)
    {
        return entry switch
        {
            File<int> internalFile => internalFile.ContentLength,
            File<string> thirdPartyFile => thirdPartyFile.ContentLength,
            _ => 0
        };
    }

    private static DateTime? GetLastOpened(FileEntry entry)
    {
        return entry switch
        {
            File<int> internalFile => internalFile.LastOpened,
            File<string> thirdPartyFile => thirdPartyFile.LastOpened,
            _ => null
        };
    }

    public Folder<string> GetFakeThirdpartyFolder(IProviderInfo providerInfo, string parentFolderId = null)
    {
        //Fake folder. Don't send request to third party
        var folder = serviceProvider.GetService<Folder<string>>();

        folder.ParentId = parentFolderId;

        folder.Id = providerInfo.RootFolderId;
        folder.CreateBy = providerInfo.Owner;
        folder.CreateOn = providerInfo.CreateOn;
        folder.FolderType = FolderType.DEFAULT;
        folder.ModifiedBy = providerInfo.Owner;
        folder.ModifiedOn = providerInfo.CreateOn;
        folder.ProviderId = providerInfo.ProviderId;
        folder.ProviderKey = providerInfo.ProviderKey;
        folder.RootCreateBy = providerInfo.Owner;
        folder.RootId = providerInfo.RootFolderId;
        folder.RootFolderType = providerInfo.RootFolderType;
        folder.Shareable = false;
        folder.Title = providerInfo.CustomerTitle;
        folder.FilesCount = 0;
        folder.FoldersCount = 0;

        return folder;
    }

    private async Task CheckEntryAsync<T>(IFolderDao<T> folderDao, FileEntry<T> entry)
    {
        if (entry.RootFolderType == FolderType.USER
            && entry.RootCreateBy != authContext.CurrentAccount.ID)
        {
            var folderId = entry.ParentId;
            var folder = await folderDao.GetFolderAsync(folderId);
            if (!await fileSecurity.CanReadAsync(folder))
            {
                entry.FolderIdDisplay = await globalFolderHelper.GetFolderShareAsync<T>();
            }
        }
    }

    public async Task<(File<T> file, Folder<T> folderIfNew)> GetFillFormDraftAsync<T>(File<T> sourceFile, T folderId)
    {
        if (sourceFile == null)
        {
            return (null, null);
        }

        Folder<T> folderIfNew = null;
        File<T> linkedFile = null;
        var fileDao = daoFactory.GetFileDao<T>();
        var sourceFileDao = daoFactory.GetFileDao<T>();
        var linkDao = daoFactory.GetLinkDao<T>();

        await using (await distributedLockProvider.TryAcquireFairLockAsync(sourceFile.Id + "_draft"))
        {
            var linkedId = await linkDao.GetLinkedAsync(sourceFile.Id);

            if (!Equals(linkedId, default(T)))
            {
                linkedFile = await fileDao.GetFileAsync(linkedId);
                if (linkedFile == null
                    || !await fileSecurity.CanFillFormsAsync(linkedFile)
                    || await lockerManager.FileLockedForMeAsync(linkedFile.Id)
                    || linkedFile.RootFolderType == FolderType.TRASH)
                {
                    await linkDao.DeleteLinkAsync(sourceFile.Id);
                    linkedFile = null;
                }
            }

            if (linkedFile == null)
            {
                var folderDao = daoFactory.GetFolderDao<T>();
                folderIfNew = await folderDao.GetFolderAsync(folderId);
                if (folderIfNew == null)
                {
                    throw new Exception(FilesCommonResource.ErrorMessage_FolderNotFound);
                }

                if (!await fileSecurity.CanFillFormsAsync(folderIfNew))
                {
                    throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_Create);
                }

                var sourceTitle = Path.GetFileNameWithoutExtension(sourceFile.Title);

                linkedFile = serviceProvider.GetService<File<T>>();

                T inProcessFormFolderId;
                T readyFormFolderId;

                var inProcessFormFolder = await folderDao.GetFoldersAsync(folderId, FolderType.InProcessFormFolder).FirstOrDefaultAsync();
                var readyFormFolder = await folderDao.GetFoldersAsync(folderId, FolderType.ReadyFormFolder).FirstOrDefaultAsync();
                if (inProcessFormFolder == null && readyFormFolder == null)
                {
                    (readyFormFolderId, inProcessFormFolderId) = await InitSystemFormFillingFolders(folderId, folderDao, sourceFile.CreateBy);
                    var systemFormFillingFolders = new List<Folder<T>>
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
                else
                {
                    readyFormFolderId = readyFormFolder.Id;
                    inProcessFormFolderId = inProcessFormFolder.Id;
                }
                var properties = await fileDao.GetProperties(sourceFile.Id);
                var user = await userManager.GetUsersAsync(securityContext.CurrentAccount.ID);
                var title = $"{user.FirstName} {user.LastName} - {sourceFile.Title}";

                var resultFolder = await folderDao.GetFolderAsync(properties.FormFilling.ToFolderId);

                if (Equals(properties.FormFilling.ResultsFolderId, default(T)))
                {
                    var initFormFillingProperties = await InitFormFillingProperties(folderIfNew.Id, sourceTitle, sourceFile.Id, sourceFile.Version, inProcessFormFolderId, readyFormFolderId, folderIfNew.CreateBy, properties, fileDao, folderDao, false);
                    linkedFile.ParentId = initFormFillingProperties.FormFilling.ToFolderId;
                }
                else if (resultFolder is not { FolderType: FolderType.FormFillingFolderInProgress })
                {
                    properties.FormFilling.ToFolderId = await CreateFormFillingFolder(sourceTitle, inProcessFormFolderId, FolderType.FormFillingFolderInProgress, folderIfNew.CreateBy, folderDao);
                    linkedFile.ParentId = properties.FormFilling.ToFolderId;
                    await formFillingReportCreator.SaveFormPropertiesAsync(sourceFile.Id, properties);
                }
                else
                {
                    linkedFile.ParentId = properties.FormFilling.ToFolderId;
                }
                linkedFile.Category = (int)FilterType.PdfForm;

                var fileState = await fileHelper.GetFileState(sourceFile);

                sourceFile.SetFileState(fileState);

                linkedFile.Title = Global.ReplaceInvalidCharsAndTruncate(title);
                linkedFile.FileStatus = sourceFile.FileStatus;
                linkedFile.EditingBy = sourceFile.EditingBy;
                linkedFile.ConvertedType = sourceFile.ConvertedType;
                linkedFile.Comment = FilesCommonResource.CommentCreateFillFormDraft;
                linkedFile.Encrypted = sourceFile.Encrypted;

                await using (var stream = await sourceFileDao.GetFileStreamAsync(sourceFile))
                {
                    linkedFile.ContentLength = stream.CanSeek ? stream.Length : sourceFile.ContentLength;
                    linkedFile = await fileDao.SaveFileAsync(linkedFile, stream);
                }

                if (folderIfNew.FolderType == FolderType.FillingFormsRoom)
                {
                    var prop = await fileDao.GetProperties(sourceFile.Id);
                    await fileDao.SaveProperties(linkedFile.Id, prop);
                }

                var aces = await fileSharing.GetSharedInfoAsync(folderIfNew);
                var users = aces.Where(ace => ace is not { Access: FileShare.FillForms }).Select(ace => ace.Id).ToList();

                await fileMarker.MarkAsNewAsync(linkedFile, users.Where(x => x != authContext.CurrentAccount.ID).ToList());
                await socketManager.CreateFileAsync(linkedFile, users);

                if (!securityContext.CurrentAccount.ID.Equals(ASC.Core.Configuration.Constants.Guest.ID))
                {
                    await linkDao.AddLinkAsync(sourceFile.Id, linkedFile.Id);
                }

                await socketManager.UpdateFileAsync(sourceFile);
            }
        }

        return (linkedFile, folderIfNew);
    }

    public async Task<bool> LinkedForMeAsync<T>(File<T> file)
    {
        if (file == null || !fileUtility.CanWebRestrictedEditing(file.Title))
        {
            return false;
        }

        var linkDao = daoFactory.GetLinkDao<T>();
        var sourceId = await linkDao.GetSourceAsync(file.Id);

        return !Equals(sourceId, default(T));
    }

    public async Task<bool> CheckFillFormDraftAsync<T>(File<T> linkedFile)
    {
        if (linkedFile == null)
        {
            return false;
        }

        var linkDao = daoFactory.GetLinkDao<T>();
        var sourceId = await linkDao.GetSourceAsync(linkedFile.Id);
        if (Equals(sourceId, default(T)))
        {
            return false;
        }

        var fileDao = daoFactory.GetFileDao<T>();
        var sourceFile = await fileDao.GetFileAsync(sourceId);
        if (sourceFile == null
            || !await fileSecurity.CanFillFormsAsync(sourceFile)
            || sourceFile.Access != FileShare.FillForms)
        {
            await linkDao.DeleteLinkAsync(sourceId);

            return false;
        }

        var draftProperties = await fileDao.GetProperties(linkedFile.Id);
        if (draftProperties?.FormFilling != null
            && draftProperties.FormFilling.OriginalFormVersion != 0
            && draftProperties.FormFilling.OriginalFormVersion != sourceFile.Version)
        {
            await linkDao.DeleteLinkAsync(sourceId);

            return false;
        }

        return true;

    }

    /// <summary>
    /// Deletes a fill-form draft for good, once its form has been submitted or the draft is no longer wanted, together
    /// with its editing session, its properties and its share of the folder size.
    /// </summary>
    public async Task DeleteFillFormDraftAsync<T>(File<T> draft)
    {
        var fileDao = daoFactory.GetFileDao<T>();
        var folderDao = daoFactory.GetFolderDao<T>();

        await fileTracker.RemoveAsync(draft.Id);
        await socketManager.StopEditAsync(draft.Id);
        await fileDao.SaveProperties(draft.Id, null);
        await socketManager.DeleteFileAsync(draft);
        await folderDao.ChangeTreeFolderSizeAsync(draft.ParentId, -1 * draft.ContentLength);
        await fileDao.DeleteFileAsync(draft.Id, ASC.Core.Configuration.Constants.CoreSystem.ID);
    }

    public async Task<File<T>> SaveEditingAsync<T>(T fileId, string fileExtension, string downloadUri, Stream stream, string comment = null, bool checkRight = true,
        bool encrypted = false, ForcesaveType? forceSave = null, bool keepLink = false, string formsDataUrl = null, string fillingSessionId = null,
        FormSubmissionClaim submissionClaim = null, bool failOnRefusedConnection = false)
    {
        var newExtension = string.IsNullOrEmpty(fileExtension)
                          ? FileUtility.GetFileExtension(downloadUri)
                          : fileExtension;

        if (!string.IsNullOrEmpty(newExtension))
        {
            newExtension = "." + newExtension.Trim('.');
        }

        var fileDao = daoFactory.GetFileDao<T>();
        var file = await fileDao.GetFileAsync(fileId);

        if (file == null)
        {
            throw new FileNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        if (checkRight && !await fileSecurity.CanEditAsync(file))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_EditFile);
        }

        if (checkRight && await lockerManager.FileLockedForMeAsync(file.Id))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_LockedFile);
        }

        if (checkRight && forceSave is null or ForcesaveType.None && await fileTracker.IsEditingAsync(file.Id))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_UpdateEditingFile);
        }

        if (file.RootFolderType == FolderType.TRASH)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_ViewTrashItem);
        }

        // Whatever comes here for end-to-end encrypted content is ciphertext; saved without the flag it would turn into an open file.
        if (!encrypted && (file.Encrypted || await DocSpaceHelper.LocatedInPrivateRoomAsync(file, daoFactory.GetCacheFolderDao<T>())))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_EditFile);
        }

        var currentExt = file.ConvertedExtension;
        if (string.IsNullOrEmpty(newExtension))
        {
            newExtension = FileUtility.GetFileExtension(file.Title);
        }

        var replaceVersion = false;
        if (file.Forcesave != ForcesaveType.None)
        {
            if (file.Forcesave == ForcesaveType.User && filesSettingsHelper.GetStoreForcesave() || encrypted)
            {
                file.Version++;
            }
            else
            {
                replaceVersion = true;
            }
        }
        else
        {
            if (file.Version != 1 || string.IsNullOrEmpty(currentExt))
            {
                file.VersionGroup++;
            }
            else
            {
                var storeTemplate = await globalStore.GetStoreTemplateAsync();

                var fileExt = currentExt != fileUtility.MasterFormExtension
                    ? fileUtility.GetInternalExtension(file.Title)
                    : currentExt;

                var path = await globalStore.GetNewDocTemplatePath(storeTemplate, fileExt, CultureInfo.CurrentCulture);

                //todo: think about the criteria for saving after creation
                if (!await storeTemplate.IsFileAsync(path) || file.ContentLength != await storeTemplate.GetFileSizeAsync("", path))
                {
                    file.VersionGroup++;
                }
            }
            file.Version++;

            if (file.VersionGroup == 1)
            {
                file.VersionGroup++;
            }
        }
        file.Forcesave = forceSave ?? ForcesaveType.None;

        if (string.IsNullOrEmpty(comment))
        {
            comment = FilesCommonResource.CommentEdit;
        }

        file.Encrypted = encrypted;

        file.ConvertedType = FileUtility.GetFileExtension(file.Title) != newExtension ? newExtension : null;
        file.ThumbnailStatus = encrypted ? Thumbnail.NotRequired : Thumbnail.Waiting;

        if (file.ProviderEntry && !newExtension.Equals(currentExt))
        {
            var extsConvertibleAsync = await fileUtility.GetExtsConvertibleAsync();
            if (extsConvertibleAsync.TryGetValue(newExtension, out var value) && value.Contains(currentExt))
            {
                if (stream != null)
                {
                    downloadUri = await pathProvider.GetTempUrlAsync(stream, newExtension);
                    downloadUri = documentServiceConnector.ReplaceCommunityAddress(downloadUri);
                }

                var key = DocumentServiceConnector.GenerateRevisionId(downloadUri);

                var resultTuple = await documentServiceConnector.GetConvertedUriAsync(downloadUri, newExtension, currentExt, key, null, CultureInfo.CurrentUICulture.Name, null, null, null, false, false);
                downloadUri = resultTuple.ConvertedDocumentUri;

                stream = null;
            }
            else
            {
                file.Id = default;
                file.Title = FileUtility.ReplaceFileExtension(file.Title, newExtension);
            }

            file.ConvertedType = null;
        }


        // a temporary file, not the memory: a saved version is as large as the document, and several are saved at once
        await using (var tmpStream = tempStream.Create())
        {
            if (stream != null)
            {
                await stream.CopyToAsync(tmpStream);
            }
            else
            {
                // The content is fetched from an address: the converted copy of a third-party file or the editor's
                // saved revision, which the document service gives, or the address the caller of restoreversion names.
                // These failures were plain exceptions, each a 500. An address that is not an http or https one is the
                // caller's input (400): another scheme (ftp:, file:) made SendAsync throw a NotSupportedException, a 415.
                // An address that does not answer, or answers with an error, is a failure of the server behind it, a
                // 502 as in DocumentServiceConnector.GetConvertedFileAsync.
                if (!Uri.TryCreate(downloadUri, UriKind.Absolute, out var downloadAddress)
                    || (downloadAddress.Scheme != Uri.UriSchemeHttp && downloadAddress.Scheme != Uri.UriSchemeHttps))
                {
                    throw new ArgumentException(FilesCommonResource.ErrorMessage_BadRequest);
                }

                using var request = new HttpRequestMessage
                {
                    RequestUri = downloadAddress
                };

                request.Options.Set(DocumentServiceHttpClientSettings.FailOnRefusedConnectionKey, failOnRefusedConnection);

                var httpClient = clientFactory.CreateClient(nameof(DocumentService));
                HttpResponseMessage sent;

                try
                {
                    sent = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
                {
                    // No token is passed, so a cancelled send is the client's timeout, not the caller giving up.
                    // The message of the failure names the address the content was fetched from: it stays inside.
                    throw new CustomHttpException(HttpStatusCode.BadGateway, FilesCommonResource.ErrorMessage_DocServiceException, e);
                }

                using var response = sent;

                if (!response.IsSuccessStatusCode)
                {
                    throw new CustomHttpException(HttpStatusCode.BadGateway, $"{FilesCommonResource.ErrorMessage_DocServiceException} {response.StatusCode}");
                }

                // a body that breaks off is a failure of the same server; a failure of the temporary stream is not
                await using var editedFileStream = await ResponseStream.FromUpstreamMessageAsync(response,
                    e => new CustomHttpException(HttpStatusCode.BadGateway, FilesCommonResource.ErrorMessage_DocServiceException, e));
                await editedFileStream.CopyToAsync(tmpStream);
            }
            tmpStream.Position = 0;
            if (file.Forcesave == ForcesaveType.UserSubmit)
            {
                var folderDao = daoFactory.GetFolderDao<T>();

                var (roomId, _, _) = await folderDao.GetParentRoomInfoFromFileEntryAsync(file);

                var rootFolder = int.TryParse(roomId?.ToString(), out var curRoomId) && curRoomId != -1 ?
                    (await folderDao.GetFolderAsync((T)Convert.ChangeType(roomId, typeof(T)))).NotFoundIfNull() :
                    await documentServiceHelper.GetRootFolderAsync(file);

                switch (rootFolder.FolderType)
                {
                    case FolderType.FillingFormsRoom:
                        return await SubmitFillingRoomFormAsync(file, rootFolder, fillingSessionId, formsDataUrl, tmpStream, comment, fileDao, folderDao);
                    case FolderType.VirtualDataRoom:
                        return await SubmitVDRFormAsync(rootFolder, file, fileDao, tmpStream, submissionClaim);
                }
            }

            if (file.IsPdf && file.IsCompletedForm && file.Forcesave != ForcesaveType.None)
            {
                await fileDao.UpdateCategoryAsync(file.Id, file.Version, (int)FilterType.PdfForm);
                return file;
            }

            file.ContentLength = tmpStream.Length;
            file.Comment = string.IsNullOrEmpty(comment) ? null : comment;

            // editor saves may overshoot the portal (tariff) quota within a grace so assembled edits are not
            // lost; opt in only for this write - uploads/conversions/copies keep the strict limit
            if (replaceVersion)
            {
                file = await fileDao.ReplaceFileVersionAsync(file, tmpStream, allowQuotaGrace: true);
            }
            else
            {
                file = await fileDao.SaveFileAsync(file, tmpStream, allowQuotaGrace: true);
            }
            if (!keepLink
               || (!file.ProviderEntry && file.CreateBy != authContext.CurrentAccount.ID)
               || !await LinkedForMeAsync(file))
            {
                var linkDao = daoFactory.GetLinkDao<T>();
                await linkDao.DeleteAllLinkAsync(file.Id);
            }
        }

        await fileMarker.MarkAsNewAsync(file);
        await fileMarker.RemoveMarkAsNewAsync(file);

        // The file is saved already: a failure here must not fail the save the document server reported.
        if (file.IsPdf)
        {
            await OnFormVersionChangedAsync(file);
        }

        return file;
    }

    // After the save or the restore has taken effect: a busy lock must not fail a version already written, so a passing
    // fault is tried once more and a failure is only logged. Left undone, the drafts of the earlier version stay linked
    // and the fillers are not told the form changed; new drafts still take the version of the file itself.
    private async Task OnFormVersionChangedAsync<T>(File<T> file)
    {
        // Only the save of the properties is tried again: it waits for one lock, and what follows waits for its own.
        EntryProperties<T> properties = null;
        try
        {
            await FormFillingReportCreator.RetryTransientAsync(async () => properties = await SaveFormVersionAsync(file),
                FormFillingReportCreator.VersionStateSaveAttempts, FormFillingReportCreator.VersionStateSaveDelay);
        }
        catch (Exception e)
        {
            logger.ErrorFormVersionStateNotUpdated(e, file.Id.ToString(), file.Version);
            return;
        }

        // Also for a save that overwrites the version.
        if (file is File<int> form && properties is EntryProperties<int> formProperties)
        {
            await formFillingReportCreator.MarkEditorRenamesSavedAsync(form, formProperties.FormFilling);

            // Without the check the first submission of the version decides its table.
            try
            {
                await formFillingReportCreator.RequestVersionCheckAsync(form, formProperties.FormFilling);
            }
            catch (Exception e)
            {
                logger.WarnFormVersionCheckNotRequested(e, file.Id.ToString(), file.Version);
            }
        }
    }

    // The properties of the original form with the saved version recorded; null for a file that is not one.
    private async Task<EntryProperties<T>> SaveFormVersionAsync<T>(File<T> file)
    {
        var properties = await daoFactory.GetFileDao<T>().GetProperties(file.Id);
        if (properties?.FormFilling == null || !Equals(properties.FormFilling.OriginalFormId, file.Id))
        {
            return null;
        }

        if (properties.FormFilling.OriginalFormVersion != 0 && properties.FormFilling.OriginalFormVersion != file.Version)
        {
            await daoFactory.GetLinkDao<T>().DeleteAllLinkAsync(file.Id);
            properties.FormFilling.OriginalFormVersion = file.Version;
            properties.FormFilling.IsVersionChanged = true;
            await formFillingReportCreator.SaveFormPropertiesAsync(file.Id, properties);
        }

        return properties;
    }

    public async Task<File<T>> TrackEditingAsync<T>(T fileId, Guid tabId, Guid userId, Tenant tenant, bool editingAlone = false, string fillingSessionId = null)
    {
        var token = externalShare.GetKey();

        var file = await daoFactory.GetFileDao<T>().GetFileStableAsync(fileId);
        if (file == null)
        {
            throw new FileNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        var docKey = await documentServiceHelper.GetDocKeyAsync(file);

        bool checkRight;
        if ((await fileTracker.GetEditingByAsync(fileId)).Contains(userId))
        {
            checkRight = await fileTracker.ProlongEditingAsync(fileId, tabId, userId, tenant, commonLinkUtility.ServerRootPath, docKey, editingAlone, token, fillingSessionId);
            if (!checkRight)
            {
                return null;
            }
        }

        if (!await CanEditAsync(userId, file))
        {
            if (!securityContext.CurrentAccount.IsAuthenticated)
            {
                throw new AuthenticationException();
            }

            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_EditFile);
        }

        if (await lockerManager.FileLockedForMeAsync(file.Id, userId))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_LockedFile);
        }

        // CanEditAsync above already refuses a file in Trash, which allows only reading, deleting and moving; the check
        // stays as a guard, and throws the type the other Trash checks of the module throw (403), not a 500.
        if (file.RootFolderType == FolderType.TRASH)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_ViewTrashItem);
        }

        checkRight = await fileTracker.ProlongEditingAsync(fileId, tabId, userId, tenant, commonLinkUtility.ServerRootPath, docKey, editingAlone, token, fillingSessionId);
        if (checkRight)
        {
            await fileTracker.ChangeRight(fileId, userId, false);
        }

        return file;

        async Task<bool> CanEditAsync(Guid guid, FileEntry<T> entry)
        {
            return await fileSecurity.CanEditAsync(entry, guid)
                   || await fileSecurity.CanCustomFilterEditAsync(entry, guid)
                   || await fileSecurity.CanReviewAsync(entry, guid)
                   || await fileSecurity.CanFillFormsAsync(entry, guid)
                   || await fileSecurity.CanCommentAsync(entry, guid);
        }
    }

    public async Task<File<T>> UpdateToVersionFileAsync<T>(T fileId, int version, bool checkRight = true, bool finalize = false)
    {
        var fileDao = daoFactory.GetFileDao<T>();
        if (version < 1)
        {
            throw new ArgumentNullException(nameof(version));
        }

        var file = await fileDao.GetFileAsync(fileId);

        if (file == null)
        {
            throw new FileNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        if (file.Version != version)
        {
            file = await fileDao.GetFileAsync(file.Id, Math.Min(file.Version, version));
        }
        else
        {
            if (!finalize)
            {
                throw new ArgumentException(FilesCommonResource.ErrorMessage_FileUpdateToVersion);
            }
        }

        if (file == null)
        {
            throw new FileNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        if (checkRight && !await fileSecurity.CanEditHistoryAsync(file))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_EditFile);
        }

        if (await lockerManager.FileLockedForMeAsync(file.Id))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_LockedFile);
        }

        // The refusals below were plain exceptions, each a 500. They throw what the same refusals throw elsewhere in the
        // module - SaveEditingAsync for a file being edited or in Trash, the history and owner calls of FileStorageService
        // for a third-party file and an update in progress: InvalidOperationException, a 403.
        if (checkRight && await fileTracker.IsEditingAsync(file.Id))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException_UpdateEditingFile);
        }

        if (file.RootFolderType == FolderType.TRASH)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_ViewTrashItem);
        }

        if (file.ProviderEntry)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_BadRequest);
        }

        if (file.Encrypted)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_NotSupportedFormat);
        }

        var updateMarkKey = GetUpdateMarkCacheKey(tenantManager.GetCurrentTenantId(), fileId);
        var exists = await IsUpdateMarkedAsync(hybridCache, updateMarkKey);
        if (exists)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_UpdateEditingFile);
        }

        var folderDao = daoFactory.GetFolderDao<T>();
        var currentFolder = await folderDao.GetFolderAsync(file.FolderIdDisplay);
        var (folderId, _, _) = await folderDao.GetParentRoomInfoFromFileEntryAsync(currentFolder);

        if (int.TryParse(folderId.ToString(), out var roomId))
        {
            if (roomId != -1)
            {
                var currentRoom = await folderDao.GetFolderAsync((T)Convert.ChangeType(roomId, typeof(T)));
                TenantEntityQuotaSettings quotaSettings = currentRoom.FolderType.IsAiHubRoom()
                   ? await settingsManager.LoadAsync<TenantAiAgentQuotaSettings>()
                   : await settingsManager.LoadAsync<TenantRoomQuotaSettings>();
                if (quotaSettings.EnableQuota)
                {
                    var roomQuotaLimit = currentRoom.SettingsQuota == TenantEntityQuotaSettings.DefaultQuotaValue ? quotaSettings.DefaultQuota : currentRoom.SettingsQuota;
                    if (roomQuotaLimit != TenantEntityQuotaSettings.NoQuota)
                    {
                        if (roomQuotaLimit - currentRoom.Counter < file.ContentLength)
                        {
                            throw FileSizeComment.GetRoomFreeSpaceException(roomQuotaLimit, currentRoom.FolderType is FolderType.AiProjectRoom);
                        }
                    }
                }
            }
            else
            {
                var tenantId = tenantManager.GetCurrentTenantId();
                var quotaUserSettings = await settingsManager.LoadAsync<TenantUserQuotaSettings>();
                if (quotaUserSettings.EnableQuota)
                {
                    var user = await userManager.GetUsersAsync(authContext.CurrentAccount.ID);
                    var userQuotaData = await settingsManager.LoadAsync<UserQuotaSettings>(user);

                    var userQuotaLimit = userQuotaData.UserQuota == userQuotaData.GetDefault().UserQuota ? quotaUserSettings.DefaultQuota : userQuotaData.UserQuota;

                    if (userQuotaLimit != UserQuotaSettings.NoQuota)
                    {
                        var userUsedSpace = Math.Max(0, (await quotaService.FindUserQuotaRowsAsync(tenantId, user.Id)).Where(r => !string.IsNullOrEmpty(r.Tag) && !string.Equals(r.Tag, Guid.Empty.ToString())).Sum(r => r.Counter));

                        if (userQuotaLimit - userUsedSpace < file.ContentLength)
                        {
                            throw FileSizeComment.GetUserFreeSpaceException(userQuotaLimit);
                        }
                    }
                }
            }
        }



        await MarkUpdateAsync(hybridCache, updateMarkKey);

        try
        {
            var currFile = await fileDao.GetFileAsync(fileId);
            var newFile = serviceProvider.GetService<File<T>>();
            var fileState = await fileHelper.GetFileState(currFile);

            currFile.SetFileState(fileState);

            newFile.Id = file.Id;
            newFile.Version = currFile.Version + 1;
            newFile.VersionGroup = currFile.VersionGroup + 1;
            newFile.Title = FileUtility.ReplaceFileExtension(currFile.Title, FileUtility.GetFileExtension(file.Title));
            newFile.FileStatus = currFile.FileStatus;
            newFile.EditingBy = currFile.EditingBy;
            newFile.ParentId = currFile.ParentId;
            newFile.CreateBy = currFile.CreateBy;
            newFile.CreateOn = currFile.CreateOn;
            newFile.ModifiedBy = file.ModifiedBy;
            newFile.ModifiedOn = file.ModifiedOn;
            newFile.ConvertedType = file.ConvertedType;
            newFile.Comment = string.Format(FilesCommonResource.CommentRevert, file.ModifiedOnString);
            newFile.Encrypted = file.Encrypted;
            newFile.ThumbnailStatus = file.ThumbnailStatus == Thumbnail.Created ? Thumbnail.Creating : Thumbnail.Waiting;

            await using (var stream = await fileDao.GetFileStreamAsync(file))
            {
                newFile.ContentLength = stream.CanSeek ? stream.Length : file.ContentLength;
                newFile = await fileDao.SaveFileAsync(newFile, stream);
            }

            if (file.ThumbnailStatus == Thumbnail.Created)
            {
                async Task CopyThumbnailsAsync()
                {
                    await using var scope = serviceProvider.CreateAsyncScope();
                    var dao = scope.ServiceProvider.GetService<IDaoFactory>().GetFileDao<T>();
                    var globalStoreLocal = scope.ServiceProvider.GetService<GlobalStore>();

                    foreach (var size in thumbnailSettings.Sizes)
                    {
                        await (await globalStoreLocal.GetStoreAsync()).CopyAsync(string.Empty, dao.GetUniqThumbnailPath(file, size.Width, size.Height), string.Empty, dao.GetUniqThumbnailPath(newFile, size.Width, size.Height));
                    }

                    await dao.SetThumbnailStatusAsync(newFile, Thumbnail.Created);
                }

                _ = Task.Run(() => CopyThumbnailsAsync().GetAwaiter().GetResult());
            }


            var linkDao = daoFactory.GetLinkDao<T>();
            await linkDao.DeleteAllLinkAsync(newFile.Id);

            await fileMarker.MarkAsNewAsync(newFile);

            await entryStatusManager.SetFileStatusAsync(newFile);

            newFile.Access = file.Access;

            if (newFile.IsTemplate
                && !fileUtility.ExtsWebTemplate.Contains(FileUtility.GetFileExtension(newFile.Title), StringComparer.CurrentCultureIgnoreCase))
            {
                var tagTemplate = Tag.Template(authContext.CurrentAccount.ID, newFile);
                var tagDao = daoFactory.GetTagDao<T>();

                await tagDao.RemoveTagsAsync(tagTemplate);

                newFile.IsTemplate = false;
            }

            if (newFile.IsPdf)
            {
                // Reverting a form is a content change like any editor save: the drafts of the earlier version are let go
                // and the fields of the restored version are checked against the table.
                await OnFormVersionChangedAsync(newFile);
            }

            return newFile;
        }
        catch (Exception e)
        {
            logger.ErrorUpdateFile(fileId.ToString(), version, e);

            // Rethrown as it is: wrapping it in a plain Exception turned every failure of the restore, a refused quota
            // or argument included, into a 500.
            throw;
        }
        finally
        {
            await UnmarkUpdateAsync(hybridCache, updateMarkKey);
        }
    }

    public async Task<File<T>> CompleteVersionFileAsync<T>(T fileId, int version, bool continueVersion, bool checkRight = true)
    {
        var fileDao = daoFactory.GetFileDao<T>();
        var fileVersion = version > 0
            ? await fileDao.GetFileAsync(fileId, version)
            : await fileDao.GetFileAsync(fileId);
        if (fileVersion == null)
        {
            throw new FileNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        if (checkRight && !await fileSecurity.CanEditHistoryAsync(fileVersion))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_EditFile);
        }

        if (await lockerManager.FileLockedForMeAsync(fileVersion.Id))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_LockedFile);
        }

        // CanEditHistoryAsync above already refuses a file in Trash and a third-party file when the rights are checked;
        // the checks stay for the callers that skip them, and throw what the other Trash and third-party checks of the
        // module throw (403), not a 500.
        if (fileVersion.RootFolderType == FolderType.TRASH)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_ViewTrashItem);
        }

        if (fileVersion.ProviderEntry)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_BadRequest);
        }

        var lastVersionFile = await fileDao.GetFileAsync(fileVersion.Id);

        if (continueVersion)
        {
            if (lastVersionFile.VersionGroup > 1)
            {
                await fileDao.ContinueVersionAsync(fileVersion.Id, fileVersion.Version);
                lastVersionFile.VersionGroup--;
            }
        }
        else
        {
            if (!await fileTracker.IsEditingAsync(lastVersionFile.Id) && fileVersion.Version == lastVersionFile.Version)
            {
                lastVersionFile = await UpdateToVersionFileAsync(fileVersion.Id, fileVersion.Version, checkRight, true);
            }
        }

        await entryStatusManager.SetFileStatusAsync(lastVersionFile);

        return lastVersionFile;
    }

    public async Task<FileOptions<T>> FileRenameAsync<T>(File<T> file, string title)
    {
        var fileDao = daoFactory.GetFileDao<T>();
        if (file == null)
        {
            throw new FileNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        if (!await fileSecurity.CanRenameAsync(file))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_RenameFile);
        }

        if (!await fileSecurity.CanDeleteAsync(file) && await userManager.IsGuestAsync(authContext.CurrentAccount.ID))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_RenameFile);
        }

        if (await lockerManager.FileLockedForMeAsync(file.Id))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_LockedFile);
        }

        // Both refusals were plain exceptions, each a 500. They throw what the same refusals throw elsewhere in the module -
        // the owner change for a file being edited, FolderRenameAsync for an entry in Trash: InvalidOperationException, a 403.
        // CanRenameAsync above already refuses a file in Trash, so that check stays only as a guard.
        if (file.ProviderEntry && await fileTracker.IsEditingAsync(file.Id))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_UpdateEditingFile);
        }

        if (file.RootFolderType == FolderType.TRASH)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_ViewTrashItem);
        }

        title = Global.ReplaceInvalidCharsAndTruncate(title);

        var ext = FileUtility.GetFileExtension(file.Title);
        if (!string.Equals(ext, FileUtility.GetFileExtension(title), StringComparison.InvariantCultureIgnoreCase))
        {
            title += ext;
        }

        var fileAccess = file.Access;

        var renamed = false;
        if (!string.Equals(file.Title, title))
        {
            var newFileId = await fileDao.FileRenameAsync(file, title);

            file = await fileDao.GetFileAsync(newFileId);
            file.Access = fileAccess;

            await documentServiceHelper.RenameFileAsync(file, fileDao);

            renamed = true;
        }

        await entryStatusManager.SetFileStatusAsync(file);

        return new FileOptions<T>
        {
            File = file,
            Renamed = renamed
        };
    }


    public async Task MarkAsRecent<T>(File<T> file, Guid? linkId = null)
    {
        if (file.Encrypted)
        {
            return;
        }

        linkId ??= await externalShare.GetShareKeyLinkIdAsync();

        var userId = authContext.CurrentAccount.ID;

        if (linkId != Guid.Empty && file.RootFolderType is FolderType.Archive)
        {
            // A file of an archived room is only read through the link and never joins Shared. A caller whose access is the link alone keeps no Recent entry either; a DocSpace admin reads the file without a share of their own
            if (file.ShareRecord is { IsLink: true } && !await userManager.IsDocSpaceAdminAsync(userId))
            {
                var ownShare = await fileSecurity.GetCurrentShareAsync(file, userId, isDocSpaceAdmin: false);
                if (ownShare is null or { Share: FileShare.Restrict } or { IsLink: true })
                {
                    return;
                }
            }

            linkId = Guid.Empty;
        }

        if (linkId != Guid.Empty && file.CreateBy != userId)
        {
            await fileMarker.MarkAsRecentByLink(file, linkId.Value);
            await socketManager.AddToSharedAsync(file, [userId]);
        }

        var tagDao = daoFactory.GetTagDao<T>();

        var tag = Tag.Recent(userId, file);

        await tagDao.SaveTagsAsync(tag, userId);

        await socketManager.AddToRecentAsync(file, [userId]);
    }

    private async Task InitFormFillingFolders<T>(File<T> file, Folder<T> folder, EntryProperties<T> properties, IFolderDao<T> folderDao, IFileDao<T> fileDao, Guid createBy)
    {
        T inProcessFormFolderId;
        T readyFormFolderId;

        var inProcessFormFolder = await folderDao.GetFoldersAsync(folder.Id, FolderType.InProcessFormFolder).FirstOrDefaultAsync();
        var readyFormFolder = await folderDao.GetFoldersAsync(folder.Id, FolderType.ReadyFormFolder).FirstOrDefaultAsync();

        if (inProcessFormFolder == null && readyFormFolder == null)
        {
            (readyFormFolderId, inProcessFormFolderId) = await InitSystemFormFillingFolders(folder.Id, folderDao, createBy);
        }
        else
        {
            inProcessFormFolderId = inProcessFormFolder.Id;
            readyFormFolderId = readyFormFolder.Id;
        }

        var systemFormFillingFolders = new List<Folder<T>>
        {
            await folderDao.GetFolderAsync(readyFormFolderId),
            await folderDao.GetFolderAsync(inProcessFormFolderId)
        };
        foreach (var formFolder in systemFormFillingFolders)
        {
            await socketManager.CreateFolderAsync(formFolder);
        }

        await InitFormFillingProperties(folder.Id, Path.GetFileNameWithoutExtension(file.Title), file.Id, file.Version, inProcessFormFolderId, readyFormFolderId, folder.CreateBy, properties, fileDao, folderDao, true);
    }

    public async Task<(T readyFormFolderId, T inProcessFolderId)> InitSystemFormFillingFolders<T>(T formFillingRoomId, IFolderDao<T> folderDao, Guid createBy)
    {
        var readyFormFolder = serviceProvider.GetService<Folder<T>>();
        readyFormFolder.Title = FilesUCResource.ReadyFormFolder;
        readyFormFolder.ParentId = formFillingRoomId;
        readyFormFolder.FolderType = FolderType.ReadyFormFolder;
        readyFormFolder.CreateBy = createBy;

        var inProcessFolder = serviceProvider.GetService<Folder<T>>();
        inProcessFolder.Title = FilesUCResource.InProcessFormFolder;
        inProcessFolder.ParentId = formFillingRoomId;
        inProcessFolder.FolderType = FolderType.InProcessFormFolder;
        inProcessFolder.CreateBy = createBy;

        var readyFormFolderTask = folderDao.SaveFolderAsync(readyFormFolder);
        var inProcessFolderTask = folderDao.SaveFolderAsync(inProcessFolder);

        await Task.WhenAll(readyFormFolderTask, inProcessFolderTask);

        return (await readyFormFolderTask, await inProcessFolderTask);
    }

    private async Task<T> CreateFormFillingFolder<T>(string sourceTitle, T parentId, FolderType folderType, Guid createBy, IFolderDao<T> folderDao)
    {
        var folder = serviceProvider.GetService<Folder<T>>();
        folder.Title = sourceTitle;
        folder.ParentId = parentId;
        folder.FolderType = folderType;
        folder.CreateBy = createBy;

        return await folderDao.SaveFolderAsync(folder);
    }

    private async Task<T> CreateFillResultsFile<T>(T resultsFolderId, Guid createBy, string sourceTitle, IFileDao<T> fileDao)
    {
        using var textStream = new MemoryStream(Encoding.UTF8.GetBytes(""));
        var resultsFile = serviceProvider.GetService<File<T>>();
        resultsFile.ParentId = resultsFolderId;
        resultsFile.Title = Global.ReplaceInvalidCharsAndTruncate(sourceTitle + ".xlsx");
        resultsFile.CreateBy = createBy;

        var file = await fileDao.SaveFormFileAsync(resultsFile, textStream, false);

        return file.Id;
    }

    public async Task<bool> EnsureFormFillingOutputAsync(
        File<int> form,
        Folder<int> room,
        File<int> resultsFile,
        Folder<int> resultFolder,
        EntryProperties<int> properties,
        IFolderDao<int> folderDao,
        IFileDao<int> fileDao)
    {
        var formFilling = properties.FormFilling;
        var title = Path.GetFileNameWithoutExtension(form.Title);

        if (resultFolder is not { FolderType: FolderType.FormFillingFolderDone })
        {
            var readyFormFolder = await folderDao.GetFoldersAsync(room.Id, FolderType.ReadyFormFolder)
                .FirstOrDefaultAsync();

            if (readyFormFolder == null)
            {
                var (readyFolderId, _) = await InitSystemFormFillingFolders(room.Id, folderDao, form.CreateBy);
                readyFormFolder = await folderDao.GetFolderAsync(readyFolderId);
            }

            var resultsFolderId = await CreateFormFillingFolder(title, readyFormFolder.Id, FolderType.FormFillingFolderDone, form.CreateBy, folderDao);
            formFilling.ResultsFileID = await CreateFillResultsFile(resultsFolderId, form.CreateBy, title, fileDao);
            formFilling.ResultsFolderId = resultsFolderId;
            await formFillingReportCreator.SaveFormPropertiesAsync(form.Id, properties);

            return true;
        }

        if (resultsFile == null || !resultsFile.ParentId.Equals(resultFolder.Id))
        {
            formFilling.ResultsFileID = await CreateFillResultsFile(resultFolder.Id, form.CreateBy, title, fileDao);
            await formFillingReportCreator.SaveFormPropertiesAsync(form.Id, properties);

            return true;
        }

        return false;
    }

    private async Task<EntryProperties<T>> InitFormFillingProperties<T>(T roomId, string sourceTitle, T sourceFileId, int sourceFileVersion, T inProcessFormFolderId, T readyFormFolderId, Guid createBy, EntryProperties<T> properties, IFileDao<T> fileDao, IFolderDao<T> folderDao, bool underFormLock)
    {
        var templatesFolderTask = CreateFormFillingFolder(sourceTitle, inProcessFormFolderId, FolderType.FormFillingFolderInProgress, createBy, folderDao);
        var resultsFolderTask = CreateFormFillingFolder(sourceTitle, readyFormFolderId, FolderType.FormFillingFolderDone, createBy, folderDao);

        await Task.WhenAll(templatesFolderTask, resultsFolderTask);

        var templatesFolderId = await templatesFolderTask;
        var resultsFolderId = await resultsFolderTask;

        properties.FormFilling.Title = sourceTitle;
        properties.FormFilling.RoomId = roomId;
        properties.FormFilling.OriginalFormId = sourceFileId;
        properties.FormFilling.OriginalFormVersion = sourceFileVersion;
        properties.FormFilling.ToFolderId = templatesFolderId;
        properties.FormFilling.ResultsFolderId = resultsFolderId;
        properties.FormFilling.StartFilling = true;

        // Read inside the form lock the properties are fresh; read outside it they would save over the version state.
        if (underFormLock)
        {
            await fileDao.SaveProperties(sourceFileId, properties);
        }
        else
        {
            await formFillingReportCreator.SaveFormPropertiesAsync(sourceFileId, properties);
        }

        return properties;
    }
    private async Task<File<T>> SubmitFillingRoomFormAsync<T>(File<T> file, Folder<T> room, string fillingSessionId, string formsDataUrl, Stream tmpStream, string comment, IFileDao<T> fileDao, IFolderDao<T> folderDao)
    {
        var userId = securityContext.CurrentAccount.ID;
        var properties = await daoFactory.GetFileDao<T>().GetProperties(file.Id);
        var originalFormId = properties.FormFilling.OriginalFormId;
        var originalForm = await fileDao.GetFileAsync(originalFormId);

        if (originalForm != null
            && properties.FormFilling.OriginalFormVersion != 0
            && properties.FormFilling.OriginalFormVersion != originalForm.Version)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_FillFormDraftObsolete);
        }

        // Runs once the submission lock is released (see FormFillingReportCreator.PublishSubmissionAsync).
        Func<Task> publishSubmission = null;
        File<T> result;

        await using (await distributedLockProvider.TryAcquireFairLockAsync(formFillingReportCreator.GetSubmissionLockKey(originalFormId)))
        {
            var origProperties = await daoFactory.GetFileDao<T>().GetProperties(originalFormId) ?? properties;
            if (userId.Equals(ASC.Core.Configuration.Constants.Guest.ID) &&
                (origProperties.FormFilling.ResultsFolderId == null || Equals(origProperties.FormFilling.ResultsFolderId, default(T))))
            {
                await InitFormFillingFolders(file, room, origProperties, folderDao, fileDao, originalForm.CreateBy);
                origProperties = await daoFactory.GetFileDao<T>().GetProperties(originalFormId);
            }

            origProperties.FormFilling.ResultFormNumber++;
            if (originalForm != null)
            {
                origProperties.FormFilling.LastSubmittedVersion = Math.Max(origProperties.FormFilling.LastSubmittedVersion, originalForm.Version);
            }

            await fileDao.SaveProperties(originalFormId, origProperties);

            var resultFolder = await folderDao.GetFolderAsync(origProperties.FormFilling.ResultsFolderId);
            var resultFile = await fileDao.GetFileAsync(origProperties.FormFilling.ResultsFileID);
            var resultFileExtension = resultFile != null ? FileUtility.GetFileExtension(resultFile.Title) : "";
            if (originalForm != null && resultFolder is not { FolderType: FolderType.FormFillingFolderDone })
            {
                logger.LogDebug("Result folder: {Folder} not found.", origProperties.FormFilling.ResultsFolderId);

                var title = Path.GetFileNameWithoutExtension(originalForm.Title);
                var readyFormFolder = await folderDao.GetFoldersAsync(room.Id, FolderType.ReadyFormFolder).FirstOrDefaultAsync()
                    ?? throw new InvalidOperationException(FilesCommonResource.ErrorMessage_FolderNotFound);
                var resultsFolderId = await CreateFormFillingFolder(title, readyFormFolder.Id, FolderType.FormFillingFolderDone, originalForm.CreateBy, folderDao);

                if (room.SettingsSaveFormAsXLSX)
                {
                origProperties.FormFilling.ResultsFileID = await CreateFillResultsFile(resultsFolderId, originalForm.CreateBy, title, fileDao);
                }
                origProperties.FormFilling.ResultsFolderId = resultsFolderId;

                await fileDao.SaveProperties(originalForm.Id, origProperties);
            }
            else if (room.SettingsSaveFormAsXLSX && (resultFile == null || !resultFile.ParentId.Equals(resultFolder.Id) || resultFileExtension == ".csv"))
            {
                origProperties.FormFilling.ResultsFileID = await CreateFillResultsFile(resultFolder.Id, originalForm.CreateBy, Path.GetFileNameWithoutExtension(originalForm.Title), fileDao);
                await fileDao.SaveProperties(originalForm.Id, origProperties);
            }

            var ext = FileUtility.GetFileExtension(file.Title);
            var sourceTitle = Path.GetFileNameWithoutExtension(file.Title);

            var pdfFile = serviceProvider.GetService<File<T>>();
            pdfFile.Title = $"{origProperties.FormFilling.ResultFormNumber} - {sourceTitle} ({tenantUtil.DateTimeNow():dd-MM-yyyy H-mm}){ext}";
            pdfFile.ParentId = origProperties.FormFilling.ResultsFolderId;
            pdfFile.Comment = string.IsNullOrEmpty(comment) ? null : comment;
            pdfFile.Category = (int)FilterType.PdfForm;
            pdfFile.IsCompletedForm = true;

            if (tmpStream.CanSeek)
            {
                pdfFile.ContentLength = tmpStream.Length;
                result = await fileDao.SaveFormFileAsync(pdfFile, tmpStream, false);
            }
            else
            {
                var (buffered, isNew) = await tempStream.TryGetBufferedAsync(tmpStream);
                try
                {
                    pdfFile.ContentLength = buffered.Length;
                    result = await fileDao.SaveFormFileAsync(pdfFile, buffered, false);
                }
                finally
                {
                    if (isNew)
                    {
                        await buffered.DisposeAsync();
                    }
                }
            }
            // the completed form is saved: a failed letter must not report the submission as failed
            try
            {
                await notifyClient.SendFormSubmittedAsync(room, originalForm, pdfFile);
            }
            catch (Exception e)
            {
                logger.WarnFormSubmittedNotNotified(e, originalFormId.ToString());
            }

            if (fillingSessionId != null)
            {
                await hybridCache.SetAsync(fillingSessionId, result.Id.ToString());
            }

            try
            {
                var linkDao = daoFactory.GetLinkDao<T>();

                var resProp = new EntryProperties<T>
                {
                    FormFilling = new FormFillingProperties<T>
                    {
                        StartFilling = false,
                        Title = origProperties.FormFilling.Title,
                        RoomId = origProperties.FormFilling.RoomId,
                        ToFolderId = origProperties.FormFilling.ToFolderId,
                        OriginalFormId = origProperties.FormFilling.OriginalFormId,
                        ResultsFolderId = origProperties.FormFilling.ResultsFolderId,
                        ResultsFileID = origProperties.FormFilling.ResultsFileID,
                        ResultFormNumber = origProperties.FormFilling.ResultFormNumber
                    }
                };
                await fileDao.SaveProperties(result.Id, resProp);

                var aces = await fileSharing.GetSharedInfoAsync(room);
                var users = aces.Where(ace => ace is not { Access: FileShare.FillForms }).Select(ace => ace.Id).ToList();

                await fileMarker.MarkAsNewAsync(result, users.Where(x => x != userId).ToList());
                await socketManager.CreateFileAsync(result, users);

                if (origProperties.FormFilling.OriginalFormId is int origFormId && origProperties.FormFilling.RoomId is int rId)
                {
                    if (originalForm != null && origProperties.FormFilling.OriginalFormVersion != originalForm.Version)
                    {
                        origProperties.FormFilling.OriginalFormVersion = originalForm.Version;
                        await fileDao.SaveProperties(originalFormId, origProperties);
                    }

                    var submittedVersion = origProperties.FormFilling.OriginalFormVersion;
                    var resultFormNumber = resProp.FormFilling.ResultFormNumber;
                    await formFillingReportCreator.IndexSubmissionAsync(origFormId, submittedVersion, rId, resultFormNumber, formsDataUrl, result);

                    var sendFormToExternalDb = room.SettingsSendFormToExternalDB;
                    var saveFormAsXlsx = room.SettingsSaveFormAsXLSX;
                    var submittedFile = result;
                    publishSubmission = () => formFillingReportCreator.PublishSubmissionAsync(
                        origFormId, submittedVersion, rId, resultFormNumber, formsDataUrl, submittedFile, sendFormToExternalDb, saveFormAsXlsx);
                }

                if (!securityContext.CurrentAccount.ID.Equals(ASC.Core.Configuration.Constants.Guest.ID))
                {
                    var sourceId = await linkDao.GetSourceAsync(file.Id);
                    var sourceFile = await fileDao.GetFileAsync(sourceId);

                    await linkDao.DeleteLinkAsync(sourceId);
                    if (sourceFile is not null)
                    {
                        await socketManager.UpdateFileAsync(sourceFile);
                    }

                    await fileMarker.RemoveMarkAsNewForAllAsync(file);
                    await linkDao.DeleteAllLinkAsync(file.Id);

                    await socketManager.RemoveFromRecentAsync(file, [authContext.CurrentAccount.ID]);

                    // if (!result.Encrypted && !result.ProviderEntry && await fileSecurity.CanReadAsync(result))
                    // {
                    //     await MarkAsRecent(result);
                    // }
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Form submission error");
            }
        }

        if (publishSubmission != null)
        {
            try
            {
                await publishSubmission();
            }
            catch (Exception ex)
            {
                logger.ErrorSubmissionNotPublished(ex, originalFormId.ToString());
            }
        }

        return result;
    }

    /// <summary>
    /// Records the submission of the caller's role in a virtual data room form, and saves the content when it completes
    /// the form. A <paramref name="claim"/> comes from a caller that holds the submission lock already and built the form
    /// for that turn; a turn that differs from it refuses the submission.
    /// </summary>
    private async Task<File<T>> SubmitVDRFormAsync<T>(Folder<T> room, File<T> form, IFileDao<T> fileDao, Stream stream, FormSubmissionClaim claim)
    {
        FormRoleTurn turn;
        List<FormRole> allRoles;

        // the turn is read and the role marked under one lock, so that two users of one role who submit at once, from
        // the editor or through docs/fillForm, do not both leave the turn to the other
        await using (claim == null ? await FormOperationLock.AcquireAsync(distributedLockProvider, logger, FormRoleQueue.GetSubmissionLockKey(form.Id)) : null)
        {
            allRoles = await fileDao.GetFormRoles(form.Id).ToListAsync();
            var properties = allRoles.Count == 0 ? null : await fileDao.GetProperties(form.Id);
            turn = FormRoleQueue.Decide(allRoles, securityContext.CurrentAccount.ID, properties?.FormFilling?.FillingStopedDate);
            if (turn.Refusal == RoleTurnRefusal.Stopped)
            {
                throw new InvalidOperationException(Resource.ErrorNotAllowedOption);
            }

            // the form was built for the turn of the claim. Under the locks the fill holds the turn does not move, so this is
            // a guard against a writer of the roles that takes neither lock: content the fill saved before this call stays
            if (claim != null && !claim.Matches(turn))
            {
                throw new InvalidOperationException("The turn of the roles changed while the form was being filled: fill it again");
            }

            // SaveEditingAsync prepared a new version for a possible write. A role-only submission
            // returns the stored revision to the socket, webhook and editor callback.
            if (!turn.Completes)
            {
                form = (await fileDao.GetFileAsync(form.Id)).NotFoundIfNull();
            }

            // a submission out of turn, or of a completed form, changes no role
            if (turn.Role == null)
            {
                return form;
            }

            // the content first, so that the submitted values are kept whatever stops the submission after it: the form
            // is then completed with its last role left open, while a role marked over content that was never saved would
            // leave every role submitted and the form not completed, which no later submission can complete
            if (turn.Completes)
            {
                form.IsCompletedForm = true;
                await SaveCompletedFormAsync(form, fileDao, stream);
            }

            turn.Role.Submitted = true;
            turn.Role.SubmissionDate = DateTime.UtcNow;
            await fileDao.SubmitFormRoleAsync(form.Id, turn.Role);
        }

        if (turn.NextSequence == FormRoleTurn.NoNext)
        {
            return form;
        }

        // the submission is saved: a failure of what follows must not report it as failed
        if (turn.Completes)
        {
            await RunAfterSubmissionAsync(form, () => fileTracker.RemoveAsync(form.Id));
            await RunAfterSubmissionAsync(form, () => socketManager.StopEditAsync(form.Id));
            await RunAfterSubmissionAsync(form, () => webhookManager.PublishAsync(WebhookTrigger.FormFilledOut, form));
            await RunAfterSubmissionAsync(form, () => SendAuditAsync(MessageAction.FormCompletelyFilled));
            await RunAfterSubmissionAsync(form, () => notifyClient.SendFormFillingEvent(room, form, allRoles.Select(role => role.UserId).ToList(), typeof(FormWasCompletelyFilledNotifyAction)));
        }
        else if (turn.NextUserIds.Count != 0)
        {
            await RunAfterSubmissionAsync(form, () => SendAuditAsync(MessageAction.FormPartiallyFilled));
            await RunAfterSubmissionAsync(form, () => notifyClient.SendFormFillingEvent(room, form, turn.NextUserIds.ToList(), typeof(YourTurnFormFillingNotifyAction)));
        }

        return form;

        async Task SendAuditAsync(MessageAction action)
        {
            var user = await userManager.GetUsersAsync(authContext.CurrentAccount.ID);
            var userName = user?.DisplayUserName(false, displayUserSettingsHelper);
            await filesMessageService.SendAsync(action, form, MessageInitiator.DocsService, userName, form.Title);
        }
    }

    private async Task SaveCompletedFormAsync<T>(File<T> form, IFileDao<T> fileDao, Stream stream)
    {
        if (stream.CanSeek)
        {
            form.ContentLength = stream.Length;
            await fileDao.SaveFormFileAsync(form, stream, false);
            return;
        }

        var (buffered, isNew) = await tempStream.TryGetBufferedAsync(stream);
        try
        {
            form.ContentLength = buffered.Length;
            await fileDao.SaveFormFileAsync(form, buffered, false);
        }
        finally
        {
            if (isNew)
            {
                await buffered.DisposeAsync();
            }
        }
    }

    private async Task RunAfterSubmissionAsync<T>(File<T> form, Func<Task> effect)
    {
        try
        {
            await effect();
        }
        catch (Exception e)
        {
            logger.WarnAfterSubmissionFailed(e, form.Id.ToString());
        }
    }

    public async Task SetOriginsForRecentFileAsync<T>(File<T> file)
    {
        if (file == null)
        {
            return;
        }

        // the chain of the parents is the one the access check of the file has read: the folder cache of the request answers it
        var folderDao = daoFactory.GetCacheFolderDao<T>();
        var tagDao = daoFactory.GetTagDao<T>();

        var tags = await tagDao.GetTagsAsync(authContext.CurrentAccount.ID, file.Id, TagType.Recent, TagType.RecentByLink).ToListAsync();
        if (tags.Any(r => Equals(r.EntryId, file.Id) && r.Type == TagType.RecentByLink))
        {
            return;
        }

        var parents = await folderDao.GetParentFoldersAsync(file.ParentId).ToListAsync();
        var room = parents.FirstOrDefault(f => f.IsRoom);
        var parentFolder = parents.LastOrDefault(f => !f.IsRoom && f.FolderType != FolderType.VirtualRooms);

        if (room != null)
        {
            file.OriginRoomId = room.Id;
            file.OriginRoomTitle = room.Title;
        }

        if (parentFolder != null)
        {
            file.OriginId = parentFolder.Id;
            file.OriginTitle = parentFolder.Title;
        }
    }

    private async Task SetOriginsAsync<T>(Folder<T> parent, List<FileEntry> entries)
    {
        if (parent.FolderType != FolderType.TRASH  || entries.Count == 0)
        {
            return;
        }

        var folderDao = daoFactory.GetFolderDao<int>();

        var originsData = await folderDao.GetOriginsDataAsync(entries.Cast<FileEntry<int>>().Select(e => e.Id)).ToListAsync();

        foreach (var entry in entries)
        {
            var fileEntry = (FileEntry<int>)entry;
            var data = originsData.Find(data => data.Entries.Contains(new KeyValuePair<string, FileEntryType>(fileEntry.Id.ToString(), fileEntry.FileEntryType)));

            if (data?.OriginRoom != null && data.OriginRoom.FolderType.IsRoom())
            {
                fileEntry.OriginRoomId = data.OriginRoom.Id;
                fileEntry.OriginRoomTitle = data.OriginRoom.Title;
            }

            if (data?.OriginFolder == null)
            {
                continue;
            }

            fileEntry.OriginId = data.OriginFolder.Id;
            fileEntry.OriginTitle = data.OriginFolder.FolderType == FolderType.USER ? FilesUCResource.Files : data.OriginFolder.Title;
        }
    }
}
