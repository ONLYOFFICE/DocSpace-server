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

namespace ASC.Files.Core.ApiModels.ResponseDto;

/// <summary>
/// One page of the contents of a folder or of a section: its entries split into files and folders, the folder itself,
/// and the counters needed to page through the rest.
/// </summary>
public class FolderContentDto<T>
{
    /// <summary>
    /// The file entries of this page. It is empty when the folder holds no files, when the filters matched none of
    /// them, and in the sections that list rooms only.
    /// </summary>
    /// <example>[{"id": 10, "title": "document.docx"}]</example>
    public List<FileEntryBaseDto> Files { get; set; }

    /// <summary>
    /// The folder entries of this page. In a section of rooms these entries are the rooms themselves, which is where
    /// their type, tags, logo and quota are read from.
    /// </summary>
    /// <example>[{"id": 20, "title": "My Folder"}]</example>
    public List<FileEntryBaseDto> Folders { get; set; }

    /// <summary>
    /// The websites of this page, present only when the folder is a knowledge base: they come before its files, in
    /// their own order. It is empty when the knowledge base holds no websites, when the filters matched none of them,
    /// and on a page past them; every other folder and section leaves the field out.
    /// </summary>
    /// <example>[{"id": 42, "url": "https://partner-portal.example.com/help"}]</example>
    public List<KnowledgeWebsiteDto> Websites { get; set; }

    /// <summary>
    /// The folder or section the page was read from, with its own title, type and access rights. It describes the
    /// container, not the entries, and is filled in even when the page is empty.
    /// </summary>
    /// <example>{"id": 10, "title": "My Documents"}</example>
    public FolderDto<T> Current { get; set; }

    /// <summary>
    /// The breadcrumbs of the current folder, ordered from the root of the section down to it. Each element carries
    /// the identifier, the title and the folder and room types, and folders the caller cannot read are left out, so
    /// the chain can be shorter than the real depth.
    /// </summary>
    /// <example>[{"id": 1, "title": "Rooms", "folderType": 14}]</example>
    public required object PathParts { get; set; }

    /// <summary>
    /// The position of the first entry of this page in the whole result, echoing the requested start index. Add the
    /// number of entries received to it to ask for the next page.
    /// </summary>
    /// <example>0</example>
    public int StartIndex { get; set; }

    /// <summary>
    /// How many entries this page carries, files, folders and websites together. A page shorter than the requested
    /// size means the result is exhausted.
    /// </summary>
    /// <example>4</example>
    public int Count { get; set; }

    /// <summary>
    /// How many entries matched before paging was applied, across the whole folder, websites included. Page until the
    /// start index plus the entries received reaches it.
    /// </summary>
    /// <example>4</example>
    public required int Total { get; set; }

    /// <summary>
    /// How many entries of this folder are marked as new for the caller. It is 0 for every listing when the account
    /// has switched the new-item badges off, so a zero here does not prove that nothing has changed.
    /// </summary>
    /// <example>0</example>
    public int New { get; set; }
}

[Singleton]
public class FolderContentDtoHelperSettings(IConfiguration configuration)
{
    public int FoldersDtoParallelism { get; } = int.TryParse(configuration["files:folders-dto:parallelism"], out var parallelism) ? parallelism : 5;
}

