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

namespace ASC.Files.Core;

public interface IFolderDao<T>
{
    /// <summary>
    ///     Get folder by id.
    /// </summary>
    /// <param name="folderId">folder id</param>
    /// <returns>folder</returns>
    Task<Folder<T>> GetFolderAsync(T folderId);

    /// <summary>
    ///     Returns the folder with the given name and id of the root
    /// </summary>
    /// <param name="title"></param>
    /// <param name="parentId"></param>
    /// <returns></returns>
    Task<Folder<T>> GetFolderAsync(string title, T parentId);
    /// <summary>
    ///    Gets the root folder
    /// </summary>
    /// <param name="folderId">folder id</param>
    /// <returns>root folder</returns>
    Task<Folder<T>> GetRootFolderAsync(T folderId);

    /// <summary>
    ///    Gets the root folder
    /// </summary>
    /// <param name="fileId">file id</param>
    /// <returns>root folder</returns>
    Task<Folder<T>> GetRootFolderByFileAsync(T fileId);

    IAsyncEnumerable<Folder<T>> GetRoomsAsync(IEnumerable<T> parentsIds, IEnumerable<FilterType> filterTypes, IEnumerable<string> tags, Guid subjectId, string searchText, bool withSubfolders,
        bool withoutTags, bool excludeSubject, ProviderFilter provider, Guid subjectOwnerId, IEnumerable<string> subjectEntriesIds, QuotaFilter quotaFilter, int? groupId = null, RoomPrivacyFilter privacyFilter = RoomPrivacyFilter.None, bool withAiFolder = false,
        // roomTypeOnly: a condition next to filterTypes, the rooms read are of this type. It does not go together with
        // withSubfolders, where the rows read are not rooms alone.
        MetadataFilter metadataFilter = null, bool shareFlagsLater = false, FolderType? roomTypeOnly = null, bool matchAllTags = false);

    IAsyncEnumerable<Folder<T>> GetRoomsAsync(IEnumerable<T> roomsIds, IEnumerable<FilterType> filterTypes, IEnumerable<string> tags, Guid subjectId, string searchText, bool withSubfolders,
        bool withoutTags, bool excludeSubject, ProviderFilter provider, Guid subjectOwnerId, IEnumerable<string> subjectEntriesIds, IEnumerable<int> parentsIds = null, int? groupId = null, RoomPrivacyFilter privacyFilter = RoomPrivacyFilter.None, bool withAiFolder = false,
        MetadataFilter metadataFilter = null, bool excludeAiProjectContent = false, bool shareFlagsLater = false, bool matchAllTags = false);

    /// <summary>
    /// The rooms that can stand on a page of the Rooms section sorted by a date (<see cref="RoomsPage"/>), for an
    /// account that sees every room of the portal: the rooms under <paramref name="parentsIds"/> that are not private,
    /// are not form filling rooms and pass the filters of <see cref="GetRoomsAsync(IEnumerable{T}, IEnumerable{FilterType}, IEnumerable{string}, Guid, string, bool, bool, bool, ProviderFilter, Guid, IEnumerable{string}, QuotaFilter, int?, RoomPrivacyFilter, bool, MetadataFilter, bool, FolderType?, bool)"/>;
    /// a room of the AI rooms kinds only when <paramref name="account"/> created it or it is in
    /// <paramref name="aiHubRoomsOfAccount"/>. The rows come without the share records of each room. The totals of the
    /// whole list are left in <paramref name="page"/>. Provider based rooms are not read here.
    /// </summary>
    Task<List<Folder<T>>> GetRoomsPageAsync(RoomsPage page, IEnumerable<T> parentsIds, IEnumerable<FilterType> filterTypes, IEnumerable<string> tags, Guid subjectId, string searchText,
        bool withoutTags, bool excludeSubject, ProviderFilter provider, Guid subjectOwnerId, IEnumerable<string> subjectEntriesIds, QuotaFilter quotaFilter, int? groupId, bool withAiFolder,
        MetadataFilter metadataFilter, bool matchAllTags, Guid account, IReadOnlyCollection<T> aiHubRoomsOfAccount, IReadOnlyCollection<T> pinnedIds);

    IAsyncEnumerable<Folder<T>> GetAiHubRootProjectsAsync(IEnumerable<T> pinnedIds, int aiHubRootId, Guid userId, int count);

