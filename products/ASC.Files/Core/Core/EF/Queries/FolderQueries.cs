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

namespace ASC.Files.Core.EF;

public partial class FilesDbContext
{
    [PreCompileQuery]
    public Task<DbFolderQuery> DbFolderQueryAsync(int tenantId, int folderId)
    {
        return FolderQueries.DbFolderQueryAsync(this, tenantId, folderId);
    }

    [PreCompileQuery]
    public Task<DbFolder> FolderAsync(int tenantId, int folderId)
    {
        return FolderQueries.FolderAsync(this, tenantId, folderId);
    }

    [PreCompileQuery]
    public Task<bool> AnyTreeAsync(int parentId, int folderId)
    {
        return FolderQueries.AnyTreeAsync(this, parentId, folderId);
    }

    [PreCompileQuery]
    public Task<int> CountFilesAsync(int tenantId, int folderId)
    {
        return FolderQueries.CountFilesAsync(this, tenantId, folderId);
    }

    [PreCompileQuery]
    public Task<int> CountTreesAsync(int parentId)
    {
        return FolderQueries.CountTreesAsync(this, parentId);
    }

    [PreCompileQuery]
    public Task<int> CountChildFoldersAsync(int parentId)
    {
        return FolderQueries.CountChildFoldersAsync(this, parentId);
    }

    [PreCompileQuery]
    public Task<int> CountListedFoldersAsync(int tenantId, int parentId, Guid userId)
    {
        return FolderQueries.CountListedFoldersAsync(this, tenantId, parentId, userId);
    }

    [PreCompileQuery]
    public Task<int> FolderIdAsync(int tenantId, int folderId, int parentId)
    {
        return FolderQueries.FolderIdAsync(this, tenantId, folderId, parentId);
    }

    [PreCompileQuery]
    public Task<int> ParentIdAsync(int folderId)
    {
        return FolderQueries.ParentIdAsync(this, folderId);
    }

    [PreCompileQuery]
    public Task<string> RightNodeAsync(int tenantId, string key)
    {
        return FolderQueries.RightNodeAsync(this, tenantId, key);
    }

    [PreCompileQuery]
    public Task<DbFolder> FolderForUpdateAsync(int tenantId, int id)
    {
        return FolderQueries.FolderForUpdateAsync(this, tenantId, id);
    }

    [PreCompileQuery]
    public Task<DbFolder> FolderWithSettingsAsync(int tenantId, int folderId)
    {
        return FolderQueries.FolderWithSettingsAsync(this, tenantId, folderId);
    }

    [PreCompileQuery]
    public Task<int> ParentIdByIdAsync(int tenantId, int id)
    {
        return FolderQueries.ParentIdByIdAsync(this, tenantId, id);
    }

    [PreCompileQuery]
    public Task<FolderType> FolderTypeByIdAsync(int tenantId, int id)
    {
        return FolderQueries.FolderTypeByIdAsync(this, tenantId, id);
    }

