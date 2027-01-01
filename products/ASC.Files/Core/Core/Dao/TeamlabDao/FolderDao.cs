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

namespace ASC.Files.Core.Data;

[Scope(typeof(IFolderDao<int>))]
internal class FolderDao(
        FactoryIndexerFolder factoryIndexer,
        FactoryIndexerFolderMetadata factoryIndexerFolderMetadata,
        MetadataIndexHelper metadataIndexHelper,
        MetadataTemplatesCache metadataTemplatesCache,
        UserManager userManager,
        IDbContextFactory<FilesDbContext> dbContextManager,
        TenantManager tenantManager,
        TenantUtil tenantUtil,
        SetupInfo setupInfo,
        MaxTotalSizeStatistic maxTotalSizeStatistic,
        SettingsManager settingsManager,
        AuthContext authContext,
        IServiceProvider serviceProvider,
        IDaoFactory daoFactory,
        SelectorFactory selectorFactory,
        CrossDao crossDao,
        FolderMapper mapper,
        SecurityTreeRecordMapper securityRecordMapper,
        GlobalStore globalStore,
    GlobalFolder globalFolder,
    Global global,
    IDistributedLockProvider distributedLockProvider,
    StorageFactory storageFactory,
    IEventBus eventBus,
    ILogger<FolderDao> logger,
    GetRequestReads getRequestReads)
    : AbstractDao(dbContextManager,
              userManager,
              tenantManager,
              tenantUtil,
              setupInfo,
              maxTotalSizeStatistic,
              settingsManager,
              authContext,
              serviceProvider,
              distributedLockProvider), IFolderDao<int>
{
    // the rooms of a list lie under the roots of a few sections; a list with more parents than this is read by the
    // row query, so that no lookup runs per listed folder
    private const int MaxParentsOfRoomRows = 8;

    private const string My = "my";
    private const string Common = "common";
    private const string Share = "share";
    private const string Recent = "recent";
    private const string Favorites = "favorites";
    private const string Templates = "templates";
    private const string Privacy = "privacy";
    private const string Trash = "trash";
    private const string Projects = "projects";
    private const string VirtualRooms = "virtualrooms";
    private const string RoomTemplates = "roomtemplates";
    private const string Archive = "archive";
    private const string AiAgents = "aiagents";
    private const string AiHub = "aihub";
    private const string Forms = "forms";
    private const string PrivateRooms = "privaterooms";
    private const string DefaultTemplates = "defaulttemplates";

    public virtual async Task<Folder<int>> GetFolderAsync(int folderId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var dbFolder = await filesDbContext.DbFolderQueryWithSharedAsync(tenantId, folderId);

        return mapper.MapDbFolderQueryToDbFolderInternal(dbFolder);
    }

    public async Task<ChatSettings> GetChatSettingsAsync(int agentId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var chatSettings = await filesDbContext.RoomChatSettingsAsync(tenantId, agentId);

        return chatSettings?.Map();
    }

    public async Task<Dictionary<int, ChatSettings>> GetChatSettingsAsync(IEnumerable<int> agentIds)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var result = new Dictionary<int, ChatSettings>();

        await foreach (var settings in filesDbContext.RoomChatSettingsAsync(tenantId, agentIds))
        {
            result[settings.RoomId] = settings.Map();
        }

        return result;
    }
    public async Task<Folder<int>> GetFolderAsync(string title, int parentId)
    {
        ArgumentException.ThrowIfNullOrEmpty(title);

        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var dbFolder = await filesDbContext.DbFolderQueryByTitleAndParentIdAsync(tenantId, title, parentId);

        return mapper.MapDbFolderQueryToDbFolderInternal(dbFolder);
    }

    public async Task<Folder<int>> GetRootFolderAsync(int folderId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var id = await filesDbContext.ParentIdAsync(folderId);

        var dbFolder = await filesDbContext.DbFolderQueryAsync(tenantId, id);

        return mapper.MapDbFolderQueryToDbFolderInternal(dbFolder);
    }

    public async Task<Folder<int>> GetRootFolderByFileAsync(int fileId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var id = await filesDbContext.ParentIdByFileIdAsync(tenantId, fileId);

        var dbFolder = await filesDbContext.DbFolderQueryAsync(tenantId, id);

        return mapper.MapDbFolderQueryToDbFolderInternal(dbFolder);
    }

    public async IAsyncEnumerable<Folder<int>> GetFoldersAsync(int parentId, FolderType type)
    {
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var q = GetFolderQuery(filesDbContext, r => r.ParentId == parentId);

        q = q.Where(f => f.FolderType == type);

        await foreach (var e in FromQuery(filesDbContext, q).AsAsyncEnumerable())
        {
            yield return mapper.MapDbFolderQueryToDbFolderInternal(e);
        }

    }
    public IAsyncEnumerable<Folder<int>> GetFoldersAsync(int parentId)
    {
        return GetFoldersAsync(parentId, null, FilterType.None, false, Guid.Empty, string.Empty);
    }

    public async IAsyncEnumerable<Folder<int>> GetRoomsAsync(
        IEnumerable<int> parentsIds,
        IEnumerable<FilterType> filterTypes,
        IEnumerable<string> tags,
        Guid subjectId,
        string searchText,
        bool withSubfolders,
        bool withoutTags,
        bool excludeSubject,
        ProviderFilter provider,
        Guid subjectOwnerId,
        IEnumerable<string> subjectEntriesIds,
        QuotaFilter quotaFilter = QuotaFilter.All,
        int? groupId = null,
        RoomPrivacyFilter privacyFilter = RoomPrivacyFilter.None,
        bool withAiFolder = false,
        MetadataFilter metadataFilter = null, bool shareFlagsLater = false, FolderType? roomTypeOnly = null, bool matchAllTags = false)
    {
        if (withSubfolders && roomTypeOnly.HasValue)
        {
            throw new ArgumentException("A room type cannot be required together with the subfolders of the rooms", nameof(roomTypeOnly));
        }

        if (CheckInvalidFilters(filterTypes) || (provider != ProviderFilter.None && provider != ProviderFilter.Storage))
        {
            yield break;
        }

        var filter = DocSpaceHelper.MapToFolderTypes(filterTypes);

        var searchByTags = tags != null && tags.Any() && !withoutTags;
        var searchByTypes = filterTypes != null && filterTypes.Any() && !filterTypes.Contains(FilterType.FoldersOnly) && !filterTypes.Contains(FilterType.None);

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var q = GetFolderQuery(filesDbContext, r => parentsIds.Contains(r.ParentId));

        q = !withSubfolders ?
            BuildRoomsQuery(filesDbContext, q, filter, tags, subjectId, searchByTags, withoutTags, searchByTypes, false, excludeSubject, subjectOwnerId, subjectEntriesIds, quotaFilter, groupId, privacyFilter, withAiFolder, roomTypeOnly, matchAllTags) :
            BuildRoomsWithSubfoldersQuery(filesDbContext, parentsIds, filter, tags, searchByTags, searchByTypes, withoutTags, excludeSubject, subjectId, subjectOwnerId, subjectEntriesIds, privacyFilter, withAiFolder, matchAllTags: matchAllTags);

        q = await ApplyFolderSearchAsync(q, filesDbContext, searchText, metadataFilter);

        foreach (var e in await RoomRowsAsync(filesDbContext, q, withSubfolders, shareFlagsLater))
        {
            yield return mapper.MapDbFolderQueryToDbFolderInternal(e);
        }
    }

    public async IAsyncEnumerable<Folder<int>> GetRoomsAsync(
        IEnumerable<int> roomsIds,
        IEnumerable<FilterType> filterTypes,
        IEnumerable<string> tags,
        Guid subjectId,
        string searchText,
        bool withSubfolders,
        bool withoutTags,
        bool excludeSubject,
        ProviderFilter provider,
        Guid subjectOwnerId,
        IEnumerable<string> subjectEntriesIds,
        IEnumerable<int> parentsIds = null,
        int? groupId = null,
        RoomPrivacyFilter privacyFilter = RoomPrivacyFilter.None,
        bool withAiFolder = false,
        MetadataFilter metadataFilter = null,
        bool excludeAiProjectContent = false, bool shareFlagsLater = false, bool matchAllTags = false)
    {
        if (CheckInvalidFilters(filterTypes) || provider != ProviderFilter.None)
        {
            yield break;
        }

        var filter = DocSpaceHelper.MapToFolderTypes(filterTypes);

        var searchByTags = tags != null && tags.Any() && !withoutTags;
        var searchByTypes = filterTypes != null && filterTypes.Any() && !filterTypes.Contains(FilterType.FoldersOnly) && !filterTypes.Contains(FilterType.None);

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var q = GetFolderQuery(filesDbContext, f => roomsIds.Contains(f.Id) || (f.CreateBy == _authContext.CurrentAccount.ID && parentsIds != null && parentsIds.Contains(f.ParentId)));

        q = !withSubfolders ?
            BuildRoomsQuery(filesDbContext, q, filter, tags, subjectId, searchByTags, withoutTags, searchByTypes, false, excludeSubject, subjectOwnerId, subjectEntriesIds, groupId: groupId, privacyFilter: privacyFilter, withAiFolder: withAiFolder, matchAllTags: matchAllTags) :
            BuildRoomsWithSubfoldersQuery(filesDbContext, roomsIds, filter, tags, searchByTags, searchByTypes, withoutTags, excludeSubject, subjectId, subjectOwnerId, subjectEntriesIds, privacyFilter, withAiFolder, excludeAiProjectContent, matchAllTags);

        q = await ApplyFolderSearchAsync(q, filesDbContext, searchText, metadataFilter);

        foreach (var e in await RoomRowsAsync(filesDbContext, q, withSubfolders, shareFlagsLater))
        {
            yield return mapper.MapDbFolderQueryToDbFolderInternal(e);
        }
    }

    // Not precompiled on purpose: composed with the room filters built per call (BuildRoomsQuery), as GetRoomsAsync is.
    public async Task<List<Folder<int>>> GetRoomsPageAsync(RoomsPage page, IEnumerable<int> parentsIds, IEnumerable<FilterType> filterTypes, IEnumerable<string> tags, Guid subjectId, string searchText,
        bool withoutTags, bool excludeSubject, ProviderFilter provider, Guid subjectOwnerId, IEnumerable<string> subjectEntriesIds, QuotaFilter quotaFilter, int? groupId, bool withAiFolder,
        MetadataFilter metadataFilter, bool matchAllTags, Guid account, IReadOnlyCollection<int> aiHubRoomsOfAccount, IReadOnlyCollection<int> pinnedIds)
    {
        page.Total = 0;
        page.FilesCount = 0;
        page.FoldersCount = 0;

        if (CheckInvalidFilters(filterTypes) || (provider != ProviderFilter.None && provider != ProviderFilter.Storage))
        {
            return [];
        }

        var filter = DocSpaceHelper.MapToFolderTypes(filterTypes);

        var searchByTags = tags != null && tags.Any() && !withoutTags;
        var searchByTypes = filterTypes != null && filterTypes.Any() && !filterTypes.Contains(FilterType.FoldersOnly) && !filterTypes.Contains(FilterType.None);

        // what the Rooms section keeps of a list read whole (FileSecurity.GetAllVirtualRoomsAsync): rooms alone, and
        // not the form filling ones, which have a section of their own (SearchArea.MatchesRoom)
        var sectionTypes = DocSpaceHelper.RoomTypes.Where(t => t != FolderType.FillingFormsRoom).ToList();
        var aiHubTypes = DocSpaceHelper.RoomTypes.Where(t => t.IsAiHubRoom()).ToList();
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var q = GetFolderQuery(filesDbContext, r => parentsIds.Contains(r.ParentId));

        q = BuildRoomsQuery(filesDbContext, q, filter, tags, subjectId, searchByTags, withoutTags, searchByTypes, false, excludeSubject, subjectOwnerId, subjectEntriesIds, quotaFilter, groupId, RoomPrivacyFilter.None, withAiFolder, null, matchAllTags);

        q = await ApplyFolderSearchAsync(q, filesDbContext, searchText, metadataFilter);

        q = q.Where(f => sectionTypes.Contains(f.FolderType)
                         && (!aiHubTypes.Contains(f.FolderType) || f.CreateBy == account || aiHubRoomsOfAccount.Contains(f.Id)));

        // The totals ask the privacy flag through the join of the settings, as RoomPrivacyFilter.NotPrivate of
        // BuildRoomsQuery does: they read every room of the list either way, and MySQL then goes through the settings
        // in the order of the room ids.
        var totals = await q.Where(f => !f.Settings.Private).GroupBy(_ => 1)
            .Select(g => new { Total = g.Count(), Files = g.Sum(f => (long)f.FilesCount), Folders = g.Sum(f => (long)f.FoldersCount) })
            .FirstOrDefaultAsync();

        if (totals == null || totals.Total == 0)
        {
            return [];
        }

        // added up as the listing adds the counters of a list read whole, in int
        page.Total = totals.Total;
        page.FilesCount = unchecked((int)totals.Files);
        page.FoldersCount = unchecked((int)(totals.Folders + totals.Total));

        // The rows ask the flag per room: with the condition on the joined table MySQL started from the settings of
        // every room of the portal, where this form reads the rooms in the order of the date and stops at the page.
        // Like the join, it leaves out a room that has no settings row.
        q = q.Where(f => filesDbContext.RoomSettings.Where(s => s.TenantId == tenantId && s.RoomId == f.Id).Select(s => (bool?)s.Private).FirstOrDefault() == false);

        var byCreation = page.SortedBy == SortedByType.DateAndTimeCreation;

        // The id after the date makes the order total, so the rows up to the limit are the same on every read. The
        // listing orders rooms of one date by title: the rooms that share the date of the last row are read below.
        var ordered = (byCreation, page.Ascending) switch
        {
            (false, false) => q.OrderByDescending(f => f.ModifiedOn).ThenByDescending(f => f.Id),
            (false, true) => q.OrderBy(f => f.ModifiedOn).ThenBy(f => f.Id),
            (true, false) => q.OrderByDescending(f => f.CreateOn).ThenByDescending(f => f.Id),
            _ => q.OrderBy(f => f.CreateOn).ThenBy(f => f.Id)
        };

        var rows = await RoomRowsAsync(filesDbContext, ordered.Take(page.Limit + 1), false, true);
        var read = rows.Select(r => r.Folder.Id).ToHashSet();

        if (rows.Count > page.Limit)
        {
            var inOrder = page.Ascending
                ? rows.OrderBy(DateOf).ThenBy(r => r.Folder.Id).ToList()
                : rows.OrderByDescending(DateOf).ThenByDescending(r => r.Folder.Id).ToList();

            var lastDate = DateOf(inOrder[page.Limit - 1]);

            if (DateOf(inOrder[page.Limit]) == lastDate)
            {
                // the date of the last row of the page goes on past the limit: the title decides which of its rooms
                // stand on the page, so all of them are read
                await AddRowsAsync(byCreation ? q.Where(f => f.CreateOn == lastDate) : q.Where(f => f.ModifiedOn == lastDate));
            }
        }

        if (pinnedIds.Count > 0)
        {
            // a pinned room stands before the others, whatever its date
            await AddRowsAsync(q.Where(f => pinnedIds.Contains(f.Id)));
        }

        return rows.Select(mapper.MapDbFolderQueryToDbFolderInternal).ToList();

        DateTime DateOf(DbFolderQuery row)
        {
            return byCreation ? row.Folder.CreateOn : row.Folder.ModifiedOn;
        }

        async Task AddRowsAsync(IQueryable<DbFolder> more)
        {
            foreach (var row in await RoomRowsAsync(filesDbContext, more, false, true))
            {
                if (read.Add(row.Folder.Id))
                {
                    rows.Add(row);
                }
            }
        }
    }

    public async IAsyncEnumerable<Folder<int>> GetAiHubRootProjectsAsync(IEnumerable<int> pinnedIds, int aiHubRootId, Guid userId, int count)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        await foreach (var e in filesDbContext.AiHubRootProjectsAsync(tenantId, pinnedIds.ToList(), aiHubRootId, userId, count))
        {
            var folder = mapper.MapDbFolderQueryToDbFolderInternal(e);
            folder.ShareRecord = e.SharedRecord != null ? securityRecordMapper.MapToInternal(e.SharedRecord) : null;
            yield return folder;
        }
    }

    /// <summary>
    /// Narrows a folder query by the free text and by the structured metadata filter.
    /// Shared by the rooms listing and by the sub-folders listing: the query itself is already limited to the
    /// requested rooms or to the folder, and the tenant is applied centrally by the indexer.
    /// </summary>
    private async Task<IQueryable<DbFolder>> ApplyFolderSearchAsync(IQueryable<DbFolder> q, FilesDbContext filesDbContext, string searchText, MetadataFilter metadataFilter)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        if (!string.IsNullOrEmpty(searchText))
        {
            var (success, searchIds) = await factoryIndexer.TrySelectIdsAsync(s => s.MatchAll(searchText));

            if (success)
            {
                // the string metadata values take part in the general text search: the folders matched by them are
                // united with the folders matched by their titles
                q = await MetadataSearchQuery.ApplyTextSearchAsync(q, filesDbContext, tenantId, FileEntryType.Folder, factoryIndexerFolderMetadata, searchIds, searchText, GetSearchText(searchText),
                    await metadataTemplatesCache.HasTemplatesAsync(), metadataFilter?.IncludeHiddenTemplates ?? false, r => r.Id);
            }
            else if (await metadataTemplatesCache.HasTemplatesAsync())
            {
                var lowerText = GetSearchText(searchText);
                var globalTextIds = MetadataSearchQuery.TemplateTextEntryIds(filesDbContext, tenantId, FileEntryType.Folder, lowerText, metadataFilter?.IncludeHiddenTemplates ?? false);

                q = q.Where(r => r.Title.ToLower().Contains(lowerText) || globalTextIds.Contains(r.Id));
            }
            else
            {
                q = BuildSearch(q, searchText, SearchType.Any);
            }
        }

        return await ApplyMetadataFilterAsync(q, filesDbContext, metadataFilter);
    }

    /// <summary>
    /// Narrows a folder query by the structured metadata filter, see <see cref="MetadataSearchQuery.ApplyFilterAsync{TRow, TDoc}"/>:
    /// the index is asked tenant-wide and the id list is intersected with the query, which is already limited to the
    /// folder, the rooms, the section tags or the share records.
    /// </summary>
    private Task<IQueryable<DbFolder>> ApplyMetadataFilterAsync(IQueryable<DbFolder> q, FilesDbContext filesDbContext, MetadataFilter metadataFilter)
    {
        return MetadataSearchQuery.ApplyFilterAsync(q, filesDbContext, _tenantManager.GetCurrentTenantId(), FileEntryType.Folder, factoryIndexerFolderMetadata, metadataFilter, r => r.Id);
    }

    /// <summary>
    /// The same narrowing for the projections that carry the folder as <see cref="IQueryResult{T}.Entry"/> (the tag listings).
    /// </summary>
    private Task<IQueryable<T>> ApplyMetadataFilterAsync<T>(IQueryable<T> q, FilesDbContext filesDbContext, MetadataFilter metadataFilter)
        where T : IQueryResult<DbFolder>
    {
        return MetadataSearchQuery.ApplyFilterAsync(q, filesDbContext, _tenantManager.GetCurrentTenantId(), FileEntryType.Folder, factoryIndexerFolderMetadata, metadataFilter, r => r.Entry.Id);
    }

    public async Task<int> GetChildFoldersCountAsync(int parentId)
    {
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.CountChildFoldersAsync(parentId);
    }

    public async Task<int> GetFoldersCountAsync(int parentId, FilterType filterType, bool subjectGroup, Guid subjectId, string searchText,
        bool withSubfolders = false, bool excludeSubject = false, int roomId = 0, FolderType parentType = FolderType.DEFAULT, AdditionalFilterOption additionalFilterOption = AdditionalFilterOption.All, List<FolderType> folderType = null,
        MetadataFilter metadataFilter = null)
    {
        if (CheckInvalidFilter(filterType))
        {
            return 0;
        }

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var currentUserId = _authContext.CurrentAccount.ID;
        var tenantId = _tenantManager.GetCurrentTenantId();

        // the shortcut counts the direct children, so it stays off under each of the filters this condition names
        if (filterType == FilterType.None && subjectId == Guid.Empty && string.IsNullOrEmpty(searchText) && !withSubfolders && !excludeSubject && roomId == 0 && (folderType == null || folderType.Count == 0) &&
            metadataFilter is not { IsEmpty: false })
        {
            return await filesDbContext.CountListedFoldersAsync(tenantId, parentId, currentUserId);
        }

        var q = await GetFoldersQueryWithFilters(parentId, null, filterType, subjectGroup, subjectId, searchText, withSubfolders, excludeSubject, roomId, filesDbContext, folderType, metadataFilter);

        q = WithoutRestrictedForUser(q, filesDbContext, tenantId, currentUserId);

        if (additionalFilterOption != AdditionalFilterOption.All)
        {
            q = ApplyAdditionalFolderFilters(q, filesDbContext, parentId, parentType, additionalFilterOption);
        }

        return await q.CountAsync();
    }

    public async IAsyncEnumerable<Folder<int>> GetFoldersAsync(int parentId, OrderBy orderBy, FilterType filterType, bool subjectGroup, Guid subjectID, string searchText, bool withSubfolders = false,
        bool excludeSubject = false, int offset = 0, int count = -1, int roomId = 0, bool containingMyFiles = false, FolderType parentType = FolderType.DEFAULT, bool containingForms = false, List<FolderType> folderType = null,
        MetadataFilter metadataFilter = null)
    {
        if (CheckInvalidFilter(filterType) || count == 0)
        {
            yield break;
        }

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var currentUserId = _authContext.CurrentAccount.ID;
        var tenantId = _tenantManager.GetCurrentTenantId();

        var q = await GetFoldersQueryWithFilters(parentId, orderBy, filterType, subjectGroup, subjectID, searchText, withSubfolders, excludeSubject, roomId, filesDbContext, folderType, metadataFilter);

        q = WithoutRestrictedForUser(q, filesDbContext, tenantId, currentUserId);

        if (containingMyFiles)
        {
            q = ApplyAdditionalFolderFilters(q, filesDbContext, parentId, parentType, AdditionalFilterOption.MyFilesAndFolders);
        }
        if (containingForms && parentType is FolderType.VirtualDataRoom)
        {
            q = ApplyAdditionalFolderFilters(q, filesDbContext, parentId, parentType, AdditionalFilterOption.FormsWithFillingRole);
        }
        q = q.Skip(offset);

        if (count > 0)
        {
            q = q.Take(count);
        }

        await foreach (var e in FromQuery(filesDbContext, q).AsAsyncEnumerable())
        {
            yield return mapper.MapDbFolderQueryToDbFolderInternal(e);
        }
    }

    /// <summary>
    /// A listing leaves out the folders the user has a Restrict record of their own on; the list of folders and
    /// their count both go through here, so the count is the length of the whole list.
    /// </summary>
    // Not precompiled on purpose: a filter added to the folder query the caller composes per call.
    private static IQueryable<DbFolder> WithoutRestrictedForUser(IQueryable<DbFolder> q, FilesDbContext filesDbContext, int tenantId, Guid userId)
    {
        return q.Where(r => !filesDbContext.Security.Any(x => x.TenantId == tenantId && x.InternalEntryId == r.Id && x.EntryType == FileEntryType.Folder && x.Share == FileShare.Restrict && x.Subject == userId));
    }

    public async Task<int> GetSharedFoldersCountAsync(int parentId)
    {
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var q = GetSharedFoldersQuery(parentId, filesDbContext);

        return await q.CountAsync();
    }

    public async IAsyncEnumerable<Folder<int>> GetSharedFoldersAsync(int parentId, int offset = 0, int count = -1)
    {
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var q = GetSharedFoldersQuery(parentId, filesDbContext);

        q = q.Skip(offset);

        if (count > 0)
        {
            q = q.Take(count);
        }

        var result = FromQuery(filesDbContext, q);

        await foreach (var e in result.AsAsyncEnumerable())
        {
            yield return mapper.MapDbFolderQueryToDbFolderInternal(e);
        }
    }

    public async Task<FilesStatisticsResultDto> GetFilesUsedSpace()
    {
        var fileRootFolders = new List<FolderType> { FolderType.USER, FolderType.Archive, FolderType.TRASH, FolderType.VirtualRooms, FolderType.RoomTemplates, FolderType.DefaultTemplates, FolderType.AiHub, FolderType.Forms };
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var tenantId = _tenantManager.GetCurrentTenantId();
        var result = new FilesStatisticsResultDto();
        await foreach (var rootFolder in filesDbContext.FolderTypeUsedSpaceAsync(tenantId, fileRootFolders))
        {
            switch (rootFolder.FolderType)
            {
                case FolderType.USER:
                    result.MyDocumentsUsedSpace = new FilesStatisticsFolder
                    {
                        Title = FilesUCResource.Files,
                        UsedSpace = rootFolder.UsedSpace
                    };
                    break;
                case FolderType.Archive:
                    result.ArchiveUsedSpace = new FilesStatisticsFolder
                    {
                        Title = FilesUCResource.Archive,
                        UsedSpace = rootFolder.UsedSpace
                    };
                    break;
                case FolderType.TRASH:
                    result.TrashUsedSpace = new FilesStatisticsFolder
                    {
                        Title = FilesUCResource.Trash,
                        UsedSpace = rootFolder.UsedSpace
                    };
                    break;
                case FolderType.VirtualRooms:
                    result.RoomsUsedSpace = new FilesStatisticsFolder
                    {
                        Title = FilesUCResource.VirtualRooms,
                        UsedSpace = rootFolder.UsedSpace
                    };
                    break;
                case FolderType.AiHub:
                    result.AiAgentsUsedSpace = new FilesStatisticsFolder
                    {
                        Title = FilesUCResource.AiAgents,
                        UsedSpace = rootFolder.UsedSpace
                    };
                    break;
                case FolderType.Forms:
                    result.FormsUsedSpace = new FilesStatisticsFolder
                    {
                        Title = FilesUCResource.Forms,
                        UsedSpace = rootFolder.UsedSpace
                    };
                    break;
            }
        }
        return result;
    }
    public virtual async Task<bool> ContainsFormsInFolder(Folder<int> folder)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        return await filesDbContext.ContainsFormsInFolder(tenantId, folder.Id);
    }

    public async IAsyncEnumerable<Folder<int>> GetFoldersAsync(IEnumerable<int> folderIds, IEnumerable<int> excludeParentIds = null, FilterType filterType = FilterType.None, bool subjectGroup = false, Guid? subjectID = null, string searchText = "", bool searchSubfolders = false, bool checkShare = true, bool excludeSubject = false,
        MetadataFilter metadataFilter = null)
    {
        if (CheckInvalidFilter(filterType))
        {
            yield break;
        }

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var q = GetFolderQuery(filesDbContext, r => folderIds.Contains(r.Id));

        if (excludeParentIds != null && excludeParentIds.Any())
        {
            q = q.Where(r => !filesDbContext.Tree.Any(t => t.FolderId == r.ParentId && excludeParentIds.Contains(r.ParentId) && t.Level == 0));
        }

        if (searchSubfolders)
        {
            q = GetFolderQuery(filesDbContext)
                .Join(filesDbContext.Tree, r => r.Id, a => a.FolderId, (folder, tree) => new { folder, tree })
                .Where(r => folderIds.Contains(r.tree.ParentId))
                .Select(r => r.folder);
        }

        if (!string.IsNullOrEmpty(searchText))
        {
            var (success, searchIds) = await factoryIndexer.TrySelectIdsAsync(s =>
                                                searchSubfolders
                                                    ? s.MatchAll(searchText)
                                                    : s.MatchAll(searchText).In(r => r.Id, folderIds.ToArray()));
            q = success ? q.Where(r => searchIds.Contains(r.Id)) : BuildSearch(q, searchText, SearchType.Any);
        }

        q = await ApplyMetadataFilterAsync(q, filesDbContext, metadataFilter);

        if (subjectID.HasValue && subjectID != Guid.Empty)
        {
            if (subjectGroup)
            {
                var users = (await _userManager.GetUsersByGroupAsync(subjectID.Value)).Select(u => u.Id).ToArray();
                q = q.Where(r => users.Contains(r.CreateBy));
            }
            else
            {
                q = excludeSubject ? q.Where(r => r.CreateBy != subjectID) : q.Where(r => r.CreateBy == subjectID);
            }
        }

        await foreach (var e in FromQuery(filesDbContext, q).AsAsyncEnumerable())
        {
            yield return mapper.MapDbFolderQueryToDbFolderInternal(e);
        }
    }

    public virtual async IAsyncEnumerable<Folder<int>> GetParentFoldersAsync(int folderId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var query = filesDbContext.DbFolderQueriesAsync(tenantId, folderId);

        await foreach (var e in query)
        {
            yield return mapper.MapDbFolderQueryToDbFolderInternal(e);
        }
    }

    /// <summary>
    /// The chains <see cref="GetParentFoldersAsync"/> returns for each of <paramref name="folderIds"/>, read with one
    /// query. A folder that has no chain (it is not stored, or belongs to another tenant) has no entry in the result.
    /// A folder that several chains pass through is one object in all of them.
    /// </summary>
    protected async Task<Dictionary<int, List<Folder<int>>>> ReadParentFoldersOfManyAsync(IReadOnlyCollection<int> folderIds)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        var chains = new Dictionary<int, List<Folder<int>>>(folderIds.Count);
        var folders = new Dictionary<int, Folder<int>>();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        await foreach (var e in filesDbContext.DbFolderChainsAsync(tenantId, folderIds))
        {
            if (!chains.TryGetValue(e.ChainOf, out var chain))
            {
                chain = [];
                chains.Add(e.ChainOf, chain);
            }

            if (!folders.TryGetValue(e.Folder.Id, out var folder))
            {
                folder = mapper.MapDbFolderQueryToDbFolderInternal(e);
                folders.Add(e.Folder.Id, folder);
            }

            chain.Add(folder);
        }

        return chains;
    }

    public async Task<int> SaveFolderAsync(Folder<int> folder, IEnumerable<Folder<int>> children)
    {
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var strategy = filesDbContext.Database.CreateExecutionStrategy();

        var folderId = folder.Id;
        var metadataInheritedIds = new List<int>();

        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await filesDbContext.Database.BeginTransactionAsync();

            // a retried transaction must not report the ids of the rolled-back attempt
            metadataInheritedIds.Clear();

            var saved = await InternalSaveFolderToDbAsync(filesDbContext, folder);
            folderId = saved.Id;

            if (saved.MetadataInherited)
            {
                metadataInheritedIds.Add(folderId);
            }

            foreach (var child in children)
            {
                child.ParentId = folderId;

                var savedChild = await InternalSaveFolderToDbAsync(filesDbContext, child);

                if (savedChild.MetadataInherited)
                {
                    metadataInheritedIds.Add(savedChild.Id);
                }
            }

            await tx.CommitAsync();
        });

        await IndexInheritedMetadataAsync(metadataInheritedIds);

        await PublishFolderIndexEventAsync(folder);

        foreach (var child in children)
        {
            await PublishFolderIndexEventAsync(child);
        }

        return folderId;
    }

    public Task<int> SaveFolderAsync(Folder<int> folder)
    {
        return SaveFolderAsync(folder, null, null);
    }

    private async Task<int> SaveFolderAsync(Folder<int> folder, IDbContextTransaction transaction, FilesDbContext dbContext)
    {
        ArgumentNullException.ThrowIfNull(folder);

        var folderId = folder.Id;
        var metadataInherited = false;

        if (transaction == null)
        {
            await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
            var strategy = filesDbContext.Database.CreateExecutionStrategy();

            await strategy.ExecuteAsync(async () =>
            {
                await using var tx = await filesDbContext.Database.BeginTransactionAsync();

                (folderId, metadataInherited) = await InternalSaveFolderToDbAsync(filesDbContext, folder);

                await tx.CommitAsync();
            });
        }
        else
        {
            // A live transaction was passed in: the caller owns the commit, so we must not
            // publish the index event here — the surrounding transaction is not committed yet.
            // The caller publishes it after tx.CommitAsync(). This path creates the system (bunch)
            // folders only, which have no cascading ancestors, so there is no inherited metadata to index.
            return (await InternalSaveFolderToDbAsync(dbContext, folder)).Id;
        }

        if (metadataInherited)
        {
            await IndexInheritedMetadataAsync([folderId]);
        }

        await PublishFolderIndexEventAsync(folder);

        return folderId;
    }

    public async Task<int> SaveThreadFolderAsync(Folder<int> folder, Guid threadId, ThreadFolderKind kind)
    {
        ArgumentNullException.ThrowIfNull(folder);

        var tenantId = _tenantManager.GetCurrentTenantId();
        var folderId = 0;
        var metadataInherited = false;

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var strategy = filesDbContext.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await filesDbContext.Database.BeginTransactionAsync();

            (folderId, metadataInherited) = await InternalSaveFolderToDbAsync(filesDbContext, folder);

            var attached = kind == ThreadFolderKind.Artifacts
                ? await filesDbContext.SetThreadArtifactsFolderAsync(tenantId, threadId, folderId)
                : await filesDbContext.SetThreadAttachmentsFolderAsync(tenantId, threadId, folderId);

            if (attached == 0)
            {
                await tx.RollbackAsync();
                folderId = 0;

                return;
            }

            await tx.CommitAsync();
        });

        if (folderId == 0)
        {
            return 0;
        }

        if (metadataInherited)
        {
            await IndexInheritedMetadataAsync([folderId]);
        }

        await PublishFolderIndexEventAsync(folder);

        return folderId;
    }

    public async Task<AiAgentConversion> ConvertAiAgentAsync(int roomId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        var currentAccount = _authContext.CurrentAccount.ID;
        AiAgentConversion conversion = null;

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var strategy = filesDbContext.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            conversion = null;

            var room = await GetFolderAsync(roomId);
            if (room is not { FolderType: FolderType.AiRoom })
            {
                return;
            }

            await using var context = await _dbContextFactory.CreateDbContextAsync();
            await using var tx = await context.Database.BeginTransactionAsync();

            var knowledgeFolder = await context.AiAgentKnowledgeFolderAsync(tenantId, roomId);
            var fileIds = knowledgeFolder == null ? [] : await context.AiAgentKnowledgeFileIdsAsync(tenantId, knowledgeFolder.Id).ToListAsync();
            var knowledge = fileIds.Count > 0 ? knowledgeFolder : null;

            var roomTitle = knowledge != null ? AiAgentMigrationTitle.Compose(room.Title, knowledge.Title) : null;

            if (await context.ClaimAiAgentRoomAsync(tenantId, roomId, roomTitle, currentAccount, DateTime.UtcNow) == 0)
            {
                await tx.RollbackAsync();

                return;
            }

            await context.ResetAiAgentRoomSettingsAsync(tenantId, roomId);

            var project = _serviceProvider.GetService<Folder<int>>();
            project.ParentId = room.ParentId;
            project.Title = room.Title;
            project.FolderType = FolderType.AiProjectRoom;
            project.CreateBy = room.CreateBy;
            project.CreateOn = room.CreateOn;
            project.SettingsColor = room.SettingsColor;
            project.SettingsCover = room.SettingsCover;
            project.SettingsQuota = TenantEntityQuotaSettings.DefaultQuotaValue;

            var (projectId, _) = await InternalSaveFolderToDbAsync(context, project);

            await context.MoveAiAgentThreadsAsync(tenantId, roomId, projectId);
            await context.MoveAiAgentAssignmentsAsync(tenantId, roomId, projectId);
            await context.MoveAiAgentToolPrefsAsync(tenantId, roomId, projectId);
            await context.MoveAiAgentMcpServersAsync(tenantId, roomId, projectId);
            await context.MoveAiAgentPreferencesAsync(tenantId, roomId, projectId);

            var shares = await context.AiAgentMemberSharesAsync(tenantId, roomId).ToListAsync();

            context.Security.AddRange(await GetProjectMembersAsync(shares, projectId, room.CreateBy));
            await context.SaveChangesAsync();

            await context.DeleteAiAgentRoomSharesAsync(tenantId, roomId);

            TagType[] tagsToMove = [TagType.Custom, TagType.Pin];
            TagType[] tagsToDrop = [TagType.Recent, TagType.New];

            await context.MoveAiAgentTagLinksAsync(tenantId, roomId.ToString(), projectId.ToString(), tagsToMove);
            await context.DeleteAiAgentTagLinksAsync(tenantId, roomId.ToString(), tagsToDrop);

            if (knowledge != null)
            {
                int[] knowledgeIds = [knowledge.Id];
                string[] knowledgeKeys = [knowledge.Id.ToString()];

                await context.DeleteAiAgentFileSharesAsync(tenantId, fileIds);
                await context.MoveAiAgentKnowledgeFilesAsync(tenantId, fileIds, knowledge.Id, roomId, DateTime.UtcNow);

                // the Knowledge folder goes with every row DeleteFolderAsync removes for a folder that an agent's Knowledge folder can have;
                // DeleteOrderAsync is the query that removes its tree rows
                await context.DeleteOrderAsync(knowledgeIds);
                await context.DeleteTagLinksAsync(tenantId, knowledgeKeys);
                await context.DeleteFilesSecurityAsync(tenantId, knowledgeIds);
                await context.DeleteOrderByFolderIdsAsync(tenantId, knowledgeIds);
                await context.DeleteAuditReferencesByFolderIdsAsync(knowledgeIds);
                await context.DeleteAiAgentKnowledgeFolderAsync(tenantId, knowledge.Id);
                await context.ChangeFoldersCountAsync(tenantId, roomId, -1);

                context.AiProjectRooms.Add(new DbFilesAiProjectRoom { TenantId = tenantId, ProjectId = projectId, RoomId = roomId });
                await context.SaveChangesAsync();
            }

            await tx.CommitAsync();

            conversion = new AiAgentConversion(projectId, knowledge?.Id, fileIds);
        });

        return conversion;

        async Task<List<DbFilesSecurity>> GetProjectMembersAsync(List<DbFilesSecurity> shares, int projectId, Guid ownerId)
        {
            var members = new Dictionary<Guid, DbFilesSecurity>();
            var timeStamp = DateTime.UtcNow;

            foreach (var share in shares.Where(s => s.SubjectType == SubjectType.User))
            {
                var role = AiAgentMigrationAccess.ToProjectRole(share.Share);

                if (role == null || share.Subject == ownerId || await _userManager.IsGuestAsync(share.Subject))
                {
                    continue;
                }

                members[share.Subject] = NewMember(share.Subject, role.Value, share.Owner);
            }

            foreach (var share in shares.Where(s => s.SubjectType == SubjectType.Group))
            {
                if (AiAgentMigrationAccess.ToProjectRole(share.Share) == null)
                {
                    continue;
                }

                foreach (var user in await _userManager.GetUsersByGroupAsync(share.Subject))
                {
                    if (user.Id == ownerId || members.ContainsKey(user.Id) || await _userManager.IsGuestAsync(user))
                    {
                        continue;
                    }

                    members[user.Id] = NewMember(user.Id, FileShare.ContentCreator, share.Owner);
                }
            }

            return [.. members.Values];

            DbFilesSecurity NewMember(Guid userId, FileShare role, Guid grantedBy)
            {
                return new DbFilesSecurity
                {
                    TenantId = tenantId,
                    EntryId = projectId.ToString(),
                    InternalEntryId = projectId,
                    EntryType = FileEntryType.Folder,
                    SubjectType = SubjectType.User,
                    Subject = userId,
                    Owner = grantedBy,
                    Share = role,
                    TimeStamp = timeStamp
                };
            }
        }
    }

    private async Task PublishFolderIndexEventAsync(Folder<int> folder)
    {
        if (folder.FolderType is FolderType.DEFAULT or FolderType.Ai or FolderType.BUNCH || folder.IsRoom)
        {
            await PublishIndexEventAsync(new FolderIndexIntegrationEvent(folder.CreateBy, _tenantManager.GetCurrentTenantId())
            {
                FolderId = folder.Id,
                Action = FolderIndexAction.Index
            });
        }
    }

    private async Task PublishIndexEventAsync(FolderIndexIntegrationEvent @event)
    {
        try
        {
            await eventBus.PublishAsync(@event);
        }
        catch (Exception e)
        {
            logger.WarningPublishFolderIndexEvent(@event.Action, @event.FolderId, @event.FolderIds is null ? null : string.Join(",", @event.FolderIds), e);
        }
    }

    /// <summary>
    /// A new folder inherits the cascading metadata of its ancestors inside the save transaction (see
    /// <see cref="FilesDbContext.ApplyMetadataCascadeLinksAsync(int, int, FileEntryType, int, Guid)"/>). The inherited
    /// values are visible to the SQL fallback at once, but the metadata search document has to be built here: the worker's
    /// <c>FolderIndexAction.Index</c> handler refreshes the folder document only, so without this call a sub-folder created
    /// in a cascading room would be missing from the metadata filter until an unrelated reindex.
    /// </summary>
    private async Task IndexInheritedMetadataAsync(IReadOnlyCollection<int> folderIds)
    {
        if (folderIds.Count > 0)
        {
            await metadataIndexHelper.IndexEntriesAsync(FileEntryType.Folder, folderIds);
        }
    }

    /// <summary>
    /// The skills of the AI chat are the Markdown files of an Instructions room, so no ordinary folder carries a
    /// special type any more: a folder that was typed as the former <c>.ai</c> skills folder becomes a plain one
    /// the next time it is saved, moved or renamed.
    /// </summary>
    private static ValueTask<FolderType> ResolveFolderTypeAsync(FilesDbContext filesDbContext, int tenantId, int folderId, int parentId, string title, FolderType folderType)
    {
        return ValueTask.FromResult(folderType is FolderType.Ai ? FolderType.DEFAULT : folderType);
    }

    private async Task<(int Id, bool MetadataInherited)> InternalSaveFolderToDbAsync(FilesDbContext filesDbContext, Folder<int> folder)
    {
        folder.Title = Global.ReplaceInvalidCharsAndTruncate(folder.Title);

        folder.ModifiedOn = _tenantUtil.DateTimeNow();
        folder.ModifiedBy = _authContext.CurrentAccount.ID;

        if (folder.CreateOn == default)
        {
            folder.CreateOn = _tenantUtil.DateTimeNow();
        }
        if (folder.CreateBy == Guid.Empty)
        {
            folder.CreateBy = _authContext.CurrentAccount.ID;
        }

        var isNew = false;
        var metadataInherited = false;

        var tenantId = _tenantManager.GetCurrentTenantId();
        var toUpdate = folder.Id != 0 ? await filesDbContext.FolderForUpdateAsync(tenantId, folder.Id) : null;

        if (toUpdate != null)
        {
            if (!string.Equals(toUpdate.Title, folder.Title, StringComparison.Ordinal))
            {
                toUpdate.Title = folder.Title;
                toUpdate.FolderType = await ResolveFolderTypeAsync(filesDbContext, tenantId, toUpdate.Id, toUpdate.ParentId, toUpdate.Title, toUpdate.FolderType);
            }

            toUpdate.CreateBy = folder.CreateBy;
            toUpdate.ModifiedOn = _tenantUtil.DateTimeToUtc(folder.ModifiedOn);
            toUpdate.ModifiedBy = folder.ModifiedBy;
            folder.FolderType = toUpdate.FolderType;

            if (toUpdate.FolderType.IsRoom())
            {
                toUpdate.Settings = new DbRoomSettings
                {
                    RoomId = toUpdate.Id,
                    TenantId = tenantId,
                    Private = folder.SettingsPrivate,
                    HasLogo = folder.SettingsHasLogo,
                    Color = folder.SettingsColor,
                    Cover = folder.SettingsCover,
                    Indexing = folder.SettingsIndexing,
                    DenyDownload = folder.SettingsDenyDownload,
                    Watermark = folder.SettingsWatermark.Map(),
                    Quota = folder.SettingsQuota,
                    Lifetime = folder.SettingsLifetime.Map(),
                    SaveFormAsXLSX = folder.SettingsSaveFormAsXLSX,
                    SendFormToExternalDB = folder.SettingsSendFormToExternalDB
                };

                if (folder.IsAgent && folder.ChatSettings != null)
                {
                    toUpdate.Settings.ChatSettings = new DbRoomChatSettings
                    {
                        RoomId = toUpdate.Id,
                        TenantId = tenantId,
                        ChatProviderId = folder.ChatSettings.ProviderId,
                        ChatParameters = new ChatParameters
                        {
                            ModelId = folder.ChatSettings.ModelId,
                            Prompt = folder.ChatSettings.Prompt
                        }
                    };
                }
            }

            filesDbContext.Update(toUpdate);

            await filesDbContext.SaveChangesAsync();
        }
        else
        {
            isNew = true;
            folder.FolderType = await ResolveFolderTypeAsync(filesDbContext, tenantId, folder.Id, folder.ParentId, folder.Title, folder.FolderType);
            var newFolder = new DbFolder
            {
                Id = 0,
                ParentId = folder.ParentId,
                Title = folder.Title,
                CreateOn = _tenantUtil.DateTimeToUtc(folder.CreateOn),
                CreateBy = folder.CreateBy,
                ModifiedOn = _tenantUtil.DateTimeToUtc(folder.ModifiedOn),
                ModifiedBy = folder.ModifiedBy,
                FolderType = folder.FolderType,
                TenantId = tenantId
            };

            if (newFolder.FolderType.IsRoom())
            {
                newFolder.Settings = new DbRoomSettings
                {
                    RoomId = newFolder.Id,
                    TenantId = tenantId,
                    Private = folder.SettingsPrivate,
                    HasLogo = folder.SettingsHasLogo,
                    Color = folder.SettingsColor,
                    Cover = folder.SettingsCover,
                    Indexing = folder.SettingsIndexing,
                    DenyDownload = folder.SettingsDenyDownload,
                    Watermark = folder.SettingsWatermark.Map(),
                    Quota = folder.SettingsQuota,
                    Lifetime = folder.SettingsLifetime.Map(),
                    SaveFormAsXLSX = folder.SettingsSaveFormAsXLSX,
                    SendFormToExternalDB = folder.SettingsSendFormToExternalDB,
                };

                if (folder.IsAgent && folder.ChatSettings != null)
                {
                    newFolder.Settings.ChatSettings = new DbRoomChatSettings
                    {
                        RoomId = newFolder.Id,
                        TenantId = tenantId,
                        ChatProviderId = folder.ChatSettings.ProviderId,
                        ChatParameters = new ChatParameters
                        {
                            ModelId = folder.ChatSettings.ModelId,
                            Prompt = folder.ChatSettings.Prompt
                        }
                    };
                }
            }

            var entityEntry = await filesDbContext.Folders.AddAsync(newFolder);
            newFolder = entityEntry.Entity;
            await filesDbContext.SaveChangesAsync();

            folder.Id = newFolder.Id;

            //itself link
            List<DbFolderTree> treeToAdd =
            [
                new() { FolderId = folder.Id, ParentId = folder.Id, Level = 0 }
            ];

            //full path to root
            treeToAdd.AddRange(await filesDbContext.FolderTreeAsync(folder.Id, folder.ParentId).ToListAsync());
            await filesDbContext.AddRangeAsync(treeToAdd);
            await filesDbContext.SaveChangesAsync();

            // without a template there is no link to inherit: the tenants without metadata skip the two lookups
            if (await metadataTemplatesCache.HasTemplatesAsync())
            {
                metadataInherited = await filesDbContext.ApplyMetadataCascadeLinksAsync(tenantId, folder.Id, FileEntryType.Folder, folder.ParentId, folder.CreateBy);
            }
        }

        if (isNew)
        {
            await IncrementCountAsync(filesDbContext, folder.ParentId, tenantId, FileEntryType.Folder);
            await SetCustomOrder(filesDbContext, folder.Id, folder.ParentId);
        }

        return (folder.Id, metadataInherited);
    }

    public async Task<int> SetWatermarkSettings(WatermarkSettings watermarkSettings, Folder<int> room)
    {
        ArgumentNullException.ThrowIfNull(room);

        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var roomSettings = await filesDbContext.RoomSettingsAsync(tenantId, room.Id);

        if (roomSettings != null)
        {
            roomSettings.Watermark = watermarkSettings.Map();
            filesDbContext.Update(roomSettings);
            await filesDbContext.SaveChangesAsync();
        }

        return room.Id;
    }

    public async Task<Folder<int>> DeleteLifetimeSettings(Folder<int> room)
    {
        ArgumentNullException.ThrowIfNull(room);

        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var roomSettings = await filesDbContext.RoomSettingsAsync(tenantId, room.Id);

        if (roomSettings?.Lifetime != null)
        {
            roomSettings.Lifetime = null;
            filesDbContext.Update(roomSettings);
            await filesDbContext.SaveChangesAsync();
        }

        return room;
    }

    public async IAsyncEnumerable<Folder<int>> GetFoldersByTagAsync(Guid tagOwner, IEnumerable<TagType> tagType, FilterType filterType, bool subjectGroup, Guid subjectId, string searchText, bool excludeSubject, Location? location, int trashId, List<FolderType> folderType, OrderBy orderBy, int offset, int count,
        MetadataFilter metadataFilter = null)
    {
        if (CheckInvalidFilter(filterType))
        {
            yield break;
        }

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var q = GetFoldersByTagQuery(filesDbContext, tagOwner, tagType, location, trashId, folderType);

        q = await GetFoldersQueryWithFilters(q, subjectGroup, subjectId, searchText, excludeSubject);
        q = await ApplyMetadataFilterAsync(q, filesDbContext, metadataFilter);

        q = orderBy == null
            ? q
            : orderBy.SortedBy switch
            {
                SortedByType.Author => orderBy.IsAsc ? q.OrderBy(r => r.Entry.CreateBy) : q.OrderByDescending(r => r.Entry.CreateBy),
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

        await foreach (var folder in FromQuery(filesDbContext, q).AsAsyncEnumerable())
        {
            yield return mapper.MapDbFolderQueryToDbFolderInternal(folder);
        }
    }

    private IQueryable<FolderByTagQuery> GetFoldersByTagQuery(FilesDbContext filesDbContext, Guid tagOwner, IEnumerable<TagType> tagType, Location? location, int? trashId, List<FolderType> folderType)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        var initQuery = filesDbContext.Tag
            .Where(x => x.TenantId == tenantId && x.Owner == tagOwner && tagType.Contains(x.Type))
            .Join(filesDbContext.TagLink, t => new { t.Id, EntryType = FileEntryType.Folder, TenantId = tenantId }, l => new { Id = l.TagId, l.EntryType, l.TenantId }, (t, l) => new { t, l })
            .Join(filesDbContext.Folders, x => new { Id = Convert.ToInt32(x.l.EntryId), TenantId = tenantId }, f => new { f.Id, f.TenantId }, (x, f) => new { f, x.l, x.t });

        if (trashId != 0)
        {
            initQuery = initQuery.Where(r => !filesDbContext.Tree.Any(a => a.FolderId == r.f.ParentId && a.ParentId == trashId));
        }

        if (folderType is { Count: > 0 })
        {
            initQuery = initQuery.Where(r => filesDbContext.Tree.Any(a => a.FolderId == r.f.ParentId &&
                filesDbContext.Folders.Any(f => f.Id == a.ParentId && f.TenantId == tenantId && folderType.Contains(f.FolderType))));
        }

        var query = initQuery.Select(x => new FolderByTagQuery
        {
            Entry = x.f,
            Tag = x.t.Type,
            LastOpened = x.l.CreateOn,
            Security = filesDbContext.Security
                .FirstOrDefault(s => s.TenantId == tenantId &&
                                     s.EntryType == FileEntryType.Folder &&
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

    private async Task<IQueryable<T>> GetFoldersQueryWithFilters<T>(IQueryable<T> q, bool subjectGroup, Guid subjectId, string searchText, bool excludeSubject)
        where T : IQueryResult<DbFolder>
    {
        if (!string.IsNullOrEmpty(searchText))
        {
            var (success, searchIds) = await factoryIndexer.TrySelectIdsAsync(s => s.MatchAll(searchText));
            q = success ? q.Where(r => searchIds.Contains(r.Entry.Id)) : BuildSearch<T, DbFolder>(q, searchText, SearchType.Any);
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


        return q;
    }

    public async Task DeleteFolderAsync(int folderId)
    {
        if (folderId == 0)
        {
            throw new ArgumentNullException(nameof(folderId));
        }

        var tenantId = _tenantManager.GetCurrentTenantId();
        List<int> deletedFolderIds = null;
        List<int> deletedKnowledgeWebsiteIds = null;

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var strategy = filesDbContext.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            await using var context = await _dbContextFactory.CreateDbContextAsync();
            await using var tx = await context.Database.BeginTransactionAsync();
            var subfolders = await filesDbContext.SubfolderIdsAsync(folderId).ToListAsync();

            if (!subfolders.Contains(folderId))
            {
                subfolders.Add(folderId); // chashed folder_tree
            }

            var folderToDelete = await filesDbContext.DbFoldersForDeleteAsync(tenantId, subfolders).ToListAsync();

            // the rows read for the delete hold the parent of the folder: 0 when the folder is gone, as a read of its own gave
            var parent = folderToDelete.Find(f => f.Id == folderId)?.ParentId ?? 0;

            deletedFolderIds = folderToDelete.Select(f => f.Id).ToList();
            var deletedKnowledgeRoomIds = folderToDelete.Where(f => f.FolderType == FolderType.KnowledgeRoom).Select(f => f.Id).ToList();

            context.Folders.RemoveRange(folderToDelete);

            await filesDbContext.DeleteOrderAsync(subfolders);

            var subfoldersStrings = subfolders.Select(r => r.ToString()).ToList();

            // A tag is left without links here only when this delete removed links. The sweep takes every tag of
            // the portal that has no link, also one that another path left without links: when no link is removed
            // here, such a tag waits for the sweep of the next delete of files or of a folder that removes links.
            if (await filesDbContext.DeleteTagLinksAsync(tenantId, subfoldersStrings) > 0)
            {
                await filesDbContext.DeleteTagsAsync(tenantId);
            }

            await filesDbContext.DeleteTagLinkByTagOriginAsync(tenantId, folderId.ToString(), subfoldersStrings);

            await filesDbContext.DeleteTagOriginAsync(tenantId, folderId.ToString(), subfoldersStrings);

            // The key material of the links of these folders goes first: their share records tell which links they are.
            await filesDbContext.DeleteShareLinkSecretWrapsOfEntriesAsync(tenantId, subfolders, FileEntryType.Folder);
            await filesDbContext.DeleteShareLinkKeysOfEntriesAsync(tenantId, subfolders, FileEntryType.Folder);
            await filesDbContext.DeleteFilesSecurityAsync(tenantId, subfolders.Select(r => r));

            // subtree-wide cleanups: the cascade removes every subfolder row,
            // so the related records of subfolders must go too, not only the root ones
            await filesDbContext.DeleteBunchObjectsByIdsAsync(tenantId, subfoldersStrings);

            await filesDbContext.DeleteOrderByFolderIdsAsync(tenantId, subfolders);

            await filesDbContext.DeleteAuditReferencesByFolderIdsAsync(subfolders);
            await filesDbContext.DeleteThreadsByFolderIdsAsync(tenantId, subfolders);
            await filesDbContext.DeleteAssignmentsByFolderIdsAsync(tenantId, subfolders);
            await filesDbContext.DeleteMcpServerToolPrefsByFolderIdsAsync(tenantId, subfolders);
            await filesDbContext.DeleteMcpServersByFolderIdsAsync(tenantId, subfolders);
            await filesDbContext.DeleteRoomGroupRefByFolderIdsAsync(tenantId, subfolders);
            await filesDbContext.DeleteMetadataLinksByEntriesAsync(tenantId, subfolders, FileEntryType.Folder);
            await filesDbContext.DeleteMetadataValuesByEntriesAsync(tenantId, subfolders, FileEntryType.Folder);

            switch (folderToDelete.Find(f => f.Id == folderId)?.FolderType)
            {
                case FolderType.AiProjectRoom:
                    await filesDbContext.DeleteAiProjectRoomsByProjectAsync(tenantId, folderId);
                    break;
                case FolderType.InstructionsRoom or FolderType.KnowledgeRoom:
                    await filesDbContext.DeleteAiProjectRoomsByRoomAsync(tenantId, folderId);
                    break;
            }

            deletedKnowledgeWebsiteIds = [];
            if (deletedKnowledgeRoomIds.Count > 0)
            {
                await context.MarkKnowledgeWebsitesDeletedByRoomsAsync(tenantId, deletedKnowledgeRoomIds);
                deletedKnowledgeWebsiteIds = await context.DeletedKnowledgeWebsiteIdsByRoomsAsync(tenantId, deletedKnowledgeRoomIds).ToListAsync();
            }

            await context.SaveChangesAsync();
            await tx.CommitAsync();
            await RecalculateFoldersCountAsync(parent, tenantId);

        });

        if (deletedFolderIds is { Count: > 0 })
        {
            await PublishIndexEventAsync(new FolderIndexIntegrationEvent(_authContext.CurrentAccount.ID, tenantId)
            {
                FolderIds = deletedFolderIds,
                Action = FolderIndexAction.Delete
            });
        }

        foreach (var websiteId in deletedKnowledgeWebsiteIds)
        {
            try
            {
                await eventBus.PublishAsync(new KnowledgeWebsiteVectorsDeletionIntegrationEvent(_authContext.CurrentAccount.ID, tenantId)
                {
                    WebsiteId = websiteId
                });
            }
            catch (Exception e)
            {
                logger.WarningKnowledgeWebsiteVectorsDeletionNotQueued(websiteId, e);
            }
        }
    }

    public async Task<TTo> MoveFolderAsync<TTo>(int folderId, TTo toFolderId, string newTitle, CancellationToken? cancellationToken)
    {
        if (toFolderId is int tId)
        {
            return IdConverter.Convert<TTo>(await MoveFolderCoreAsync(folderId, tId, newTitle, null));
        }

        if (toFolderId is string tsId)
        {
            return IdConverter.Convert<TTo>(await MoveFolderAsync(folderId, tsId, cancellationToken));
        }

        throw new NotImplementedException();
    }

    public Task<int> MoveFolderAsync(int folderId, int toFolderId, CancellationToken? cancellationToken)
    {
        return MoveFolderCoreAsync(folderId, toFolderId, null, null);
    }

    public Task<int> MoveFolderAsync(int folderId, int toFolderId, string newTitle, Func<FilesDbContext, Task> inTransaction)
    {
        return MoveFolderCoreAsync(folderId, toFolderId, newTitle, inTransaction);
    }

    /// <summary>
    /// Moves the folder; a non-null <paramref name="newTitle"/> is stored in the same update, so the folder
    /// arrives under it instead of being renamed afterwards. A non-null <paramref name="inTransaction"/> runs on the context
    /// of the move right before its commit.
    /// </summary>
    private async Task<int> MoveFolderCoreAsync(int folderId, int toFolderId, string newTitle, Func<FilesDbContext, Task> inTransaction)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        var title = newTitle == null ? null : Global.ReplaceInvalidCharsAndTruncate(newTitle);
        var currentAccount = _authContext.CurrentAccount.ID;
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var strategy = filesDbContext.Database.CreateExecutionStrategy();
        var trashIdTask = globalFolder.GetFolderTrashAsync(daoFactory);
        var movedFolderHasContent = false;
        var movedFolderInherited = false;
        await strategy.ExecuteAsync(async () =>
        {
            await using var context = await _dbContextFactory.CreateDbContextAsync();
            await using var tx = await context.Database.BeginTransactionAsync();
            var folder = await GetFolderAsync(folderId);
            var oldParentId = folder.ParentId;
            movedFolderHasContent = folder.FoldersCount > 0 || folder.FilesCount > 0;

            if (folder.FolderType is not (FolderType.DEFAULT or FolderType.Ai or FolderType.FormFillingFolderInProgress or FolderType.FormFillingFolderDone) &&
                !folder.IsRoom)
            {
                throw new ArgumentException("It is forbidden to move the System folder.", nameof(folderId));
            }

            var toCounterFolderId = toFolderId;
            var fromCounterFolderId = folder.ParentId;

            if (folder.FolderType == FolderType.FillingFormsRoom)
            {
                // the counter of a form filling room is kept on the Forms root folder, not on the VirtualRooms root;
                // the Forms root is resolved before the move so that the counter transfer performed on its lazy creation
                // still sees the room at its old place
                var virtualRoomsFolderId = await GetFolderIDVirtualRooms(false);

                if (toCounterFolderId == virtualRoomsFolderId)
                {
                    toCounterFolderId = await GetFolderIDFormsAsync(true);
                }

                if (fromCounterFolderId == virtualRoomsFolderId)
                {
                    fromCounterFolderId = await GetFolderIDFormsAsync(true);
                }
            }

            var trashId = await trashIdTask;
            var folderType = await ResolveFolderTypeAsync(filesDbContext, tenantId, folderId, toFolderId, title ?? folder.Title, folder.FolderType);

            await context.UpdateFoldersAsync(tenantId, folderId, toFolderId, folderType, currentAccount, title);

            if (folder.FolderType is FolderType.InstructionsRoom or FolderType.KnowledgeRoom)
            {
                await context.DeleteAiProjectRoomsByRoomAsync(tenantId, folderId);
            }

            var subfolders = await context.SubfolderAsync(folderId).ToDictionaryAsync(r => r.FolderId, r => r.Level);

            await context.DeleteTreesBySubfoldersDictionaryAsync(subfolders.Select(r => r.Key));
            var toInsert = await context.TreesOrderByLevel(toFolderId).ToListAsync();

            foreach (var subfolder in subfolders)
            {
                foreach (var f in toInsert)
                {
                    var newTree = new DbFolderTree { FolderId = subfolder.Key, ParentId = f.ParentId, Level = subfolder.Value + 1 + f.Level };

                    if (subfolders.ContainsKey(f.ParentId))
                    {
                        // the destination is inside the moved folder: such a row was not deleted above and may exist
                        await context.AddOrUpdateAsync(r => r.Tree, newTree);
                    }
                    else
                    {
                        // every row that links a folder of the subtree to a folder outside it was deleted above, in this
                        // transaction, so the row is new: no lookup of it
                        context.Tree.Add(newTree);
                    }
                }
            }

            var tagDao = daoFactory.GetTagDao<int>();
            var toFolder = await GetFolderAsync(toFolderId);
            var (roomId, _, _) = await GetParentRoomInfoFromFileEntryAsync(folder);
            var (toFolderRoomId, _, _) = await GetParentRoomInfoFromFileEntryAsync(toFolder);
            if (toFolderId == trashId)
            {
                var tagList = new List<Tag>();

                if (roomId != -1)
                {
                    tagList.Add(Tag.FromRoom(folder.Id, FileEntryType.Folder, currentAccount));
                }

                var origin = Tag.Origin(folderId, FileEntryType.Folder, oldParentId, currentAccount);
                tagList.Add(origin);
                await tagDao.SaveTagsAsync(tagList);
            }
            else if (oldParentId == trashId || roomId != -1 || toFolderRoomId != -1)
            {
                // The FromRoom tag is asked only about a folder that leaves the trash, and the Archive and AI rooms folders
                // only when the move takes the folder out of a room's quota or into one: a move from a room to a room
                // reads none of the three
                var fromTrash = oldParentId == trashId;
                var fromRoomTag = fromTrash
                    ? await tagDao.GetTagsAsync(folder.Id, FileEntryType.Folder, TagType.FromRoom).FirstOrDefaultAsync()
                    : null;
                var toUserQuota = toFolderRoomId == -1 && ((fromTrash && fromRoomTag != null) || roomId != -1);
                var fromUserQuota = toFolderRoomId != -1 && ((fromTrash && fromRoomTag == null) || (!fromTrash && roomId == -1));

                if (toUserQuota || fromUserQuota)
                {
                    var archiveId = await GetFolderIDArchive(false);

                    if (folder.ParentId != archiveId && toFolder.Id != archiveId)
                    {
                        if (toUserQuota && toFolder.Id != await GetFolderIDAiHubAsync(false))
                        {
                            await storageFactory.QuotaUsedAddAsync(
                                _tenantManager.GetCurrentTenantId(),
                                FileConstant.ModuleId, "",
                                WebItemManager.DocumentsProductID.ToString(),
                                folder.Counter, toFolder.RootCreateBy);
                        }

                        if (fromUserQuota)
                        {
                            await storageFactory.QuotaUsedDeleteAsync(
                                _tenantManager.GetCurrentTenantId(),
                                FileConstant.ModuleId, "",
                                WebItemManager.DocumentsProductID.ToString(),
                                folder.Counter, toFolder.RootCreateBy);
                        }
                    }
                }

                if (fromTrash)
                {
                    await tagDao.RemoveTagLinksAsync(folderId, FileEntryType.Folder, TagType.Origin);
                    await tagDao.RemoveTagLinksAsync(folderId, FileEntryType.Folder, TagType.FromRoom);
                }
            }

            if (!trashId.Equals(toFolderId))
            {
                await SetCustomOrder(context, folderId, toFolderId);

                if (await metadataTemplatesCache.HasTemplatesAsync())
                {
                    movedFolderInherited = await context.ApplyMetadataCascadeLinksAsync(tenantId, folderId, FileEntryType.Folder, toFolderId, currentAccount);
                }
            }
            else
            {
                await DeleteCustomOrder(context, folderId);
            }

            await context.SaveChangesAsync();

            if (!trashId.Equals(toFolderId) && await metadataTemplatesCache.HasTemplatesAsync())
            {
                // the content of the moved folder keeps what it inherited from the ancestors left behind as its own metadata.
                // Only after the save above: the query tells a source left behind from a source still above by the ancestor
                // rows of the moved folder, and the re-parented rows are pending in the change tracker until then
                await context.ConvertOrphanedMetadataCascadeLinksInSubtreeAsync(tenantId, folderId);
            }

            if (inTransaction != null)
            {
                await inTransaction(context);
            }

            await tx.CommitAsync();
            await ChangeTreeFolderSizeAsync(toCounterFolderId, folder.Counter);
            await ChangeTreeFolderSizeAsync(fromCounterFolderId, -1 * folder.Counter);
            var recalculateFolders = new HashSet<int> { toFolderId, folderId, folder.ParentId };
            await filesDbContext.UpdateFoldersCountsAsync(tenantId, recalculateFolders);

            await foreach (var f in filesDbContext.FoldersAsync(tenantId, recalculateFolders))
            {
                f.FilesCount = await filesDbContext.FilesCountAsync(f.TenantId, f.Id);
            }

            await filesDbContext.SaveChangesAsync();
        });

        var movedToTrash = (await trashIdTask).Equals(toFolderId);

        if (movedFolderInherited)
        {
            await metadataIndexHelper.IndexEntriesAsync(FileEntryType.Folder, [folderId]);
        }

        // the worker refreshes the search document of the folder: the ancestor chain stored in it is stale after
        // the move, and so is the title when the folder arrived under a new one
        await PublishIndexEventAsync(new FolderIndexIntegrationEvent(currentAccount, tenantId)
        {
            FolderId = folderId,
            Action = title == null ? FolderIndexAction.UpdateFolders : FolderIndexAction.Index
        });

        // the moved folder itself is stamped inline in the transaction above; its content is
        // stamped by a background pass over the subtree (the cascade has no live link, so the
        // template of the new ancestors is materialized once, on entry into their tree)
        if (movedFolderHasContent && !movedToTrash && await filesDbContext.MetadataCascadeLinksExistAsync(tenantId, toFolderId))
        {
            var cascadeWorker = _serviceProvider.GetRequiredService<MetadataCascadeWorker>();

            await cascadeWorker.StartAsync(tenantId, currentAccount, folderId, [], MetadataConflictResolveType.Skip, MetadataCascadeMode.Stamp);
        }

        return folderId;
    }

    public async Task<string> MoveFolderAsync(int folderId, string toFolderId, CancellationToken? cancellationToken)
    {
        var toSelector = selectorFactory.GetSelector(toFolderId);

        var moved = await crossDao.PerformCrossDaoFolderCopyAsync(
            folderId, this, daoFactory.GetFileDao<int>(), r => r,
            toFolderId, toSelector.GetFolderDao(toFolderId), toSelector.GetFileDao(toFolderId), toSelector.ConvertId,
            true, cancellationToken)
            ;

        return moved.Id;
    }

    public async Task<Folder<TTo>> CopyFolderAsync<TTo>(int folderId, TTo toFolderId, CancellationToken? cancellationToken)
    {
        if (toFolderId is int tId)
        {
            return await CopyFolderAsync(folderId, tId, cancellationToken) as Folder<TTo>;
        }

        if (toFolderId is string tsId)
        {
            return await CopyFolderAsync(folderId, tsId, cancellationToken) as Folder<TTo>;
        }

        throw new NotImplementedException();
    }

    public async Task<Folder<int>> CopyFolderAsync(int folderId, int toFolderId, CancellationToken? cancellationToken)
    {
        var folder = await GetFolderAsync(folderId);

        var toFolder = await GetFolderAsync(toFolderId);

        if (folder.FolderType == FolderType.BUNCH)
        {
            folder.FolderType = FolderType.DEFAULT;
        }

        var copy = _serviceProvider.GetService<Folder<int>>();
        copy.ParentId = toFolderId;
        copy.RootId = toFolder.RootId;
        copy.RootCreateBy = toFolder.RootCreateBy;
        copy.RootFolderType = toFolder.RootFolderType;
        copy.Title = folder.Title;
        copy.FolderType = folder.FolderType is
            FolderType.ReadyFormFolder or
            FolderType.InProcessFormFolder or
            FolderType.FormFillingFolderDone or
            FolderType.FormFillingFolderInProgress ?
            FolderType.DEFAULT : folder.FolderType;
        copy.SettingsColor = folder.SettingsColor;
        copy.SettingsIndexing = folder.SettingsIndexing;
        copy.SettingsLifetime = folder.SettingsLifetime;
        copy.SettingsQuota = folder.SettingsQuota;
        copy.SettingsWatermark = folder.SettingsWatermark;
        copy.SettingsDenyDownload = folder.SettingsDenyDownload;
        copy.SettingsHasLogo = folder.SettingsHasLogo;

        // The first free title of the folder is chosen where the row is written, under the lock of that choice: no
        // other copy finds the title free in between.
        int copyId;
        await using (await global.AcquireAvailableTitleLockAsync(toFolderId))
        {
            copy.Title = await Global.FindAvailableTitleAsync(folder.Title, toFolderId, IsExistAsync, FileEntryType.Folder);
            copyId = await SaveFolderAsync(copy);
        }

        copy = await GetFolderAsync(copyId);
        var tagDao = daoFactory.GetTagDao<int>();
        var tags = await tagDao.GetTagsAsync(folder.Id, FileEntryType.Folder, TagType.Custom).ToListAsync();
        foreach (var t in tags)
        {
            t.EntryId = copy.Id;
        }
        await tagDao.SaveTagsAsync(tags);

        if (await daoFactory.GetMetadataDao<int>().CopyMetadataAsync(folder.Id, copy.Id, FileEntryType.Folder))
        {
            await metadataIndexHelper.IndexEntriesAsync(FileEntryType.Folder, [copy.Id]);
        }

        //FactoryIndexer.IndexAsync(FoldersWrapper.GetFolderWrapper(ServiceProvider, copy));
        return copy;
    }

    public async Task<Folder<string>> CopyFolderAsync(int folderId, string toFolderId, CancellationToken? cancellationToken)
    {
        var toSelector = selectorFactory.GetSelector(toFolderId);

        var moved = await crossDao.PerformCrossDaoFolderCopyAsync(
            folderId, this, daoFactory.GetFileDao<int>(), r => r,
            toFolderId, toSelector.GetFolderDao(toFolderId), toSelector.GetFileDao(toFolderId), toSelector.ConvertId,
            false, cancellationToken)
            ;

        return moved;
    }

    public Task<IDictionary<int, string>> CanMoveOrCopyAsync<TTo>(IEnumerable<int> folderIds, TTo to)
    {
        return to switch
        {
            int tId => CanMoveOrCopyAsync(folderIds, tId),
            string tsId => CanMoveOrCopyAsync(folderIds, tsId),
            _ => throw new NotImplementedException()
        };
    }

    public Task<IDictionary<int, string>> CanMoveOrCopyAsync(IEnumerable<int> folderIds, string to)
    {
        return Task.FromResult<IDictionary<int, string>>(new Dictionary<int, string>());
    }

    public async Task<IDictionary<int, string>> CanMoveOrCopyAsync(IEnumerable<int> folderIds, int to)
    {
        var result = new Dictionary<int, string>();
        if (!folderIds.Any())
        {
            return result;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        foreach (var folderId in folderIds)
        {
            var exists = await filesDbContext.AnyTreeAsync(folderId, to);

            if (exists)
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_FolderCopyError);
            }

            var conflict = await filesDbContext.FolderIdAsync(tenantId, folderId, to);

            if (conflict != 0)
            {
                result[folderId] = "";
            }
        }

        return result;
    }
    public async Task<int> ChangeTreeFolderSizeAsync(int folderId, long size)
    {
        if (size == 0)
        {
            // nothing to add: the statement would lock the row of every folder above for no change
            return folderId;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var insideFillingFormsRoom = await filesDbContext.IsInsideFillingFormsRoomAsync(tenantId, folderId);
        // the Forms root is resolved before the counters are updated so that the counter transfer
        // performed on its lazy creation does not include this change
        var formsFolderId = insideFillingFormsRoom ? await GetFolderIDFormsAsync(true) : 0;

        await filesDbContext.UpdateTreeFolderCounterAsync(tenantId, folderId, size);

        if (insideFillingFormsRoom)
        {
            // form filling rooms physically live under the VirtualRooms root but belong to the Forms section,
            // so the root part of the counter change is reattributed to the Forms root folder
            var virtualRoomsFolderId = await GetFolderIDVirtualRooms(false);

            await filesDbContext.UpdateFolderCounterAsync(tenantId, virtualRoomsFolderId, -size);
            await filesDbContext.UpdateFolderCounterAsync(tenantId, formsFolderId, size);
        }

        return folderId;
    }
    public async Task<int> ChangeFolderQuotaAsync(Folder<int> folder, long quota)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var toUpdate = await filesDbContext.FolderWithSettingsAsync(tenantId, folder.Id);

        if (toUpdate.FolderType.IsRoom())
        {
            var newQuota = quota >= TenantEntityQuotaSettings.NoQuota ? quota : TenantEntityQuotaSettings.DefaultQuotaValue;

            // only the quota changes: rebuilding the row from the domain object reset the settings it does not
            // copy (the form room's SendFormToExternalDB and SaveFormAsXLSX)
            if (toUpdate.Settings is not null)
            {
                toUpdate.Settings.Quota = newQuota;
            }
            else
            {
                toUpdate.Settings = new DbRoomSettings
                {
                    RoomId = toUpdate.Id,
                    TenantId = tenantId,
                    Private = folder.SettingsPrivate,
                    HasLogo = folder.SettingsHasLogo,
                    Color = folder.SettingsColor,
                    Cover = folder.SettingsCover,
                    Indexing = folder.SettingsIndexing,
                    DenyDownload = folder.SettingsDenyDownload,
                    Watermark = folder.SettingsWatermark.Map(),
                    Quota = newQuota,
                    Lifetime = folder.SettingsLifetime.Map(),
                    SendFormToExternalDB = folder.SettingsSendFormToExternalDB,
                    SaveFormAsXLSX = folder.SettingsSaveFormAsXLSX
                };
            }
        }

        filesDbContext.Update(toUpdate);
        await filesDbContext.SaveChangesAsync();

        await PublishIndexEventAsync(new FolderIndexIntegrationEvent(_authContext.CurrentAccount.ID, tenantId)
        {
            FolderId = folder.Id,
            Action = FolderIndexAction.Index
        });

        return folder.Id;
    }

    public async Task<int> UpdateFolderAsync(Folder<int> folder, string newTitle, long newQuota, bool indexing, bool denyDownload, RoomDataLifetime lifeTime, WatermarkSettings watermark, string color, string cover, ChatSettings chatSettings = null, bool? sendFormToExternalDB = null, bool? saveFormAsXLSX = null)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var toUpdate = await filesDbContext.FolderWithSettingsAsync(tenantId, folder.Id);

        if (folder.IsRoom)
        {
            toUpdate.Settings.Quota = newQuota >= TenantEntityQuotaSettings.NoQuota ? newQuota : TenantEntityQuotaSettings.DefaultQuotaValue;
        }

        toUpdate.Title = Global.ReplaceInvalidCharsAndTruncate(newTitle);
        toUpdate.ModifiedOn = DateTime.UtcNow;
        toUpdate.ModifiedBy = _authContext.CurrentAccount.ID;
        toUpdate.Settings.Indexing = indexing;
        toUpdate.Settings.DenyDownload = denyDownload;

        if (chatSettings != null)
        {
            toUpdate.Settings.ChatSettings = new DbRoomChatSettings
            {
                ChatProviderId = chatSettings.ProviderId,
                ChatParameters = new ChatParameters
                {
                    ModelId = chatSettings.ModelId,
                    Prompt = chatSettings.Prompt
                }
            };
        }

        if (lifeTime != null)
        {
            if (lifeTime.Enabled.HasValue && !lifeTime.Enabled.Value)
            {
                toUpdate.Settings.Lifetime = null;
            }
            else
            {
                toUpdate.Settings.Lifetime = lifeTime.Map();
            }
        }

        toUpdate.Settings.Watermark = watermark.Map();

        if (color != null)
        {
            if (RoomLogoManager.ColorChanged(color, folder))
            {
                toUpdate.Settings.Color = color;
            }
        }

        if (cover != null)
        {
            if (await RoomLogoManager.CoverChanged(cover, folder))
            {
                toUpdate.Settings.Cover = cover;
            }
        }

        if (sendFormToExternalDB.HasValue)
        {
            toUpdate.Settings.SendFormToExternalDB = sendFormToExternalDB.Value;
        }

        if (saveFormAsXLSX.HasValue)
        {
            toUpdate.Settings.SaveFormAsXLSX = saveFormAsXLSX.Value;
        }

        filesDbContext.Update(toUpdate);

        await filesDbContext.SaveChangesAsync();

        await PublishIndexEventAsync(new FolderIndexIntegrationEvent(_authContext.CurrentAccount.ID, tenantId)
        {
            FolderId = folder.Id,
            Action = FolderIndexAction.Index
        });

        return folder.Id;
    }
    public async Task<int> RenameFolderAsync(Folder<int> folder, string newTitle)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        var title = Global.ReplaceInvalidCharsAndTruncate(newTitle);

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var toUpdate = await filesDbContext.FolderAsync(tenantId, folder.Id);

        if (!string.Equals(toUpdate.Title, title, StringComparison.Ordinal))
        {
            toUpdate.Title = title;
            toUpdate.FolderType = await ResolveFolderTypeAsync(filesDbContext, tenantId, toUpdate.Id, toUpdate.ParentId, toUpdate.Title, toUpdate.FolderType);
        }

        toUpdate.ModifiedOn = DateTime.UtcNow;
        toUpdate.ModifiedBy = _authContext.CurrentAccount.ID;
        filesDbContext.Update(toUpdate);

        await filesDbContext.SaveChangesAsync();

        await PublishIndexEventAsync(new FolderIndexIntegrationEvent(_authContext.CurrentAccount.ID, tenantId)
        {
            FolderId = folder.Id,
            Action = FolderIndexAction.Index
        });

        return folder.Id;
    }

    public async Task<int> ChangeFolderTypeAsync(Folder<int> folder, FolderType folderType)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var toUpdate = await filesDbContext.FolderAsync(tenantId, folder.Id);

        toUpdate.FolderType = folderType;
        toUpdate.ModifiedOn = DateTime.UtcNow;
        toUpdate.ModifiedBy = _authContext.CurrentAccount.ID;
        filesDbContext.Update(toUpdate);

        await filesDbContext.SaveChangesAsync();

        await PublishIndexEventAsync(new FolderIndexIntegrationEvent(_authContext.CurrentAccount.ID, tenantId)
        {
            FolderId = folder.Id,
            Action = FolderIndexAction.Index
        });

        return folder.Id;
    }

    public async Task<int> GetItemsCountAsync(int folderId)
    {
        return await GetFoldersCountAsync(folderId) +
               await GetFilesCountAsync(folderId);
    }

    private async Task<int> GetFoldersCountAsync(int parentId)
    {
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        return await filesDbContext.CountTreesAsync(parentId);
    }

    private async Task<int> GetFilesCountAsync(int folderId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        return await filesDbContext.CountFilesAsync(tenantId, folderId);
    }

    public async Task<bool> IsEmptyAsync(int folderId)
    {
        return await GetItemsCountAsync(folderId) == 0;
    }

    public bool UseTrashForRemoveAsync(Folder<int> folder)
    {
        return folder.RootFolderType != FolderType.TRASH && folder.RootFolderType != FolderType.Privacy && folder.FolderType != FolderType.BUNCH && !folder.SettingsPrivate;
    }

    public bool UseRecursiveOperation(int folderId, string toRootFolderId)
    {
        return true;
    }

    public bool UseRecursiveOperation(int folderId, int toRootFolderId)
    {
        return true;
    }

    public bool UseRecursiveOperation<TTo>(int folderId, TTo toRootFolderId)
    {
        return true;
    }

    public bool CanCalculateSubitems(int entryId)
    {
        return true;
    }

    public async Task<long> GetMaxUploadSizeAsync(int folderId, bool chunkedUpload = false)
    {
        var tmp = long.MaxValue;

        return Math.Min(tmp, chunkedUpload ?
            await _setupInfo.MaxChunkedUploadSize(_tenantManager, _maxTotalSizeStatistic) :
            await _setupInfo.MaxUploadSize(_tenantManager, _maxTotalSizeStatistic));
    }

    private async Task RecalculateFoldersCountAsync(int id, int tenantId)
    {
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        await filesDbContext.UpdateFoldersCountAsync(tenantId, id);
    }

    #region Only for TMFolderDao



    public async Task<bool> IsExistAsync(string title, int folderId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        return await filesDbContext.DbFoldersAnyAsync(tenantId, title, folderId);
    }

    public async Task<string> GetAvailableTitleAsync(string requestTitle, int parentFolderId)
    {
        return await global.GetAvailableTitleAsync(requestTitle, parentFolderId, IsExistAsync, FileEntryType.Folder);
    }

    public async Task ReassignFoldersAsync(Guid oldOwnerId, Guid newOwnerId, IEnumerable<int> exceptFolderIds)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var except = await filesDbContext.AiProjectChildFolderIdsAsync(tenantId).ToListAsync();
        except.AddRange(exceptFolderIds ?? []);

        if (except.Count == 0)
        {
            await filesDbContext.ReassignFoldersAsync(tenantId, oldOwnerId, newOwnerId);
        }
        else
        {
            await filesDbContext.ReassignFoldersPartiallyAsync(tenantId, oldOwnerId, newOwnerId, except);
        }
    }

    public async Task ReassignFoldersAsync(Guid newOwnerId, IEnumerable<int> folderIds)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        await filesDbContext.ReassignSpecificFoldersAsync(tenantId, folderIds, newOwnerId);
    }

    public async Task<List<int>> GetPrivateRoomIdsWithFileKeysOfUserAsync(Guid userId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        return await filesDbContext.GetPrivateRoomIdsWithFileKeysOfUserAsync(tenantId, userId).ToListAsync();
    }

    public async Task<List<int>> GetPrivateRoomIdsByOwnerAsync(Guid ownerId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        return await filesDbContext.GetPrivateRoomIdsByOwnerAsync(tenantId, ownerId).ToListAsync();
    }

    public async Task<List<int>> GetPrivateRoomIdsWithMemberAsync(Guid userId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        return await filesDbContext.GetPrivateRoomIdsWithMemberAsync(tenantId, userId).ToListAsync();
    }

    public async Task ReassignRoomsAsync(Guid oldOwnerId, Guid newOwnerId, IEnumerable<int> exceptRoomIds)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        await filesDbContext.ReassignRoomsAsync(tenantId, oldOwnerId, newOwnerId, exceptRoomIds);
    }

    public async Task ReassignRoomFoldersAsync(Guid oldOwnerId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var except = await filesDbContext.AiProjectChildFolderIdsAsync(tenantId).ToListAsync();
        var items = await filesDbContext.GetRoomsFoldersReassignInfoAsync(tenantId, oldOwnerId, except).ToListAsync();

        foreach (var group in items.GroupBy(x => x.RoomOwnerId))
        {
            await filesDbContext.ReassignSpecificFoldersAsync(tenantId, group.Select(f => f.FolderId), group.Key);
        }
    }

    public async Task<int> GetFolderIDAsync(string module, string bunch, string data, bool createIfNotExists)
    {
        var (folderId, _) = await GetFolderIdWithCreateInfoAsync(module, bunch, data, createIfNotExists);

        return folderId;
    }

    private async Task<(int folderId, bool created)> GetFolderIdWithCreateInfoAsync(
        string module,
        string bunch,
        string data,
        bool createIfNotExists)
    {
        ArgumentException.ThrowIfNullOrEmpty(module);
        ArgumentException.ThrowIfNullOrEmpty(bunch);

        var key = $"{module}/{bunch}/{data}";
        var folderId = await InternalGetFolderIDAsync(key);

        if (folderId != null)
        {
            return (Convert.ToInt32(folderId), false);
        }

        var newFolderId = 0;
        if (!createIfNotExists)
        {
            return (newFolderId, false);
        }

        var tenantId = _tenantManager.GetCurrentTenantId();

        await using (await _distributedLockProvider.TryAcquireFairLockAsync($"{key}_{tenantId}"))
        {
            folderId = await InternalGetFolderIDAsync(key);

            if (folderId != null)
            {
                return (Convert.ToInt32(folderId), false);
            }

            var folder = _serviceProvider.GetService<Folder<int>>();
            folder.ParentId = 0;
            switch (bunch)
            {
                case My:
                    folder.FolderType = FolderType.USER;
                    folder.Title = My;
                    folder.CreateBy = new Guid(data);
                    break;
                case Common:
                    folder.FolderType = FolderType.COMMON;
                    folder.Title = Common;
                    break;
                case Trash:
                    folder.FolderType = FolderType.TRASH;
                    folder.Title = Trash;
                    folder.CreateBy = new Guid(data);
                    break;
                case Share:
                    folder.FolderType = FolderType.SHARE;
                    folder.Title = Share;
                    break;
                case Recent:
                    folder.FolderType = FolderType.Recent;
                    folder.Title = Recent;
                    break;
                case Favorites:
                    folder.FolderType = FolderType.Favorites;
                    folder.Title = Favorites;
                    break;
                case Templates:
                    folder.FolderType = FolderType.Templates;
                    folder.Title = Templates;
                    break;
                case DefaultTemplates:
                    folder.FolderType = FolderType.DefaultTemplates;
                    folder.Title = DefaultTemplates;
                    break;
                case Privacy:
                    folder.FolderType = FolderType.Privacy;
                    folder.Title = Privacy;
                    folder.CreateBy = new Guid(data);
                    break;
                case Projects:
                    folder.FolderType = FolderType.Projects;
                    folder.Title = Projects;
                    break;
                case VirtualRooms:
                    folder.FolderType = FolderType.VirtualRooms;
                    folder.Title = VirtualRooms;
                    break;
                case RoomTemplates:
                    folder.FolderType = FolderType.RoomTemplates;
                    folder.Title = RoomTemplates;
                    break;
                case Archive:
                    folder.FolderType = FolderType.Archive;
                    folder.Title = Archive;
                    break;
                case AiAgents:
                    folder.FolderType = FolderType.AiAgents;
                    folder.Title = AiAgents;
                    break;
                case AiHub:
                    folder.FolderType = FolderType.AiHub;
                    folder.Title = AiHub;
                    break;
                case Forms:
                    folder.FolderType = FolderType.Forms;
                    folder.Title = Forms;
                    break;
                case PrivateRooms:
                    folder.FolderType = FolderType.PrivateRooms;
                    folder.Title = PrivateRooms;
                    break;
                default:
                    folder.FolderType = FolderType.BUNCH;
                    folder.Title = key;
                    break;
            }

            await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
            var strategy = filesDbContext.Database.CreateExecutionStrategy();

            await strategy.ExecuteAsync(async () =>
            {
                await using var tx = await filesDbContext.Database.BeginTransactionAsync(); //NOTE: Maybe we shouldn't start transaction here at all
                newFolderId = await SaveFolderAsync(folder, tx, filesDbContext);
                var toInsert = new DbFilesBunchObjects
                {
                    LeftNode = newFolderId.ToString(),
                    RightNode = key,
                    TenantId = tenantId
                };

                await filesDbContext.AddOrUpdateAsync(r => r.BunchObjects, toInsert);
                await filesDbContext.SaveChangesAsync();

                await tx.CommitAsync(); //Commit changes
            });

            await PublishFolderIndexEventAsync(folder); //Publish only after the transaction has committed
        }

        return (newFolderId, true);
    }

    private async Task<string> InternalGetFolderIDAsync(string key)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.LeftNodeAsync(tenantId, key);
    }

    Task<int> IFolderDao<int>.GetFolderIDProjectsAsync(bool createIfNotExists)
    {
        return (this as IFolderDao<int>).GetFolderIDAsync(FileConstant.ModuleId, Projects, null, createIfNotExists);
    }

    public async Task<int> GetFolderIDTrashAsync(bool createIfNotExists, Guid? userId = null)
    {
        return await (this as IFolderDao<int>).GetFolderIDAsync(FileConstant.ModuleId, Trash, (userId ?? _authContext.CurrentAccount.ID).ToString(), createIfNotExists);
    }

    public async Task<int> GetFolderIDUserAsync(bool createIfNotExists, Guid? userId = null)
    {
        return await (this as IFolderDao<int>).GetFolderIDAsync(FileConstant.ModuleId, My, (userId ?? _authContext.CurrentAccount.ID).ToString(), createIfNotExists);
    }

    public async Task<(int folderId, bool created)> GetFolderIdUserWithCreateInfoAsync(bool createIfNotExists, Guid? userId = null)
    {
        return await GetFolderIdWithCreateInfoAsync(FileConstant.ModuleId, My, (userId ?? _authContext.CurrentAccount.ID).ToString(), createIfNotExists);
    }

    public async Task<(int folderId, bool created)> GetFolderIdCommonWithCreateInfoAsync(bool createIfNotExists)
    {
        return await GetFolderIdWithCreateInfoAsync(FileConstant.ModuleId, Common, null, createIfNotExists);
    }

    public async Task<int> GetFolderIDShareAsync(bool createIfNotExists)
    {
        return await (this as IFolderDao<int>).GetFolderIDAsync(FileConstant.ModuleId, Share, null, createIfNotExists);
    }

    public async Task<int> GetFolderIDRecentAsync(bool createIfNotExists)
    {
        return await (this as IFolderDao<int>).GetFolderIDAsync(FileConstant.ModuleId, Recent, null, createIfNotExists);
    }

    public Task<int> GetFolderIDFavoritesAsync(bool createIfNotExists)
    {
        return (this as IFolderDao<int>).GetFolderIDAsync(FileConstant.ModuleId, Favorites, null, createIfNotExists);
    }

    public async Task<int> GetFolderIDTemplatesAsync(bool createIfNotExists)
    {
        return await (this as IFolderDao<int>).GetFolderIDAsync(FileConstant.ModuleId, Templates, null, createIfNotExists);
    }

    public async Task<int> GetFolderIDDefaultTemplatesAsync(bool createIfNotExists)
    {
        return await (this as IFolderDao<int>).GetFolderIDAsync(FileConstant.ModuleId, DefaultTemplates, null, createIfNotExists);
    }

    public async Task<int> GetFolderIDPrivacyAsync(bool createIfNotExists, Guid? userId = null)
    {
        return await (this as IFolderDao<int>).GetFolderIDAsync(FileConstant.ModuleId, Privacy, (userId ?? _authContext.CurrentAccount.ID).ToString(), createIfNotExists);
    }

    public async Task<int> GetFolderIDVirtualRooms(bool createIfNotExists)
    {
        return await (this as IFolderDao<int>).GetFolderIDAsync(FileConstant.ModuleId, VirtualRooms, null, createIfNotExists);
    }

    public async Task<int> GetFolderIDRoomTemplatesAsync(bool createIfNotExists)
    {
        return await (this as IFolderDao<int>).GetFolderIDAsync(FileConstant.ModuleId, RoomTemplates, null, createIfNotExists);
    }

    public async Task<int> GetFolderIDArchive(bool createIfNotExists)
    {
        return await (this as IFolderDao<int>).GetFolderIDAsync(FileConstant.ModuleId, Archive, null, createIfNotExists);
    }

    public async Task<int> GetFolderIDAiAgentsAsync(bool createIfNotExists)
    {
        return await (this as IFolderDao<int>).GetFolderIDAsync(FileConstant.ModuleId, AiAgents, null, createIfNotExists);
    }

    public async Task<int> GetFolderIDAiHubAsync(bool createIfNotExists)
    {
        return await (this as IFolderDao<int>).GetFolderIDAsync(FileConstant.ModuleId, AiHub, null, createIfNotExists);
    }

    public async Task<int> GetFolderIDFormsAsync(bool createIfNotExists)
    {
        var folderId = await (this as IFolderDao<int>).GetFolderIDAsync(FileConstant.ModuleId, Forms, null, false);

        if (folderId != 0 || !createIfNotExists)
        {
            return folderId;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();

        await using (await _distributedLockProvider.TryAcquireFairLockAsync($"forms_root_counter_{tenantId}"))
        {
            folderId = await (this as IFolderDao<int>).GetFolderIDAsync(FileConstant.ModuleId, Forms, null, false);

            if (folderId != 0)
            {
                return folderId;
            }

            folderId = await (this as IFolderDao<int>).GetFolderIDAsync(FileConstant.ModuleId, Forms, null, true);

            // form filling rooms created before the Forms root existed had been counted in the VirtualRooms root,
            // so their accumulated counter is moved to the newly created Forms root
            var virtualRoomsFolderId = await GetFolderIDVirtualRooms(false);

            if (virtualRoomsFolderId != 0)
            {
                await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
                var formRoomsCounter = await filesDbContext.FillingFormsRoomsCounterSumAsync(tenantId, virtualRoomsFolderId);

                if (formRoomsCounter != 0)
                {
                    await filesDbContext.UpdateFolderCounterAsync(tenantId, virtualRoomsFolderId, -formRoomsCounter);
                    await filesDbContext.UpdateFolderCounterAsync(tenantId, folderId, formRoomsCounter);
                }
            }
        }

        return folderId;
    }

    public async Task<int> GetFolderIDPrivateRoomsAsync(bool createIfNotExists)
    {
        // Unlike Forms, nothing is counted in this root: the space of private rooms stays in the Rooms counter.
        return await (this as IFolderDao<int>).GetFolderIDAsync(FileConstant.ModuleId, PrivateRooms, null, createIfNotExists);
    }

    public async IAsyncEnumerable<OriginData> GetOriginsDataAsync(IEnumerable<int> entriesIds)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        // the links hold the id of an entry as text, and the statement compares text with text
        var entriesIdsAsText = entriesIds.Select(id => id.ToString(CultureInfo.InvariantCulture)).ToList();

        await foreach (var data in filesDbContext.OriginsDataAsync(tenantId, entriesIdsAsText))
        {
            yield return data;
        }
    }

    #endregion

    private IQueryable<DbFolder> GetFolderQuery(FilesDbContext filesDbContext, Expression<Func<DbFolder, bool>> where = null)
    {
        var q = Query(filesDbContext.Folders);
        if (where != null)
        {
            q = q.Where(where);
        }

        return q;
    }

    // Not precompiled on purpose: the projection of a folder query the callers compose per call from their filters.
    private IQueryable<DbFolderQuery> FromQuery(FilesDbContext filesDbContext, IQueryable<DbFolder> dbFiles)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        // joined by the primary key: as a subquery with FirstOrDefault the settings of every room of the tenant
        // become a derived table, built again for each statement
        return dbFiles
            .LeftJoin(filesDbContext.RoomSettings,
                r => new { TenantId = tenantId, RoomId = r.Id },
                rs => new { rs.TenantId, rs.RoomId },
                (r, rs) => new { folder = r, settings = rs })
            .Select(r => new DbFolderQuery
            {
                Folder = r.folder,
                Root = (from f in filesDbContext.Folders
                        where f.Id ==
                              (from t in filesDbContext.Tree
                               where t.FolderId == r.folder.ParentId
                               orderby t.Level descending
                               select t.ParentId
                              ).FirstOrDefault()
                        where f.TenantId == tenantId
                        select f
                    ).FirstOrDefault(),
                UserShared = filesDbContext.Security.Where(x =>
                        x.TenantId == tenantId &&
                        x.InternalEntryId == r.folder.Id && x.EntryType == FileEntryType.Folder)
                    .Select(s => new { s.SubjectType, s.Options }).Distinct().Select(s => new UserShareInfo { SubjectType = s.SubjectType, Internal = s.Options.Internal }).ToList(),
                ParentShared = filesDbContext.Security.Any(x =>
                    x.TenantId == tenantId &&
                    (x.SubjectType == SubjectType.ExternalLink || x.SubjectType == SubjectType.PrimaryExternalLink) &&
                    x.EntryType == FileEntryType.Folder &&
                    filesDbContext.Tree.Any(t => t.FolderId == r.folder.ParentId && t.ParentId == x.InternalEntryId)),
                Order = (
                    from f in filesDbContext.FileOrder
                    where (
                        from rs in filesDbContext.RoomSettings
                        where rs.TenantId == tenantId && rs.RoomId ==
                            (from t in filesDbContext.Tree
                             where t.FolderId == r.folder.ParentId
                             orderby t.Level descending
                             select t.ParentId
                            ).Skip(1).FirstOrDefault()
                        select rs.Indexing).FirstOrDefault() && f.EntryId == r.folder.Id && f.TenantId == tenantId && f.EntryType == FileEntryType.Folder
                    select f.Order
                ).FirstOrDefault(),
                Settings = r.settings
            });
    }

    /// <summary>
    /// The rows of a room list. Rooms lie next to each other under a section root, so what a row takes from its
    /// parent alone (<see cref="FolderParentParts"/>) is read once per parent and not by subqueries of every row.
    /// A list that goes into subfolders has a parent per folder and is read by <see cref="FromQuery(FilesDbContext, IQueryable{DbFolder})"/> as before.
    /// With <paramref name="shareFlagsLater"/> the rows come without the share records of each room, a row per member
    /// and link of it: the caller sets the flags they give for the rooms of its page
    /// (<see cref="ISecurityDao{T}.SetFolderShareFlagsAsync"/>). The rows read as before carry them either way.
    /// </summary>
    private async Task<List<DbFolderQuery>> RoomRowsAsync(FilesDbContext filesDbContext, IQueryable<DbFolder> dbFolders, bool withSubfolders, bool shareFlagsLater)
    {
        if (!withSubfolders)
        {
            var rows = await FromQueryWithoutParentParts(filesDbContext, dbFolders, shareFlagsLater).ToListAsync();

            if (await TrySetParentPartsAsync(filesDbContext, rows))
            {
                return rows;
            }
        }

        return await FromQuery(filesDbContext, dbFolders).ToListAsync();
    }

    /// <summary>
    /// Fills <see cref="DbFolderQuery.Root"/> and <see cref="DbFolderQuery.ParentShared"/> of the rows from their parents.
    /// </summary>
    /// <returns>False when the rows have to be read with their own subqueries: a parent cannot stand for them
    /// (<see cref="FolderParentParts.StandsForRows"/>), or the rows have more parents than <see cref="MaxParentsOfRoomRows"/>.</returns>
    private async Task<bool> TrySetParentPartsAsync(FilesDbContext filesDbContext, List<DbFolderQuery> rows)
    {
        var parentIds = rows.Select(r => r.Folder.ParentId).Distinct().ToList();
        if (parentIds.Count > MaxParentsOfRoomRows)
        {
            return false;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();
        var parts = new Dictionary<int, FolderParentParts>(parentIds.Count);

        foreach (var parentId in parentIds)
        {
            // the rooms root is the parent of the rooms of several sections of a start page
            var parentParts = await getRequestReads.GetAsync((nameof(FolderParentParts), tenantId, parentId), () => filesDbContext.FolderParentPartsAsync(tenantId, parentId));
            if (!FolderParentParts.StandsForRows(parentParts))
            {
                return false;
            }

            parts[parentId] = parentParts;
        }

        foreach (var row in rows)
        {
            var parentParts = parts[row.Folder.ParentId];
            row.Root = parentParts.Root;
            row.ParentShared = parentParts.ParentShared;
        }

        return true;
    }

    // Not precompiled on purpose: composed with the room filters built per call (BuildRoomsQuery), as FromQuery is.
    // The same row as FromQuery gives, without Root and ParentShared, which TrySetParentPartsAsync fills, without
    // Order, which stays 0 (the rows are kept only when no parent gives its folders an order,
    // FolderParentParts.StandsForRows), and with withoutShares also without UserShared (RoomRowsAsync).
    // The settings come through the navigation, which the privacy and quota filters of BuildRoomsQuery use too:
    // the statement then joins files_room_settings once, by the unique index on room_id, where a join written
    // out here stood next to the one of the filter.
    private IQueryable<DbFolderQuery> FromQueryWithoutParentParts(FilesDbContext filesDbContext, IQueryable<DbFolder> dbFolders, bool withoutShares)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        var rows = dbFolders.Select(r => new { folder = r, settings = r.Settings });

        if (withoutShares)
        {
            return rows.Select(r => new DbFolderQuery
            {
                Folder = r.folder,
                Settings = r.settings
            });
        }

        return rows
            .Select(r => new DbFolderQuery
            {
                Folder = r.folder,
                UserShared = filesDbContext.Security.Where(x =>
                        x.TenantId == tenantId &&
                        x.InternalEntryId == r.folder.Id && x.EntryType == FileEntryType.Folder)
                    .Select(s => new { s.SubjectType, s.Options }).Distinct().Select(s => new UserShareInfo { SubjectType = s.SubjectType, Internal = s.Options.Internal }).ToList(),
                Settings = r.settings
            });
    }

    // Not precompiled on purpose: the projection of a folders-by-tag query the callers compose per call.
    private IQueryable<DbFolderQuery> FromQuery(FilesDbContext filesDbContext, IQueryable<FolderByTagQuery> dbFoldersByTag)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        return dbFoldersByTag
            .LeftJoin(filesDbContext.RoomSettings,
                r => new { TenantId = tenantId, RoomId = r.Entry.Id },
                rs => new { rs.TenantId, rs.RoomId },
                (r, rs) => new { r.Entry, r.Security, r.LastOpened, r.OriginRoom, r.Origin, Settings = rs })
            .Select(r => new DbFolderQuery
            {
                Folder = r.Entry,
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
                Origin = r.Origin,
                // a room listed by its tag (Favorites, Recent) keeps its settings, the private flag among them
                Settings = r.Settings
            });
    }

    public async Task<string> GetBunchObjectIDAsync(int folderID)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        return await filesDbContext.RightNodeAsync(tenantId, folderID.ToString());
    }

    public IAsyncEnumerable<Folder<int>> GetProviderBasedRoomsAsync(SearchArea searchArea, IEnumerable<FilterType> filterTypes, IEnumerable<string> tags, Guid subjectId, string searchText,
        bool withoutTags, bool excludeSubject, ProviderFilter provider, Guid subjectOwnerId, IEnumerable<string> subjectEntriesIds, int? groupId = null, bool matchAllTags = false)
    {
        return AsyncEnumerable.Empty<Folder<int>>();
    }

    public IAsyncEnumerable<Folder<int>> GetProviderBasedRoomsAsync(SearchArea searchArea, IEnumerable<int> roomsIds, IEnumerable<FilterType> filterTypes, IEnumerable<string> tags, Guid subjectId,
        string searchText, bool withoutTags, bool excludeSubject, ProviderFilter provider, Guid subjectOwnerId, IEnumerable<string> subjectEntriesIds, int? groupId = null, bool matchAllTags = false)
    {
        return AsyncEnumerable.Empty<Folder<int>>();
    }

    public Task<int> GetProviderBasedRoomsCountAsync(SearchArea searchArea)
    {
        return Task.FromResult(0);
    }

    public async Task<Folder<int>> GetFirstParentTypeFromFileEntryAsync(FileEntry<int> entry)
    {
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var folderId = Convert.ToInt32(entry.ParentId);

        var parentFolder = await filesDbContext.ParentIdTypePairAsync(folderId);

        return mapper.MapDbFolderQueryToDbFolderInternal(parentFolder);
    }

    public Task<(int RoomId, string RoomTitle, FolderType)> GetParentRoomInfoFromFileEntryAsync(FileEntry<int> entry)
    {
        var rootFolderType = entry.RootFolderType;

        if (rootFolderType != FolderType.VirtualRooms && rootFolderType != FolderType.RoomTemplates
            && rootFolderType != FolderType.Archive && rootFolderType != FolderType.AiAgents && rootFolderType != FolderType.AiHub)
        {
            return Task.FromResult((-1, "", rootFolderType));
        }

        var rootFolderId = Convert.ToInt32(entry.RootId);
        var entryId = Convert.ToInt32(entry.Id);

        if (rootFolderId == entryId)
        {
            return Task.FromResult((-1, "", rootFolderType));
        }

        var folderId = Convert.ToInt32(entry.ParentId);

        if (rootFolderId == folderId)
        {
            // The entry is the room itself: report its own type, as the lookup below does for
            // nested entries, so a file saved straight into a knowledge room is recognized.
            var roomType = entry is Folder<int> room ? room.FolderType : rootFolderType;

            return Task.FromResult((entryId, entry.Title, roomType));
        }

        return ParentRoomInfoFromFileEntryFromDbAsync(folderId);
    }

    private async Task<(int RoomId, string RoomTitle, FolderType folderType)> ParentRoomInfoFromFileEntryFromDbAsync(int folderId)
    {
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var parentFolders = await filesDbContext.ParentIdTitlePairAsync(folderId).ToListAsync();

        if (parentFolders.Count > 1)
        {
            return (parentFolders[1].ParentId, parentFolders[1].Title, parentFolders[1].FolderType);
        }

        return (parentFolders[0].ParentId, parentFolders[0].Title, parentFolders[0].FolderType);
    }

    public async Task<int> SetCustomOrder(int folderId, int parentFolderId, int order = 0)
    {
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        return await SetCustomOrder(filesDbContext, folderId, parentFolderId, order);
    }

    public async Task InitCustomOrder(Dictionary<int, int> folderIds, int parentFolderId)
    {
        await InitCustomOrder(folderIds, parentFolderId, FileEntryType.Folder);
    }

    private async Task<int> SetCustomOrder(FilesDbContext filesDbContext, int folderId, int parentFolderId, int order = 0)
    {
        return await SetCustomOrder(filesDbContext, folderId, parentFolderId, FileEntryType.Folder, order);
    }

    private async Task DeleteCustomOrder(FilesDbContext filesDbContext, int folderId)
    {
        await DeleteCustomOrder(filesDbContext, folderId, FileEntryType.Folder);
    }

    private IQueryable<DbFolder> BuildRoomsQuery(FilesDbContext filesDbContext, IQueryable<DbFolder> query, IEnumerable<FolderType> folderTypes, IEnumerable<string> tags, Guid subjectId, bool searchByTags, bool withoutTags,
        bool searchByFilter, bool withSubfolders, bool excludeSubject, Guid subjectOwnerId, IEnumerable<string> subjectEntriesIds, QuotaFilter quotaFilter = QuotaFilter.All, int? groupId = null, RoomPrivacyFilter privacyFilter = RoomPrivacyFilter.None, bool withAiFolder = false, FolderType? roomTypeOnly = null,
        bool matchAllTags = false)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        if (roomTypeOnly.HasValue)
        {
            var roomType = roomTypeOnly.Value;
            query = query.Where(f => f.FolderType == roomType);
        }

        if (subjectId != Guid.Empty)
        {
            query = excludeSubject ? query.Where(f => f.CreateBy != subjectId && !subjectEntriesIds.Contains(f.Id.ToString()))
                    : query.Where(f => f.CreateBy == subjectId || subjectEntriesIds.Contains(f.Id.ToString()));
        }

        if (subjectOwnerId != Guid.Empty)
        {
            query = excludeSubject ? query.Where(f => f.CreateBy != subjectOwnerId) : query.Where(f => f.CreateBy == subjectOwnerId);
        }

        if (searchByFilter)
        {
            query = query.Where(f => folderTypes.Contains(f.FolderType));
        }

        if (quotaFilter != QuotaFilter.All)
        {
            query = quotaFilter == QuotaFilter.Default
                ? query.Where(f => f.Settings.Quota == TenantEntityQuotaSettings.DefaultQuotaValue)
                : query.Where(f => f.Settings.Quota != TenantEntityQuotaSettings.DefaultQuotaValue);
        }

        if (privacyFilter != RoomPrivacyFilter.None)
        {
            query = privacyFilter == RoomPrivacyFilter.Private
                ? query.Where(f => f.Settings.Private)
                : query.Where(f => !f.Settings.Private);
        }

        if (withAiFolder)
        {
            // The rooms that provide skills to the AI chat: Instructions rooms, whose Markdown files are the skills.
            query = query.Where(f => f.FolderType == FolderType.InstructionsRoom);
        }

        if (withoutTags)
        {
            query = query.Where(f => !filesDbContext.TagLink.Where(l => l.TenantId == tenantId).Join(filesDbContext.Tag, l => l.TagId, t => t.Id, (link, tag) => new { link.EntryId, tag })
                .Where(r => r.tag.TenantId == tenantId && r.tag.Type == TagType.Custom).Any(t => t.EntryId == f.Id.ToString()));
        }

        if (searchByTags && !withSubfolders && matchAllTags)
        {
            query = WhereCarriesAllTags(filesDbContext, query, tags);
        }
        else if (searchByTags && !withSubfolders)
        {
            query = query.Join(filesDbContext.TagLink.Where(l => l.TenantId == tenantId), f => f.Id.ToString(), t => t.EntryId, (folder, tag) => new { folder, tag.TagId })
                .Join(filesDbContext.Tag, r => r.TagId, t => t.Id, (result, tagInfo) => new { result.folder, result.TagId, tagInfo.TenantId, tagInfo.Name })
                .Where(r => r.TenantId == tenantId && tags.Contains(r.Name))
                .Select(r => r.folder).Distinct();
        }
        if (groupId.HasValue)
        {
            query =
                query.Join(filesDbContext.RoomGroupRef,
                        folder => folder.Id,
                        rg => rg.InternalRoomId,
                        (folder, rg) => new { folder, rg.GroupId })
                    .Where(x => x.GroupId == groupId.Value)
                    .Select(x => x.folder);
        }

        return query;
    }

    /// <summary>
    /// Keeps the rooms that carry a custom tag of each given name.
    /// </summary>
    private IQueryable<DbFolder> WhereCarriesAllTags(FilesDbContext filesDbContext, IQueryable<DbFolder> query, IEnumerable<string> tags)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        var carrying = filesDbContext.FolderIdsCarryingAllTags(tenantId, tags);

        return query.Where(f => carrying.Contains(f.Id.ToString()));
    }

    private IQueryable<DbFolder> BuildRoomsWithSubfoldersQuery(FilesDbContext filesDbContext, IEnumerable<int> roomsIds, IEnumerable<FolderType> folderTypes, IEnumerable<string> tags, bool searchByTags, bool searchByFilter, bool withoutTags,
        bool withoutMe, Guid subjectId, Guid subjectOwnerId, IEnumerable<string> subjectEntriesIds, RoomPrivacyFilter privacyFilter = RoomPrivacyFilter.None, bool withAiFolder = false,
        bool excludeAiProjectContent = false, bool matchAllTags = false)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        var q1 = GetFolderQuery(filesDbContext, f => roomsIds.Contains(f.Id));

        q1 = BuildRoomsQuery(filesDbContext, q1, folderTypes, tags, subjectId, searchByTags, withoutTags, searchByFilter, true, withoutMe, subjectOwnerId, subjectEntriesIds, privacyFilter: privacyFilter, withAiFolder: withAiFolder);

        IQueryable<DbFolder> subtree;

        if (searchByTags)
        {
            var q2 = matchAllTags ? WhereCarriesAllTags(filesDbContext, q1, tags).Select(f => f.Id) : q1.Join(filesDbContext.TagLink.Where(l => l.TenantId == tenantId), f => f.Id.ToString(), t => t.EntryId, (folder, tagLink) => new { folder, tagLink.TagId })
                .Join(filesDbContext.Tag, r => r.TagId, t => t.Id, (result, tag) => new { result.folder, tag.TenantId, tag.Name })
                .Where(r => r.TenantId == tenantId && tags.Contains(r.Name))
                .Select(r => r.folder.Id).Distinct();

            subtree = GetFolderQuery(filesDbContext)
                .Join(filesDbContext.Tree, f => f.Id, t => t.FolderId, (folder, tree) => new { folder, tree })
                .Where(r => q2.Contains(r.tree.ParentId))
                .Select(r => r.folder);
        }
        else if (!searchByFilter && !withoutTags && !withoutMe && !withAiFolder)
        {
            subtree = GetFolderQuery(filesDbContext)
                .Join(filesDbContext.Tree, r => r.Id, a => a.FolderId, (folder, tree) => new { folder, tree })
                .Where(r => roomsIds.Contains(r.tree.ParentId))
                .Select(r => r.folder);
        }
        else
        {
            subtree = GetFolderQuery(filesDbContext)
                .Join(filesDbContext.Tree, f => f.Id, t => t.FolderId, (folder, tree) => new { folder, tree })
                .Where(r => q1.Select(f => f.Id).Contains(r.tree.ParentId))
                .Select(r => r.folder);
        }

        if (!excludeAiProjectContent)
        {
            return subtree;
        }

        return subtree.Where(f => !filesDbContext.Tree.Any(t => t.FolderId == f.Id && t.Level > 0 &&
            filesDbContext.Folders.Any(p => p.Id == t.ParentId && p.FolderType == FolderType.AiProjectRoom)));
    }

    private static bool CheckInvalidFilters(IEnumerable<FilterType> filterTypes)
    {
        return filterTypes != null && filterTypes.Any(CheckInvalidFilter);
    }

    private static bool CheckInvalidFilter(FilterType filterType)
    {
        return filterType is
            FilterType.FilesOnly or
            FilterType.ByExtension or
            FilterType.DocumentsOnly or
            FilterType.ImagesOnly or
            FilterType.PresentationsOnly or
            FilterType.SpreadsheetsOnly or
            FilterType.ArchiveOnly or
            FilterType.MediaOnly or
            FilterType.DiagramsOnly or
            FilterType.Pdf or
            FilterType.PdfForm;
    }

    public async Task<IDataWriteOperator> CreateDataWriteOperatorAsync(
           int folderId,
           CommonChunkedUploadSession chunkedUploadSession,
           CommonChunkedUploadSessionHolder sessionHolder)
    {
        return (await globalStore.GetStoreAsync()).CreateDataWriteOperator(chunkedUploadSession, sessionHolder);
    }

    private async Task<IQueryable<DbFolder>> GetFoldersQueryWithFilters(
        int parentId,
        OrderBy orderBy,
        FilterType filterType,
        bool subjectGroup,
        Guid subjectId,
        string searchText,
        bool withSubfolders,
        bool excludeSubject,
        int roomId,
        FilesDbContext filesDbContext,
        List<FolderType> folderType = null,
        MetadataFilter metadataFilter = null)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        var q = GetFolderQuery(filesDbContext, r => r.ParentId == parentId);

        if (withSubfolders && (filterType != FilterType.None || subjectId != Guid.Empty || !string.IsNullOrEmpty(searchText) || metadataFilter is { IsEmpty: false }))
        {
            q = GetFolderQuery(filesDbContext)
                    .Join(filesDbContext.Tree, r => r.Id, a => a.FolderId, (folder, tree) => new { folder, tree })
                    .Where(r => r.tree.ParentId == parentId && r.tree.Level != 0)
                    .Select(r => r.folder);
        }

        q = await ApplyFolderSearchAsync(q, filesDbContext, searchText, metadataFilter);

        q = orderBy == null ? q : orderBy.SortedBy switch
        {
            SortedByType.Author => orderBy.IsAsc ? q.OrderBy(r => r.CreateBy) : q.OrderByDescending(r => r.CreateBy),
            SortedByType.AZ => orderBy.IsAsc ? q.OrderBy(r => r.Title) : q.OrderByDescending(r => r.Title),
            SortedByType.DateAndTime => orderBy.IsAsc ? q.OrderBy(r => r.ModifiedOn) : q.OrderByDescending(r => r.ModifiedOn),
            SortedByType.DateAndTimeCreation => orderBy.IsAsc ? q.OrderBy(r => r.CreateOn) : q.OrderByDescending(r => r.CreateOn),
            SortedByType.CustomOrder => q.Join(filesDbContext.FileOrder, a => a.Id, b => b.EntryId, (folder, order) => new { folder, order })
                                    .Where(r => r.order.EntryType == FileEntryType.Folder && r.order.TenantId == tenantId)
                                    .OrderBy(r => r.order.Order)
                                    .Select(r => r.folder),
            _ => q.OrderBy(r => r.Title)
        };

        if (subjectId != Guid.Empty)
        {
            if (subjectGroup)
            {
                var users = (await _userManager.GetUsersByGroupAsync(subjectId)).Select(u => u.Id).ToArray();
                q = q.Where(r => users.Contains(r.CreateBy));
            }
            else
            {
                q = excludeSubject ? q.Where(r => r.CreateBy != subjectId) : q.Where(r => r.CreateBy == subjectId);
            }
        }

        if (roomId != 0)
        {
            q = q.Join(filesDbContext.TagLink.Where(l => l.TenantId == tenantId).Join(filesDbContext.Tag, l => l.TagId, t => t.Id, (l, t) => new
            {
                t.TenantId,
                t.Type,
                t.Name,
                l.EntryId,
                l.EntryType
            }), f => f.Id.ToString(), t => t.EntryId, (folder, tag) => new { folder, tag })
                .Where(r => r.tag.TenantId == tenantId && r.tag.Type == TagType.Origin && r.tag.EntryType == FileEntryType.Folder &&
                            filesDbContext.Folders
                                .Any(f => f.TenantId == tenantId && f.Id ==
                                    filesDbContext.Tree
                                        .Where(t => t.FolderId == Convert.ToInt32(r.tag.Name) && t.ParentId == roomId)
                                        .OrderByDescending(t => t.Level)
                                        .Select(t => t.ParentId)
                                        .FirstOrDefault()))
                .Select(r => r.folder);
        }

        if (folderType is { Count: > 0 })
        {
            q = q.Join(filesDbContext.TagLink.Where(l => l.TenantId == tenantId).Join(filesDbContext.Tag, l => l.TagId, t => t.Id, (l, t) => new
                {
                    t.TenantId, t.Type, t.Name, l.EntryId, l.EntryType
                }), f => f.Id.ToString(), t => t.EntryId, (folder, tag) => new { folder, tag })
                .Where(r => r.tag.TenantId == tenantId && r.tag.Type == TagType.Origin && r.tag.EntryType == FileEntryType.Folder &&
                            filesDbContext.Tree.Any(t => t.FolderId == Convert.ToInt32(r.tag.Name) &&
                                                         filesDbContext.Folders.Any(f =>
                                                             f.Id == t.ParentId && f.TenantId == tenantId && folderType.Contains(f.FolderType))))
                .Select(r => r.folder);
        }

        return q;
    }
    private IQueryable<DbFolder> ApplyAdditionalFolderFilters(
            IQueryable<DbFolder> q,
            FilesDbContext filesDbContext,
            int parentId,
            FolderType parentType,
            AdditionalFilterOption additionalFilterOption)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        var currentUserId = _authContext.CurrentAccount.ID;
        var guestUserId = ASC.Core.Configuration.Constants.Guest.ID;
        var pdfCategories = new[] { (int)FilterType.PdfForm, (int)FilterType.Pdf };

        switch (additionalFilterOption)
        {
            case AdditionalFilterOption.MyFilesAndFolders:
                switch (parentType)
                {
                    case FolderType.FillingFormsRoom:
                        var foldersContainingMyFiles = filesDbContext.Folders
                            .Join(filesDbContext.Files, f => f.Id, file => file.ParentId, (folder, file) => new { folder, file })
                            .Join(filesDbContext.Tree, ff => ff.folder.Id, tree => tree.FolderId, (ff, tree) => new { ff.folder, ff.file, tree })
                            .Where(x => x.folder.TenantId == tenantId &&
                                        x.tree.ParentId == parentId &&
                                        x.file.CreateBy == currentUserId &&
                                        x.file.CreateBy != guestUserId)
                            .Select(x => x.folder.Id);

                        var parentFolderIds = filesDbContext.Folders
                            .Join(filesDbContext.Tree, f => f.Id, tree => tree.ParentId, (folder, tree) => new { folder, tree })
                            .Where(x => x.folder.TenantId == tenantId &&
                                        foldersContainingMyFiles.Contains(x.tree.FolderId))
                            .Select(x => x.folder.Id);

                        q = q.Where(f => parentFolderIds.Contains(f.Id) ||
                            (f.FolderType == FolderType.DEFAULT &&
                             filesDbContext.Files.Any(file =>
                                 file.ParentId == f.Id &&
                                 file.TenantId == tenantId &&
                                 pdfCategories.Contains(file.Category) &&
                                 filesDbContext.FilesProperties.Any(p =>
                                     p.EntryId == file.Id.ToString() &&
                                     p.TenantId == tenantId &&
                                     p.StartFilling == true))));
                        break;

                    default:
                        q = q.Join(filesDbContext.Files, folder => folder.Id, file => file.ParentId, (folder, file) => new { folder, file })
                             .Where(x => x.file.CreateBy == currentUserId)
                             .Select(x => x.folder);
                        break;
                }
                break;

            case AdditionalFilterOption.FormsWithFillingRole:
                q = q.Where(r =>
                    filesDbContext.Files.Any(f =>
                        f.ParentId == r.Id &&
                        pdfCategories.Contains(f.Category) &&
                        f.TenantId == tenantId &&
                        filesDbContext.FilesFormRoleMapping.Any(m =>
                            m.TenantId == tenantId &&
                            m.FormId == f.Id &&
                            m.UserId == currentUserId)
                    ) ||
                    filesDbContext.Tree.Any(t =>
                        t.ParentId == r.Id &&
                        filesDbContext.Files.Any(f =>
                            f.ParentId == t.FolderId &&
                            pdfCategories.Contains(f.Category) &&
                            f.TenantId == tenantId &&
                            filesDbContext.FilesFormRoleMapping.Any(m =>
                                m.TenantId == tenantId &&
                                m.FormId == f.Id &&
                                m.UserId == currentUserId)
                        )
                    )
                );
                break;
        }

        return q;
    }

    public async Task<string> GetBackupExtensionAsync(int folderId)
    {
        return (await globalStore.GetStoreAsync()).GetBackupExtension();
    }

    private IQueryable<DbFolder> GetSharedFoldersQuery(int parentId, FilesDbContext filesDbContext)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        var q = GetFolderQuery(filesDbContext)
                .Join(filesDbContext.Tree, folder => folder.Id, tree => tree.FolderId, (folder, tree) => new { folder, tree })
                .Where(r => r.tree.ParentId == parentId && r.tree.Level != 0)
                .Join(filesDbContext.Security, r => r.folder.Id, security => security.InternalEntryId, (r, security) => new { r.folder, security })
                .Where(r => r.security.TenantId == tenantId
                    && r.security.EntryType == FileEntryType.Folder
                    && (r.security.SubjectType == SubjectType.ExternalLink ||
                        r.security.SubjectType == SubjectType.PrimaryExternalLink ||
                        r.security.SubjectType == SubjectType.User ||
                        r.security.SubjectType == SubjectType.Group))
                .Select(r => r.folder);

        return q;
    }
}