    IAsyncEnumerable<Folder<T>> GetProviderBasedRoomsAsync(SearchArea searchArea, IEnumerable<FilterType> filterTypes, IEnumerable<string> tags, Guid subjectId, string searchText, bool withoutTags,
        bool excludeSubject, ProviderFilter provider, Guid subjectOwnerId, IEnumerable<string> subjectEntriesIds, int? groupId = null, bool matchAllTags = false);

    IAsyncEnumerable<Folder<T>> GetProviderBasedRoomsAsync(SearchArea searchArea, IEnumerable<T> roomsIds, IEnumerable<FilterType> filterTypes, IEnumerable<string> tags,
        Guid subjectId, string searchText, bool withoutTags, bool excludeSubject, ProviderFilter provider, Guid subjectOwnerId, IEnumerable<string> subjectEntriesIds, int? groupId = null, bool matchAllTags = false);

    Task<int> GetProviderBasedRoomsCountAsync(SearchArea searchArea);

    /// <summary>
    ///     Get a list of folders in current folder.
    /// </summary>
    /// <param name="parentId"></param>
    IAsyncEnumerable<Folder<T>> GetFoldersAsync(T parentId);

    /// <summary>
    ///     Get a list of folders in current folder.
    /// </summary>
    /// <param name="parentId"></param>
    /// <param name="type"></param>
    IAsyncEnumerable<Folder<T>> GetFoldersAsync(T parentId, FolderType type);

    /// <summary>
    /// Get a list of folders.
    /// </summary>
    /// <param name="parentId"></param>
    /// <param name="orderBy"></param>
    /// <param name="filterType"></param>
    /// <param name="subjectGroup"></param>
    /// <param name="subjectID"></param>
    /// <param name="searchText"></param>
    /// <param name="withSubfolders"></param>
    /// <param name="excludeSubject"></param>
    /// <param name="offset"></param>
    /// <param name="count"></param>
    /// <param name="roomId"></param>
    /// <param name="containingMyFiles"></param>
    /// <param name="parentType"></param>
    /// <param name="containingForms"></param>
    /// <param name="folderType"></param>
    /// <param name="metadataFilter">the structured metadata filter</param>
    /// <returns></returns>
    IAsyncEnumerable<Folder<T>> GetFoldersAsync(T parentId, OrderBy orderBy, FilterType filterType, bool subjectGroup, Guid subjectID, string searchText,
        bool withSubfolders = false, bool excludeSubject = false, int offset = 0, int count = -1, T roomId = default, bool containingMyFiles = false, FolderType parentType = FolderType.DEFAULT, bool containingForms = false, List<FolderType> folderType = null,
        MetadataFilter metadataFilter = null);

    /// <summary>
    /// Gets the folder (s) by ID (s)
    /// </summary>
    /// <param name="folderIds"></param>
    /// <param
    ///     name="excludeParentIds">
    /// </param>
    /// <param name="filterType"></param>
    /// <param name="subjectGroup"></param>
    /// <param name="subjectID"></param>
    /// <param name="searchText"></param>
    /// <param name="searchSubfolders"></param>
    /// <param name="checkShare"></param>
    /// <param name="excludeSubject"></param>
    /// <param name="metadataFilter">the structured metadata filter; the third-party folders never carry metadata and are left out when it is set</param>
    /// <returns></returns>
    IAsyncEnumerable<Folder<T>> GetFoldersAsync(IEnumerable<T> folderIds, IEnumerable<T> excludeParentIds = null, FilterType filterType = FilterType.None, bool subjectGroup = false, Guid? subjectID = null, string searchText = "", bool searchSubfolders = false, bool checkShare = true, bool excludeSubject = false,
        MetadataFilter metadataFilter = null);

    /// <summary>
    ///     Get folder, contains folder with id
    /// </summary>
    /// <param name="folderId">folder id</param>
    /// <returns></returns>
    IAsyncEnumerable<Folder<T>> GetParentFoldersAsync(T folderId);
    /// <summary>
    ///     save or update folder
    /// </summary>
    /// <param name="folder"></param>
    /// <returns></returns>
    Task<T> SaveFolderAsync(Folder<T> folder);

    Task<T> SaveFolderAsync(Folder<T> folder, IEnumerable<Folder<T>> children);

    Task<T> SaveThreadFolderAsync(Folder<T> folder, Guid threadId, ThreadFolderKind kind);