    [PreCompileQuery]
    public Task<DbFolderQuery> DbFolderQueryWithSharedAsync(int tenantId, int folderId)
    {
        return FolderQueries.DbFolderQueryWithSharedAsync(this, tenantId, folderId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> ArrayAsync(int tenantId, int folderId)
    {
        return FolderQueries.ArrayAsync(this, tenantId, folderId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesBunchObjects> NodeAsync(int tenantId, string[] keys)
    {
        return FolderQueries.NodeAsync(this, tenantId, keys);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesBunchObjects> NodeOnlyAsync(int tenantId, string key)
    {
        return FolderQueries.NodeOnlyAsync(this, tenantId, key);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFolderTree> SubfolderAsync(int folderId)
    {
        return FolderQueries.SubfolderAsync(this, folderId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<OriginData> OriginsDataAsync(int tenantId, IEnumerable<int> entriesIds)
    {
        return FolderQueries.OriginsDataAsync(this, tenantId, entriesIds);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> SubfolderIdsAsync(int id)
    {
        return FolderQueries.SubfolderIdsAsync(this, id);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFolderQuery> DbFolderQueriesAsync(int tenantId, int folderId)
    {
        return FolderQueries.DbFolderQueriesAsync(this, tenantId, folderId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFolderChainQuery> DbFolderChainsAsync(int tenantId, IEnumerable<int> folderIds)
    {
        return FolderQueries.DbFolderChainsAsync(this, tenantId, folderIds);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFolderTree> TreesOrderByLevel(int toFolderId)
    {
        return FolderQueries.TreesOrderByLevel(this, toFolderId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFolder> DbFoldersForDeleteAsync(int tenantId, IEnumerable<int> subfolders)
    {
        return FolderQueries.DbFoldersForDeleteAsync(this, tenantId, subfolders);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<FolderTypeUsedSpacePair> FolderTypeUsedSpaceAsync(int tenantId, IEnumerable<FolderType> folderTypes)
    {
        return FolderQueries.FolderTypeUsedSpaceAsync(this, tenantId, folderTypes);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesBunchObjects> NodeByFolderIdsAsync(int tenantId, IEnumerable<string> folderIds)
    {
        return FolderQueries.NodeByFolderIdsAsync(this, tenantId, folderIds);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<ParentIdTitlePair> ParentIdTitlePairAsync(int folderId)
    {
        return FolderQueries.ParentIdTitlePairAsync(this, folderId);
    }

    [PreCompileQuery]
    public Task<DbFolderQuery> ParentIdTypePairAsync(int folderId)
    {
        return FolderQueries.ParentIdTypePairAsync(this, folderId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFolderQuery> DbFolderQueriesByIdsAsync(int tenantId, IEnumerable<int> ids)
    {
        return FolderQueries.DbFolderQueriesByIdsAsync(this, tenantId, ids);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFolderQuery> AiHubRootProjectsAsync(int tenantId, IEnumerable<int> pinnedIds, int parentId, Guid userId, int count)
    {
        return FolderQueries.AiHubRootProjectsAsync(this, tenantId, pinnedIds, parentId, userId, count);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFolderQuery> DbFolderQueriesByTextAsync(int tenantId, string text)
    {
        return FolderQueries.DbFolderQueriesByTextAsync(this, tenantId, text);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFolderTree> FolderTreeAsync(int id, int parentId)
    {
        return FolderQueries.FolderTreeAsync(this, id, parentId);
    }

    [PreCompileQuery]
    public Task<int> UpdateFoldersCountAsync(int tenantId, int id)
    {
        return FolderQueries.UpdateFoldersCountAsync(this, tenantId, id);
    }

    [PreCompileQuery]
    public Task<int> UpdateFoldersCountsAsync(int tenantId, IEnumerable<int> ids)
    {
        return FolderQueries.UpdateFoldersCountsAsync(this, tenantId, ids);
    }

    [PreCompileQuery]
    public Task<DbFolderQuery> DbFolderQueryByTitleAndParentIdAsync(int tenantId, string title, int parentId)
    {
        return FolderQueries.DbFolderQueryByTitleAndParentIdAsync(this, tenantId, title, parentId);
    }

    [PreCompileQuery]
    public Task<int> ParentIdByFileIdAsync(int tenantId, int fileId)
    {
        return FolderQueries.ParentIdByFileIdAsync(this, tenantId, fileId);
    }

    [PreCompileQuery]
    public Task<int> DeleteOrderAsync(IEnumerable<int> subfolders)
    {
        return FolderQueries.DeleteOrderAsync(this, subfolders);
    }

    [PreCompileQuery]
    public Task<int> DeleteTagLinksAsync(int tenantId, IEnumerable<string> subfolders)
    {
        return FolderQueries.DeleteTagLinksAsync(this, tenantId, subfolders);
    }

    [PreCompileQuery]
    public Task<int> DeleteTagsAsync(int tenantId)
    {
        return FolderQueries.DeleteTagsAsync(this, tenantId);
    }

    [PreCompileQuery]
    public Task<int> DeleteTagLinkByTagOriginAsync(int tenantId, string id, IEnumerable<string> subfolders)
    {
        return FolderQueries.DeleteTagLinkByTagOriginAsync(this, tenantId, id, subfolders);
    }

    [PreCompileQuery]
    public Task<int> DeleteTagOriginAsync(int tenantId, string id, IEnumerable<string> subfolders)
    {
        return FolderQueries.DeleteTagOriginAsync(this, tenantId, id, subfolders);
    }

    [PreCompileQuery]
    public Task<int> DeleteBunchObjectsByIdsAsync(int tenantId, IEnumerable<string> ids)
    {
        return FolderQueries.DeleteBunchObjectsByIdsAsync(this, tenantId, ids);
    }

    [PreCompileQuery]
    public Task<int> DeleteOrderByFolderIdsAsync(int tenantId, IEnumerable<int> folderIds)
    {
        return FolderQueries.DeleteOrderByFolderIdsAsync(this, tenantId, folderIds);
    }

    [PreCompileQuery]
    public Task<int> DeleteAuditReferencesByFolderIdsAsync(IEnumerable<int> folderIds)
    {
        return FolderQueries.DeleteAuditReferencesByFolderIdsAsync(this, folderIds);
    }

    [PreCompileQuery]
    public Task<int> DeleteFilesSecurityAsync(int tenantId, IEnumerable<int> subfolders)
    {
        return FolderQueries.DeleteFilesSecurityAsync(this, tenantId, subfolders);
    }

    [PreCompileQuery]
    public Task<int> DeleteTreesBySubfoldersDictionaryAsync(IEnumerable<int> subfolders)
    {
        return FolderQueries.DeleteTreesBySubfoldersDictionaryAsync(this, subfolders);
    }

    [PreCompileQuery]
    public Task<int> UpdateFoldersAsync(int tenantId, int folderId, int parentId, FolderType folderType, Guid modifiedBy, string title)
    {
        return FolderQueries.UpdateFoldersAsync(this, tenantId, folderId, parentId, folderType, modifiedBy, title);
    }

    [PreCompileQuery]
    public Task<bool> DbFoldersAnyAsync(int tenantId, string title, int folderId)
    {
        return FolderQueries.DbFoldersAnyAsync(this, tenantId, title, folderId);
    }

    [PreCompileQuery]
    public Task<int> ReassignFoldersAsync(int tenantId, Guid oldOwnerId, Guid newOwnerId)
    {
        return FolderQueries.ReassignFoldersAsync(this, tenantId, oldOwnerId, newOwnerId);
    }

    [PreCompileQuery]
    public Task<int> ReassignFoldersPartiallyAsync(int tenantId, Guid oldOwnerId, Guid newOwnerId, IEnumerable<int> exceptFolderIds)
    {
        return FolderQueries.ReassignFoldersPartiallyAsync(this, tenantId, oldOwnerId, newOwnerId, exceptFolderIds);
    }

    [PreCompileQuery]
    public Task<int> ReassignSpecificFoldersAsync(int tenantId, IEnumerable<int> foldersIds, Guid newOwnerId)
    {
        return FolderQueries.ReassignSpecificFoldersAsync(this, tenantId, foldersIds, newOwnerId);
    }

    [PreCompileQuery]
    public Task<int> ReassignRoomsAsync(int tenantId, Guid oldOwnerId, Guid newOwnerId, IEnumerable<int> exceptRoomIds)
    {
        return FolderQueries.ReassignRoomsAsync(this, tenantId, DocSpaceHelper.RoomTypes, oldOwnerId, newOwnerId, exceptRoomIds);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> GetPrivateRoomIdsWithFileKeysOfUserAsync(int tenantId, Guid userId)
    {
        return FolderQueries.GetPrivateRoomIdsWithFileKeysOfUserAsync(this, tenantId, userId, DocSpaceHelper.RoomTypes);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> GetPrivateRoomIdsByOwnerAsync(int tenantId, Guid ownerId)
    {
        return FolderQueries.GetPrivateRoomIdsByOwnerAsync(this, tenantId, ownerId, DocSpaceHelper.RoomTypes);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> GetPrivateRoomIdsWithMemberAsync(int tenantId, Guid userId)
    {
        return FolderQueries.GetPrivateRoomIdsWithMemberAsync(this, tenantId, userId, DocSpaceHelper.RoomTypes);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<FolderReassignInfo> GetRoomsFoldersReassignInfoAsync(int tenantId, Guid ownerId, IEnumerable<int> exceptFolderIds)
    {
        return FolderQueries.GetRoomsFoldersReassignInfoAsync(this, tenantId, ownerId, DocSpaceHelper.RoomTypes, exceptFolderIds);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> AiProjectIdsAsync(int tenantId)
    {
        return FolderQueries.AiProjectIdsAsync(this, tenantId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> AiProjectChildFolderIdsAsync(int tenantId)
    {
        return FolderQueries.AiProjectChildFolderIdsAsync(this, tenantId);
    }

    [PreCompileQuery]
    public Task<string> LeftNodeAsync(int tenantId, string key)
    {
        return FolderQueries.LeftNodeAsync(this, tenantId, key);
    }

    [PreCompileQuery]
    public Task<int> UpdateTreeFolderCounterAsync(int tenantId, int folderId, long size)
    {
        return FolderQueries.UpdateTreeFolderCounterAsync(this, tenantId, folderId, size);
    }

    [PreCompileQuery]
    public Task<int> UpdateFolderCounterAsync(int tenantId, int folderId, long size)
    {
        return FolderQueries.UpdateFolderCounterAsync(this, tenantId, folderId, size);
    }

    [PreCompileQuery]
    public Task<bool> IsInsideFillingFormsRoomAsync(int tenantId, int folderId)
    {
        return FolderQueries.IsInsideFillingFormsRoomAsync(this, tenantId, folderId);
    }

    [PreCompileQuery]
    public Task<long> FillingFormsRoomsCounterSumAsync(int tenantId, int parentId)
    {
        return FolderQueries.FillingFormsRoomsCounterSumAsync(this, tenantId, parentId);
    }

    [PreCompileQuery]
    public Task<DbRoomSettings> RoomSettingsAsync(int tenantId, int roomId)
    {
        return FolderQueries.RoomSettingsAsync(this, tenantId, roomId);
    }

    [PreCompileQuery]
    public Task<DbRoomChatSettings> RoomChatSettingsAsync(int tenantId, int roomId)
    {
        return FolderQueries.RoomChatSettingsAsync(this, tenantId, roomId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbRoomChatSettings> RoomChatSettingsAsync(int tenantId, IEnumerable<int> roomIds)
    {
        return FolderQueries.RoomChatSettingsByIdsAsync(this, tenantId, roomIds);
    }

    [PreCompileQuery]
    public Task<bool> ContainsFormsInFolder(int tenantId, int folderId)
    {
        return FolderQueries.ContainsFormsInFolder(this, tenantId, folderId);
    }

    /// <summary>
    /// What the folders of one parent take from it alone: its root, whether it or a folder above it has an external
    /// link, and whether it is, or lies in, a room with indexing on. Null when the tenant has no such folder.
    /// </summary>
    [PreCompileQuery]
    public Task<FolderParentParts> FolderParentPartsAsync(int tenantId, int parentId)
    {
        return FolderQueries.FolderParentPartsAsync(this, tenantId, parentId);
    }
}

static file class FolderQueries
{
    // The settings of a room are joined by their primary key (tenant, room). Selected as a subquery with FirstOrDefault
    // they become a derived table of the settings of every room of the tenant, built again for each statement.
    public static readonly Func<FilesDbContext, int, IEnumerable<int>, int, Guid, int, IAsyncEnumerable<DbFolderQuery>> AiHubRootProjectsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> pinnedIds, int parentId, Guid userId, int count) =>
                ctx.Folders
                    .Where(f => f.TenantId == tenantId && f.FolderType == FolderType.AiProjectRoom && f.ParentId == parentId)
                    .Join(ctx.Folders,
                        f => new { f.TenantId, Id = f.ParentId },
                        root => new { root.TenantId, root.Id },
                        (f, root) => new { Folder = f, Root = root })
                    .GroupJoin(ctx.RoomSettings,
                        x => new { x.Folder.TenantId, RoomId = x.Folder.Id },
                        rs => new { rs.TenantId, rs.RoomId },
                        (x, settings) => new { x.Folder, x.Root, settings })
                    .SelectMany(x => x.settings.DefaultIfEmpty(), (x, rs) => new { x.Folder, x.Root, Settings = rs })
                    .GroupJoin(ctx.Security.Where(s =>
                            s.EntryType == FileEntryType.Folder &&
                            s.Subject == userId &&
                            s.Share != FileShare.Restrict),
                        x => new { x.Folder.TenantId, x.Folder.Id },
                        s => new { s.TenantId, Id = s.InternalEntryId },
                        (x, records) => new { x.Folder, x.Root, x.Settings, records })
                    .SelectMany(x => x.records.DefaultIfEmpty(), (x, s) => new { x.Folder, x.Root, x.Settings, Record = s })
                    .Where(x => x.Folder.CreateBy == userId || x.Record != null)
                    .OrderByDescending(x => pinnedIds.Contains(x.Folder.Id))
                    .ThenByDescending(x => x.Folder.ModifiedOn)
                    .ThenByDescending(x => x.Folder.Id)
                    .Take(count)
                    .Select(x => new DbFolderQuery
                    {
                        Folder = x.Folder,
                        Root = x.Root,
                        Settings = x.Settings,
                        SharedRecord = x.Record
                    }));

    public static readonly Func<FilesDbContext, int, int, Task<DbFolderQuery>> DbFolderQueryAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int folderId) =>
                ctx.Folders
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.Id == folderId)
                    .LeftJoin(ctx.RoomSettings,
                        r => new { TenantId = tenantId, RoomId = r.Id },
                        rs => new { rs.TenantId, rs.RoomId },
                        (r, rs) => new { folder = r, settings = rs })
                    .Select(r =>
                        new DbFolderQuery
                        {
                            Folder = r.folder,
                            Root = (from f in ctx.Folders
                                    where f.Id ==
                                          (from t in ctx.Tree
                                           where t.FolderId == r.folder.ParentId
                                           orderby t.Level descending
                                           select t.ParentId
                                          ).FirstOrDefault()
                                    where f.TenantId == tenantId
                                    select f
                                ).FirstOrDefault(),
                            Order = (
                                from f in ctx.FileOrder
                                where (
                                    from rs in ctx.RoomSettings
                                    where rs.TenantId == tenantId && rs.RoomId ==
                                        (from t in ctx.Tree
                                         where t.FolderId == r.folder.ParentId
                                         orderby t.Level descending
                                         select t.ParentId
                                        ).Skip(1).FirstOrDefault()
                                    select rs.Indexing).FirstOrDefault() && f.EntryId == r.folder.Id && f.TenantId == tenantId && f.EntryType == FileEntryType.Folder
                                select f.Order
                            ).FirstOrDefault(),
                            Settings = r.settings
                        }
                    ).SingleOrDefault());

    public static readonly Func<FilesDbContext, int, int, Task<DbFolderQuery>> DbFolderQueryWithSharedAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int folderId) =>
                ctx.Folders
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.Id == folderId)
                    .LeftJoin(ctx.RoomSettings,
                        r => new { TenantId = tenantId, RoomId = r.Id },
                        rs => new { rs.TenantId, rs.RoomId },
                        (r, rs) => new { folder = r, settings = rs })
                    .Select(r =>
                        new DbFolderQuery
                        {
                            Folder = r.folder,
                            Root = (from f in ctx.Folders
                                    where f.Id ==
                                          (from t in ctx.Tree
                                           where t.FolderId == r.folder.ParentId
                                           orderby t.Level descending
                                           select t.ParentId
                                          ).FirstOrDefault()
                                    where f.TenantId == tenantId
                                    select f
                                ).FirstOrDefault(),
                            UserShared = ctx.Security.Where(x =>
                                    x.TenantId == tenantId &&
                                    x.InternalEntryId == r.folder.Id && x.EntryType == FileEntryType.Folder)
                                .Select(s => new { s.SubjectType, s.Options }).Distinct().Select(s => new UserShareInfo { SubjectType = s.SubjectType, Internal = s.Options.Internal }).ToList(),
                            ParentShared = ctx.Security.Any(x =>
                                x.TenantId == tenantId &&
                                (x.SubjectType == SubjectType.ExternalLink || x.SubjectType == SubjectType.PrimaryExternalLink) &&
                                 x.EntryType == FileEntryType.Folder &&
                                ctx.Tree.Any(t => t.FolderId == r.folder.ParentId && t.ParentId == x.InternalEntryId)),
                            Settings = r.settings,
                            Order = (
                                from f in ctx.FileOrder
                                where (
                                    from rs in ctx.RoomSettings
                                    where rs.TenantId == tenantId && rs.RoomId ==
                                        (from t in ctx.Tree
                                         where t.FolderId == r.folder.ParentId
                                         orderby t.Level descending
                                         select t.ParentId
                                        ).Skip(1).FirstOrDefault()
                                    select rs.Indexing).FirstOrDefault() && f.EntryId == r.folder.Id && f.TenantId == tenantId && f.EntryType == FileEntryType.Folder
                                select f.Order
                            ).FirstOrDefault()
                        }
                    ).SingleOrDefault());

    public static readonly Func<FilesDbContext, int, string, int, Task<DbFolderQuery>> DbFolderQueryByTitleAndParentIdAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, string title, int parentId) =>
                ctx.Folders.Where(r => r.TenantId == tenantId)
                    .Where(r => r.Title == title && r.ParentId == parentId)
                    .OrderBy(r => r.CreateOn)
                    .Select(r =>
                        new DbFolderQuery
                        {
                            Folder = r,
                            Root = (from f in ctx.Folders
                                    where f.Id ==
                                          (from t in ctx.Tree
                                           where t.FolderId == r.ParentId
                                           orderby t.Level descending
                                           select t.ParentId
                                          ).FirstOrDefault()
                                    where f.TenantId == tenantId
                                    select f
                                ).FirstOrDefault()
                        }
                    ).FirstOrDefault());

    public static readonly Func<FilesDbContext, int, int, IAsyncEnumerable<DbFolderQuery>> DbFolderQueriesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int folderId) =>
                ctx.Folders
                    .Where(r => r.TenantId == tenantId)
                    .Join(ctx.Tree, r => r.Id, a => a.ParentId, (folder, tree) => new { folder, tree })
                    .Where(r => r.tree.FolderId == folderId)
                    .LeftJoin(ctx.RoomSettings,
                        r => new { TenantId = tenantId, RoomId = r.folder.Id },
                        rs => new { rs.TenantId, rs.RoomId },
                        (r, rs) => new { r.folder, r.tree, settings = rs })
                    .OrderByDescending(r => r.tree.Level)
                    .Select(r =>
                        new DbFolderQuery
                        {
                            Folder = r.folder,
                            Root = (from f in ctx.Folders
                                    where f.Id ==
                                          (from t in ctx.Tree
                                           where t.FolderId == r.folder.ParentId
                                           orderby t.Level descending
                                           select t.ParentId
                                          ).FirstOrDefault()
                                    where f.TenantId == tenantId
                                    select f
                                ).FirstOrDefault(),
                            Order = (
                                from f in ctx.FileOrder
                                where (
                                    from rs in ctx.RoomSettings
                                    where rs.TenantId == tenantId && rs.RoomId ==
                                        (from t in ctx.Tree
                                         where t.FolderId == r.folder.ParentId
                                         orderby t.Level descending
                                         select t.ParentId
                                        ).Skip(1).FirstOrDefault()
                                    select rs.Indexing).FirstOrDefault() && f.EntryId == r.folder.Id && f.TenantId == tenantId && f.EntryType == FileEntryType.Folder
                                select f.Order
                            ).FirstOrDefault(),
                            Settings = r.settings
                        }
                    ));

    // DbFolderQueriesAsync for several folders at once: each row says whose chain it belongs to, and the rows of one
    // chain go from the root down to the folder itself
    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IAsyncEnumerable<DbFolderChainQuery>> DbFolderChainsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> folderIds) =>
                ctx.Folders
                    .Where(r => r.TenantId == tenantId)
                    .Join(ctx.Tree, r => r.Id, a => a.ParentId, (folder, tree) => new { folder, tree })
                    .Where(r => folderIds.Contains(r.tree.FolderId))
                    .LeftJoin(ctx.RoomSettings,
                        r => new { TenantId = tenantId, RoomId = r.folder.Id },
                        rs => new { rs.TenantId, rs.RoomId },
                        (r, rs) => new { r.folder, r.tree, settings = rs })
                    .OrderBy(r => r.tree.FolderId)
                    .ThenByDescending(r => r.tree.Level)
                    .Select(r =>
                        new DbFolderChainQuery
                        {
                            ChainOf = r.tree.FolderId,
                            Folder = r.folder,
                            Root = (from f in ctx.Folders
                                    where f.Id ==
                                          (from t in ctx.Tree
                                           where t.FolderId == r.folder.ParentId
                                           orderby t.Level descending
                                           select t.ParentId
                                          ).FirstOrDefault()
                                    where f.TenantId == tenantId
                                    select f
                                ).FirstOrDefault(),
                            Order = (
                                from f in ctx.FileOrder
                                where (
                                    from rs in ctx.RoomSettings
                                    where rs.TenantId == tenantId && rs.RoomId ==
                                        (from t in ctx.Tree
                                         where t.FolderId == r.folder.ParentId
                                         orderby t.Level descending
                                         select t.ParentId
                                        ).Skip(1).FirstOrDefault()
                                    select rs.Indexing).FirstOrDefault() && f.EntryId == r.folder.Id && f.TenantId == tenantId && f.EntryType == FileEntryType.Folder
                                select f.Order
                            ).FirstOrDefault(),
                            Settings = r.settings
                        }
                    ));

    public static readonly Func<FilesDbContext, int, Task<int>> ParentIdAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int folderId) =>
                ctx.Tree
                    .Where(r => r.FolderId == folderId)
                    .OrderByDescending(r => r.Level)
                    .Select(r => r.ParentId)
                    .FirstOrDefault());

    public static readonly Func<FilesDbContext, int, int, Task<int>> ParentIdByFileIdAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int fileId) =>
                ctx.Tree
                    .Where(r => ctx.Files
                        .Where(f => f.TenantId == tenantId)
                        .Where(f => f.Id == fileId && f.CurrentVersion)
                        .Select(f => f.ParentId)
                        .Distinct()
                        .Contains(r.FolderId))
                    .OrderByDescending(r => r.Level)
                    .Select(r => r.ParentId)
                    .FirstOrDefault());

    public static readonly Func<FilesDbContext, int, int, Task<DbFolder>> FolderForUpdateAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int id) =>
                ctx.Folders.FirstOrDefault(r => r.TenantId == tenantId && r.Id == id));

    public static readonly Func<FilesDbContext, int, int, IAsyncEnumerable<DbFolderTree>> FolderTreeAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int id, int parentId) =>
                ctx.Tree
                    .Where(r => r.FolderId == parentId)
                    .Select(o => new DbFolderTree
                    {
                        FolderId = id,
                        ParentId = o.ParentId,
                        Level = o.Level + 1
                    }));

    public static readonly Func<FilesDbContext, int, IAsyncEnumerable<int>> SubfolderIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int id) =>
                ctx.Tree
                    .Where(r => r.ParentId == id)
                    .Select(r => r.FolderId));

    public static readonly Func<FilesDbContext, int, int, Task<int>> ParentIdByIdAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int id) =>
                ctx.Folders
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.Id == id)
                    .Select(r => r.ParentId)
                    .FirstOrDefault());

    public static readonly Func<FilesDbContext, int, int, Task<FolderType>> FolderTypeByIdAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int id) =>
                ctx.Folders
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.Id == id)
                    .Select(r => r.FolderType)
                    .FirstOrDefault());

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IAsyncEnumerable<DbFolder>> DbFoldersForDeleteAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> subfolders) =>
                ctx.Folders
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => subfolders.Contains(r.Id)));


    public static readonly Func<FilesDbContext, IEnumerable<int>, Task<int>> DeleteOrderAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, IEnumerable<int> subfolders) =>
                ctx.Tree
                    .Where(r => subfolders.Contains(r.FolderId))
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, IEnumerable<string>, Task<int>> DeleteTagLinksAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<string> subfolders) =>
                ctx.TagLink
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => subfolders.Contains(r.EntryId))
                    .Where(r => r.EntryType == FileEntryType.Folder)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, Task<int>> DeleteTagsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId) =>
                ctx.Tag
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => !ctx.TagLink.Any(a => a.TenantId == tenantId && a.TagId == r.Id))
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, string, IEnumerable<string>, Task<int>> DeleteTagLinkByTagOriginAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, string id, IEnumerable<string> subfolders) =>
                ctx.TagLink
                    .Where(r => r.TenantId == tenantId)
                    .Where(l =>
                        ctx.Tag
                            .Where(r => r.TenantId == tenantId)
                            .Where(t => t.Name == id || subfolders.Contains(t.Name))
                            .Select(t => t.Id)
                            .Contains(l.TagId)
                    )
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, string, IEnumerable<string>, Task<int>> DeleteTagOriginAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, string id, IEnumerable<string> subfolders) =>
                ctx.Tag
                    .Where(r => r.TenantId == tenantId)
                    .Where(t => t.Name == id || subfolders.Contains(t.Name))
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, Task<int>> DeleteFilesSecurityAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> subfolders) =>
                ctx.Security
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => subfolders.Contains(r.InternalEntryId))
                    .Where(r => r.EntryType == FileEntryType.Folder)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, IEnumerable<string>, Task<int>> DeleteBunchObjectsByIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<string> ids) =>
                ctx.BunchObjects
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => ids.Contains(r.LeftNode))
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, Task<int>> DeleteOrderByFolderIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> folderIds) =>
                ctx.FileOrder
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => folderIds.Contains(r.EntryId) && r.EntryType == FileEntryType.Folder)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, IEnumerable<int>, Task<int>> DeleteAuditReferencesByFolderIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, IEnumerable<int> folderIds) =>
                ctx.FilesAuditReference
                    .Where(r => folderIds.Contains(r.EntryId))
                    .Where(r => r.EntryType == (byte)FileEntryType.Folder)
                    .ExecuteDelete());

    // a null title keeps the one the folder has
    public static readonly Func<FilesDbContext, int, int, int, FolderType, Guid, string, Task<int>> UpdateFoldersAsync =
        (FilesDbContext ctx, int tenantId, int folderId, int parentId, FolderType folderType, Guid modifiedBy, string title) =>
            ctx.Folders
                .Where(r => r.TenantId == tenantId)
                .Where(r => r.Id == folderId)
                .ExecuteUpdateAsync(toUpdate => toUpdate
                    .SetProperty(p => p.ParentId, parentId)
                    .SetProperty(p => p.Title, p => title ?? p.Title)
                    .SetProperty(p => p.FolderType, folderType)
                    .SetProperty(p => p.ModifiedOn, DateTime.UtcNow)
                    .SetProperty(p => p.ModifiedBy, modifiedBy)
                );

    public static readonly Func<FilesDbContext, int, string, int, Task<bool>> DbFoldersAnyAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, string title, int folderId) =>
                ctx.Folders
                    .Any(r => r.Title == title &&
                              r.ParentId == folderId &&
                              r.TenantId == tenantId));

    public static readonly Func<FilesDbContext, int, IAsyncEnumerable<DbFolderTree>> SubfolderAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int folderId) =>
                ctx.Tree
                    .Where(r => r.ParentId == folderId));

    public static readonly Func<FilesDbContext, IEnumerable<int>, Task<int>> DeleteTreesBySubfoldersDictionaryAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, IEnumerable<int> subfolders) =>
                ctx.Tree
                    .Where(r => subfolders.Contains(r.FolderId) && !subfolders.Contains(r.ParentId))
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, IAsyncEnumerable<DbFolderTree>> TreesOrderByLevel =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int toFolderId) =>
                ctx.Tree
                    .Where(r => r.FolderId == toFolderId)
                    .OrderBy(r => r.Level)
                    .AsQueryable());

    public static readonly Func<FilesDbContext, int, int, Task<bool>> AnyTreeAsync = Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
        (FilesDbContext ctx, int parentId, int folderId) =>
            ctx.Tree
                .Any(r => r.ParentId == parentId && r.FolderId == folderId));

    public static readonly Func<FilesDbContext, int, int, int, Task<int>> FolderIdAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int folderId, int parentId) =>
                ctx.Folders
                    .Where(r => r.TenantId == tenantId)
                    .Where(a => a.Title.ToLower() == ctx.Folders
                        .Where(r => r.TenantId == tenantId)
                        .Where(r => r.Id == folderId)
                        .Select(r => r.Title.ToLower())
                        .FirstOrDefault()
                    )
                    .Where(r => r.ParentId == parentId)
                    .Select(r => r.Id)
                    .FirstOrDefault());

    public static readonly Func<FilesDbContext, int, int, IAsyncEnumerable<int>> ArrayAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int folderId) =>
                ctx.Folders
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.ParentId == folderId)
                    .Select(r => r.Id));

    public static readonly Func<FilesDbContext, int, int, Task<DbFolder>> FolderAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int folderId) =>
                ctx.Folders.FirstOrDefault(r => r.TenantId == tenantId && r.Id == folderId));

    public static readonly Func<FilesDbContext, int, int, Task<DbFolder>> FolderWithSettingsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int folderId) =>
                ctx.Folders.Include(r => r.Settings).FirstOrDefault(r => r.TenantId == tenantId && r.Id == folderId));

    public static readonly Func<FilesDbContext, int, Task<int>> CountTreesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int parentId) =>
                ctx.Tree
                    .Join(ctx.Folders, tree => tree.FolderId, folder => folder.Id, (tree, folder) => tree)
                    .Count(r => r.ParentId == parentId && r.Level > 0));

    // The direct children of a folder, whoever asks: what a quota counts.
    public static readonly Func<FilesDbContext, int, Task<int>> CountChildFoldersAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int parentId) =>
                ctx.Tree.Count(r => r.ParentId == parentId && r.Level == 1));

    // The direct children of a folder that a listing without a filter shows the user: all of them except the ones
    // the user has a Restrict record on.
    public static readonly Func<FilesDbContext, int, int, Guid, Task<int>> CountListedFoldersAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int parentId, Guid userId) =>
                ctx.Tree.Count(r => r.ParentId == parentId && r.Level == 1 &&
                                    !ctx.Security.Any(x => x.TenantId == tenantId && x.InternalEntryId == r.FolderId && x.EntryType == FileEntryType.Folder &&
                                                           x.Share == FileShare.Restrict && x.Subject == userId)));

    public static readonly Func<FilesDbContext, int, int, Task<int>> CountFilesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int folderId) =>
                ctx.Files
                    .Where(r => r.TenantId == tenantId)
                    .Join(ctx.Tree, r => r.ParentId, r => r.FolderId, (file, tree) => new { tree, file })
                    .Where(r => r.tree.ParentId == folderId)
                    .Select(r => r.file.Id)
                    .Distinct()
                    .Count());

    public static readonly Func<FilesDbContext, int, int, Task<int>> UpdateFoldersCountAsync =
        (FilesDbContext ctx, int tenantId, int id) =>
            ctx.Folders
                .Where(r => r.TenantId == tenantId)
                .Join(ctx.Tree, r => r.Id, r => r.ParentId, (file, tree) => new { file, tree })
                .Where(r => r.tree.FolderId == id)
                .Select(r => r.file)
                .ExecuteUpdateAsync(q =>
                    q.SetProperty(r => r.FoldersCount, r => ctx.Tree.Count(t => t.ParentId == r.Id) - 1)
                );

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, Task<int>> UpdateFoldersCountsAsync =
        (FilesDbContext ctx, int tenantId, IEnumerable<int> ids) =>
            ctx.Folders
                .Where(r => r.TenantId == tenantId)
                .Join(ctx.Tree, r => r.Id, r => r.ParentId, (file, tree) => new { file, tree })
                .Where(r => ids.Contains(r.tree.FolderId))
                .Select(r => r.file)
                .ExecuteUpdateAsync(q =>
                    q.SetProperty(r => r.FoldersCount, r => ctx.Tree.Count(t => t.ParentId == r.Id) - 1)
                );

    public static readonly Func<FilesDbContext, int, Guid, Guid, Task<int>> ReassignFoldersAsync =
        (FilesDbContext ctx, int tenantId, Guid oldOwnerId, Guid newOwnerId) =>
            ctx.Folders
                .Where(r => r.TenantId == tenantId)
                .Where(r => r.CreateBy == oldOwnerId)
                .ExecuteUpdateAsync(f => f.SetProperty(p => p.CreateBy, newOwnerId));

    public static readonly Func<FilesDbContext, int, Guid, Guid, IEnumerable<int>, Task<int>> ReassignFoldersPartiallyAsync =
        (FilesDbContext ctx, int tenantId, Guid oldOwnerId, Guid newOwnerId, IEnumerable<int> exceptFolderIds) =>
            ctx.Folders
                .Where(f => f.TenantId == tenantId)
                .Where(f => f.CreateBy == oldOwnerId)
                .Where(f => ctx.Tree.FirstOrDefault(t => t.FolderId == f.Id && exceptFolderIds.Contains(t.ParentId)) == null)
                .ExecuteUpdateAsync(p => p.SetProperty(f => f.CreateBy, newOwnerId));

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, Guid, Task<int>> ReassignSpecificFoldersAsync =
        (FilesDbContext ctx, int tenantId, IEnumerable<int> foldersIds, Guid newOwnerId) =>
            ctx.Folders
                .Where(r => r.TenantId == tenantId && foldersIds.Contains(r.Id))
                .ExecuteUpdateAsync(p => p.SetProperty(f => f.CreateBy, newOwnerId));

    public static readonly Func<FilesDbContext, int, IEnumerable<FolderType>, Guid, Guid, IEnumerable<int>, Task<int>> ReassignRoomsAsync =
        (FilesDbContext ctx, int tenantId, IEnumerable<FolderType> roomTypes, Guid oldOwnerId, Guid newOwnerId, IEnumerable<int> exceptRoomIds) =>
            ctx.Folders
                .Where(r => r.TenantId == tenantId && roomTypes.Contains(r.FolderType) && r.CreateBy == oldOwnerId && !exceptRoomIds.Contains(r.Id))
                .ExecuteUpdateAsync(p => p.SetProperty(f => f.CreateBy, newOwnerId));

    public static readonly Func<FilesDbContext, int, Guid, IEnumerable<FolderType>, IAsyncEnumerable<int>> GetPrivateRoomIdsWithFileKeysOfUserAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid userId, IEnumerable<FolderType> roomTypes) =>
                ctx.Folders
                    .Where(r => r.TenantId == tenantId && roomTypes.Contains(r.FolderType))
                    .Where(r => ctx.RoomSettings.Any(s => s.TenantId == tenantId && s.RoomId == r.Id && s.Private))
                    .Where(r => ctx.DbFileKeys.Any(k => k.TenantId == tenantId && k.UserId == userId &&
                        ctx.Files.Any(f => f.TenantId == tenantId && f.Id == k.FileId &&
                            ctx.Tree.Any(tr => tr.FolderId == f.ParentId && tr.ParentId == r.Id))))
                    .Select(r => r.Id));

    public static readonly Func<FilesDbContext, int, Guid, IEnumerable<FolderType>, IAsyncEnumerable<int>> GetPrivateRoomIdsByOwnerAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid ownerId, IEnumerable<FolderType> roomTypes) =>
                ctx.Folders
                    .Where(f => f.TenantId == tenantId && f.CreateBy == ownerId && roomTypes.Contains(f.FolderType))
                    .Where(f => ctx.RoomSettings.Any(s => s.TenantId == tenantId && s.RoomId == f.Id && s.Private))
                    .Select(f => f.Id));

    // the private rooms in which the user holds an access record of their own (a member, not the owner)
    public static readonly Func<FilesDbContext, int, Guid, IEnumerable<FolderType>, IAsyncEnumerable<int>> GetPrivateRoomIdsWithMemberAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid userId, IEnumerable<FolderType> roomTypes) =>
                ctx.Folders
                    .Where(f => f.TenantId == tenantId && roomTypes.Contains(f.FolderType))
                    .Where(f => ctx.RoomSettings.Any(s => s.TenantId == tenantId && s.RoomId == f.Id && s.Private))
                    .Where(f => ctx.Security.Any(s => s.TenantId == tenantId && s.EntryType == FileEntryType.Folder &&
                        s.InternalEntryId == f.Id && s.Subject == userId))
                    .Select(f => f.Id));

    public static readonly Func<FilesDbContext, int, IAsyncEnumerable<int>> AiProjectIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId) =>
                ctx.Folders
                    .Where(f => f.TenantId == tenantId && f.FolderType == FolderType.AiProjectRoom)
                    .Select(f => f.Id));

    public static readonly Func<FilesDbContext, int, IAsyncEnumerable<int>> AiProjectChildFolderIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId) =>
                ctx.Folders
                    .Where(f => f.TenantId == tenantId &&
                                ctx.Folders.Any(p => p.TenantId == tenantId && p.Id == f.ParentId && p.FolderType == FolderType.AiProjectRoom))
                    .Select(f => f.Id));

    public static readonly Func<FilesDbContext, int, Guid, IEnumerable<FolderType>, IEnumerable<int>, IAsyncEnumerable<FolderReassignInfo>> GetRoomsFoldersReassignInfoAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid ownerId, IEnumerable<FolderType> roomTypes, IEnumerable<int> exceptFolderIds) =>
                ctx.Folders
                    .Where(f =>
                        f.TenantId == tenantId &&
                        f.CreateBy == ownerId &&
                        (f.FolderType == FolderType.DEFAULT || f.FolderType == FolderType.Ai) &&
                        ctx.Tree.FirstOrDefault(t => t.FolderId == f.Id && exceptFolderIds.Contains(t.ParentId)) == null)
                    .Select(f => new FolderReassignInfo
                    {
                        FolderId = f.Id,
                        RoomOwnerId = ctx.Folders.FirstOrDefault(f1 =>
                            f1.TenantId == f.TenantId &&
                            f1.Id == ctx.Tree
                                .Where(t => t.FolderId == f.ParentId)
                                .OrderByDescending(t => t.Level)
                                .Skip(1)
                                .Select(t => t.ParentId)
                                .FirstOrDefault() &&
                            roomTypes.Contains(f1.FolderType)).CreateBy
                    }));

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IAsyncEnumerable<DbFolderQuery>>
        DbFolderQueriesByIdsAsync = Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> ids) =>
                ctx.Folders
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => ids.Contains(r.Id))
                    .Select(r =>
                        new DbFolderQuery
                        {
                            Folder = r,
                            Root = (from f in ctx.Folders
                                    where f.Id ==
                                          (from t in ctx.Tree
                                           where t.FolderId == r.ParentId
                                           orderby t.Level descending
                                           select t.ParentId
                                          ).FirstOrDefault()
                                    where f.TenantId == r.TenantId
                                    select f
                                ).FirstOrDefault()
                        }
                    ));

    public static readonly Func<FilesDbContext, int, string, IAsyncEnumerable<DbFolderQuery>> DbFolderQueriesByTextAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, string text) =>
                ctx.Folders
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.Title.ToLower().Contains(text))
                    .Select(r =>
                        new DbFolderQuery
                        {
                            Folder = r,
                            Root = (from f in ctx.Folders
                                    where f.Id ==
                                          (from t in ctx.Tree
                                           where t.FolderId == r.ParentId
                                           orderby t.Level descending
                                           select t.ParentId
                                          ).FirstOrDefault()
                                    where f.TenantId == r.TenantId
                                    select f
                                ).FirstOrDefault()
                        }
                    ));

    public static readonly Func<FilesDbContext, int, string[], IAsyncEnumerable<DbFilesBunchObjects>> NodeAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, string[] keys) =>
                ctx.BunchObjects
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => keys.Any(a => a == r.RightNode)));

    public static readonly Func<FilesDbContext, int, string, IAsyncEnumerable<DbFilesBunchObjects>> NodeOnlyAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, string key) =>
                ctx.BunchObjects
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.RightNode == key));

    public static readonly Func<FilesDbContext, int, string, Task<string>> LeftNodeAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, string key) =>
                ctx.BunchObjects
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.RightNode == key)
                    .Select(r => r.LeftNode)
                    .FirstOrDefault());

    public static readonly Func<FilesDbContext, int, string, Task<string>> RightNodeAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, string key) =>
                ctx.BunchObjects
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.LeftNode == key)
                    .Select(r => r.RightNode)
                    .FirstOrDefault());

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IAsyncEnumerable<OriginData>> OriginsDataAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> entriesIds) =>
                ctx.TagLink
                    .Where(l => l.TenantId == tenantId)
                    .Where(l => entriesIds.Contains(Convert.ToInt32(l.EntryId)))
                    .Join(ctx.Tag.Where(t => t.Type == TagType.Origin && t.TenantId == tenantId), l => l.TagId, t => t.Id,
                        (l, t) => new { t.Name, t.Type, l.EntryType, l.EntryId })
                    .GroupBy(r => r.Name, r => new { r.EntryId, r.EntryType })
                    .Select(r => new OriginData
                    {
                        OriginRoom = ctx.Folders.FirstOrDefault(f => f.TenantId == tenantId &&
                            f.Id == ctx.Tree
                                .Where(t => t.FolderId == Convert.ToInt32(r.Key))
                                .OrderByDescending(t => t.Level)
                                .Select(t => t.ParentId)
                                .Skip(1)
                                .FirstOrDefault()),
                        OriginFolder =
                            ctx.Folders.FirstOrDefault(f =>
                                f.TenantId == tenantId && f.Id == Convert.ToInt32(r.Key)),
                        Entries = r.Select(e => new KeyValuePair<string, FileEntryType>(e.EntryId, e.EntryType))
                            .ToHashSet()
                    }));

    public static readonly Func<FilesDbContext, int, IEnumerable<string>, IAsyncEnumerable<DbFilesBunchObjects>> NodeByFolderIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<string> folderIds) =>
                ctx.BunchObjects
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => folderIds.Any(a => a == r.LeftNode)));

    public static readonly Func<FilesDbContext, int, IAsyncEnumerable<ParentIdTitlePair>> ParentIdTitlePairAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int folderId) =>
                ctx.Tree
                    .Join(ctx.Folders, r => r.ParentId, s => s.Id, (t, f) => new { Tree = t, Folders = f })
                    .Where(r => r.Tree.FolderId == folderId)
                    .OrderByDescending(r => r.Tree.Level)
                    .Select(r => new ParentIdTitlePair { ParentId = r.Tree.ParentId, Title = r.Folders.Title, FolderType = r.Folders.FolderType }));

    public static readonly Func<FilesDbContext, int, Task<DbFolderQuery>> ParentIdTypePairAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int folderId) =>
                ctx.Tree
                    .Join(ctx.Folders, r => r.ParentId, s => s.Id, (t, f) => new { Tree = t, Folders = f })
                    .Where(r => r.Tree.FolderId == folderId)
                    .LeftJoin(ctx.RoomSettings,
                        r => new { r.Folders.TenantId, RoomId = r.Folders.Id },
                        rs => new { rs.TenantId, rs.RoomId },
                        (r, rs) => new { r.Tree, r.Folders, Settings = rs })
                    .OrderByDescending(r => r.Tree.Level)
                    .Select(r => new DbFolderQuery
                    {
                        Folder = r.Folders,
                        Settings = r.Settings
                    })
                    .Skip(1)
                    .FirstOrDefault());

    public static readonly Func<FilesDbContext, int, IEnumerable<FolderType>, IAsyncEnumerable<FolderTypeUsedSpacePair>> FolderTypeUsedSpaceAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<FolderType> folderTypes) =>
                ctx.Folders
                    .Where(r => r.TenantId == tenantId)
                    .AsNoTracking()
                    .Where(r => folderTypes.Contains(r.FolderType))
                    .GroupBy(r => r.FolderType)
                    .Select(f => new FolderTypeUsedSpacePair { FolderType = f.Select(r => r.FolderType).FirstOrDefault(), UsedSpace = f.Sum(r => r.Counter) }));

    public static readonly Func<FilesDbContext, int, int, long, Task<int>> UpdateTreeFolderCounterAsync =
        (FilesDbContext ctx, int tenantId, int folderId, long size) =>
            ctx.Folders
                .Where(r => r.TenantId == tenantId)
                .AsNoTracking()
                .Join(ctx.Tree, r => r.Id, a => a.ParentId, (folder, tree) => new { folder, tree })
                .Where(r => r.tree.FolderId == folderId)
                .OrderByDescending(r => r.tree.Level)
                .ExecuteUpdateAsync(toUpdate => toUpdate
                        .SetProperty(p => p.folder.Counter, p => p.folder.Counter + size)
                    );

    public static readonly Func<FilesDbContext, int, int, long, Task<int>> UpdateFolderCounterAsync =
        (FilesDbContext ctx, int tenantId, int folderId, long size) =>
            ctx.Folders
                .Where(r => r.TenantId == tenantId && r.Id == folderId)
                .AsNoTracking()
                .ExecuteUpdateAsync(toUpdate => toUpdate
                        .SetProperty(p => p.Counter, p => p.Counter + size)
                    );

    public static readonly Func<FilesDbContext, int, int, Task<bool>> IsInsideFillingFormsRoomAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int folderId) =>
                ctx.Tree
                    .AsNoTracking()
                    .Where(t => t.FolderId == folderId)
                    .Join(ctx.Folders, t => t.ParentId, f => f.Id, (t, f) => f)
                    .Any(f => f.TenantId == tenantId
                        && f.FolderType == FolderType.FillingFormsRoom
                        && ctx.Folders.Any(p => p.TenantId == tenantId && p.Id == f.ParentId && p.FolderType == FolderType.VirtualRooms)));

    public static readonly Func<FilesDbContext, int, int, Task<long>> FillingFormsRoomsCounterSumAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int parentId) =>
                ctx.Folders
                    .AsNoTracking()
                    .Where(r => r.TenantId == tenantId && r.ParentId == parentId && r.FolderType == FolderType.FillingFormsRoom)
                    .Sum(r => r.Counter));

    public static readonly Func<FilesDbContext, int, int, Task<DbRoomSettings>> RoomSettingsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId) =>
                ctx.RoomSettings
                    .FirstOrDefault(r => r.TenantId == tenantId && r.RoomId == roomId));

    public static readonly Func<FilesDbContext, int, int, Task<DbRoomChatSettings>> RoomChatSettingsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId) =>
                ctx.Set<DbRoomChatSettings>()
                    .FirstOrDefault(r => r.TenantId == tenantId && r.RoomId == roomId));

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IAsyncEnumerable<DbRoomChatSettings>> RoomChatSettingsByIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> roomIds) =>
                ctx.Set<DbRoomChatSettings>()
                    .Where(r => r.TenantId == tenantId && roomIds.Contains(r.RoomId)));

    public static readonly Func<FilesDbContext, int, int, Task<bool>> ContainsFormsInFolder =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int folderId) =>
                ctx.Files
                    .AsNoTracking()
                    .Any(f =>
                        f.TenantId == tenantId
                        && f.Category == (int)FilterType.PdfForm
                        && (f.ParentId == folderId
                            || ctx.Tree
                                .AsNoTracking()
                                .Any(t =>
                                    t.ParentId == folderId
                                    && t.FolderId == f.ParentId
                                    && t.Folder.TenantId == tenantId
                                )
                        )
                    ));

    // the three values are the expressions of FolderDao.FromQuery, with the parent itself in place of the parent of a row
    public static readonly Func<FilesDbContext, int, int, Task<FolderParentParts>> FolderParentPartsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int parentId) =>
                ctx.Folders
                    .Where(p => p.TenantId == tenantId && p.Id == parentId)
                    .Select(p => new FolderParentParts
                    {
                        Root = (from f in ctx.Folders
                                where f.Id ==
                                      (from t in ctx.Tree
                                       where t.FolderId == p.Id
                                       orderby t.Level descending
                                       select t.ParentId
                                      ).FirstOrDefault()
                                where f.TenantId == tenantId
                                select f
                            ).FirstOrDefault(),
                        ParentShared = ctx.Security.Any(x =>
                            x.TenantId == tenantId &&
                            (x.SubjectType == SubjectType.ExternalLink || x.SubjectType == SubjectType.PrimaryExternalLink) &&
                            x.EntryType == FileEntryType.Folder &&
                            ctx.Tree.Any(t => t.FolderId == p.Id && t.ParentId == x.InternalEntryId)),
                        Indexing = (from rs in ctx.RoomSettings
                                    where rs.TenantId == tenantId && rs.RoomId ==
                                        (from t in ctx.Tree
                                         where t.FolderId == p.Id
                                         orderby t.Level descending
                                         select t.ParentId
                                        ).Skip(1).FirstOrDefault()
                                    select rs.Indexing).FirstOrDefault()
                    })
                    .FirstOrDefault());
}
