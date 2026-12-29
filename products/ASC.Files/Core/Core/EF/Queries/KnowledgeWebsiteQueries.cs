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
    public IAsyncEnumerable<DbFilesKnowledgeWebsite> KnowledgeWebsitesAsync(int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators,
        OrderBy orderBy, int offset, int count)
    {
        return (orderBy.SortedBy, orderBy.IsAsc) switch
        {
            (SortedByType.AZ, true) => KnowledgeWebsitesByTitleAsync(tenantId, roomId, lowerText, byCreators, creators, excludeCreators, offset, count),
            (SortedByType.AZ, false) => KnowledgeWebsitesByTitleDescAsync(tenantId, roomId, lowerText, byCreators, creators, excludeCreators, offset, count),
            (SortedByType.Author, true) => KnowledgeWebsitesByCreatorAsync(tenantId, roomId, lowerText, byCreators, creators, excludeCreators, offset, count),
            (SortedByType.Author, false) => KnowledgeWebsitesByCreatorDescAsync(tenantId, roomId, lowerText, byCreators, creators, excludeCreators, offset, count),
            (_, true) => KnowledgeWebsitesByCreatedAsync(tenantId, roomId, lowerText, byCreators, creators, excludeCreators, offset, count),
            (_, false) => KnowledgeWebsitesByCreatedDescAsync(tenantId, roomId, lowerText, byCreators, creators, excludeCreators, offset, count)
        };
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesKnowledgeWebsite> KnowledgeWebsitesByTitleAsync(int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators,
        int offset, int count)
    {
        return KnowledgeWebsiteQueries.KnowledgeWebsitesByTitleAsync(this, tenantId, roomId, lowerText, byCreators, creators, excludeCreators, offset, count);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesKnowledgeWebsite> KnowledgeWebsitesByTitleDescAsync(int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators,
        int offset, int count)
    {
        return KnowledgeWebsiteQueries.KnowledgeWebsitesByTitleDescAsync(this, tenantId, roomId, lowerText, byCreators, creators, excludeCreators, offset, count);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesKnowledgeWebsite> KnowledgeWebsitesByCreatorAsync(int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators,
        int offset, int count)
    {
        return KnowledgeWebsiteQueries.KnowledgeWebsitesByCreatorAsync(this, tenantId, roomId, lowerText, byCreators, creators, excludeCreators, offset, count);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesKnowledgeWebsite> KnowledgeWebsitesByCreatorDescAsync(int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators,
        int offset, int count)
    {
        return KnowledgeWebsiteQueries.KnowledgeWebsitesByCreatorDescAsync(this, tenantId, roomId, lowerText, byCreators, creators, excludeCreators, offset, count);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesKnowledgeWebsite> KnowledgeWebsitesByCreatedAsync(int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators,
        int offset, int count)
    {
        return KnowledgeWebsiteQueries.KnowledgeWebsitesByCreatedAsync(this, tenantId, roomId, lowerText, byCreators, creators, excludeCreators, offset, count);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesKnowledgeWebsite> KnowledgeWebsitesByCreatedDescAsync(int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators,
        int offset, int count)
    {
        return KnowledgeWebsiteQueries.KnowledgeWebsitesByCreatedDescAsync(this, tenantId, roomId, lowerText, byCreators, creators, excludeCreators, offset, count);
    }

    [PreCompileQuery]
    public Task<int> KnowledgeWebsitesTotalAsync(int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators)
    {
        return KnowledgeWebsiteQueries.KnowledgeWebsitesTotalAsync(this, tenantId, roomId, lowerText, byCreators, creators, excludeCreators);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<AiRoomVectorizationStatus> KnowledgeWebsitesVectorizationStatusesAsync(int tenantId, IEnumerable<int> roomIds)
    {
        return KnowledgeWebsiteQueries.KnowledgeWebsitesVectorizationStatusesAsync(this, tenantId, roomIds);
    }

    [PreCompileQuery]
    public Task<DbFilesKnowledgeWebsite> KnowledgeWebsiteAsync(int tenantId, int roomId, int id)
    {
        return KnowledgeWebsiteQueries.KnowledgeWebsiteAsync(this, tenantId, roomId, id);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesKnowledgeWebsite> KnowledgeWebsitesByIdsAsync(int tenantId, int roomId, IEnumerable<int> ids)
    {
        return KnowledgeWebsiteQueries.KnowledgeWebsitesByIdsAsync(this, tenantId, roomId, ids);
    }

    [PreCompileQuery]
    public Task<int> MarkKnowledgeWebsiteDeletedAsync(int tenantId, int roomId, int id)
    {
        return KnowledgeWebsiteQueries.MarkKnowledgeWebsiteDeletedAsync(this, tenantId, roomId, id, DateTime.UtcNow);
    }

    [PreCompileQuery]
    public Task<int> MarkKnowledgeWebsitesDeletedByRoomsAsync(int tenantId, IEnumerable<int> roomIds)
    {
        return KnowledgeWebsiteQueries.MarkKnowledgeWebsitesDeletedByRoomsAsync(this, tenantId, roomIds, DateTime.UtcNow);
    }

    [PreCompileQuery]
    public Task<int> RemoveDeletedKnowledgeWebsiteAsync(int tenantId, int id)
    {
        return KnowledgeWebsiteQueries.RemoveDeletedKnowledgeWebsiteAsync(this, tenantId, id);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> DeletedKnowledgeWebsiteIdsByRoomsAsync(int tenantId, IEnumerable<int> roomIds)
    {
        return KnowledgeWebsiteQueries.DeletedKnowledgeWebsiteIdsByRoomsAsync(this, tenantId, roomIds);
    }

    [PreCompileQuery]
    public Task<bool> IsKnowledgeWebsiteDeletedAsync(int tenantId, int id)
    {
        return KnowledgeWebsiteQueries.IsKnowledgeWebsiteDeletedAsync(this, tenantId, id);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesKnowledgeWebsite> DeletedKnowledgeWebsitesAsync(DateTime cutoffDate, int take)
    {
        return KnowledgeWebsiteQueries.DeletedKnowledgeWebsitesAsync(this, cutoffDate, take);
    }

    [PreCompileQuery]
    public Task<int> UpdateKnowledgeWebsitesDeletedOnAsync(int tenantId, IEnumerable<int> ids, DateTime deletedOn)
    {
        return KnowledgeWebsiteQueries.UpdateKnowledgeWebsitesDeletedOnAsync(this, tenantId, ids, deletedOn);
    }

    [PreCompileQuery]
    public Task<int> UpdateKnowledgeWebsiteVectorizationStatusAsync(int tenantId, int roomId, int id, VectorizationStatus status)
    {
        return KnowledgeWebsiteQueries.UpdateKnowledgeWebsiteVectorizationStatusAsync(this, tenantId, roomId, id, status);
    }

    [PreCompileQuery]
    public Task<int> CompleteKnowledgeWebsiteVectorizationAsync(int tenantId, int roomId, int id, string title)
    {
        return KnowledgeWebsiteQueries.CompleteKnowledgeWebsiteVectorizationAsync(this, tenantId, roomId, id, title);
    }

    [PreCompileQuery]
    public Task<int> LockKnowledgeWebsitesAsync(int tenantId, IEnumerable<int> ids)
    {
        return KnowledgeWebsiteQueries.LockKnowledgeWebsitesAsync(this, tenantId, ids);
    }

    public Task<int> RequeueKnowledgeWebsitesAsync(int tenantId, int roomId, IEnumerable<int> ids)
    {
        return KnowledgeWebsiteQueries.RequeueKnowledgeWebsitesAsync(this, tenantId, roomId, ids);
    }

    [PreCompileQuery]
    public Task<int> ReassignKnowledgeWebsitesAsync(int tenantId, Guid oldOwnerId, Guid newOwnerId)
    {
        return KnowledgeWebsiteQueries.ReassignKnowledgeWebsitesAsync(this, tenantId, oldOwnerId, newOwnerId);
    }

    [PreCompileQuery]
    public Task<int> ReassignKnowledgeWebsitesToRoomOwnersAsync(int tenantId, Guid oldOwnerId)
    {
        return KnowledgeWebsiteQueries.ReassignKnowledgeWebsitesToRoomOwnersAsync(this, tenantId, oldOwnerId);
    }
}

static file class KnowledgeWebsiteQueries
{
    public static readonly Func<FilesDbContext, int, int, string, bool, IEnumerable<Guid>, bool, int, int, IAsyncEnumerable<DbFilesKnowledgeWebsite>> KnowledgeWebsitesByTitleAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators, int offset, int count) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && r.RoomId == roomId && r.DeletedOn == null)
                    .Where(r => lowerText == null || r.Url.ToLower().Contains(lowerText) || r.Title.ToLower().Contains(lowerText))
                    .Where(r => !byCreators || (!excludeCreators && creators.Contains(r.CreateBy)) || (excludeCreators && !creators.Contains(r.CreateBy)))
                    .OrderBy(r => r.SortTitle)
                    .ThenBy(r => r.Id)
                    .Skip(offset)
                    .Take(count));

    public static readonly Func<FilesDbContext, int, int, string, bool, IEnumerable<Guid>, bool, int, int, IAsyncEnumerable<DbFilesKnowledgeWebsite>> KnowledgeWebsitesByTitleDescAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators, int offset, int count) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && r.RoomId == roomId && r.DeletedOn == null)
                    .Where(r => lowerText == null || r.Url.ToLower().Contains(lowerText) || r.Title.ToLower().Contains(lowerText))
                    .Where(r => !byCreators || (!excludeCreators && creators.Contains(r.CreateBy)) || (excludeCreators && !creators.Contains(r.CreateBy)))
                    .OrderByDescending(r => r.SortTitle)
                    .ThenByDescending(r => r.Id)
                    .Skip(offset)
                    .Take(count));

    public static readonly Func<FilesDbContext, int, int, string, bool, IEnumerable<Guid>, bool, int, int, IAsyncEnumerable<DbFilesKnowledgeWebsite>> KnowledgeWebsitesByCreatorAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators, int offset, int count) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && r.RoomId == roomId && r.DeletedOn == null)
                    .Where(r => lowerText == null || r.Url.ToLower().Contains(lowerText) || r.Title.ToLower().Contains(lowerText))
                    .Where(r => !byCreators || (!excludeCreators && creators.Contains(r.CreateBy)) || (excludeCreators && !creators.Contains(r.CreateBy)))
                    .OrderBy(r => r.CreateBy)
                    .ThenBy(r => r.Id)
                    .Skip(offset)
                    .Take(count));

    public static readonly Func<FilesDbContext, int, int, string, bool, IEnumerable<Guid>, bool, int, int, IAsyncEnumerable<DbFilesKnowledgeWebsite>> KnowledgeWebsitesByCreatorDescAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators, int offset, int count) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && r.RoomId == roomId && r.DeletedOn == null)
                    .Where(r => lowerText == null || r.Url.ToLower().Contains(lowerText) || r.Title.ToLower().Contains(lowerText))
                    .Where(r => !byCreators || (!excludeCreators && creators.Contains(r.CreateBy)) || (excludeCreators && !creators.Contains(r.CreateBy)))
                    .OrderByDescending(r => r.CreateBy)
                    .ThenByDescending(r => r.Id)
                    .Skip(offset)
                    .Take(count));

    public static readonly Func<FilesDbContext, int, int, string, bool, IEnumerable<Guid>, bool, int, int, IAsyncEnumerable<DbFilesKnowledgeWebsite>> KnowledgeWebsitesByCreatedAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators, int offset, int count) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && r.RoomId == roomId && r.DeletedOn == null)
                    .Where(r => lowerText == null || r.Url.ToLower().Contains(lowerText) || r.Title.ToLower().Contains(lowerText))
                    .Where(r => !byCreators || (!excludeCreators && creators.Contains(r.CreateBy)) || (excludeCreators && !creators.Contains(r.CreateBy)))
                    .OrderBy(r => r.CreateOn)
                    .ThenBy(r => r.Id)
                    .Skip(offset)
                    .Take(count));

    public static readonly Func<FilesDbContext, int, int, string, bool, IEnumerable<Guid>, bool, int, int, IAsyncEnumerable<DbFilesKnowledgeWebsite>> KnowledgeWebsitesByCreatedDescAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators, int offset, int count) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && r.RoomId == roomId && r.DeletedOn == null)
                    .Where(r => lowerText == null || r.Url.ToLower().Contains(lowerText) || r.Title.ToLower().Contains(lowerText))
                    .Where(r => !byCreators || (!excludeCreators && creators.Contains(r.CreateBy)) || (excludeCreators && !creators.Contains(r.CreateBy)))
                    .OrderByDescending(r => r.CreateOn)
                    .ThenByDescending(r => r.Id)
                    .Skip(offset)
                    .Take(count));

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IAsyncEnumerable<AiRoomVectorizationStatus>> KnowledgeWebsitesVectorizationStatusesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> roomIds) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && roomIds.Contains(r.RoomId) && r.DeletedOn == null)
                    .GroupBy(r => new { r.RoomId, r.VectorizationStatus })
                    .Select(g => new AiRoomVectorizationStatus { RoomId = g.Key.RoomId, Status = g.Key.VectorizationStatus, WebsitesCount = g.Count() }));

    public static readonly Func<FilesDbContext, int, int, string, bool, IEnumerable<Guid>, bool, Task<int>> KnowledgeWebsitesTotalAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && r.RoomId == roomId && r.DeletedOn == null)
                    .Where(r => lowerText == null || r.Url.ToLower().Contains(lowerText) || r.Title.ToLower().Contains(lowerText))
                    .Count(r => !byCreators || (!excludeCreators && creators.Contains(r.CreateBy)) || (excludeCreators && !creators.Contains(r.CreateBy))));

    public static readonly Func<FilesDbContext, int, int, int, Task<DbFilesKnowledgeWebsite>> KnowledgeWebsiteAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, int id) =>
                ctx.KnowledgeWebsites.FirstOrDefault(r => r.TenantId == tenantId && r.RoomId == roomId && r.Id == id && r.DeletedOn == null));

    public static readonly Func<FilesDbContext, int, int, IEnumerable<int>, IAsyncEnumerable<DbFilesKnowledgeWebsite>> KnowledgeWebsitesByIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, IEnumerable<int> ids) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && r.RoomId == roomId && ids.Contains(r.Id) && r.DeletedOn == null));

    // Not precompiled on purpose: ExecuteUpdate does not translate inside EF.CompileAsyncQuery.
    public static readonly Func<FilesDbContext, int, int, int, DateTime, Task<int>> MarkKnowledgeWebsiteDeletedAsync =
        (FilesDbContext ctx, int tenantId, int roomId, int id, DateTime deletedOn) =>
            ctx.KnowledgeWebsites
                .Where(r => r.TenantId == tenantId && r.RoomId == roomId && r.Id == id && r.DeletedOn == null)
                .ExecuteUpdateAsync(r => r.SetProperty(p => p.DeletedOn, deletedOn));

    // Not precompiled on purpose: ExecuteUpdate does not translate inside EF.CompileAsyncQuery.
    public static readonly Func<FilesDbContext, int, IEnumerable<int>, DateTime, Task<int>> MarkKnowledgeWebsitesDeletedByRoomsAsync =
        (FilesDbContext ctx, int tenantId, IEnumerable<int> roomIds, DateTime deletedOn) =>
            ctx.KnowledgeWebsites
                .Where(r => r.TenantId == tenantId && roomIds.Contains(r.RoomId) && r.DeletedOn == null)
                .ExecuteUpdateAsync(r => r.SetProperty(p => p.DeletedOn, deletedOn));

    public static readonly Func<FilesDbContext, int, int, Task<int>> RemoveDeletedKnowledgeWebsiteAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int id) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && r.Id == id && r.DeletedOn != null)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IAsyncEnumerable<int>> DeletedKnowledgeWebsiteIdsByRoomsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> roomIds) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && roomIds.Contains(r.RoomId) && r.DeletedOn != null)
                    .Select(r => r.Id));

    public static readonly Func<FilesDbContext, int, int, Task<bool>> IsKnowledgeWebsiteDeletedAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int id) =>
                ctx.KnowledgeWebsites.Any(r => r.TenantId == tenantId && r.Id == id && r.DeletedOn != null));

    public static readonly Func<FilesDbContext, DateTime, int, IAsyncEnumerable<DbFilesKnowledgeWebsite>> DeletedKnowledgeWebsitesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, DateTime cutoffDate, int take) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.DeletedOn != null && r.DeletedOn <= cutoffDate)
                    .OrderBy(r => r.DeletedOn)
                    .Take(take));

    // Not precompiled on purpose: ExecuteUpdate does not translate inside EF.CompileAsyncQuery.
    public static readonly Func<FilesDbContext, int, IEnumerable<int>, DateTime, Task<int>> UpdateKnowledgeWebsitesDeletedOnAsync =
        (FilesDbContext ctx, int tenantId, IEnumerable<int> ids, DateTime deletedOn) =>
            ctx.KnowledgeWebsites
                .Where(r => r.TenantId == tenantId && ids.Contains(r.Id) && r.DeletedOn != null)
                .ExecuteUpdateAsync(r => r.SetProperty(p => p.DeletedOn, deletedOn));

    // Not precompiled on purpose: ExecuteUpdate does not translate inside EF.CompileAsyncQuery.
    public static readonly Func<FilesDbContext, int, int, int, VectorizationStatus, Task<int>> UpdateKnowledgeWebsiteVectorizationStatusAsync =
        (FilesDbContext ctx, int tenantId, int roomId, int id, VectorizationStatus status) =>
            ctx.KnowledgeWebsites
                .Where(r => r.TenantId == tenantId && r.RoomId == roomId && r.Id == id && r.DeletedOn == null &&
                            r.VectorizationStatus == VectorizationStatus.InProgress)
                .ExecuteUpdateAsync(r => r.SetProperty(p => p.VectorizationStatus, status));

    // Not precompiled on purpose: ExecuteUpdate does not translate inside EF.CompileAsyncQuery.
    public static readonly Func<FilesDbContext, int, int, int, string, Task<int>> CompleteKnowledgeWebsiteVectorizationAsync =
        (FilesDbContext ctx, int tenantId, int roomId, int id, string title) =>
            ctx.KnowledgeWebsites
                .Where(r => r.TenantId == tenantId && r.RoomId == roomId && r.Id == id && r.DeletedOn == null &&
                            r.VectorizationStatus == VectorizationStatus.InProgress)
                .ExecuteUpdateAsync(r => r
                    .SetProperty(p => p.VectorizationStatus, VectorizationStatus.Completed)
                    .SetProperty(p => p.Title, title));

    // Not precompiled on purpose: ExecuteUpdate does not translate inside EF.CompileAsyncQuery.
    // Must run inside a transaction. Locks the rows until the transaction ends, so that what a read after it finds in them
    // is what the update that follows changes. It writes a column back unchanged: an UPDATE takes the same exclusive row
    // locks as SELECT ... FOR UPDATE on MySQL and PostgreSQL, and LINQ has no FOR UPDATE (as
    // WebhooksDbContext.LockWebhooksLogsAsync). The row count is not used. By primary key only, so that MySQL locks the
    // rows and no gap between them.
    public static readonly Func<FilesDbContext, int, IEnumerable<int>, Task<int>> LockKnowledgeWebsitesAsync =
        (FilesDbContext ctx, int tenantId, IEnumerable<int> ids) =>
            ctx.KnowledgeWebsites
                .Where(r => r.TenantId == tenantId && ids.Contains(r.Id))
                .ExecuteUpdateAsync(r => r.SetProperty(p => p.VectorizationStatus, p => p.VectorizationStatus));

    // Not precompiled on purpose: ExecuteUpdate does not translate inside EF.CompileAsyncQuery.
    public static readonly Func<FilesDbContext, int, int, IEnumerable<int>, Task<int>> RequeueKnowledgeWebsitesAsync =
        (FilesDbContext ctx, int tenantId, int roomId, IEnumerable<int> ids) =>
            ctx.KnowledgeWebsites
                .Where(r => r.TenantId == tenantId && r.RoomId == roomId && ids.Contains(r.Id) && r.DeletedOn == null)
                .ExecuteUpdateAsync(r => r.SetProperty(p => p.VectorizationStatus, VectorizationStatus.InProgress));

    // Not precompiled on purpose: ExecuteUpdate does not translate inside EF.CompileAsyncQuery.
    public static readonly Func<FilesDbContext, int, Guid, Guid, Task<int>> ReassignKnowledgeWebsitesAsync =
        (FilesDbContext ctx, int tenantId, Guid oldOwnerId, Guid newOwnerId) =>
            ctx.KnowledgeWebsites
                .Where(r => r.TenantId == tenantId && r.CreateBy == oldOwnerId && r.DeletedOn == null)
                .ExecuteUpdateAsync(r => r.SetProperty(p => p.CreateBy, newOwnerId));

    // Not precompiled on purpose: ExecuteUpdate does not translate inside EF.CompileAsyncQuery.
    public static readonly Func<FilesDbContext, int, Guid, Task<int>> ReassignKnowledgeWebsitesToRoomOwnersAsync =
        (FilesDbContext ctx, int tenantId, Guid oldOwnerId) =>
            ctx.KnowledgeWebsites
                .Where(r => r.TenantId == tenantId && r.CreateBy == oldOwnerId && r.DeletedOn == null)
                .Join(ctx.Folders,
                    website => new { website.TenantId, Id = website.RoomId },
                    room => new { room.TenantId, room.Id },
                    (website, room) => new { website, room })
                .ExecuteUpdateAsync(r => r.SetProperty(p => p.website.CreateBy, p => p.room.CreateBy));
}