    /// <summary>
    /// Converts an AI agent into an AI project in one transaction: the room becomes a Knowledge room, linked to the
    /// project when it holds knowledge files, and a new project takes the agent's threads, model, members and marks. Returns null when the room is not
    /// an AI agent, which is how a repeated call sees an agent that is already converted.
    /// </summary>
    Task<AiAgentConversion> ConvertAiAgentAsync(T roomId);

    /// <summary>
    ///     delete folder
    /// </summary>
    /// <param name="folderId">folder id</param>
    Task DeleteFolderAsync(T folderId);
    /// <summary>
    ///  move folder
    /// </summary>
    /// <param name="folderId">folder id</param>
    /// <param name="toFolderId">destination folder id</param>
    /// <param name="cancellationToken"></param>
    Task<T> MoveFolderAsync(T folderId, T toFolderId, CancellationToken? cancellationToken);
    /// <summary>
    /// Moves the folder. A non-null <paramref name="newTitle"/> is the title it arrives under, set by the move
    /// itself; third-party storages ignore it.
    /// </summary>
    Task<TTo> MoveFolderAsync<TTo>(T folderId, TTo toFolderId, string newTitle, CancellationToken? cancellationToken);
    Task<string> MoveFolderAsync(T folderId, string toFolderId, CancellationToken? cancellationToken);
    Task<int> MoveFolderAsync(T folderId, int toFolderId, CancellationToken? cancellationToken);

    /// <summary>
    /// Moves the folder like <see cref="MoveFolderAsync{TTo}"/> and runs <paramref name="inTransaction"/> on the context of the
    /// move right before its commit, so what it writes is committed together with the new parent and tree rows of the
    /// folder. The delegate can run more than once when the database retries the move. Third-party storages do not support it.
    /// </summary>
    Task<int> MoveFolderAsync(T folderId, int toFolderId, string newTitle, Func<FilesDbContext, Task> inTransaction);

    /// <summary>
    ///     copy folder
    /// </summary>
    /// <param name="folderId"></param>
    /// <param name="toFolderId"></param>
    /// <param name="cancellationToken"></param>
    /// <returns>
    /// </returns>
    Task<Folder<T>> CopyFolderAsync(T folderId, T toFolderId, CancellationToken? cancellationToken);
    Task<Folder<TTo>> CopyFolderAsync<TTo>(T folderId, TTo toFolderId, CancellationToken? cancellationToken);
    Task<Folder<string>> CopyFolderAsync(T folderId, string toFolderId, CancellationToken? cancellationToken);
    Task<Folder<int>> CopyFolderAsync(T folderId, int toFolderId, CancellationToken? cancellationToken);

    /// <summary>
    /// Validate the transfer operation directory to another directory.
    /// </summary>
    /// <param name="folderIds"></param>
    /// <param name="to"></param>
    /// <returns>
    /// Returns pair of file ID, file name, in which the same name.
    /// </returns>
    Task<IDictionary<T, string>> CanMoveOrCopyAsync(IEnumerable<T> folderIds, T to);
    Task<IDictionary<T, string>> CanMoveOrCopyAsync<TTo>(IEnumerable<T> folderIds, TTo to);
    Task<IDictionary<T, string>> CanMoveOrCopyAsync(IEnumerable<T> folderIds, string to);
    Task<IDictionary<T, string>> CanMoveOrCopyAsync(IEnumerable<T> folderIds, int to);

    /// <summary>
    ///     Rename folder
    /// </summary>
    /// <param name="folder"></param>
    /// <param name="newTitle">new name</param>
    Task<T> RenameFolderAsync(Folder<T> folder, string newTitle);

    /// <summary>
    ///    Update folder
    /// </summary>
    /// <param name="folder"></param>
    /// <param name="newTitle">new name</param>
    /// <param name="newQuota">new quota</param>
    /// <param name="indexing">indexing</param>
    /// <param name="denyDownload">denyDownload</param>
    /// <param name="lifetime">lifetime</param>
    /// <param name="watermark">watermark</param>
    /// <param name="color">color</param>
    /// <param name="cover">cover</param>
    /// <param name="chatSettings">chat settings</param>
    /// <param name="sendFormToExternalDB">send form to external DB</param>
    /// <param name="saveFormAsXLSX">save form as XLSX</param>
    Task<T> UpdateFolderAsync(Folder<T> folder, string newTitle, long newQuota, bool indexing, bool denyDownload, RoomDataLifetime lifetime, WatermarkSettings watermark, string color, string cover, ChatSettings chatSettings = null, bool? sendFormToExternalDB = null, bool? saveFormAsXLSX = null);