[Scope]
public class FolderContentDtoHelper(
    FileStorageService fileStorageService,
    FileSecurity fileSecurity,
    FileDtoHelper fileWrapperHelper,
    FolderDtoHelper folderWrapperHelper,
    BadgesSettingsHelper badgesSettingsHelper,
    FileSecurityCommon fileSecurityCommon,
    AuthContext authContext,
    BreadCrumbsManager breadCrumbsManager,
    AiAccessibility accessibility,
    AiHubRoomsInfoProvider aiHubRoomsInfoProvider,
    IDaoFactory daoFactory,
    FolderContentDtoHelperSettings settings,
    KnowledgeWebsiteDtoMapper knowledgeWebsiteDtoMapper)
{
    public async Task<FolderContentDto<T>> GetAsync<T>(T folderId, Guid? userIdOrGroupId, Guid? sharedBy, FilterType? filterType, T roomId, bool? searchInContent, bool? withSubFolders, bool? excludeSubject, ApplyFilterOption? applyFilterOption, SearchArea? searchArea, string sortByFilter, SortOrder sortOrder, int startIndex, int limit, string text, string[] extension = null, FormsItemDto formsItemDto = null, Location? location = null, List<FolderType> folderType = null, MetadataFilter metadataFilter = null, bool aiHubRootProjects = false)
    {
        var types = filterType.HasValue ? new[] { filterType.Value } : null;

        var folderContentWrapper = await ToFolderContentWrapperAsync(folderId, userIdOrGroupId ?? Guid.Empty, sharedBy ?? Guid.Empty,types, roomId, searchInContent ?? false, withSubFolders ?? false, excludeSubject ?? false, applyFilterOption ?? ApplyFilterOption.All, text, extension, searchArea ?? SearchArea.Active, formsItemDto, location, sortByFilter, sortOrder, startIndex, limit, folderType, metadataFilter, aiHubRootProjects);

        return folderContentWrapper.NotFoundIfNull();
    }

    /// <summary>
    /// Reads what the listings of the given folders ask about the folders themselves with one read per kind, before
    /// they are listed one after another (<see cref="FileStorageService.PrefetchListedFoldersAsync"/>).
    /// </summary>
    public Task PrefetchListedFoldersAsync(IReadOnlyCollection<int> folderIds)
    {
        return fileStorageService.PrefetchListedFoldersAsync(folderIds);
    }

    /// <summary>
    /// The access check of an entry asks for the chain of its parent. The entries of a folder share one parent, whose
    /// chain the request has read by now; the entries of a search through the subfolders lie in many folders, and their
    /// chains are read here with one query instead of one per folder.
    /// </summary>
    private Task PrefetchParentChainsAsync(List<FileEntry> entries)
    {
        if (entries.Count < 2 || daoFactory.GetCacheFolderDao<int>() is not ICacheFolderDao<int> folderDao)
        {
            return Task.CompletedTask;
        }

        return folderDao.PrefetchParentFoldersAsync(entries.OfType<FileEntry<int>>().Where(e => e.Security == null).Select(e => e.ParentId));
    }

    /// <summary>
    /// Builds the page from the entries already read. The search text the listing was filtered by, when there was one,
    /// lets the page say where its entries matched it in their metadata, the hidden templates included when the search
    /// looked at them.
    /// </summary>
    public async Task<FolderContentDto<T>> GetAsync<T>(T parentId, DataWrapper<T> folderItems, int startIndex, string searchText = null, bool includeHiddenMetadata = false)
    {
        var result = new FolderContentDto<T>
        {
            PathParts = folderItems.FolderPathParts,
            StartIndex = startIndex,
            Total = folderItems.Total,
            Count = folderItems.Entries.Count + (folderItems.Websites?.Count ?? 0)
        };

        var expiration = TimeSpan.MaxValue;
        if (folderItems.ParentRoom is { SettingsLifetime: not null })
        {
            expiration = DateTime.UtcNow - folderItems.ParentRoom.SettingsLifetime.GetExpirationUtc();
        }

        List<FileShareRecord<string>> currentUsersRecords = null;
        if (folderItems.FolderInfo is { FolderType: FolderType.VirtualRooms or FolderType.Archive or FolderType.RoomTemplates or FolderType.DefaultTemplates } ||
            folderItems.FolderInfo is { FolderType: FolderType.AiHub } && folderItems.Entries.Count > 0)
        {
            currentUsersRecords = await fileSecurity.GetUserRecordsAsync().ToListAsync();
        }

        if (folderItems.FolderInfo is { FolderType: FolderType.AiAgents })
        {
            await SetAgentsChatSettingsAsync(folderItems);
        }

        var aiStatus = await accessibility.GetStatusAsync();

        var pageFolders = folderItems.Entries.Append(folderItems.FolderInfo);
        var linkedProjectsCounts = await aiHubRoomsInfoProvider.GetLinkedProjectsCountsAsync(pageFolders);
        var aiSummaries = await aiHubRoomsInfoProvider.GetSummariesAsync(pageFolders);
        var knowledgeRoomsInfo = await aiHubRoomsInfoProvider.GetKnowledgeRoomsInfoAsync(pageFolders);

        await folderWrapperHelper.PrefetchPrivateLinksCountsAsync(folderItems.Entries, currentUsersRecords);

        // what the folder DTOs would otherwise ask once per entry, read here once for the page
        await folderWrapperHelper.PrefetchIsFavoriteAsync(pageFolders);
        await PrefetchParentChainsAsync(folderItems.Entries);

        if (pageFolders.Any(f => f is IFolder { IsRoom: true }))
        {
            await folderWrapperHelper.PrefetchRoomQuotaAsync();
        }

        if (folderItems.ParentRoom is { FolderType: FolderType.VirtualDataRoom, SettingsIndexing: true })
        {
            var order = await breadCrumbsManager.GetBreadCrumbsOrderAsync(parentId);

            if (currentUsersRecords == null &&
                folderItems.Entries.Exists(f => f is IFolder { IsRoom: true }) &&
                await fileSecurityCommon.IsDocSpaceAdministratorAsync(authContext.CurrentAccount.ID))
            {
                currentUsersRecords = await fileSecurity.GetUserRecordsAsync().ToListAsync();
            }

            var entries = (await GetEntriesDto(folderItems.Entries, order, folderItems.FolderInfo)).ToList();

            result.Files = entries.Where(r => r.FileEntryType == FileEntryType.File).ToList();
            result.Folders = entries.Where(r => r.FileEntryType == FileEntryType.Folder).ToList();
        }
        else
        {
            var files = new List<FileEntry>();
            var folders = new List<FileEntry>();

            foreach (var e in folderItems.Entries)
            {
                switch (e.FileEntryType)
                {
                    case FileEntryType.File:
                        files.Add(e);
                        break;
                    case FileEntryType.Folder:
                        folders.Add(e);
                        break;
                }
            }

            if (currentUsersRecords == null &&
                folders.Exists(f => f is IFolder { IsRoom: true }) &&
                await fileSecurityCommon.IsDocSpaceAdministratorAsync(authContext.CurrentAccount.ID))
            {
                currentUsersRecords = await fileSecurity.GetUserRecordsAsync().ToListAsync();
            }

            var foldersTask = GetFoldersDto(folders, contextFolder: folderItems.FolderInfo);
            var filesTask = GetFilesDto(files, contextFolder: folderItems.FolderInfo);

            await Task.WhenAll(foldersTask, filesTask);

            result.Files = [.. filesTask.Result];
            result.Folders = [.. foldersTask.Result];
        }


        var currentTask = GetFolderDto(folderItems.FolderInfo, contextFolder: folderItems.FolderInfo);
        var isEnableBadges = badgesSettingsHelper.GetEnabledForCurrentUserAsync();

        await Task.WhenAll(currentTask, isEnableBadges);

        result.PathParts = folderItems.FolderPathParts;
        result.StartIndex = startIndex;
        result.Total = folderItems.Total;
        result.New = isEnableBadges.Result ? folderItems.New : 0;
        result.Current = (FolderDto<T>)currentTask.Result;

        if (folderItems.Websites != null)
        {
            result.Websites = await knowledgeWebsiteDtoMapper.MapAsync(folderItems.FolderInfo, folderItems.Websites);
        }

        if (folderItems.ParentRoom is { FolderType: FolderType.AiRoom })
        {
            result.Current.RootRoomType = DocSpaceHelper.MapToRoomType(folderItems.ParentRoom.FolderType);
        }

        // the metadata of the whole page, files and folders together, in one pass
        List<FileEntryDto<int>> pageEntries = [.. (result.Files ?? []).OfType<FileEntryDto<int>>(), .. (result.Folders ?? []).OfType<FileEntryDto<int>>()];

        await fileWrapperHelper.SetMetadataAsync(pageEntries, searchText, includeHiddenMetadata);

        return result;

        async Task<IEnumerable<FileEntryBaseDto>> GetEntriesDto(List<FileEntry> fileEntries, string entriesOrder = null, IFolder contextFolder = null)
        {
            var count = fileEntries.Count;
            var entryDtos = new FileEntryBaseDto[count];
            await Parallel.ForEachAsync(Enumerable.Range(0, count),
                new ParallelOptions { MaxDegreeOfParallelism = settings.FoldersDtoParallelism },
                async (i, _) =>
                {
                    var e = fileEntries[i];
                    entryDtos[i] = e.FileEntryType == FileEntryType.File
                        ? await GetFileDto(e, entriesOrder, contextFolder)
                        : await GetFolderDto(e, entriesOrder, contextFolder);
                });
            return entryDtos;
        }

        async Task<IEnumerable<FileEntryBaseDto>> GetFilesDto(List<FileEntry> fileEntries, string entriesOrder = null, IFolder contextFolder = null)
        {
            var count = fileEntries.Count;
            var fileDtos = new FileEntryBaseDto[count];
            await Parallel.ForEachAsync(Enumerable.Range(0, count),
                new ParallelOptions { MaxDegreeOfParallelism = settings.FoldersDtoParallelism },
                async (i, _) => fileDtos[i] = await GetFileDto(fileEntries[i], entriesOrder, contextFolder));
            return fileDtos;
        }

        async Task<FileEntryBaseDto> GetFileDto(FileEntry fileEntry, string entriesOrder = null, IFolder contextFolder = null)
        {
            return fileEntry switch
            {
                File<int> fol1 => await fileWrapperHelper.GetAsync(fol1, entriesOrder, expiration, contextFolder, aiStatus),
                File<string> fol2 => await fileWrapperHelper.GetAsync(fol2, entriesOrder, expiration, contextFolder, aiStatus),
                _ => null
            };
        }

        async Task<IEnumerable<FileEntryBaseDto>> GetFoldersDto(List<FileEntry> folderEntries, string entriesOrder = null, IFolder contextFolder = null)
        {
            var count = folderEntries.Count;
            var folderDtos = new FileEntryBaseDto[count];
            await Parallel.ForEachAsync(Enumerable.Range(0, count),
                new ParallelOptions { MaxDegreeOfParallelism = settings.FoldersDtoParallelism },
                async (i, _) => folderDtos[i] = await GetFolderDto(folderEntries[i], entriesOrder, contextFolder));
            return folderDtos;
        }

        async Task<FileEntryBaseDto> GetFolderDto(FileEntry folderEntry, string entriesOrder = null, IFolder contextFolder = null)
        {
            return folderEntry switch
            {
                Folder<int> fol1 => await folderWrapperHelper.GetAsync(fol1, currentUsersRecords, entriesOrder, contextFolder, linkedProjectsCounts, aiSummaries, knowledgeRoomsInfo),
                Folder<string> fol2 => await folderWrapperHelper.GetAsync(fol2, currentUsersRecords, entriesOrder, contextFolder),
                _ => null,
            };
        }
    }

    private async Task SetAgentsChatSettingsAsync<T>(DataWrapper<T> folderItems)
    {
        var agentFolders = folderItems.Entries.OfType<Folder<int>>().Where(f => f.IsAgent).ToList();

        var ids = agentFolders.Where(f => f.ChatSettings == null).Select(f => f.Id).Distinct().ToList();
        if (ids.Count == 0)
        {
            return;
        }

        var chatSettings = await daoFactory.GetFolderDao<int>().GetChatSettingsAsync(ids);
        foreach (var folder in agentFolders)
        {
            if (folder.ChatSettings == null && chatSettings.TryGetValue(folder.Id, out var settings))
            {
                folder.ChatSettings = settings;
            }
        }
    }

    private async Task<FolderContentDto<T>> ToFolderContentWrapperAsync<T>(
        T folderId,
        Guid userIdOrGroupId,
        Guid sharedBy,
        IEnumerable<FilterType> filterTypes,
        T roomId,
        bool searchInContent,
        bool withSubFolders,
        bool excludeSubject,
        ApplyFilterOption applyFilterOption,
        string text,
        string[] extension,
        SearchArea searchArea,
        FormsItemDto formsItemDto,
        Location? location,
        string sortByFilter,
        SortOrder sortOrder,
        int startIndex,
        int count,
        List<FolderType> folderType = null,
        MetadataFilter metadataFilter = null,
        bool aiHubRootProjects = false)
    {
        OrderBy orderBy = null;
        if (SortedByTypeExtensions.TryParse(sortByFilter, true, out var sortBy))
        {
            orderBy = new OrderBy(sortBy, sortOrder == SortOrder.Ascending);
        }

        var items = await fileStorageService.GetFolderItemsAsync(
            folderId,
            startIndex,
            count,
            filterTypes,
            filterTypes?.FirstOrDefault() == FilterType.ByUser,
            userIdOrGroupId,
            sharedBy,
            text,
            extension,
            searchInContent,
            withSubFolders,
            orderBy,
            excludeSubject: excludeSubject,
            roomId: roomId,
            applyFilterOption: applyFilterOption,
            searchArea: searchArea,
            formsItemDto: formsItemDto,
            location: location,
            folderType: folderType,
            metadataFilter: metadataFilter,
            aiHubRootProjects: aiHubRootProjects);

        var aiHubRoot = aiHubRootProjects && items.FolderInfo is { FolderType: FolderType.AiHub };

        return await GetAsync(folderId, items, aiHubRoot ? 0 : startIndex, text, metadataFilter?.IncludeHiddenTemplates ?? false);
    }

}
