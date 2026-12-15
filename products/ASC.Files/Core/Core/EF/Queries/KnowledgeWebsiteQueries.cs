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
    // Not precompiled on purpose: the ORDER BY is chosen per call (address, creator or creation time, in either
    // direction), and a compiled query has one fixed ORDER BY.
    public IAsyncEnumerable<DbFilesKnowledgeWebsite> KnowledgeWebsitesAsync(int tenantId, int roomId, string lowerText, Guid? createBy, bool excludeCreator,
        OrderBy orderBy, int offset, int count)
    {
        var query = KnowledgeWebsites.Where(r => r.TenantId == tenantId && r.RoomId == roomId);

        if (lowerText != null)
        {
            query = query.Where(r => r.Url.ToLower().Contains(lowerText));
        }

        if (createBy != null)
        {
            query = excludeCreator
                ? query.Where(r => r.CreateBy != createBy)
                : query.Where(r => r.CreateBy == createBy);
        }

        var ordered = (orderBy.SortedBy, orderBy.IsAsc) switch
        {
            (SortedByType.AZ, true) => query.OrderBy(r => r.Url).ThenBy(r => r.Id),
            (SortedByType.AZ, false) => query.OrderByDescending(r => r.Url).ThenByDescending(r => r.Id),
            (SortedByType.Author, true) => query.OrderBy(r => r.CreateBy).ThenBy(r => r.Id),
            (SortedByType.Author, false) => query.OrderByDescending(r => r.CreateBy).ThenByDescending(r => r.Id),
            (_, true) => query.OrderBy(r => r.CreateOn).ThenBy(r => r.Id),
            (_, false) => query.OrderByDescending(r => r.CreateOn).ThenByDescending(r => r.Id)
        };

        var page = ordered.Skip(offset);
        if (count > 0)
        {
            page = page.Take(count);
        }

        return page.AsAsyncEnumerable();
    }

    [PreCompileQuery]
    public Task<int> KnowledgeWebsitesTotalAsync(int tenantId, int roomId, string lowerText, Guid? createBy, bool excludeCreator)
    {
        return KnowledgeWebsiteQueries.KnowledgeWebsitesTotalAsync(this, tenantId, roomId, lowerText, createBy, excludeCreator);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<KnowledgeWebsitesCount> KnowledgeWebsitesCountsAsync(int tenantId, IEnumerable<int> roomIds)
    {
        return KnowledgeWebsiteQueries.KnowledgeWebsitesCountsAsync(this, tenantId, roomIds);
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
}

public class KnowledgeWebsitesCount
{
    public int RoomId { get; init; }
    public int Count { get; init; }
}

static file class KnowledgeWebsiteQueries
{
    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IAsyncEnumerable<KnowledgeWebsitesCount>> KnowledgeWebsitesCountsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> roomIds) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && roomIds.Contains(r.RoomId))
                    .GroupBy(r => r.RoomId)
                    .Select(g => new KnowledgeWebsitesCount { RoomId = g.Key, Count = g.Count() }));

    public static readonly Func<FilesDbContext, int, int, string, Guid?, bool, Task<int>> KnowledgeWebsitesTotalAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, string lowerText, Guid? createBy, bool excludeCreator) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && r.RoomId == roomId)
                    .Where(r => lowerText == null || r.Url.ToLower().Contains(lowerText))
                    .Count(r => createBy == null || (!excludeCreator && r.CreateBy == createBy) || (excludeCreator && r.CreateBy != createBy)));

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
}