    /// <summary>
    ///    Change folder type
    /// </summary>
    /// <param name="folder"></param>
    /// <param name="folderType">new name</param>
    Task<T> ChangeFolderTypeAsync(Folder<T> folder, FolderType folderType);

    /// <summary>
    ///    Gets the number of files and folders to the container in your
    /// </summary>
    /// <param name="folderId">folder id</param>
    /// <returns></returns>
    Task<int> GetItemsCountAsync(T folderId);

    /// <summary>
    ///    Check folder on emptiness
    /// </summary>
    /// <param name="folderId">folder id</param>
    /// <returns></returns>
    Task<bool> IsEmptyAsync(T folderId);
    /// <summary>
    /// Check the need to use the trash before removing
    /// </summary>
    /// <param name="folder"></param>
    /// <returns></returns>
    bool UseTrashForRemoveAsync(Folder<T> folder);

    /// <summary>
    /// Check the need to use recursion for operations
    /// </summary>
    /// <param name="folderId"> </param>
    /// <param name="toRootFolderId"> </param>
    /// <returns></returns>
    bool UseRecursiveOperation(T folderId, T toRootFolderId);
    bool UseRecursiveOperation<TTo>(T folderId, TTo toRootFolderId);
    bool UseRecursiveOperation(T folderId, string toRootFolderId);
    bool UseRecursiveOperation(T folderId, int toRootFolderId);

    /// <summary>
    /// Check the possibility to calculate the number of subitems
    /// </summary>
    /// <param name="entryId"> </param>
    /// <returns></returns>
    bool CanCalculateSubitems(T entryId);

    /// <summary>
    /// Returns maximum size of file which can be uploaded to specific folder
    /// </summary>
    /// <param name="folderId">Id of the folder</param>
    /// <param name="chunkedUpload">Determines whenever supposed upload will be chunked (true) or not (false)</param>
    /// <returns>Maximum size of file which can be uploaded to folder</returns>
    Task<long> GetMaxUploadSizeAsync(T folderId, bool chunkedUpload = false);

    Task<IDataWriteOperator> CreateDataWriteOperatorAsync(
            T folderId,
            CommonChunkedUploadSession chunkedUploadSession,
            CommonChunkedUploadSessionHolder sessionHolder);


    Task<string> GetBackupExtensionAsync(T folderId);

    Task<bool> IsExistAsync(string title, T folderId);

    /// <summary>
    /// Get an available title for a file or folder entry that doesn't conflict with existing entries in the specified parent folder.
    /// </summary>
    /// <param name="requestTitle">The requested title for the file or folder</param>
    /// <param name="parentFolderId">The parent folder id where the entry will be placed</param>
    /// <returns>An available title that doesn't conflict with existing entries</returns>
    Task<string> GetAvailableTitleAsync(string requestTitle, T parentFolderId);

    #region Only for TMFolderDao

    /// <summary>
    /// Set created by
    /// </summary>
    /// <param name="oldOwnerId"></param>
    /// <param name="newOwnerId"></param>
    /// <param name="exceptFolderIds"></param>
    Task ReassignFoldersAsync(Guid oldOwnerId, Guid newOwnerId, IEnumerable<T> exceptFolderIds);


    /// <summary>
    /// Set created by
    /// </summary>
    /// <param name="newOwnerId"></param>
    /// <param name="folderIds"></param>
    Task ReassignFoldersAsync(Guid newOwnerId, IEnumerable<T> folderIds);

    /// <summary>
    /// Only in TMFolderDao
    /// </summary>
    /// <param name="module"></param>
    /// <param name="bunch"></param>
    /// <param name="data"></param>
    /// <param name="createIfNotExists"></param>
    /// <returns></returns>
    Task<T> GetFolderIDAsync(string module, string bunch, string data, bool createIfNotExists);

    /// <summary>
    /// Only in TMFolderDao
    /// </summary>
    /// <param name="folder"></param>
    /// <param name="quota">new quota</param>
    /// <returns></returns>
    Task<T> ChangeFolderQuotaAsync(Folder<T> folder, long quota);

    /// <summary>
    /// Only in TMFolderDao
    /// </summary>
    /// <param name="folderId"></param>
    /// <param name="size">folder size</param>
    /// <returns></returns>
    Task<T> ChangeTreeFolderSizeAsync(T folderId, long size);

