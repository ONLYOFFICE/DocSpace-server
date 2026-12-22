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

namespace ASC.Files.Thirdparty.ProviderDao;

[Scope(typeof(IFolderDao<string>))]
internal class ProviderFolderDao(SetupInfo setupInfo,
        IServiceProvider serviceProvider,
        TenantManager tenantManager,
        ISecurityDao<string> securityDao,
        CrossDao crossDao,
        GlobalFolderHelper globalFolderHelper,
        IProviderDao providerDao,
        IDbContextFactory<FilesDbContext> dbContextFactory,
        AuthContext authContext,
        SelectorFactory selectorFactory)
    : ProviderDaoBase(serviceProvider, tenantManager, crossDao, selectorFactory, securityDao), IFolderDao<string>
{
    public async Task<Folder<string>> GetFolderAsync(string folderId)
    {
        var selector = _selectorFactory.GetSelector(folderId);
        if (selector == null)
        {
            return null;
        }

        var folderDao = selector.GetFolderDao(folderId);
        var result = await folderDao.GetFolderAsync(selector.ConvertId(folderId));

        return await ResolveParentAsync(result);
    }

    public async Task<Folder<string>> GetFolderAsync(string title, string parentId)
    {
        var selector = _selectorFactory.GetSelector(parentId);

        // A numeric string has no selector (SelectorFactory.GetSelector gives null): it is no third-party id,
        // so nothing is found, as GetFolderAsync(string) answers it. Used as a selector, the null was a
        // NullReferenceException (500).
        if (selector == null)
        {
            return null;
        }

        var folder = await selector.GetFolderDao(parentId).GetFolderAsync(title, selector.ConvertId(parentId));

        return await ResolveParentAsync(folder);
    }

    public async Task<Folder<string>> GetRootFolderAsync(string folderId)
    {
        var selector = _selectorFactory.GetSelector(folderId);

        // Not a third-party id: see GetFolderAsync(string, string).
        if (selector == null)
        {
            return null;
        }

        var folderDao = selector.GetFolderDao(folderId);

        var folder = await folderDao.GetRootFolderAsync(selector.ConvertId(folderId));

        return await ResolveParentAsync(folder);
    }

    public async Task<Folder<string>> GetRootFolderByFileAsync(string fileId)
    {
        var selector = _selectorFactory.GetSelector(fileId);

        // Not a third-party id: see GetFolderAsync(string, string).
        if (selector == null)
        {
            return null;
        }

        var folderDao = selector.GetFolderDao(fileId);

        var folder = await folderDao.GetRootFolderByFileAsync(selector.ConvertId(fileId));

        return await ResolveParentAsync(folder);
    }

    public IAsyncEnumerable<Folder<string>> GetRoomsAsync(IEnumerable<string> roomsIds, IEnumerable<FilterType> filterTypes, IEnumerable<string> tags, Guid subjectId, string searchText, bool withSubfolders, bool withoutTags,
        bool excludeSubject, ProviderFilter provider, Guid subjectOwnerId, IEnumerable<string> subjectEntriesIds, IEnumerable<int> parentsIds = null, int? groupId = null, RoomPrivacyFilter privacyFilter = RoomPrivacyFilter.None, bool withAiFolder = false,
        MetadataFilter metadataFilter = null, bool excludeAiProjectContent = false, bool shareFlagsLater = false, bool matchAllTags = false)
    {
        var result = AsyncEnumerable.Empty<Folder<string>>();

        foreach (var (selectorLocal, matchedIds) in _selectorFactory.GetSelectors(roomsIds))
        {
            if (selectorLocal == null)
            {
                continue;
            }

            result = result.Concat(matchedIds.GroupBy(selectorLocal.GetIdCode).ToAsyncEnumerable()
                .SelectMany(matchedId =>
                {
                    var folderDao = selectorLocal.GetFolderDao(matchedId.FirstOrDefault());

                    return folderDao.GetRoomsAsync(matchedId.Select(selectorLocal.ConvertId).ToList(), filterTypes, tags, subjectId, searchText, withSubfolders, withoutTags,
                        excludeSubject, provider, subjectOwnerId, subjectEntriesIds, matchAllTags: matchAllTags);
                })
                .Where(r => r != null))
                .Select(async (Folder<string> r, CancellationToken _) => await ResolveParentAsync(r));
        }

        result = FilterByProvider(result, provider);

        return result.Distinct();
    }

    public IAsyncEnumerable<Folder<string>> GetAiHubRootProjectsAsync(IEnumerable<string> pinnedIds, int aiHubRootId, Guid userId, int count)
    {
        return AsyncEnumerable.Empty<Folder<string>>();
    }

    public override async IAsyncEnumerable<Folder<string>> GetProviderBasedRoomsAsync(SearchArea searchArea, IEnumerable<FilterType> filterTypes, IEnumerable<string> tags, Guid subjectId,
        string searchText, bool withoutTags, bool excludeSubject, ProviderFilter provider, Guid subjectOwnerId, IEnumerable<string> subjectEntriesIds, int? groupId = null,
        bool matchAllTags = false)
    {
        if (provider == ProviderFilter.Storage)
        {
            yield break;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        // the listing query below is built anew by every call; a portal with no storage connected as a room is
        // answered by the compiled check alone
        if (!await filesDbContext.AnyThirdPartyRoomAccountAsync(tenantId))
        {
            yield break;
        }

        var q = filesDbContext.ThirdpartyAccount
            .Where(a => a.TenantId == tenantId && !string.IsNullOrEmpty(a.FolderId));

        var q1 = GetRoomsProvidersQuery(searchArea, filterTypes, tags, subjectId, searchText, withoutTags, excludeSubject, provider, subjectOwnerId,
            subjectEntriesIds, q, filesDbContext, tenantId, groupId, matchAllTags);

        var virtualRoomsFolderId = IdConverter.Convert<string>(await globalFolderHelper.GetFolderVirtualRooms());
        var archiveFolderId = IdConverter.Convert<string>(await globalFolderHelper.GetFolderArchive());

        await foreach (var queryItem in q1.AsAsyncEnumerable())
        {
            yield return ToProviderRoom(providerDao.ToProviderInfo(queryItem.Account), virtualRoomsFolderId, archiveFolderId, queryItem.Shared);
        }
    }

    public override async IAsyncEnumerable<Folder<string>> GetProviderBasedRoomsAsync(SearchArea searchArea, IEnumerable<string> roomsIds, IEnumerable<FilterType> filterTypes, IEnumerable<string> tags,
        Guid subjectId, string searchText, bool withoutTags, bool excludeSubject, ProviderFilter provider, Guid subjectOwnerId, IEnumerable<string> subjectEntriesIds, int? groupId = null,
        bool matchAllTags = false)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        // the listing query below is built anew by every call; a portal with no storage connected as a room is
        // answered by the compiled check alone
        if (!await filesDbContext.AnyThirdPartyRoomAccountAsync(tenantId))
        {
            yield break;
        }

        var q = filesDbContext.ThirdpartyAccount
            .Where(a => a.TenantId == tenantId && !string.IsNullOrEmpty(a.FolderId)
                                               && (a.UserId == authContext.CurrentAccount.ID || roomsIds.Contains(a.FolderId)));

        var q1 = GetRoomsProvidersQuery(searchArea, filterTypes, tags, subjectId, searchText, withoutTags, excludeSubject, provider, subjectOwnerId,
            subjectEntriesIds, q, filesDbContext, tenantId, groupId, matchAllTags);

        var virtualRoomsFolderId = IdConverter.Convert<string>(await globalFolderHelper.GetFolderVirtualRooms());
        var archiveFolderId = IdConverter.Convert<string>(await globalFolderHelper.GetFolderArchive());

        await foreach (var providerQuery in q1.AsAsyncEnumerable())
        {
            yield return ToProviderRoom(providerDao.ToProviderInfo(providerQuery.Account), virtualRoomsFolderId, archiveFolderId, providerQuery.Shared);
        }
    }

    public override async Task<int> GetProviderBasedRoomsCountAsync(SearchArea searchArea)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        var q = filesDbContext.ThirdpartyAccount.Where(a => a.TenantId == tenantId
            && !string.IsNullOrEmpty(a.FolderId)
            && a.RoomType == FolderType.PublicRoom);

        q = searchArea switch
        {
            SearchArea.Active => q.Where(a => a.FolderType == FolderType.VirtualRooms),
            SearchArea.Archive => q.Where(a => a.FolderType == FolderType.Archive),
            SearchArea.Templates => q.Where(a => a.FolderType == FolderType.RoomTemplates),
            SearchArea.AiAgents => q.Where(a => a.FolderType == FolderType.AiAgents),
            SearchArea.AiHub => q.Where(a => false),
            SearchArea.Forms => q.Where(a => a.FolderType == FolderType.Forms),
            SearchArea.FormTemplates => q.Where(a => false),
            SearchArea.PrivateRooms => q.Where(a => false),
            _ => q
        };

        return await q.CountAsync();
    }

    public IAsyncEnumerable<Folder<string>> GetFoldersAsync(string parentId, FolderType type)
    {
        return GetFoldersAsync(parentId);
    }

    public async IAsyncEnumerable<Folder<string>> GetFoldersAsync(string parentId)
    {
        var selector = _selectorFactory.GetSelector(parentId);

        // Not a third-party id: see GetFolderAsync(string, string).
        if (selector == null)
        {
            yield break;
        }

        var folderDao = selector.GetFolderDao(parentId);
        var folders = folderDao.GetFoldersAsync(selector.ConvertId(parentId));

        await foreach (var folder in folders.Where(r => r != null))
        {
            yield return await ResolveParentAsync(folder);
        }
    }

    public async IAsyncEnumerable<Folder<string>> GetFoldersAsync(string parentId, OrderBy orderBy, FilterType filterType, bool subjectGroup, Guid subjectID, string searchText,
        bool withSubfolders = false, bool excludeSubject = false, int offset = 0, int count = -1, string roomId = null, bool containingMyFiles = false, FolderType parentType = FolderType.DEFAULT, bool containingForms = false, List<FolderType> folderType = null,
        MetadataFilter metadataFilter = null)
    {
        var selector = _selectorFactory.GetSelector(parentId);

        // Not a third-party id: see GetFolderAsync(string, string).
        if (selector == null)
        {
            yield break;
        }

        var folderDao = selector.GetFolderDao(parentId);
        var folders = folderDao.GetFoldersAsync(selector.ConvertId(parentId), orderBy, filterType, subjectGroup, subjectID, searchText, withSubfolders, excludeSubject);
        var result = await folders.Where(r => r != null).ToListAsync();

        foreach (var r in result)
        {
            yield return await ResolveParentAsync(r);
        }
    }

    public IAsyncEnumerable<Folder<string>> GetFoldersAsync(IEnumerable<string> folderIds, IEnumerable<string> excludeParentIds  = null, FilterType filterType = FilterType.None, bool subjectGroup = false, Guid? subjectID = null, string searchText = "", bool searchSubfolders = false, bool checkShare = true, bool excludeSubject = false,
        MetadataFilter metadataFilter = null)
    {
        var result = AsyncEnumerable.Empty<Folder<string>>();

        if (metadataFilter is { IsEmpty: false })
        {
            // the third-party entries never carry metadata: nothing can match, the providers are not asked
            return result;
        }

        foreach (var (selectorLocal, matchedIds) in _selectorFactory.GetSelectors(folderIds))
        {
            if (selectorLocal == null)
            {
                continue;
            }

            result = result.Concat(matchedIds.GroupBy(selectorLocal.GetIdCode)
                .ToAsyncEnumerable()
                .SelectMany(matchedId =>
                {
                    IFolderDao<string> folderDao;
                    try
                    {
                        folderDao = selectorLocal.GetFolderDao(matchedId.FirstOrDefault());
                    }
                    catch (ProviderInfoArgumentException)
                    {
                        // the connection behind these ids is gone, so are its folders: they are left out the way
                        // missing internal folders are, instead of failing the whole listing (a room group that
                        // still links a room of a removed connection used to take down every group)
                        return AsyncEnumerable.Empty<Folder<string>>();
                    }

                    return folderDao.GetFoldersAsync(matchedId.Select(selectorLocal.ConvertId).ToList(),
                        filterType: filterType, subjectGroup: subjectGroup, subjectID: subjectID, searchText: searchText, searchSubfolders: searchSubfolders, checkShare: checkShare, excludeSubject: excludeSubject);
                })
                .Where(r => r != null))
                .Select(async (Folder<string> r, CancellationToken _) => await ResolveParentAsync(r));
        }

        return result.Distinct();
    }

    public async IAsyncEnumerable<Folder<string>> GetParentFoldersAsync(string folderId)
    {
        if (string.IsNullOrEmpty(folderId))
        {
            yield break;
        }

        var selector = _selectorFactory.GetSelector(folderId);
        if (selector == null)
        {
            yield break;
        }

        var folderDao = selector.GetFolderDao(folderId);

        await foreach (var folder in folderDao.GetParentFoldersAsync(selector.ConvertId(folderId)))
        {
            yield return await ResolveParentAsync(folder);
        }
    }

    public Task<string> SaveFolderAsync(Folder<string> folder, IEnumerable<Folder<string>> children)
    {
        throw new NotSupportedException();
    }

    public Task<string> SaveThreadFolderAsync(Folder<string> folder, Guid threadId, ThreadFolderKind kind)
    {
        throw new NotSupportedException();
    }

    public Task<AiAgentConversion> ConvertAiAgentAsync(string roomId)
    {
        throw new NotSupportedException();
    }

    public Task<int> MoveFolderAsync(string folderId, int toFolderId, string newTitle, Func<FilesDbContext, Task> inTransaction)
    {
        throw new NotSupportedException();
    }

    public async Task<string> SaveFolderAsync(Folder<string> folder)
    {
        ArgumentNullException.ThrowIfNull(folder);

        if (folder.Id != null)
        {
            var folderId = folder.Id;
            var selector = _selectorFactory.GetSelector(folderId);
            folder.Id = selector.ConvertId(folderId);
            var folderDao = selector.GetFolderDao(folderId);
            var newFolderId = await folderDao.SaveFolderAsync(folder);
            folder.Id = folderId;

            return newFolderId;
        }

        if (folder.ParentId != null)
        {
            var folderId = folder.ParentId;
            var selector = _selectorFactory.GetSelector(folderId);
            folder.ParentId = selector.ConvertId(folderId);
            var folderDao = selector.GetFolderDao(folderId);
            var newFolderId = await folderDao.SaveFolderAsync(folder);
            folder.ParentId = folderId;

            return newFolderId;

        }

        throw new ArgumentException("No folder id or parent folder id to determine provider");
    }

    public async Task DeleteFolderAsync(string folderId)
    {
        var selector = _selectorFactory.GetSelector(folderId);
        var folderDao = selector.GetFolderDao(folderId);

        await folderDao.DeleteFolderAsync(selector.ConvertId(folderId));
    }

    public async Task<TTo> MoveFolderAsync<TTo>(string folderId, TTo toFolderId, string newTitle, CancellationToken? cancellationToken)
    {
        if (toFolderId is int tId)
        {
            return (TTo)Convert.ChangeType(await MoveFolderAsync(folderId, tId, cancellationToken), typeof(TTo));
        }

        if (toFolderId is string tsId)
        {
            return (TTo)Convert.ChangeType(await MoveFolderAsync(folderId, tsId, cancellationToken), typeof(TTo));
        }

        throw new NotImplementedException();
    }

    public async Task<string> MoveFolderAsync(string folderId, string toFolderId, CancellationToken? cancellationToken)
    {
        var selector = _selectorFactory.GetSelector(folderId);
        if (IsCrossDao(folderId, toFolderId))
        {
            var newFolder = await PerformCrossDaoFolderCopyAsync(folderId, toFolderId, true, cancellationToken);

            return newFolder?.Id;
        }

        var folderDao = selector.GetFolderDao(folderId);

        return await folderDao.MoveFolderAsync(selector.ConvertId(folderId), selector.ConvertId(toFolderId), null);
    }

    public async Task<int> MoveFolderAsync(string folderId, int toFolderId, CancellationToken? cancellationToken)
    {
        var newFolder = await PerformCrossDaoFolderCopyAsync(folderId, toFolderId, true, cancellationToken);

        return newFolder.Id;
    }

    public async Task<Folder<TTo>> CopyFolderAsync<TTo>(string folderId, TTo toFolderId, CancellationToken? cancellationToken)
    {
        return toFolderId switch
        {
            int tId => await CopyFolderAsync(folderId, tId, cancellationToken) as Folder<TTo>,
            string tsId => await ResolveParentAsync(await CopyFolderAsync(folderId, tsId, cancellationToken) as Folder<TTo>),
            _ => throw new NotImplementedException()
        };
    }

    public async Task<Folder<int>> CopyFolderAsync(string folderId, int toFolderId, CancellationToken? cancellationToken)
    {
        return await PerformCrossDaoFolderCopyAsync(folderId, toFolderId, false, cancellationToken);
    }

    public async Task<Folder<string>> CopyFolderAsync(string folderId, string toFolderId, CancellationToken? cancellationToken)
    {
        var selector = _selectorFactory.GetSelector(folderId);
        var folderDao = selector.GetFolderDao(folderId);

        return IsCrossDao(folderId, toFolderId)
                ? await PerformCrossDaoFolderCopyAsync(folderId, toFolderId, false, cancellationToken)
                : await folderDao.CopyFolderAsync(selector.ConvertId(folderId), selector.ConvertId(toFolderId), null);
    }

    public Task<IDictionary<string, string>> CanMoveOrCopyAsync<TTo>(IEnumerable<string> folderIds, TTo to)
    {
        return to switch
        {
            int tId => CanMoveOrCopyAsync(folderIds, tId),
            string tsId => CanMoveOrCopyAsync(folderIds, tsId),
            _ => throw new NotImplementedException()
        };
    }

    public Task<IDictionary<string, string>> CanMoveOrCopyAsync(IEnumerable<string> folderIds, int to)
    {
        return Task.FromResult<IDictionary<string, string>>(new Dictionary<string, string>());
    }

    public Task<IDictionary<string, string>> CanMoveOrCopyAsync(IEnumerable<string> folderIds, string to)
    {
        if (!folderIds.Any())
        {
            return Task.FromResult<IDictionary<string, string>>(new Dictionary<string, string>());
        }

        var selector = _selectorFactory.GetSelector(to);
        var matchedIds = folderIds.Where(selector.IsMatch).ToArray();

        if (matchedIds.Length == 0)
        {
            return Task.FromResult<IDictionary<string, string>>(new Dictionary<string, string>());
        }

        return InternalCanMoveOrCopyAsync(to, matchedIds, selector);
    }

    private Task<IDictionary<string, string>> InternalCanMoveOrCopyAsync(string to, string[] matchedIds, IDaoSelector selector)
    {
        var folderDao = selector.GetFolderDao(matchedIds.FirstOrDefault());

        return folderDao.CanMoveOrCopyAsync(matchedIds, to);
    }

    public async Task<string> UpdateFolderAsync(Folder<string> folder, string newTitle, long newQuota, bool indexing, bool denyDownload, RoomDataLifetime lifeTime, WatermarkSettings watermark, string color, string cover, ChatSettings chatSettings = null, bool? sendFormToExternalDB = null, bool? saveFormAsXLSX = null)
    {
        var newId = await RenameFolderAsync(folder, newTitle);

        await providerDao.UpdateRoomProviderInfoAsync(new ProviderData
        {
            Id = folder.ProviderId,
            Color = color,
            Cover = cover
        });

        return newId;
    }

    public Task<string> ChangeFolderTypeAsync(Folder<string> folder, FolderType folderType)
    {
        return Task.FromResult<string>(null);
    }

    public async Task<string> RenameFolderAsync(Folder<string> folder, string newTitle)
    {
        var folderId = folder.Id;
        var parentId = folder.ParentId;

        var selector = _selectorFactory.GetSelector(folderId);
        folder.Id = selector.ConvertId(folderId);
        folder.ParentId = selector.ConvertId(folder.ParentId);

        var folderDao = selector.GetFolderDao(folderId);
        var newId = await folderDao.RenameFolderAsync(folder, newTitle);
        folder.Id = folderId;
        folder.ParentId = parentId;

        return newId;
    }

    public async Task<int> GetItemsCountAsync(string folderId)
    {
        var selector = _selectorFactory.GetSelector(folderId);
        var folderDao = selector.GetFolderDao(folderId);

        return await folderDao.GetItemsCountAsync(selector.ConvertId(folderId));
    }

    public async Task<bool> IsEmptyAsync(string folderId)
    {
        var selector = _selectorFactory.GetSelector(folderId);
        var folderDao = selector.GetFolderDao(folderId);

        return await folderDao.IsEmptyAsync(selector.ConvertId(folderId));
    }

    public bool UseTrashForRemoveAsync(Folder<string> folder)
    {
        var selector = _selectorFactory.GetSelector(folder.Id);
        var folderDao = selector.GetFolderDao(folder.Id);

        return folderDao.UseTrashForRemoveAsync(folder);
    }

    public bool UseRecursiveOperation<TTo>(string folderId, TTo toRootFolderId)
    {
        return false;
    }

    public bool UseRecursiveOperation(string folderId, int toRootFolderId)
    {
        return false;
    }

    public bool UseRecursiveOperation(string folderId, string toRootFolderId)
    {
        var selector = _selectorFactory.GetSelector(folderId);

        var folderDao = selector.GetFolderDao(folderId);
        var useRecursive = folderDao.UseRecursiveOperation(folderId, null);

        if (toRootFolderId != null)
        {
            var toFolderSelector = _selectorFactory.GetSelector(toRootFolderId);

            var folderDao1 = toFolderSelector.GetFolderDao(toRootFolderId);
            useRecursive = useRecursive && folderDao1.UseRecursiveOperation(folderId, toFolderSelector.ConvertId(toRootFolderId));
        }

        return useRecursive;
    }

    public bool CanCalculateSubitems(string entryId)
    {
        var selector = _selectorFactory.GetSelector(entryId);
        var folderDao = selector.GetFolderDao(entryId);

        return folderDao.CanCalculateSubitems(entryId);
    }

    public async Task<long> GetMaxUploadSizeAsync(string folderId, bool chunkedUpload = false)
    {
        var selector = _selectorFactory.GetSelector(folderId);
        var folderDao = selector.GetFolderDao(folderId);
        var storageMaxUploadSize = await folderDao.GetMaxUploadSizeAsync(selector.ConvertId(folderId), chunkedUpload);

        if (storageMaxUploadSize is -1 or long.MaxValue)
        {
            storageMaxUploadSize = setupInfo.ProviderMaxUploadSize;
        }

        return storageMaxUploadSize;
    }

    public async Task<IDataWriteOperator> CreateDataWriteOperatorAsync(
            string folderId,
            CommonChunkedUploadSession chunkedUploadSession,
            CommonChunkedUploadSessionHolder sessionHolder)
    {
        var selector = _selectorFactory.GetSelector(folderId);
        var folderDao = selector.GetFolderDao(folderId);
        return await folderDao.CreateDataWriteOperatorAsync(folderId, chunkedUploadSession, sessionHolder);
    }

    public async Task<string> GetBackupExtensionAsync(string folderId)
    {
        var selector = _selectorFactory.GetSelector(folderId);
        var folderDao = selector.GetFolderDao(folderId);
        return await folderDao.GetBackupExtensionAsync(folderId);
    }

    public Task<bool> IsExistAsync(string title, string folderId)
    {
        var selector = _selectorFactory.GetSelector(folderId);
        var folderDao = selector.GetFolderDao(folderId);
        return folderDao.IsExistAsync(title, folderId);
    }

    public Task<string> GetAvailableTitleAsync(string requestTitle, string parentFolderId)
    {
        var selector = _selectorFactory.GetSelector(parentFolderId);
        var folderDao = selector.GetFolderDao(parentFolderId);
        return folderDao.GetAvailableTitleAsync(requestTitle, parentFolderId);
    }

    private static IAsyncEnumerable<Folder<string>> FilterByProvider(IAsyncEnumerable<Folder<string>> folders, ProviderFilter provider)
    {
        if (provider != ProviderFilter.kDrive && provider != ProviderFilter.WebDav && provider != ProviderFilter.Yandex)
        {
            return folders;
        }

        var providerKey = provider switch
        {
            ProviderFilter.Yandex => ProviderTypes.Yandex.ToStringFast(),
            ProviderFilter.WebDav => ProviderTypes.WebDav.ToStringFast(),
            ProviderFilter.kDrive => ProviderTypes.kDrive.ToStringFast(),
            _ => throw new NotImplementedException()
        };

        return folders.Where(x => providerKey == x.ProviderKey);
    }

    private static IQueryable<RoomProviderQuery> GetRoomsProvidersQuery(SearchArea searchArea, IEnumerable<FilterType> filterTypes, IEnumerable<string> tags, Guid subjectId, string searchText,
        bool withoutTags, bool excludeSubject, ProviderFilter provider, Guid subjectOwnerId, IEnumerable<string> subjectEntriesIds, IQueryable<DbFilesThirdpartyAccount> q,
        FilesDbContext filesDbContext, int tenantId, int? groupId = null, bool matchAllTags = false)
    {
        q = searchArea switch
        {
            SearchArea.Active => q.Where(a => a.FolderType == FolderType.VirtualRooms),
            SearchArea.Archive => q.Where(a => a.FolderType == FolderType.Archive),
            SearchArea.Templates => q.Where(a => a.FolderType == FolderType.RoomTemplates),
            SearchArea.AiAgents => q.Where(a => a.FolderType == FolderType.AiAgents),
            SearchArea.AiHub => q.Where(a => false),
            SearchArea.Forms => q.Where(a => a.FolderType == FolderType.Forms),
            // Provider-based rooms are always public rooms, so no form filling room templates can exist there
            SearchArea.FormTemplates => q.Where(a => false),
            SearchArea.PrivateRooms => q.Where(a => false),
            SearchArea.Any => q.Where(a => a.FolderType == FolderType.VirtualRooms || a.FolderType == FolderType.Archive),
            _ => q
        };

        if (groupId.HasValue)
        {
            q = q.Join(filesDbContext.RoomGroupRef,
                    a => a.FolderId,
                    rg => rg.ThirdpartyRoomId,
                    (a, rg) => new { a, rg.GroupId })
                .Where(x => x.GroupId == groupId.Value)
                .Select(x => x.a);
        }

        if (provider != ProviderFilter.None)
        {
            var providers = GetProviderType(provider);

            q = q.Where(a => providers == a.Provider);
        }

        if (filterTypes != null && filterTypes.Any() && !filterTypes.Contains(FilterType.None) && !filterTypes.Contains(FilterType.FoldersOnly))
        {
            var types = DocSpaceHelper.MapToFolderTypes(filterTypes);

            q = q.Where(a => types.Contains(a.RoomType));
        }

        if (subjectId != Guid.Empty)
        {
            q = excludeSubject
                    ? q.Where(a => a != null && a.UserId != subjectId && !subjectEntriesIds.Contains(a.FolderId))
                    : q.Where(a => a != null && (a.UserId == subjectId || subjectEntriesIds.Contains(a.FolderId)));
        }

        if (subjectOwnerId != Guid.Empty)
        {
            q = excludeSubject
                ? q.Where(a => a != null && a.UserId != subjectOwnerId)
                : q.Where(f => f != null && f.UserId == subjectOwnerId);
        }

        if (!string.IsNullOrEmpty(searchText))
        {
            q = BuildSearch(q, searchText, SearchType.Any);
        }

        var q1 = from account in q
                 join mapping in filesDbContext.ThirdpartyIdMapping on account.FolderId equals mapping.Id into result
                 from mapping in result.DefaultIfEmpty()
                 select new
                 {
                     Account = account,
                     Hash = mapping.HashId
                 };

        if (withoutTags)
        {
            q1 = q.Join(filesDbContext.ThirdpartyIdMapping, a => a.FolderId, m => m.Id, (a, m) => new { a, m.HashId })
                .Where(a => filesDbContext.TagLink.Join(filesDbContext.Tag, l => l.TagId, t => t.Id, (link, tag) => new { link.EntryId, tag })
                    .Where(r => r.tag.Type == TagType.Custom)
                    .Any(t => t.EntryId == a.HashId))
                .Select(r => new { Account = r.a, Hash = r.HashId });
        }
        else if (tags != null && tags.Any() && matchAllTags)
        {
            // A custom tag of each given name on the room, one condition per name, each compared as the database compares names.
            // Not precompiled on purpose: the conditions are composed per call from the requested names.
            var mapped = q.Join(filesDbContext.ThirdpartyIdMapping, f => f.FolderId, m => m.Id, (account, map) => new { account, map.HashId });

            foreach (var name in tags.Distinct(StringComparer.Ordinal))
            {
                mapped = mapped.Where(r => filesDbContext.TagLink
                    .Where(l => l.TenantId == tenantId && l.EntryType == FileEntryType.Folder && l.EntryId == r.HashId)
                    .Join(filesDbContext.Tag, l => l.TagId, t => t.Id, (l, t) => t)
                    .Any(t => t.TenantId == tenantId && t.Type == TagType.Custom && t.Name == name));
            }

            q1 = mapped.Select(r => new { Account = r.account, Hash = r.HashId });
        }
        else if (tags != null && tags.Any())
        {
            q1 = q.Join(filesDbContext.ThirdpartyIdMapping, f => f.FolderId, m => m.Id, (account, map) => new { account, map.HashId })
                .Join(filesDbContext.TagLink, r => r.HashId, t => t.EntryId, (result, tag) => new { result.account, result.HashId, tag.TagId })
                .Join(filesDbContext.Tag, r => r.TagId, t => t.Id, (result, tagInfo) => new { result.account, result.HashId, tagInfo.Name })
                .Where(r => tags.Contains(r.Name))
                .Select(r => new { Account = r.account, Hash = r.HashId });
        }

        var q2 = q1.Select(r => new RoomProviderQuery
        {
            Account = r.Account,
            Shared = filesDbContext.Security.Any(s => s.TenantId == tenantId && s.EntryType == FileEntryType.Folder && s.EntryId == r.Hash
                                                      && s.SubjectType == SubjectType.PrimaryExternalLink)
        });

        return q2;
    }

    private Folder<string> ToProviderRoom(IProviderInfo providerInfo, string roomsFolderId, string archiveFolderId, bool shared)
    {
        var rootId = providerInfo.RootFolderType == FolderType.VirtualRooms ? roomsFolderId : archiveFolderId;

        var folder = _serviceProvider.GetRequiredService<Folder<string>>();
        folder.Id = providerInfo.FolderId;
        folder.ParentId = rootId;
        folder.RootCreateBy = providerInfo.Owner;
        folder.CreateBy = providerInfo.Owner;
        folder.ProviderKey = providerInfo.ProviderKey;
        folder.RootId = rootId;
        folder.Title = providerInfo.CustomerTitle;
        folder.CreateOn = providerInfo.CreateOn;
        folder.FileEntryType = FileEntryType.Folder;
        folder.FolderType = providerInfo.FolderType;
        folder.ProviderId = providerInfo.ProviderId;
        folder.RootFolderType = providerInfo.RootFolderType;
        folder.SettingsHasLogo = providerInfo.HasLogo;
        folder.ModifiedBy = providerInfo.Owner;
        folder.ModifiedOn = providerInfo.ModifiedOn;
        folder.MutableId = providerInfo.MutableEntityId;
        folder.Shared = shared;
        folder.SettingsColor = providerInfo.Color;
        folder.SettingsCover = providerInfo.Cover;
        folder.ProviderMapped = !string.IsNullOrEmpty(providerInfo.FolderId);

        return folder;
    }
    public Task<Folder<string>> GetFirstParentTypeFromFileEntryAsync(FileEntry<string> entry)
    {
        var selector = _selectorFactory.GetSelector(entry.Id);
        var folderDao = selector.GetFolderDao(entry.Id);

        return folderDao.GetFirstParentTypeFromFileEntryAsync(entry);
    }
    public Task<(string RoomId, string RoomTitle, FolderType)> GetParentRoomInfoFromFileEntryAsync(FileEntry<string> entry)
    {
        var selector = _selectorFactory.GetSelector(entry.Id);
        var folderDao = selector.GetFolderDao(entry.Id);

        return folderDao.GetParentRoomInfoFromFileEntryAsync(entry);
    }

    public async Task<int> SetCustomOrder(string folderId, string parentFolderId, int order)
    {
        var selector = _selectorFactory.GetSelector(folderId);
        var folderDao = selector.GetFolderDao(folderId);
        return await folderDao.SetCustomOrder(folderId, parentFolderId, order);
    }

    public async Task InitCustomOrder(Dictionary<string, int> folderIds, string parentFolderId)
    {
        var selector = _selectorFactory.GetSelector(parentFolderId);
        var folderDao = selector.GetFolderDao(parentFolderId);
        await folderDao.InitCustomOrder(folderIds, parentFolderId);
    }

    private async ValueTask<Folder<T>> ResolveParentAsync<T>(Folder<T> folder)
    {
        if (folder == null)
        {
            return null;
        }

        if (!folder.IsRoom)
        {
            return folder;
        }

        folder.FolderIdDisplay = folder.RootFolderType switch
        {
            FolderType.VirtualRooms => IdConverter.Convert<T>(await globalFolderHelper.FolderVirtualRoomsAsync),
            FolderType.Archive => IdConverter.Convert<T>(await globalFolderHelper.FolderArchiveAsync),
            FolderType.Templates => IdConverter.Convert<T>(await globalFolderHelper.FolderRoomTemplatesAsync),
            FolderType.DefaultTemplates => IdConverter.Convert<T>(await globalFolderHelper.FolderDefaultTemplatesAsync),
            FolderType.AiAgents => IdConverter.Convert<T>(await globalFolderHelper.FolderAiAgentsAsync),
            _ => folder.FolderIdDisplay
        };

        return folder;
    }

    private class RoomProviderQuery
    {
        public DbFilesThirdpartyAccount Account { get; init; }
        public bool Shared { get; init; }
    }

    public Task<string> SetWatermarkSettings(WatermarkSettings watermarkSettings, Folder<string> folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        var selector = _selectorFactory.GetSelector(folder.Id);
        var folderDao = selector.GetFolderDao(folder.Id);

        return folderDao.SetWatermarkSettings(watermarkSettings, folder);
    }

    public async Task<WatermarkSettings> GetWatermarkSettings(Folder<string> room)
    {
        ArgumentNullException.ThrowIfNull(room);
        var selector = _selectorFactory.GetSelector(room.Id);
        var folderDao = selector.GetFolderDao(room.Id);

        return await folderDao.GetWatermarkSettings(room);
    }
    public Task<Folder<string>> DeleteWatermarkSettings(Folder<string> room)
    {
        ArgumentNullException.ThrowIfNull(room);
        var selector = _selectorFactory.GetSelector(room.Id);
        var folderDao = selector.GetFolderDao(room.Id);

        return folderDao.DeleteWatermarkSettings(room);
    }
    public Task<Folder<string>> DeleteLifetimeSettings(Folder<string> room)
    {
        ArgumentNullException.ThrowIfNull(room);
        var selector = _selectorFactory.GetSelector(room.Id);
        var folderDao = selector.GetFolderDao(room.Id);

        return folderDao.DeleteLifetimeSettings(room);
    }

    public Task<ChatSettings> GetChatSettingsAsync(string agentId)
    {
        throw new NotImplementedException();
    }

    public Task<Dictionary<string, ChatSettings>> GetChatSettingsAsync(IEnumerable<string> agentIds)
    {
        throw new NotImplementedException();
    }

    public async IAsyncEnumerable<Folder<string>> GetFoldersByTagAsync(Guid tagOwner, IEnumerable<TagType> tagType, FilterType filterType, bool subjectGroup, Guid subjectId, string searchText, bool excludeSubject, Location? location, int trashId, List<FolderType> folderType, OrderBy orderBy, int offset, int count,
        MetadataFilter metadataFilter = null)
    {
        if (CheckInvalidFilter(filterType) || location == Location.Link || metadataFilter is { IsEmpty: false })
        {
            yield break;
        }

        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        var taggedIds = await GetTaggedThirdPartyIdsAsync(filesDbContext, tagOwner, tagType, FileEntryType.Folder);
        if (taggedIds.Count == 0)
        {
            yield break;
        }

        var providers = await providerDao.GetProvidersInfoAsync().ToDictionaryAsync(r => r.ProviderId);
        var folders = new List<Folder<string>>();

        await foreach (var folder in GetFoldersAsync(taggedIds.Keys, filterType: filterType, subjectGroup: subjectGroup, subjectID: excludeSubject ? Guid.Empty : subjectId,
                           searchText: searchText, excludeSubject: excludeSubject))
        {
            if (!string.IsNullOrEmpty(folder.Error) || !CheckTagEntryLocation(folder, providers, location, folderType))
            {
                continue;
            }

            if (excludeSubject && subjectId != Guid.Empty && folder.CreateBy == subjectId)
            {
                continue;
            }

            if (providers.TryGetValue(folder.ProviderId, out var provider) && !string.IsNullOrEmpty(provider.FolderId))
            {
                folder.OriginRoomId = provider.FolderId;
                folder.OriginRoomTitle = provider.CustomerTitle;
            }

            folders.Add(folder);
        }

        foreach (var folder in SortFolders(folders, orderBy).Skip(Math.Max(offset, 0)).Take(count > 0 ? count : folders.Count))
        {
            yield return folder;
        }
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

    private static IEnumerable<Folder<string>> SortFolders(List<Folder<string>> folders, OrderBy orderBy)
    {
        if (orderBy == null)
        {
            return folders.OrderBy(r => r.Title);
        }

        return orderBy.SortedBy switch
        {
            SortedByType.Author => orderBy.IsAsc ? folders.OrderBy(r => r.CreateBy) : folders.OrderByDescending(r => r.CreateBy),
            SortedByType.DateAndTime => orderBy.IsAsc ? folders.OrderBy(r => r.ModifiedOn) : folders.OrderByDescending(r => r.ModifiedOn),
            SortedByType.DateAndTimeCreation => orderBy.IsAsc ? folders.OrderBy(r => r.CreateOn) : folders.OrderByDescending(r => r.CreateOn),
            _ => folders.OrderBy(r => r.Title)
        };
    }
}
