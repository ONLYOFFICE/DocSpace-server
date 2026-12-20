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
            (SortedByType.AZ, true) => KnowledgeWebsitesByUrlAsync(tenantId, roomId, lowerText, byCreators, creators, excludeCreators, offset, count),
            (SortedByType.AZ, false) => KnowledgeWebsitesByUrlDescAsync(tenantId, roomId, lowerText, byCreators, creators, excludeCreators, offset, count),
            (SortedByType.Author, true) => KnowledgeWebsitesByCreatorAsync(tenantId, roomId, lowerText, byCreators, creators, excludeCreators, offset, count),
            (SortedByType.Author, false) => KnowledgeWebsitesByCreatorDescAsync(tenantId, roomId, lowerText, byCreators, creators, excludeCreators, offset, count),
            (_, true) => KnowledgeWebsitesByCreatedAsync(tenantId, roomId, lowerText, byCreators, creators, excludeCreators, offset, count),
            (_, false) => KnowledgeWebsitesByCreatedDescAsync(tenantId, roomId, lowerText, byCreators, creators, excludeCreators, offset, count)
        };
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesKnowledgeWebsite> KnowledgeWebsitesByUrlAsync(int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators,
        int offset, int count)
    {
        return KnowledgeWebsiteQueries.KnowledgeWebsitesByUrlAsync(this, tenantId, roomId, lowerText, byCreators, creators, excludeCreators, offset, count);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesKnowledgeWebsite> KnowledgeWebsitesByUrlDescAsync(int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators,
        int offset, int count)
    {
        return KnowledgeWebsiteQueries.KnowledgeWebsitesByUrlDescAsync(this, tenantId, roomId, lowerText, byCreators, creators, excludeCreators, offset, count);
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
    public IAsyncEnumerable<KnowledgeWebsitesCount> KnowledgeWebsitesCountsAsync(int tenantId, IEnumerable<int> roomIds)
    {
        return KnowledgeWebsiteQueries.KnowledgeWebsitesCountsAsync(this, tenantId, roomIds);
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
    public Task<int> DeleteKnowledgeWebsiteAsync(int tenantId, int roomId, int id)
    {
        return KnowledgeWebsiteQueries.DeleteKnowledgeWebsiteAsync(this, tenantId, roomId, id);
    }

    [PreCompileQuery]
    public Task<int> DeleteKnowledgeWebsitesByRoomsAsync(int tenantId, IEnumerable<int> roomIds)
    {
        return KnowledgeWebsiteQueries.DeleteKnowledgeWebsitesByRoomsAsync(this, tenantId, roomIds);
    }

    [PreCompileQuery]
    public Task<int> UpdateKnowledgeWebsiteVectorizationStatusAsync(int tenantId, int roomId, int id, VectorizationStatus status)
    {
        return KnowledgeWebsiteQueries.UpdateKnowledgeWebsiteVectorizationStatusAsync(this, tenantId, roomId, id, status);
    }
}

public class KnowledgeWebsitesCount
{
    public int RoomId { get; init; }
    public int Count { get; init; }
}

static file class KnowledgeWebsiteQueries
{
    public static readonly Func<FilesDbContext, int, int, string, bool, IEnumerable<Guid>, bool, int, int, IAsyncEnumerable<DbFilesKnowledgeWebsite>> KnowledgeWebsitesByUrlAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators, int offset, int count) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && r.RoomId == roomId)
                    .Where(r => lowerText == null || r.Url.ToLower().Contains(lowerText))
                    .Where(r => !byCreators || (!excludeCreators && creators.Contains(r.CreateBy)) || (excludeCreators && !creators.Contains(r.CreateBy)))
                    .OrderBy(r => r.Url)
                    .ThenBy(r => r.Id)
                    .Skip(offset)
                    .Take(count));

    public static readonly Func<FilesDbContext, int, int, string, bool, IEnumerable<Guid>, bool, int, int, IAsyncEnumerable<DbFilesKnowledgeWebsite>> KnowledgeWebsitesByUrlDescAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators, int offset, int count) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && r.RoomId == roomId)
                    .Where(r => lowerText == null || r.Url.ToLower().Contains(lowerText))
                    .Where(r => !byCreators || (!excludeCreators && creators.Contains(r.CreateBy)) || (excludeCreators && !creators.Contains(r.CreateBy)))
                    .OrderByDescending(r => r.Url)
                    .ThenByDescending(r => r.Id)
                    .Skip(offset)
                    .Take(count));

    public static readonly Func<FilesDbContext, int, int, string, bool, IEnumerable<Guid>, bool, int, int, IAsyncEnumerable<DbFilesKnowledgeWebsite>> KnowledgeWebsitesByCreatorAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators, int offset, int count) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && r.RoomId == roomId)
                    .Where(r => lowerText == null || r.Url.ToLower().Contains(lowerText))
                    .Where(r => !byCreators || (!excludeCreators && creators.Contains(r.CreateBy)) || (excludeCreators && !creators.Contains(r.CreateBy)))
                    .OrderBy(r => r.CreateBy)
                    .ThenBy(r => r.Id)
                    .Skip(offset)
                    .Take(count));

    public static readonly Func<FilesDbContext, int, int, string, bool, IEnumerable<Guid>, bool, int, int, IAsyncEnumerable<DbFilesKnowledgeWebsite>> KnowledgeWebsitesByCreatorDescAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators, int offset, int count) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && r.RoomId == roomId)
                    .Where(r => lowerText == null || r.Url.ToLower().Contains(lowerText))
                    .Where(r => !byCreators || (!excludeCreators && creators.Contains(r.CreateBy)) || (excludeCreators && !creators.Contains(r.CreateBy)))
                    .OrderByDescending(r => r.CreateBy)
                    .ThenByDescending(r => r.Id)
                    .Skip(offset)
                    .Take(count));

    public static readonly Func<FilesDbContext, int, int, string, bool, IEnumerable<Guid>, bool, int, int, IAsyncEnumerable<DbFilesKnowledgeWebsite>> KnowledgeWebsitesByCreatedAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators, int offset, int count) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && r.RoomId == roomId)
                    .Where(r => lowerText == null || r.Url.ToLower().Contains(lowerText))
                    .Where(r => !byCreators || (!excludeCreators && creators.Contains(r.CreateBy)) || (excludeCreators && !creators.Contains(r.CreateBy)))
                    .OrderBy(r => r.CreateOn)
                    .ThenBy(r => r.Id)
                    .Skip(offset)
                    .Take(count));

    public static readonly Func<FilesDbContext, int, int, string, bool, IEnumerable<Guid>, bool, int, int, IAsyncEnumerable<DbFilesKnowledgeWebsite>> KnowledgeWebsitesByCreatedDescAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators, int offset, int count) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && r.RoomId == roomId)
                    .Where(r => lowerText == null || r.Url.ToLower().Contains(lowerText))
                    .Where(r => !byCreators || (!excludeCreators && creators.Contains(r.CreateBy)) || (excludeCreators && !creators.Contains(r.CreateBy)))
                    .OrderByDescending(r => r.CreateOn)
                    .ThenByDescending(r => r.Id)
                    .Skip(offset)
                    .Take(count));

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IAsyncEnumerable<KnowledgeWebsitesCount>> KnowledgeWebsitesCountsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> roomIds) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && roomIds.Contains(r.RoomId))
                    .GroupBy(r => r.RoomId)
                    .Select(g => new KnowledgeWebsitesCount { RoomId = g.Key, Count = g.Count() }));

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IAsyncEnumerable<AiRoomVectorizationStatus>> KnowledgeWebsitesVectorizationStatusesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> roomIds) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && roomIds.Contains(r.RoomId))
                    .GroupBy(r => new { r.RoomId, r.VectorizationStatus })
                    .Select(g => new AiRoomVectorizationStatus { RoomId = g.Key.RoomId, Status = g.Key.VectorizationStatus }));

    public static readonly Func<FilesDbContext, int, int, string, bool, IEnumerable<Guid>, bool, Task<int>> KnowledgeWebsitesTotalAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, string lowerText, bool byCreators, IEnumerable<Guid> creators, bool excludeCreators) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && r.RoomId == roomId)
                    .Where(r => lowerText == null || r.Url.ToLower().Contains(lowerText))
                    .Count(r => !byCreators || (!excludeCreators && creators.Contains(r.CreateBy)) || (excludeCreators && !creators.Contains(r.CreateBy))));

    public static readonly Func<FilesDbContext, int, int, int, Task<DbFilesKnowledgeWebsite>> KnowledgeWebsiteAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, int id) =>
                ctx.KnowledgeWebsites.FirstOrDefault(r => r.TenantId == tenantId && r.RoomId == roomId && r.Id == id));

    public static readonly Func<FilesDbContext, int, int, int, Task<int>> DeleteKnowledgeWebsiteAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, int id) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && r.RoomId == roomId && r.Id == id)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, Task<int>> DeleteKnowledgeWebsitesByRoomsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> roomIds) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && roomIds.Contains(r.RoomId))
                    .ExecuteDelete());

    // Not precompiled on purpose: ExecuteUpdate does not translate inside EF.CompileAsyncQuery.
    public static readonly Func<FilesDbContext, int, int, int, VectorizationStatus, Task<int>> UpdateKnowledgeWebsiteVectorizationStatusAsync =
        (FilesDbContext ctx, int tenantId, int roomId, int id, VectorizationStatus status) =>
            ctx.KnowledgeWebsites
                .Where(r => r.TenantId == tenantId && r.RoomId == roomId && r.Id == id)
                .ExecuteUpdateAsync(r => r.SetProperty(p => p.VectorizationStatus, status));
}