    /// <summary>
    ///  Returns id folder "My Documents"
    /// Only in TMFolderDao
    /// </summary>
    /// <param name="createIfNotExists"></param>
    /// <param name="userId"></param>
    /// <returns></returns>
    Task<T> GetFolderIDUserAsync(bool createIfNotExists, Guid? userId = null);

    /// <summary>
    /// Returns id folder "Shared with me"
    /// Only in TMFolderDao
    /// </summary>
    /// <param name="createIfNotExists"></param>
    /// <returns></returns>
    Task<T> GetFolderIDShareAsync(bool createIfNotExists);

    /// <summary>
    /// Returns id folder "Recent"
    /// Only in TMFolderDao
    /// </summary>
    /// <param name="createIfNotExists"></param>
    /// <returns></returns>
    Task<T> GetFolderIDRecentAsync(bool createIfNotExists);

    /// <summary>
    /// Returns id folder "Favorites"
    /// Only in TMFolderDao
    /// </summary>
    /// <param name="createIfNotExists"></param>
    /// <returns></returns>
    Task<T> GetFolderIDFavoritesAsync(bool createIfNotExists);

    /// <summary>
    /// Returns id folder "Templates"
    /// Only in TMFolderDao
    /// </summary>
    /// <param name="createIfNotExists"></param>
    /// <returns></returns>
    Task<T> GetFolderIDTemplatesAsync(bool createIfNotExists);

    /// <summary>
    /// Returns id folder "Privacy"
    /// Only in TMFolderDao
    /// </summary>
    /// <param name="createIfNotExists"></param>
    /// <param name="userId"></param>
    /// <returns></returns>
    Task<T> GetFolderIDPrivacyAsync(bool createIfNotExists, Guid? userId = null);

    /// <summary>
    /// Returns id folder "Trash"
    /// Only in TMFolderDao
    /// </summary>
    /// <param name="createIfNotExists"></param>
    /// <param name="userId"></param>
    /// <returns></returns>
    Task<T> GetFolderIDTrashAsync(bool createIfNotExists, Guid? userId = null);

    /// <summary>
    /// Returns id folder "Projects"
    /// Only in TMFolderDao
    /// </summary>
    /// <param name="createIfNotExists"></param>
    /// <returns></returns>
    Task<T> GetFolderIDProjectsAsync(bool createIfNotExists);

    /// <summary>
    /// Returns id folder "VirtualRooms"
    /// Only in TMFolderDao
    /// </summary>
    /// <param name="createIfNotExists"></param>
    /// <returns></returns>
    Task<T> GetFolderIDVirtualRooms(bool createIfNotExists);

    Task<T> GetFolderIDRoomTemplatesAsync(bool createIfNotExists);
    Task<T> GetFolderIDDefaultTemplatesAsync(bool createIfNotExists);

    /// <summary>
    /// Returns id folder "Archive"
    /// Only in TMFolderDao
    /// </summary>
    /// <param name="createIfNotExists"></param>
    /// <returns></returns>
    Task<T> GetFolderIDArchive(bool createIfNotExists);

    /// <summary>
    /// Returns id folder "AiAgents"
    /// Only in TMFolderDao
    /// </summary>
    /// <param name="createIfNotExists"></param>
    /// <returns></returns>
    Task<T> GetFolderIDAiAgentsAsync(bool createIfNotExists);

    /// <summary>
    /// Returns id folder "AiHub"
    /// Only in TMFolderDao
    /// </summary>
    /// <param name="createIfNotExists"></param>
    /// <returns></returns>
    Task<T> GetFolderIDAiHubAsync(bool createIfNotExists);

    /// <summary>
    /// Returns id folder "Forms"
    /// Only in TMFolderDao
    /// </summary>
    /// <param name="createIfNotExists"></param>
    /// <returns></returns>
    Task<T> GetFolderIDFormsAsync(bool createIfNotExists);

    /// <summary>
    /// The ID of the root of the private rooms section.
    /// </summary>
    Task<T> GetFolderIDPrivateRoomsAsync(bool createIfNotExists);

    /// <summary>
    /// Return id of related object
    /// Only in TMFolderDao
    /// </summary>
    /// <param name="folderID"></param>
    /// <returns></returns>
    Task<string> GetBunchObjectIDAsync(T folderID);

    IAsyncEnumerable<OriginData> GetOriginsDataAsync(IEnumerable<T> entriesIds);

