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
    public Task<DbFileQuery> DbFileQueryAsync(int tenantId, Guid userId, int fileId)
    {
        return FileQueries.DbFileQueryAsync(this, tenantId, userId, fileId, fileId.ToString());
    }

    [PreCompileQuery]
    public Task<DbFileQuery> DbFileQueryByFileVersionAsync(int tenantId, Guid userId, int fileId, int fileVersion)
    {
        return FileQueries.DbFileQueryByFileVersionAsync(this, tenantId, userId, fileId, fileId.ToString(), fileVersion);
    }

    [PreCompileQuery]
    public Task<DbFileQuery> DbFileQueryFileStableAsync(int tenantId, Guid userId, int fileId, int fileVersion)
    {
        return FileQueries.DbFileQueryFileStableAsync(this, tenantId, userId, fileId, fileId.ToString(), fileVersion);
    }

    [PreCompileQuery]
    public Task<DbFileQuery> DbFileQueryByTitleAsync(int tenantId, string title, int parentId)
    {
        return FileQueries.DbFileQueryByTitleAsync(this, tenantId, title, parentId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFileQuery> DbFileQueriesAsync(int tenantId, int fileId)
    {
        return FileQueries.DbFileQueriesAsync(this, tenantId, fileId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFileQuery> DbFileQueriesByFileIdsAsync(int tenantId, IEnumerable<int> fileIds)
    {
        return FileQueries.DbFileQueriesByFileIdsAsync(this, tenantId, fileIds);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> FileIdsAsync(int tenantId, int parentId)
    {
        return FileQueries.FileIdsAsync(this, tenantId, parentId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFileQuery> TreeFilesPageAsync(int tenantId, Guid userId, int folderId, int afterId, IEnumerable<FolderType> excludedFolderTypes, int count)
    {
        return FileQueries.TreeFilesPageAsync(this, tenantId, userId, folderId, afterId, excludedFolderTypes, count);
    }

    [PreCompileQuery]
    public Task<int> FileMaxIdAsync()
    {
        return FileQueries.FileMaxIdAsync(this);
    }

    /// <summary>
    /// Removes the rows that reserved blocks of file ids below <paramref name="belowId"/>. They belong to the tenant of
    /// the installation-wide settings (<see cref="FileIdAllocator.MarkTenantId"/>), never to a portal.
    /// </summary>
    /// <remarks>
    /// Who reads the files table without naming a tenant, and so meets these rows: <see cref="FileMaxIdAsync"/>,
    /// which they exist for, and the dump of a whole installation (a backup with <c>Dump</c>), which copies them with
    /// the table; after a restore of the dump the next reservation removes them. The search indexer joins the files to
    /// the active portals, and the tenant of these rows is not one: its row is the suspended "settings" tenant. The other statements of the module on the table name a
    /// portal's tenant or join the files to folders of one, and a row of a mark has no folder. Read from the queries;
    /// no test pins the list.
    /// </remarks>
    [PreCompileQuery]
    public Task<int> DeleteFileIdMarksAsync(int belowId)
    {
        return FileQueries.DeleteFileIdMarksAsync(this, belowId);
    }

    [PreCompileQuery]
    public Task<int> DisableCurrentVersionAsync(int tenantId, int fileId)
    {
        return FileQueries.DisableCurrentVersionAsync(this, tenantId, fileId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFolderTree> DbFolderTreesAsync(int folderId)
    {
        return FileQueries.DbFolderTreesAsync(this, folderId);
    }

    [PreCompileQuery]
    public Task<int> UpdateFoldersAsync(IEnumerable<int> parentFoldersIds, DateTime modifiedOn, Guid modifiedBy, int tenantId)
    {
        return FileQueries.UpdateFoldersAsync(this, parentFoldersIds, modifiedOn, modifiedBy, tenantId);
    }

    [PreCompileQuery]
    public Task<DbFile> DbFileByVersionAsync(int tenantId, int id, int version)
    {
        return FileQueries.DbFileByVersionAsync(this, tenantId, id, version);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFolderTree> DbFolderTeesAsync(int parentId)
    {
        return FileQueries.DbFolderTeesAsync(this, parentId);
    }

    [PreCompileQuery]
    public Task<int> DeleteDbFilesByVersionAsync(int tenantId, int fileId, int version)
    {
        return FileQueries.DeleteDbFilesByVersionAsync(this, tenantId, fileId, version);
    }

    [PreCompileQuery]
    public Task<int> UpdateDbFilesByVersionAsync(int tenantId, int fileId, int version)
    {
        return FileQueries.UpdateDbFilesByVersionAsync(this, tenantId, fileId, version);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> ParentIdsAsync(int tenantId, int fileId)
    {
        return FileQueries.ParentIdsAsync(this, tenantId, fileId);
    }

    [PreCompileQuery]
    public Task<int> DeleteTagLinksAsync(int tenantId, string fileId)
    {
        return FileQueries.DeleteTagLinksAsync(this, tenantId, fileId);
    }

    [PreCompileQuery]
    public Task<int> DeleteTagLinksByTypeAsync(int tenantId, string entryId, FileEntryType entryType, TagType type, string name = null)
    {
        return FileQueries.DeleteTagLinksByTypeAsync(this, tenantId, entryId, entryType, type, name);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> PdfTenantFileIdsAsync(int tenantId)
    {
        return FileQueries.PdfTenantFileIdsAsync(this, tenantId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFile> DbFilesByIdsAsync(int tenantId, IEnumerable<int> fileIds)
    {
        return FileQueries.DbFilesByIdsAsync(this, tenantId, fileIds);
    }

    [PreCompileQuery]
    public Task<int> DeleteTagLinksByFileIdsAsync(int tenantId, IEnumerable<string> fileIds)
    {
        return FileQueries.DeleteTagLinksByFileIdsAsync(this, tenantId, fileIds);
    }

    [PreCompileQuery]
    public Task<int> DeleteSecurityByFileIdsAsync(int tenantId, IEnumerable<int> fileIds)
    {
        return FileQueries.DeleteSecurityByFileIdsAsync(this, tenantId, fileIds);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> VectorizedFileIdsAsync(int tenantId, IEnumerable<int> fileIds)
    {
        return FileQueries.VectorizedFileIdsAsync(this, tenantId, fileIds);
    }

    [PreCompileQuery]
    public Task<int> MarkVectorizationDeletedByFileIdsAsync(int tenantId, IEnumerable<int> fileIds)
    {
        return FileQueries.MarkVectorizationDeletedByFileIdsAsync(this, tenantId, fileIds, DateTime.UtcNow);
    }

    [PreCompileQuery]
    public Task<int> DeleteOrderByFileIdsAsync(int tenantId, IEnumerable<int> fileIds)
    {
        return FileQueries.DeleteOrderByFileIdsAsync(this, tenantId, fileIds);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> AuditEventsIdsByFileIdsAsync(IEnumerable<int> fileIds)
    {
        return FileQueries.AuditEventsIdsByFileIdsAsync(this, fileIds);
    }

    [PreCompileQuery]
    public Task<int> DeleteAuditReferencesByFileIdsAsync(IEnumerable<int> fileIds)
    {
        return FileQueries.DeleteAuditReferencesByFileIdsAsync(this, fileIds);
    }

    [PreCompileQuery]
    public Task<int> DeleteFileKeysByFileIdsAsync(int tenantId, IEnumerable<int> fileIds)
    {
        return FileQueries.DeleteFileKeysByFileIdsAsync(this, tenantId, fileIds);
    }

    [PreCompileQuery]
    public Task<int> DeleteDbFilesByIdsAsync(int tenantId, IEnumerable<int> fileIds)
    {
        return FileQueries.DeleteDbFilesByIdsAsync(this, tenantId, fileIds);
    }

    [PreCompileQuery]
    public Task<int> DeleteFilesPropertiesByIdsAsync(int tenantId, IEnumerable<string> entryIds)
    {
        return FileQueries.DeleteFilesPropertiesByIdsAsync(this, tenantId, entryIds);
    }

    [PreCompileQuery]
    public Task<int> DeleteFileLinksByIdsAsync(int tenantId, IEnumerable<string> fileIds)
    {
        return FileQueries.DeleteFileLinksByIdsAsync(this, tenantId, fileIds);
    }

    [PreCompileQuery]
    public Task<int> DeleteFormRoleMappingsByFileIdsAsync(int tenantId, IEnumerable<int> formIds)
    {
        return FileQueries.DeleteFormRoleMappingsByFileIdsAsync(this, tenantId, formIds);
    }

    [PreCompileQuery]
    public Task<int> UpdateFilesFolderIdAsync(int tenantId, IEnumerable<int> fileIds, IEnumerable<int> fromParentIds, int parentId)
    {
        return FileQueries.UpdateFilesFolderIdAsync(this, tenantId, fileIds, fromParentIds, parentId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<string> ConflictTitlesAsync(int tenantId, int parentId, IEnumerable<string> titles)
    {
        return FileQueries.ConflictTitlesAsync(this, tenantId, parentId, titles);
    }

    [PreCompileQuery]
    public Task<bool> DbFilesAnyAsync(int tenantId, string title, int category, int folderId)
    {
        return FileQueries.DbFilesAnyAsync(this, tenantId, title, category, folderId);
    }

    [PreCompileQuery]
    public Task<DbFile> DbFileAsync(int tenantId, int fileId)
    {
        return FileQueries.DbFileAsync(this, tenantId, fileId);
    }

    [PreCompileQuery]
    public Task<int> UpdateDbFilesCommentAsync(int tenantId, int fileId, int fileVersion, string comment)
    {
        return FileQueries.UpdateDbFilesCommentAsync(this, tenantId, fileId, fileVersion, comment);
    }

    [PreCompileQuery]
    public Task<int> UpdateDbFilesVersionGroupAsync(int tenantId, int fileId, int fileVersion)
    {
        return FileQueries.UpdateDbFilesVersionGroupAsync(this, tenantId, fileId, fileVersion);
    }

    [PreCompileQuery]
    public Task<int> VersionGroupAsync(int tenantId, int fileId, int fileVersion)
    {
        return FileQueries.VersionGroupAsync(this, tenantId, fileId, fileVersion);
    }

    [PreCompileQuery]
    public Task<int> UpdateVersionGroupAsync(int tenantId, int fileId, int fileVersion, int versionGroup)
    {
        return FileQueries.UpdateVersionGroupAsync(this, tenantId, fileId, fileVersion, versionGroup);
    }

    [PreCompileQuery]
    public Task<int> ReassignFilesByCreateByAsync(int tenantId, Guid oldOwnerId, Guid newOwnerId)
    {
        return FileQueries.ReassignFilesByCreateByAsync(this, tenantId, oldOwnerId, newOwnerId);
    }

    [PreCompileQuery]
    public Task<int> ReassignFilesAsync(int tenantId, Guid newOwnerId, IEnumerable<int> fileIds)
    {
        return FileQueries.ReassignFilesAsync(this, tenantId, newOwnerId, fileIds);
    }

    [PreCompileQuery]
    public Task<int> ReassignFilesPartiallyAsync(int tenantId, Guid oldOwnerId, Guid newOwnerId, IEnumerable<int> exceptFolderIds)
    {
        return FileQueries.ReassignFilesPartiallyAsync(this, tenantId, oldOwnerId, newOwnerId, exceptFolderIds);
    }

    [PreCompileQuery]
    public Task<int> ReassignSpecificFilesAsync(int tenantId, IEnumerable<int> filesIds, Guid newOwnerId)
    {
        return FileQueries.ReassignSpecificFilesAsync(this, tenantId, filesIds, newOwnerId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<FileReassignInfo> GetRoomsFilesReassignInfoAsync(int tenantId, Guid ownerId, IEnumerable<int> exceptFolderIds)
    {
        return FileQueries.GetRoomsFilesReassignInfoAsync(this, tenantId, ownerId, DocSpaceHelper.RoomTypes, exceptFolderIds);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFileQuery> DbFileQueriesByTextAsync(int tenantId, string text)
    {
        return FileQueries.DbFileQueriesByTextAsync(this, tenantId, text);
    }

    [PreCompileQuery]
    public Task<int> UpdateChangesAsync(int tenantId, int fileId, int version, string changes)
    {
        return FileQueries.UpdateChangesAsync(this, tenantId, fileId, version, changes);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFile> DbFilesByVersionAndWithoutForcesaveAsync(int tenantId, int fileId, int version)
    {
        return FileQueries.DbFilesByVersionAndWithoutForcesaveAsync(this, tenantId, fileId, version);
    }

    [PreCompileQuery]
    public Task<bool> DbFileAnyAsync(int tenantId, int fileId, int version)
    {
        return FileQueries.DbFileAnyAsync(this, tenantId, fileId, version);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFileQueryWithSecurity> DbFileQueryWithSecurityByPeriodAsync(int tenantId, DateTime from, DateTime to)
    {
        return FileQueries.DbFileQueryWithSecurityByPeriodAsync(this, tenantId, from, to);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFileQueryWithSecurity> DbFileQueryWithSecurityAsync(int tenantId)
    {
        return FileQueries.DbFileQueryWithSecurityAsync(this, tenantId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> TenantIdsByFilesAsync(DateTime fromTime)
    {
        return FileQueries.TenantIdsByFilesAsync(this, fromTime);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> TenantIdsBySecurityAsync(DateTime fromTime)
    {
        return FileQueries.TenantIdsBySecurityAsync(this, fromTime);
    }

    [PreCompileQuery]
    public Task<int> UpdateThumbnailStatusAsync(int tenantId, int fileId, int version, Thumbnail status)
    {
        return FileQueries.UpdateThumbnailStatusAsync(this, tenantId, fileId, version, status);
    }

    [PreCompileQuery]
    public Task<string> DataAsync(int tenantId, string entryId)
    {
        return FileQueries.DataAsync(this, tenantId, entryId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesProperties> FilesPropertiesAsync(int tenantId, IEnumerable<string> filesIds)
    {
        return FileQueries.FilesPropertiesAsync(this, tenantId, filesIds);
    }

    [PreCompileQuery]
    public Task<int> DeleteFilesPropertiesAsync(int tenantId, string entryId)
    {
        return FileQueries.DeleteFilesPropertiesAsync(this, tenantId, entryId);
    }

    [PreCompileQuery]
    public Task DeleteFormRoleMappingsAsync(int tenantId, int formId)
    {
        return FileQueries.DeleteFormRoleMappingsAsync(this, tenantId, formId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<FormRole> DbFormUserRolesQueryAsync(int tenantId, int formId, Guid userId)
    {
        return FileQueries.DbFormUserRolesQueryAsync(this, tenantId, formId, userId);
    }
    [PreCompileQuery]
    public IAsyncEnumerable<FormRole> DbUserFormRolesInRoomQueryAsync(int tenantId, int roomId, Guid userId)
    {
        return FileQueries.DbUserFormRolesInRoomQueryAsync(this, tenantId, roomId, userId);
    }
    [PreCompileQuery]
    public Task<int> DbFormRoleCurrentStepAsync(int tenantId, int formId)
    {
        return FileQueries.DbFormRoleCurrentStepAsync(this, tenantId, formId);
    }
    [PreCompileQuery]
    public Task<bool> DbFormRoleExistsAsync(int tenantId, int formId)
    {
        return FileQueries.DbFormRoleExistsAsync(this, tenantId, formId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<FormRole> DbFormRolesAsync(int tenantId, int formId)
    {
        return FileQueries.DbFormRolesAsync(this, tenantId, formId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesFormRoleMapping> DbFilesFormRoleMappingForDeleteAsync(int tenantId, int formId)
    {
        return FileQueries.DbFilesFormRoleMappingForDeleteAsync(this, tenantId, formId);
    }

    [PreCompileQuery]
    public Task<int> UpdateDbFilesCategoryForcesaveAsync(int tenantId, int fileId, int fileVersion, int category, ForcesaveType forcesave)
    {
        return FileQueries.UpdateDbFilesCategoryForcesaveAsync(this, tenantId, fileId, fileVersion, category, forcesave);
    }

    [PreCompileQuery]
    public Task<int> UpdateVectorizationStatusAsync(int tenantId, int fileId, VectorizationStatus status)
    {
        return FileQueries.UpdateVectorizationStatusAsync(this, tenantId, fileId, status, DateTime.UtcNow);
    }

    [PreCompileQuery]
    public Task<int> UpdateVectorizationStatusesAsync(int tenantId, IEnumerable<int> fileIds, VectorizationStatus status)
    {
        return FileQueries.UpdateVectorizationStatusesAsync(this, tenantId, fileIds, status, DateTime.UtcNow);
    }

    [PreCompileQuery]
    public Task<int> MarkVectorizationDeletedAsync(int tenantId, int fileId)
    {
        return FileQueries.MarkVectorizationDeletedAsync(this, tenantId, fileId, DateTime.UtcNow);
    }

    [PreCompileQuery]
    public Task<bool> IsVectorizationDeletedAsync(int tenantId, int fileId)
    {
        return FileQueries.IsVectorizationDeletedAsync(this, tenantId, fileId);
    }

    [PreCompileQuery]
    public Task<int> DeleteVectorizationIfDeletedAsync(int tenantId, int fileId)
    {
        return FileQueries.DeleteVectorizationIfDeletedAsync(this, tenantId, fileId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFileVectorization> GetDeletedVectorizationsAsync(DateTime cutoffDate, int take)
    {
        return FileQueries.GetDeletedVectorizationsAsync(this, cutoffDate, take);
    }

    [PreCompileQuery]
    public Task<int> UpdateVectorizationsDeletedOnAsync(int tenantId, IEnumerable<int> fileIds, DateTime deletedOn)
    {
        return FileQueries.UpdateVectorizationsDeletedOnAsync(this, tenantId, fileIds, deletedOn);
    }

    /// <summary>
    /// The current versions of files of active portals whose thumbnail is still being created and that were last changed
    /// at or before <paramref name="modifiedBefore"/>: the files a thumbnail build left behind.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<DbFile> FrozenThumbnailFilesAsync(DateTime modifiedBefore)
    {
        return FileQueries.FrozenThumbnailFilesAsync(this, modifiedBefore);
    }

    /// <summary>
    /// The <c>modifiedBefore</c> of <see cref="FrozenThumbnailFilesAsync"/> for a pass that runs every
    /// <paramref name="period"/>: the files changed more than the period's whole minutes ago, what MySQL's
    /// TIMESTAMPDIFF(MINUTE, modified_on, now) > m selected, so changed m + 1 minutes ago or earlier.
    /// </summary>
    public static DateTime FrozenThumbnailCutoff(DateTime now, TimeSpan period)
    {
        return now.AddMinutes(-(Math.Floor(period.TotalMinutes) + 1));
    }
}

static file class FileQueries
{
    public static readonly Func<FilesDbContext, int, Guid, int, string, Task<DbFileQuery>> DbFileQueryAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid userId, int fileId, string fileIdForTagLink) =>
                ctx.Files
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.Id == fileId && r.CurrentVersion)
                    .Select(r => new DbFileQuery
                    {
                        File = r,
                        Root = (from f in ctx.Folders
                                where f.Id ==
                                      (from t in ctx.Tree
                                       where t.FolderId == r.ParentId
                                       orderby t.Level descending
                                       select t.ParentId
                                      ).FirstOrDefault()
                                where f.TenantId == tenantId
                                select f
                            ).FirstOrDefault(),
                        UserShared = ctx.Security.Where(x =>
                                x.TenantId == tenantId &&
                                x.InternalEntryId == r.Id && x.EntryType == FileEntryType.File)
                            .Select(s => new UserShareInfo { SubjectType = s.SubjectType, Internal = s.Options.Internal }).ToList(),
                        ParentShared = ctx.Security.Any(x =>
                            x.TenantId == tenantId &&
                            (x.SubjectType == SubjectType.ExternalLink || x.SubjectType == SubjectType.PrimaryExternalLink) &&
                            x.EntryType == FileEntryType.Folder &&
                            ctx.Tree.Any(t => t.FolderId == r.ParentId && t.ParentId == x.InternalEntryId)),
                        Order = (
                            from f in ctx.FileOrder
                            where (
                                from rs in ctx.RoomSettings
                                where rs.TenantId == tenantId && rs.RoomId ==
                                    (from t in ctx.Tree
                                     where t.FolderId == r.ParentId
                                     orderby t.Level descending
                                     select t.ParentId
                                    ).Skip(1).FirstOrDefault()
                                select rs.Indexing).FirstOrDefault() && f.EntryId == r.Id && f.TenantId == tenantId && f.EntryType == FileEntryType.File
                            select f.Order
                        ).FirstOrDefault(),
                        LastOpened = ctx.TagLink
                            .Where(a =>
                                a.EntryId == fileIdForTagLink &&
                                a.CreateBy == userId &&
                                a.TenantId == tenantId)
                            .Select(a => a.CreateOn)
                            .FirstOrDefault(),
                        VectorizationStatus = ctx.FileVectorization
                            .FirstOrDefault(x => x.TenantId == tenantId && x.FileId == r.Id && x.DeletedOn == null).Status
                    })
                    .SingleOrDefault());

    public static readonly Func<FilesDbContext, int, Guid, int, string, int, Task<DbFileQuery>> DbFileQueryByFileVersionAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid userId, int fileId, string fileIdForTagLink, int fileVersion) =>
                ctx.Files
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.Id == fileId && r.Version == fileVersion)
                    .Select(r => new DbFileQuery
                    {
                        File = r,
                        Root = (from f in ctx.Folders
                                where f.Id ==
                                      (from t in ctx.Tree
                                       where t.FolderId == r.ParentId
                                       orderby t.Level descending
                                       select t.ParentId
                                      ).FirstOrDefault()
                                where f.TenantId == tenantId
                                select f
                            ).FirstOrDefault(),
                        UserShared = ctx.Security.Where(x =>
                                x.TenantId == tenantId &&
                                x.InternalEntryId == r.Id && x.EntryType == FileEntryType.File)
                            .Select(s => new UserShareInfo { SubjectType = s.SubjectType, Internal = s.Options.Internal }).ToList(),
                        ParentShared = ctx.Security.Any(x =>
                            x.TenantId == tenantId &&
                            (x.SubjectType == SubjectType.ExternalLink || x.SubjectType == SubjectType.PrimaryExternalLink) &&
                            x.EntryType == FileEntryType.Folder &&
                            ctx.Tree.Any(t => t.FolderId == r.ParentId && t.ParentId == x.InternalEntryId)),
                        LastOpened = ctx.TagLink
                            .Where(a =>
                                a.EntryId == fileIdForTagLink &&
                                a.CreateBy == userId &&
                                a.TenantId == tenantId)
                            .Select(a => a.CreateOn)
                            .FirstOrDefault()
                    })
                    .SingleOrDefault());

    public static readonly Func<FilesDbContext, int, Guid, int, string, int, Task<DbFileQuery>> DbFileQueryFileStableAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid userId, int fileId, string fileIdForTagLink, int fileVersion) =>
                ctx.Files
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.Id == fileId && r.Forcesave == ForcesaveType.None)
                    .Where(r => fileVersion < 0 || r.Version <= fileVersion)
                    .OrderByDescending(r => r.Version)
                    .Select(r => new DbFileQuery
                    {
                        File = r,
                        Root = (from f in ctx.Folders
                                where f.Id ==
                                      (from t in ctx.Tree
                                       where t.FolderId == r.ParentId
                                       orderby t.Level descending
                                       select t.ParentId
                                      ).FirstOrDefault()
                                where f.TenantId == tenantId
                                select f
                            ).FirstOrDefault(),
                        LastOpened = ctx.TagLink
                            .Where(a =>
                                a.EntryId == fileIdForTagLink &&
                                a.CreateBy == userId &&
                                a.TenantId == tenantId)
                            .Select(a => a.CreateOn)
                            .FirstOrDefault()
                    })
                    .FirstOrDefault());

    public static readonly Func<FilesDbContext, int, string, int, Task<DbFileQuery>> DbFileQueryByTitleAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, string title, int parentId) =>
                ctx.Files
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.Title == title && r.CurrentVersion && r.ParentId == parentId)

                    .OrderBy(r => r.CreateOn)
                    .Select(r => new DbFileQuery
                    {
                        File = r,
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
                    })
                    .FirstOrDefault());

    public static readonly Func<FilesDbContext, int, int, IAsyncEnumerable<DbFileQuery>> DbFileQueriesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int fileId) =>
                ctx.Files
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.Id == fileId)
                    .OrderByDescending(r => r.Version)

                    .Select(r => new DbFileQuery
                    {
                        File = r,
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
                    }));

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IAsyncEnumerable<DbFileQuery>> DbFileQueriesByFileIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> fileIds) =>
                ctx.Files
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => fileIds.Contains(r.Id) && r.CurrentVersion)
                    .Select(r => new DbFileQuery
                    {
                        File = r,
                        Root = (from f in ctx.Folders
                                where f.Id ==
                                      (from t in ctx.Tree
                                       where t.FolderId == r.ParentId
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
                                     where t.FolderId == r.ParentId
                                     orderby t.Level descending
                                     select t.ParentId
                                    ).Skip(1).FirstOrDefault()
                                select rs.Indexing).FirstOrDefault() && f.EntryId == r.Id && f.TenantId == tenantId && f.EntryType == FileEntryType.File
                            select f.Order
                        ).FirstOrDefault(),
                        VectorizationStatus = ctx.FileVectorization
                            .FirstOrDefault(x => x.TenantId == tenantId && x.FileId == r.Id && x.DeletedOn == null).Status
                    }));

    // the files at any depth under the folder (the tree holds a row of each folder for itself, at level 0), ordered by
    // id so that a page starts where the last one ended; left out are the files under a folder of the excluded types
    // and those the user is restricted from, on the file or on a folder above it
    public static readonly Func<FilesDbContext, int, Guid, int, int, IEnumerable<FolderType>, int, IAsyncEnumerable<DbFileQuery>> TreeFilesPageAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid userId, int folderId, int afterId, IEnumerable<FolderType> excludedFolderTypes, int count) =>
                ctx.Files
                    .Where(r => r.TenantId == tenantId && r.CurrentVersion && r.Id > afterId)
                    .Where(r => ctx.Tree.Any(t => t.FolderId == r.ParentId && t.ParentId == folderId))
                    .Where(r => !ctx.Tree.Any(t => t.FolderId == r.ParentId &&
                                                   (ctx.Folders.Any(f => f.TenantId == tenantId && f.Id == t.ParentId && excludedFolderTypes.Contains(f.FolderType)) ||
                                                    ctx.Security.Any(s => s.TenantId == tenantId && s.InternalEntryId == t.ParentId && s.EntryType == FileEntryType.Folder &&
                                                                          s.Share == FileShare.Restrict && s.Subject == userId))))
                    .Where(r => !ctx.Security.Any(s => s.TenantId == tenantId && s.InternalEntryId == r.Id && s.EntryType == FileEntryType.File &&
                                                       s.Share == FileShare.Restrict && s.Subject == userId))
                    .OrderBy(r => r.Id)
                    .Take(count)
                    .Select(r => new DbFileQuery
                    {
                        File = r,
                        Root = (from f in ctx.Folders
                                where f.Id ==
                                      (from t in ctx.Tree
                                       where t.FolderId == r.ParentId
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
                                     where t.FolderId == r.ParentId
                                     orderby t.Level descending
                                     select t.ParentId
                                    ).Skip(1).FirstOrDefault()
                                select rs.Indexing).FirstOrDefault() && f.EntryId == r.Id && f.TenantId == tenantId && f.EntryType == FileEntryType.File
                            select f.Order
                        ).FirstOrDefault()
                    }));

    public static readonly Func<FilesDbContext, int, int, IAsyncEnumerable<int>> FileIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int parentId) =>
                ctx.Files
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.ParentId == parentId && r.CurrentVersion)
                    .Select(r => r.Id));

    public static readonly Func<FilesDbContext, Task<int>> FileMaxIdAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx) =>
                ctx.Files.OrderByDescending(r => r.Id).Select(r => r.Id).FirstOrDefault());

    // The tenant is a constant on purpose: these rows exist only under the tenant of the installation-wide settings.
    public static readonly Func<FilesDbContext, int, Task<int>> DeleteFileIdMarksAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int belowId) =>
                ctx.Files
                    .Where(r => r.TenantId == FileIdAllocator.MarkTenantId && r.Id < belowId)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, int, Task<int>> DisableCurrentVersionAsync =
        (FilesDbContext ctx, int tenantId, int fileId) =>
            ctx.Files
                .Where(r => r.TenantId == tenantId)
                .Where(r => r.Id == fileId && r.CurrentVersion)
                .ExecuteUpdateAsync(f => f.SetProperty(p => p.CurrentVersion, false));

    public static readonly Func<FilesDbContext, int, IAsyncEnumerable<DbFolderTree>> DbFolderTreesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int folderId) =>
                ctx.Tree
                    .Where(r => r.FolderId == folderId)
                    .OrderByDescending(r => r.Level)
                    .AsQueryable());

    public static readonly Func<FilesDbContext, IEnumerable<int>, DateTime, Guid, int, Task<int>> UpdateFoldersAsync =
        (FilesDbContext ctx, IEnumerable<int> parentFoldersIds, DateTime modifiedOn, Guid modifiedBy, int tenantId) =>
            ctx.Folders
                .Where(r => parentFoldersIds.Contains(r.Id) && r.TenantId == tenantId)
                .ExecuteUpdateAsync(f => f
                    .SetProperty(p => p.ModifiedOn, modifiedOn)
                    .SetProperty(p => p.ModifiedBy, modifiedBy));

    public static readonly Func<FilesDbContext, int, int, int, Task<DbFile>> DbFileByVersionAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int id, int version) =>
                ctx.Files
                    .FirstOrDefault(r => r.Id == id
                                         && r.Version == version
                                         && r.TenantId == tenantId));

    public static readonly Func<FilesDbContext, int, IAsyncEnumerable<DbFolderTree>> DbFolderTeesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int parentId) =>
                ctx.Tree
                    .Where(r => r.FolderId == parentId)
                    .OrderByDescending(r => r.Level)
                    .AsQueryable());

    public static readonly Func<FilesDbContext, int, int, int, Task<int>> DeleteDbFilesByVersionAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int fileId, int version) =>
                ctx.Files
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.Id == fileId && r.Version == version)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, int, int, Task<int>> UpdateDbFilesByVersionAsync =
        (FilesDbContext ctx, int tenantId, int fileId, int version) =>
            ctx.Files
                .Where(r => r.TenantId == tenantId)
                .Where(r => r.Id == fileId && r.Version == version)
                .ExecuteUpdateAsync(q => q.SetProperty(p => p.CurrentVersion, true));

    public static readonly Func<FilesDbContext, int, int, IAsyncEnumerable<int>> ParentIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int fileId) =>
                ctx.Files
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.Id == fileId)
                    .Select(a => a.ParentId)
                    .Distinct());

    public static readonly Func<FilesDbContext, int, string, Task<int>> DeleteTagLinksAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, string fileId) =>
                ctx.TagLink
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.EntryId == fileId && r.EntryType == FileEntryType.File)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, string, FileEntryType, TagType, string, Task<int>> DeleteTagLinksByTypeAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, string entryId, FileEntryType entryType, TagType type, string name) =>
                ctx.Tag
                    .Where(t => t.TenantId == tenantId)
                    .Where(t => t.Type == type)
                    .Where(r => string.IsNullOrEmpty(name) || r.Name == name)
                    .Join(ctx.TagLink, t => t.Id, l => l.TagId, (t, l) => l)
                    .Where(l => l.EntryId == entryId)
                    .Where(l => l.EntryType == entryType)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, IAsyncEnumerable<int>> PdfTenantFileIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId) =>
                ctx.Files
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.Category == (int)FilterType.None)
                    .Where(r => r.Title.EndsWith(".pdf"))
                    .Select(r => r.Id));

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IAsyncEnumerable<DbFile>> DbFilesByIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> fileIds) =>
                ctx.Files
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => fileIds.Contains(r.Id)));

    public static readonly Func<FilesDbContext, int, IEnumerable<string>, Task<int>> DeleteTagLinksByFileIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<string> fileIds) =>
                ctx.TagLink
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => fileIds.Contains(r.EntryId) && r.EntryType == FileEntryType.File)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, Task<int>> DeleteSecurityByFileIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> fileIds) =>
                ctx.Security
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => fileIds.Contains(r.InternalEntryId))
                    .Where(r => r.EntryType == FileEntryType.File)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IAsyncEnumerable<int>> VectorizedFileIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> fileIds) =>
                ctx.FileVectorization
                    .Where(r => r.TenantId == tenantId && fileIds.Contains(r.FileId))
                    .Select(r => r.FileId));

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, DateTime, Task<int>> MarkVectorizationDeletedByFileIdsAsync =
        (FilesDbContext ctx, int tenantId, IEnumerable<int> fileIds, DateTime deletedOn) =>
            ctx.FileVectorization
                .Where(r => r.TenantId == tenantId && fileIds.Contains(r.FileId))
                .ExecuteUpdateAsync(f => f.SetProperty(x => x.DeletedOn, deletedOn));

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, Task<int>> DeleteOrderByFileIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> fileIds) =>
                ctx.FileOrder
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => fileIds.Contains(r.EntryId) && r.EntryType == FileEntryType.File)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, IEnumerable<int>, IAsyncEnumerable<int>> AuditEventsIdsByFileIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, IEnumerable<int> fileIds) =>
                ctx.FilesAuditReference
                    .Where(r => fileIds.Contains(r.EntryId))
                    .Where(r => r.EntryType == (byte)FileEntryType.File)
                    .Select(r => r.AuditEventId));

    public static readonly Func<FilesDbContext, IEnumerable<int>, Task<int>> DeleteAuditReferencesByFileIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, IEnumerable<int> fileIds) =>
                ctx.FilesAuditReference
                    .Where(r => fileIds.Contains(r.EntryId))
                    .Where(r => r.EntryType == (byte)FileEntryType.File)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, Task<int>> DeleteFileKeysByFileIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> fileIds) =>
                ctx.DbFileKeys
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => fileIds.Contains(r.FileId))
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, Task<int>> DeleteDbFilesByIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> fileIds) =>
                ctx.Files
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => fileIds.Contains(r.Id))
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, IEnumerable<string>, Task<int>> DeleteFilesPropertiesByIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<string> entryIds) =>
                ctx.FilesProperties
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => entryIds.Contains(r.EntryId))
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, IEnumerable<string>, Task<int>> DeleteFileLinksByIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<string> fileIds) =>
                ctx.FilesLink
                    .Where(r => r.TenantId == tenantId && (fileIds.Contains(r.SourceId) || fileIds.Contains(r.LinkedId)))
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, Task<int>> DeleteFormRoleMappingsByFileIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> formIds) =>
                ctx.FilesFormRoleMapping
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => formIds.Contains(r.FormId))
                    .ExecuteDelete());

    // the parent guard keeps files moved concurrently (their parent no longer matches the
    // caller's snapshot) untouched — such files need the full per-file move handling
    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IEnumerable<int>, int, Task<int>> UpdateFilesFolderIdAsync =
        (FilesDbContext ctx, int tenantId, IEnumerable<int> fileIds, IEnumerable<int> fromParentIds, int parentId) =>
            ctx.Files
                .Where(r => r.TenantId == tenantId)
                .Where(r => fileIds.Contains(r.Id) && fromParentIds.Contains(r.ParentId))
                .ExecuteUpdateAsync(f => f.SetProperty(p => p.ParentId, parentId));

    public static readonly Func<FilesDbContext, int, int, IEnumerable<string>, IAsyncEnumerable<string>> ConflictTitlesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int parentId, IEnumerable<string> titles) =>
                ctx.Files
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.ParentId == parentId && r.CurrentVersion && titles.Contains(r.Title))
                    .Select(r => r.Title));

    public static readonly Func<FilesDbContext, int, string, int, int, Task<bool>> DbFilesAnyAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, string title, int category, int folderId) =>
                ctx.Files
                    .Any(r => r.Title == title &&
                              r.ParentId == folderId &&
                              (category == 0 || r.Category == category) &&
                              r.CurrentVersion &&
                              r.TenantId == tenantId));

    public static readonly Func<FilesDbContext, int, int, Task<DbFile>> DbFileAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int fileId) =>
                ctx.Files.FirstOrDefault(r => r.TenantId == tenantId && r.Id == fileId && r.CurrentVersion));

    public static readonly Func<FilesDbContext, int, int, int, string, Task<int>> UpdateDbFilesCommentAsync =
        (FilesDbContext ctx, int tenantId, int fileId, int fileVersion, string comment) =>
            ctx.Files
                .Where(r => r.TenantId == tenantId)
                .Where(r => r.Id == fileId)
                .Where(r => r.Version == fileVersion)
                .ExecuteUpdateAsync(f => f.SetProperty(p => p.Comment, comment));

    public static readonly Func<FilesDbContext, int, int, int, Task<int>> UpdateDbFilesVersionGroupAsync =
        (FilesDbContext ctx, int tenantId, int fileId, int fileVersion) =>
            ctx.Files
                .Where(r => r.TenantId == tenantId)
                .Where(r => r.Id == fileId)
                .Where(r => r.Version > fileVersion)
                .ExecuteUpdateAsync(f => f.SetProperty(p => p.VersionGroup, p => p.VersionGroup + 1));

    public static readonly Func<FilesDbContext, int, int, int, Task<int>> VersionGroupAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int fileId, int fileVersion) =>
                ctx.Files

                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.Id == fileId)
                    .Where(r => r.Version == fileVersion)
                    .Select(r => r.VersionGroup)
                    .FirstOrDefault());

    public static readonly Func<FilesDbContext, int, int, int, int, Task<int>> UpdateVersionGroupAsync =
        (FilesDbContext ctx, int tenantId, int fileId, int fileVersion, int versionGroup) =>
            ctx.Files
                .Where(r => r.TenantId == tenantId)
                .Where(r => r.Id == fileId)
                .Where(r => r.Version > fileVersion)
                .Where(r => r.VersionGroup > versionGroup)
                .ExecuteUpdateAsync(f => f.SetProperty(p => p.VersionGroup, p => p.VersionGroup - 1));

    public static readonly Func<FilesDbContext, int, Guid, Guid, Task<int>> ReassignFilesByCreateByAsync =
        (FilesDbContext ctx, int tenantId, Guid oldOwnerId, Guid newOwnerId) =>
            ctx.Files
                .Where(r => r.TenantId == tenantId)
                .Where(r => r.CreateBy == oldOwnerId)
                .ExecuteUpdateAsync(p => p.SetProperty(f => f.CreateBy, newOwnerId));

    public static readonly Func<FilesDbContext, int, Guid, IEnumerable<int>, Task<int>> ReassignFilesAsync =
        (FilesDbContext ctx, int tenantId, Guid newOwnerId, IEnumerable<int> fileIds) =>
            ctx.Files
                .Where(r => r.TenantId == tenantId)
                .Where(r => fileIds.Contains(r.Id))
                .ExecuteUpdateAsync(p => p.SetProperty(f => f.CreateBy, newOwnerId));

    public static readonly Func<FilesDbContext, int, Guid, Guid, IEnumerable<int>, Task<int>> ReassignFilesPartiallyAsync =
        (FilesDbContext ctx, int tenantId, Guid oldOwnerId, Guid newOwnerId, IEnumerable<int> exceptFolderIds) =>
            ctx.Files
                .Where(f => f.TenantId == tenantId)
                .Where(f => f.CreateBy == oldOwnerId)
                .Where(f => ctx.Tree.FirstOrDefault(t => t.FolderId == f.ParentId && exceptFolderIds.Contains(t.ParentId)) == null)
                .ExecuteUpdateAsync(p => p.SetProperty(f => f.CreateBy, newOwnerId));

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, Guid, Task<int>> ReassignSpecificFilesAsync =
        (FilesDbContext ctx, int tenantId, IEnumerable<int> filesIds, Guid newOwnerId) =>
            ctx.Files
                .Where(r => r.TenantId == tenantId && filesIds.Contains(r.Id))
                .ExecuteUpdateAsync(p => p.SetProperty(f => f.CreateBy, newOwnerId));

    public static readonly Func<FilesDbContext, int, Guid, IEnumerable<FolderType>, IEnumerable<int>, IAsyncEnumerable<FileReassignInfo>> GetRoomsFilesReassignInfoAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid ownerId, IEnumerable<FolderType> roomTypes, IEnumerable<int> exceptFolderIds) =>
                ctx.Files.Where(f =>
                        f.TenantId == tenantId &&
                        f.CurrentVersion &&
                        f.CreateBy == ownerId &&
                        ctx.Tree.FirstOrDefault(t => t.FolderId == f.ParentId && exceptFolderIds.Contains(t.ParentId)) == null)
                    .Select(f => new FileReassignInfo
                    {
                        FileId = f.Id,
                        RoomOwnerId = ctx.Folders.FirstOrDefault(f1 =>
                            f1.TenantId == tenantId &&
                            f1.Id == ctx.Tree
                                .Where(t => t.FolderId == f.ParentId)
                                .OrderByDescending(t => t.Level)
                                .Skip(1)
                                .Select(t => t.ParentId)
                                .FirstOrDefault() &&
                            roomTypes.Contains(f1.FolderType)).CreateBy
                    }));

    public static readonly Func<FilesDbContext, int, string, IAsyncEnumerable<DbFileQuery>> DbFileQueriesByTextAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, string text) =>
                ctx.Files
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.CurrentVersion)
                    .Where(r => r.Title.ToLower().Contains(text))

                    .Select(r => new DbFileQuery
                    {
                        File = r,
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
                    }));

    public static readonly Func<FilesDbContext, int, int, int, string, Task<int>> UpdateChangesAsync =
        (FilesDbContext ctx, int tenantId, int fileId, int version, string changes) =>
            ctx.Files
                .Where(r => r.TenantId == tenantId)
                .Where(r => r.Id == fileId)
                .Where(r => r.Version == version)
                .ExecuteUpdateAsync(f => f.SetProperty(p => p.Changes, changes));

    public static readonly Func<FilesDbContext, int, int, int, IAsyncEnumerable<DbFile>> DbFilesByVersionAndWithoutForcesaveAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int fileId, int version) =>
                ctx.Files
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.Id == fileId)
                    .Where(r => r.Forcesave == ForcesaveType.None)
                    .Where(r => version <= 0 || r.Version == version)
                    .OrderBy(r => r.Version)
                    .AsQueryable());

    public static readonly Func<FilesDbContext, int, int, int, Task<bool>> DbFileAnyAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int fileId, int version) =>
                ctx.Files
                    .Where(r => r.TenantId == tenantId)
                    .Any(r => r.Id == fileId &&
                              r.Version == version &&
                              r.Changes != null));

    public static readonly Func<FilesDbContext, int, DateTime, DateTime, IAsyncEnumerable<DbFileQueryWithSecurity>> DbFileQueryWithSecurityByPeriodAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, DateTime from, DateTime to) =>
                ctx.Files
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.CurrentVersion)
                    .Where(r => r.ModifiedOn >= from && r.ModifiedOn <= to)
                    .Select(r => new DbFileQuery
                    {
                        File = r,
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
                    })
                    .Select(r => new DbFileQueryWithSecurity { DbFileQuery = r, Security = null }));

    public static readonly Func<FilesDbContext, int, IAsyncEnumerable<DbFileQueryWithSecurity>> DbFileQueryWithSecurityAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId) =>
                ctx.Files
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.CurrentVersion)
                    .Select(r => new DbFileQuery
                    {
                        File = r,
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
                    })
                    .Join(ctx.Security.DefaultIfEmpty(), r => r.File.Id, s => s.InternalEntryId, (f, s) => new DbFileQueryWithSecurity { DbFileQuery = f, Security = s })
                    .Where(r => r.Security.TenantId == tenantId)
                    .Where(r => r.Security.EntryType == FileEntryType.File)
                    .Where(r => r.Security.Share == FileShare.Restrict));

    public static readonly Func<FilesDbContext, DateTime, IAsyncEnumerable<int>> TenantIdsByFilesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, DateTime fromTime) =>
                ctx.Files
                    .Where(r => r.ModifiedOn > fromTime)
                    .Select(r => r.TenantId)
                    .Distinct());

    public static readonly Func<FilesDbContext, DateTime, IAsyncEnumerable<int>> TenantIdsBySecurityAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, DateTime fromTime) =>
                ctx.Security
                    .Where(r => r.TimeStamp > fromTime)
                    .Select(r => r.TenantId)
                    .Distinct());

    public static readonly Func<FilesDbContext, int, int, int, Thumbnail, Task<int>> UpdateThumbnailStatusAsync =
        (FilesDbContext ctx, int tenantId, int fileId, int version, Thumbnail status) =>
            ctx.Files
                .Where(r => r.Id == fileId && r.Version == version && r.TenantId == tenantId)
                .ExecuteUpdateAsync(f => f.SetProperty(p => p.ThumbnailStatus, status));

    public static readonly Func<FilesDbContext, int, string, Task<string>> DataAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, string entryId) =>
                ctx.FilesProperties
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.EntryId == entryId)
                    .Select(r => r.Data)
                    .FirstOrDefault());

    public static readonly Func<FilesDbContext, int, IEnumerable<string>, IAsyncEnumerable<DbFilesProperties>> FilesPropertiesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<string> filesIds) =>
                ctx.FilesProperties
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => filesIds.Contains(r.EntryId)));

    public static readonly Func<FilesDbContext, int, string, Task<int>> DeleteFilesPropertiesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, string entryId) =>
                ctx.FilesProperties
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.EntryId == entryId)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, int, Task<int>> DeleteFormRoleMappingsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int formId) =>
                ctx.FilesFormRoleMapping
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.FormId == formId)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, int, Guid, IAsyncEnumerable<FormRole>> DbFormUserRolesQueryAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int formId, Guid userId) =>
                ctx.FilesFormRoleMapping
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.FormId == formId)
                    .Where(r => r.UserId == userId)
                    .OrderBy(r => r.Sequence)
                    .Select(r => new FormRole
                    {
                        UserId = r.UserId,
                        RoomId = r.RoomId,
                        RoleName = r.RoleName,
                        RoleColor = r.RoleColor,
                        Sequence = r.Sequence,
                        Submitted = r.Submitted,
                        OpenedAt = r.OpenedAt,
                        SubmissionDate = r.SubmissionDate
                    })
            );
    public static readonly Func<FilesDbContext, int, int, Guid, IAsyncEnumerable<FormRole>> DbUserFormRolesInRoomQueryAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, Guid userId) =>
                ctx.FilesFormRoleMapping
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.RoomId == roomId)
                    .Where(r => r.UserId == userId)
                    .OrderBy(r => r.Sequence)
                    .Select(r => new FormRole
                    {
                        UserId = r.UserId,
                        RoomId = r.RoomId,
                        RoleName = r.RoleName,
                        RoleColor = r.RoleColor,
                        Sequence = r.Sequence,
                        Submitted = r.Submitted,
                        OpenedAt = r.OpenedAt,
                        SubmissionDate = r.SubmissionDate
                    })
            );

    public static readonly Func<FilesDbContext, int, int, Task<bool>> DbFormRoleExistsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int formId) =>
                ctx.FilesFormRoleMapping
                    .Any(r => r.TenantId == tenantId && r.FormId == formId));

    public static readonly Func<FilesDbContext, int, int, Task<int>> DbFormRoleCurrentStepAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int formId) =>
                ctx.FilesFormRoleMapping
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.FormId == formId)
                    .Where(r => r.Submitted == false)
                    .OrderBy(r => r.Sequence)
                    .Select(r => r.Sequence)
                    .FirstOrDefault());

    public static readonly Func<FilesDbContext, int, int, IAsyncEnumerable<FormRole>> DbFormRolesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int formId) =>
                ctx.FilesFormRoleMapping
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.FormId == formId)
                    .OrderBy(r => r.Sequence)
                    .Select(r => new FormRole
                    {
                        UserId = r.UserId,
                        RoomId = r.RoomId,
                        RoleName = r.RoleName,
                        RoleColor = r.RoleColor,
                        Sequence = r.Sequence,
                        Submitted = r.Submitted,
                        OpenedAt = r.OpenedAt,
                        SubmissionDate = r.SubmissionDate
                    }));
    public static readonly Func<FilesDbContext, int, int, IAsyncEnumerable<DbFilesFormRoleMapping>> DbFilesFormRoleMappingForDeleteAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int formId) =>
                ctx.FilesFormRoleMapping
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.FormId == formId));

    public static readonly Func<FilesDbContext, int, int, int, int, ForcesaveType, Task<int>> UpdateDbFilesCategoryForcesaveAsync =
        (FilesDbContext ctx, int tenantId, int fileId, int fileVersion, int category, ForcesaveType forcesave) =>
            ctx.Files
                .Where(r => r.TenantId == tenantId)
                .Where(r => r.Id == fileId)
                .Where(r => r.Version == fileVersion)
                .ExecuteUpdateAsync(f => f
                    .SetProperty(p => p.Category, category)
                    .SetProperty(p => p.Forcesave, forcesave));

    public static readonly Func<FilesDbContext, int, int, VectorizationStatus, DateTime, Task<int>> UpdateVectorizationStatusAsync =
        (FilesDbContext ctx, int tenantId, int fileId, VectorizationStatus status, DateTime date) =>
            ctx.FileVectorization
                .Where(r => r.TenantId == tenantId)
                .Where(r => r.FileId == fileId)
                .ExecuteUpdateAsync(f => f
                    .SetProperty(x => x.Status, status)
                    .SetProperty(x => x.UpdatedOn, date));

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, VectorizationStatus, DateTime, Task<int>> UpdateVectorizationStatusesAsync =
        (FilesDbContext ctx, int tenantId, IEnumerable<int> filesIds, VectorizationStatus status, DateTime date) =>
            ctx.FileVectorization
                .Where(r => r.TenantId == tenantId && filesIds.Contains(r.FileId))
                .ExecuteUpdateAsync(f => f
                    .SetProperty(x => x.Status, status)
                    .SetProperty(x => x.UpdatedOn, date));

    public static readonly Func<FilesDbContext, int, int, DateTime, Task<int>> MarkVectorizationDeletedAsync =
        (FilesDbContext ctx, int tenantId, int fileId, DateTime deletedOn) =>
            ctx.FileVectorization
                .Where(r => r.TenantId == tenantId && r.FileId == fileId)
                .ExecuteUpdateAsync(f => f.SetProperty(x => x.DeletedOn, deletedOn));

    public static readonly Func<FilesDbContext, int, int, Task<bool>> IsVectorizationDeletedAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int fileId) =>
                ctx.FileVectorization
                    .Any(r => r.TenantId == tenantId && r.FileId == fileId && r.DeletedOn != null));

    public static readonly Func<FilesDbContext, int, int, Task<int>> DeleteVectorizationIfDeletedAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int fileId) =>
                ctx.FileVectorization
                    .Where(r => r.TenantId == tenantId && r.FileId == fileId && r.DeletedOn != null)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, DateTime, int, IAsyncEnumerable<DbFileVectorization>> GetDeletedVectorizationsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, DateTime cutoffDate, int take) =>
                ctx.FileVectorization
                    .Where(r => r.DeletedOn != null && r.DeletedOn <= cutoffDate)
                    .OrderBy(r => r.DeletedOn)
                    .Take(take));

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, DateTime, Task<int>> UpdateVectorizationsDeletedOnAsync =
        (FilesDbContext ctx, int tenantId, IEnumerable<int> fileIds, DateTime deletedOn) =>
            ctx.FileVectorization
                .Where(r => r.TenantId == tenantId && fileIds.Contains(r.FileId))
                .ExecuteUpdateAsync(f => f.SetProperty(x => x.DeletedOn, deletedOn));

    // The cut-off is a parameter rather than a date difference in SQL (EF.Functions.DateDiffMinute is a MySQL function
    // that Npgsql cannot translate), which keeps the query the same on both databases.
    public static readonly Func<FilesDbContext, DateTime, IAsyncEnumerable<DbFile>> FrozenThumbnailFilesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, DateTime modifiedBefore) =>
                ctx.Files
                    .Join(ctx.Tenants, f => f.TenantId, t => t.Id, (file, tenant) => new { file, tenant })
                    .Where(r => r.tenant.Status == TenantStatus.Active)
                    .Where(r => r.file.CurrentVersion && r.file.ThumbnailStatus == Thumbnail.Creating && r.file.ModifiedOn <= modifiedBefore)
                    .Select(r => r.file));
}