/// <summary>A row of the chains of several folders: a folder of the chain of the folder <see cref="ChainOf"/>.</summary>
public class DbFolderChainQuery : DbFolderQuery
{
    public int ChainOf { get; init; }
}

public class DbFolderQuery
{
    public DbFolder Folder { get; init; }
    public DbFolder Root { get; set; }
    public DbRoomSettings Settings { get; set; }
    public List<UserShareInfo> UserShared { get; set; }
    public bool ParentShared { get; set; }
    public int Order { get; set; }

    public DbFolder Origin { get; set; }
    public DbFolder OriginRoom { get; set; }
    public DbFilesSecurity SharedRecord { get; set; }
    public DateTime? LastOpened { get; set; }
}

/// <summary>
/// What a row of <see cref="DbFolderQuery"/> takes from its parent folder alone, the same for every folder of that parent.
/// </summary>
public class FolderParentParts
{
    /// <summary>The root folder of the parent, which is the root of its folders too.</summary>
    public DbFolder Root { get; set; }

    /// <summary>Whether the parent or a folder above it has an external link.</summary>
    public bool ParentShared { get; set; }

    /// <summary>Whether the parent is, or lies in, a room with indexing on, where each folder has an order of its own.</summary>
    public bool Indexing { get; set; }

    /// <summary>
    /// Whether the parts of a parent can stand for the subqueries of its rows: the parent was found, and it gives
    /// its folders no order of their own, so their order is 0 as the row query would answer.
    /// </summary>
    public static bool StandsForRows(FolderParentParts parts)
    {
        return parts is { Indexing: false };
    }
}