    /// <summary>
    /// Tries to return id of the parent virtual room
    /// Only in TMFolderDao
    /// </summary>
    /// <param name="entry"></param>
    /// <returns></returns>
    Task<(T RoomId, string RoomTitle, FolderType)> GetParentRoomInfoFromFileEntryAsync(FileEntry<T> entry);
    Task<Folder<T>> GetFirstParentTypeFromFileEntryAsync(FileEntry<T> entry);

    /// <summary>
    /// The number of folders directly in <paramref name="parentId"/>, the same for every caller: the count a quota
    /// is checked against. <see cref="GetFoldersCountAsync"/> is the total of a listing and leaves out the folders
    /// the caller has a Restrict record on.
    /// Only in TMFolderDao
    /// </summary>
    Task<int> GetChildFoldersCountAsync(T parentId);

    Task<int> GetFoldersCountAsync(T parentId, FilterType filterType, bool subjectGroup, Guid subjectId, string searchText, bool withSubfolders = false, bool excludeSubject = false,
        T roomId = default, FolderType parentType = FolderType.DEFAULT, AdditionalFilterOption additionalFilterOption = AdditionalFilterOption.All, List<FolderType> folderType = null,
        MetadataFilter metadataFilter = null);
    Task<FilesStatisticsResultDto> GetFilesUsedSpace();
    Task<bool> ContainsFormsInFolder(Folder<T> folder);
    Task<int> SetCustomOrder(T folderId, T parentFolderId, int order);

    Task InitCustomOrder(Dictionary<T, int> folderIds, T parentFolderId);
    Task<T> SetWatermarkSettings(WatermarkSettings waterMarks, Folder<T> folder);
    Task<Folder<T>> DeleteLifetimeSettings(Folder<T> room);

    /// <summary>
    /// Get chat settings for the agent.
    /// </summary>
    /// <param name="agentId">agent (room) id</param>
    /// <returns>chat settings</returns>
    Task<ChatSettings> GetChatSettingsAsync(T agentId);

    /// <summary>
    /// Get chat settings for the list of agents.
    /// </summary>
    /// <param name="agentIds">agent (room) ids</param>
    /// <returns>chat settings by agent (room) id</returns>
    Task<Dictionary<T, ChatSettings>> GetChatSettingsAsync(IEnumerable<T> agentIds);

    IAsyncEnumerable<Folder<T>> GetFoldersByTagAsync(Guid tagOwner, IEnumerable<TagType> tagType, FilterType filterType, bool subjectGroup, Guid subjectId,
        string searchText, bool excludeSubject, Location? location, int trashId, List<FolderType> folderType, OrderBy orderBy, int offset, int count,
        MetadataFilter metadataFilter = null);

    Task<int> GetSharedFoldersCountAsync(T parentId);

    IAsyncEnumerable<Folder<T>> GetSharedFoldersAsync(T parentId, int offset = 0, int count = -1);

    #endregion
}

public interface ICacheFolderDao<T> : IFolderDao<T>
{
    /// <summary>
    /// Reads the folders among the given ones that the scope has not read yet with one query, so that
    /// <see cref="IFolderDao{T}.GetFolderAsync(T)"/> answers each stored one of them without a query of its own. A
    /// single folder not read yet, and an id of no stored folder, are left to their own read. For a caller that
    /// knows several folders it is about to read one by one: the section roots of a start page.
    /// </summary>
    /// <param name="folderIds">The folders to read; repeated ids and ids of no stored folder are allowed.</param>
    Task PrefetchFoldersAsync(IEnumerable<T> folderIds);

    /// <summary>
    /// Reads the parent chains of the given folders that the scope has not read yet with one query, so that
    /// <see cref="IFolderDao{T}.GetParentFoldersAsync"/> answers each of them without a query of its own. For a page
    /// whose entries lie in several folders: a search through the subfolders, a view.
    /// </summary>
    /// <param name="folderIds">The folders the chains end with; repeated ids and ids of no stored folder are allowed.</param>
    Task PrefetchParentFoldersAsync(IEnumerable<T> folderIds);

    /// <summary>
    /// The chain <see cref="IFolderDao{T}.GetParentFoldersAsync"/> returns, as the list the scope keeps for the folder.
    /// The list is shared by every caller of the scope: it is read, never changed.
    /// </summary>
    Task<List<Folder<T>>> GetParentFoldersListAsync(T folderId);
}