public class FolderByTagQuery : IQueryResult<DbFolder>
{
    public DbFolder Entry { get; set; }
    public TagType Tag { get; set; }

    public DbFolder Origin { get; set; }
    public DbFolder OriginRoom { get; set; }
    public DateTime? LastOpened { get; set; }
    public DbFilesSecurity Security { get; set; }
}

public class ParentIdTitlePair
{
    public int ParentId { get; init; }
    public string Title { get; init; }
    public FolderType FolderType { get; init; }
}

public class FolderTypeUsedSpacePair
{
    public FolderType FolderType { get; set; }
    public long UsedSpace { get; set; }
}

public class OriginData
{
    public DbFolder OriginRoom { get; init; }
    public DbFolder OriginFolder { get; init; }
    public HashSet<KeyValuePair<string, FileEntryType>> Entries { get; init; }
}

public record FolderReassignInfo
{
    public int FolderId { get; init; }
    public Guid RoomOwnerId { get; init; }
}

[Scope(typeof(ICacheFolderDao<int>))]
internal class CacheFolderDao(
    FactoryIndexerFolder factoryIndexer,
    FactoryIndexerFolderMetadata factoryIndexerFolderMetadata,
    MetadataIndexHelper metadataIndexHelper,
    MetadataTemplatesCache metadataTemplatesCache,
    UserManager userManager,
    IDbContextFactory<FilesDbContext> dbContextManager,
    TenantManager tenantManager,
    TenantUtil tenantUtil,
    SetupInfo setupInfo,
    MaxTotalSizeStatistic maxTotalSizeStatistic,
    SettingsManager settingsManager,
    AuthContext authContext,
    IServiceProvider serviceProvider,
    IDaoFactory daoFactory,
    SelectorFactory selectorFactory,
    CrossDao crossDao,
    FolderMapper mapper,
    SecurityTreeRecordMapper securityRecordMapper,
    GlobalStore globalStore,
    GlobalFolder globalFolder,
    Global global,
    IDistributedLockProvider distributedLockProvider,
    StorageFactory storageFactory,
    IEventBus eventBus,
    ILogger<FolderDao> logger,
    GetRequestReads getRequestReads,
    IHttpContextAccessor httpContextAccessor)
    : FolderDao(
        factoryIndexer,
        factoryIndexerFolderMetadata,
        metadataIndexHelper,
        metadataTemplatesCache,
        userManager,
        dbContextManager,
        tenantManager,
        tenantUtil,
        setupInfo,
        maxTotalSizeStatistic,
        settingsManager,
        authContext,
        serviceProvider,
        daoFactory,
        selectorFactory,
        crossDao,
        mapper,
        securityRecordMapper,
        globalStore,
        globalFolder,
        global,
        distributedLockProvider,
        storageFactory,
        eventBus,
        logger,
        getRequestReads), ICacheFolderDao<int>
{
    private readonly FolderByIdMemo _folders = new();
    public override async Task<Folder<int>> GetFolderAsync(int folderId)
    {
        if (!_folders.TryGet(folderId, out var result))
        {
            result = _folders.Keep(folderId, await base.GetFolderAsync(folderId));
            KeepChainOfRoot(result);
        }

        return result;
    }

    private Func<IReadOnlyCollection<int>, IAsyncEnumerable<Folder<int>>> _readFolders;
    public async Task PrefetchFoldersAsync(IEnumerable<int> folderIds)
    {
        _readFolders ??= ReadFoldersAsync;

        foreach (var folder in await _folders.PrefetchAsync(folderIds, _readFolders))
        {
            KeepChainOfRoot(folder);
        }
    }

    // the read of several folders has the projection of the read of one (FromQuery, DbFolderQueryWithSharedAsync)
    private IAsyncEnumerable<Folder<int>> ReadFoldersAsync(IReadOnlyCollection<int> folderIds)
    {
        return base.GetFoldersAsync(folderIds);
    }

    private void KeepChainOfRoot(Folder<int> folder)
    {
        if (folder is { ParentId: 0 })
        {
            _parentFoldersCache.KeepKnown(folder.Id, [AsReadInChain(folder)]);
        }
    }

    /// <summary>
    /// The chain of a root is the root alone, so the root read here saves the query of its chain. The chain gets a
    /// copy: its folders and the folder read here are filled in by their readers apart from each other, and the
    /// query of a chain does not read the shares of a folder, so the copy carries none of the marks made from them.
    /// </summary>
    private static Folder<int> AsReadInChain(Folder<int> root)
    {
        var copy = (Folder<int>)root.Clone();

        copy.Shared = false;
        copy.SharedForUser = false;
        copy.SharedExternal = false;

        return copy;
    }

    // The chain of a folder stays as read until the scope ends. While a request is served, the chain of each of its
    // ancestors is kept with it; a scope without a request (a file operation, which moves folders between its reads)
    // keeps only the chains it has read itself.
    private readonly ParentChainMemo _parentFoldersCache = new();
    private Func<int, Task<List<Folder<int>>>> _readParentFolders;

    private bool KeepsAncestorChains => httpContextAccessor?.HttpContext != null;
    public override async IAsyncEnumerable<Folder<int>> GetParentFoldersAsync(int folderId)
    {
        if (folderId <= 0)
        {
            // the parent of a root, or a folder that is not stored yet: there is no chain to read
            yield break;
        }

        _readParentFolders ??= ReadParentFoldersAsync;

        foreach (var folder in await _parentFoldersCache.GetAsync(folderId, _readParentFolders, KeepsAncestorChains))
        {
            yield return folder;
        }
    }

    public Task<List<Folder<int>>> GetParentFoldersListAsync(int folderId)
    {
        if (folderId <= 0)
        {
            return Task.FromResult(new List<Folder<int>>());
        }

        _readParentFolders ??= ReadParentFoldersAsync;

        return _parentFoldersCache.GetAsync(folderId, _readParentFolders, KeepsAncestorChains);
    }

    private async Task<List<Folder<int>>> ReadParentFoldersAsync(int folderId)
    {
        return await base.GetParentFoldersAsync(folderId).ToListAsync();
    }

    private Func<IReadOnlyCollection<int>, Task<Dictionary<int, List<Folder<int>>>>> _readParentFoldersOfMany;
    public Task PrefetchParentFoldersAsync(IEnumerable<int> folderIds)
    {
        _readParentFoldersOfMany ??= ReadParentFoldersOfManyAsync;

        return _parentFoldersCache.PrefetchAsync(folderIds, _readParentFoldersOfMany, KeepsAncestorChains);
    }

    private readonly ConcurrentDictionary<int, bool> _containsFormsInFolderCache = new();
    public override async Task<bool> ContainsFormsInFolder(Folder<int> folder)
    {
        if (!_containsFormsInFolderCache.TryGetValue(folder.Id, out var result))
        {
            result = await base.ContainsFormsInFolder(folder);
            _containsFormsInFolderCache.TryAdd(folder.Id, result);
        }

        return result;
    }
}
