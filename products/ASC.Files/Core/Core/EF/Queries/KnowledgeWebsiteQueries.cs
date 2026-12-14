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
    public IAsyncEnumerable<DbFilesKnowledgeWebsite> KnowledgeWebsitesAsync(int tenantId, int roomId, string lowerText, Guid? createBy, bool excludeCreator,
        KnowledgeWebsiteSortColumn sortColumn, bool isAsc, int offset, int count)
    {
        return KnowledgeWebsiteQueries.KnowledgeWebsitesAsync(this, tenantId, roomId, lowerText, createBy, excludeCreator, sortColumn, isAsc, offset, count);
    }

    [PreCompileQuery]
    public Task<int> KnowledgeWebsitesTotalAsync(int tenantId, int roomId, string lowerText, Guid? createBy, bool excludeCreator)
    {
        return KnowledgeWebsiteQueries.KnowledgeWebsitesTotalAsync(this, tenantId, roomId, lowerText, createBy, excludeCreator);
    }
}

public enum KnowledgeWebsiteSortColumn
{
    Created,
    Url,
    Creator
}

static file class KnowledgeWebsiteQueries
{
    public static readonly Func<FilesDbContext, int, int, string, Guid?, bool, KnowledgeWebsiteSortColumn, bool, int, int, IAsyncEnumerable<DbFilesKnowledgeWebsite>> KnowledgeWebsitesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, string lowerText, Guid? createBy, bool excludeCreator, KnowledgeWebsiteSortColumn sortColumn, bool isAsc, int offset, int count) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && r.RoomId == roomId)
                    .Where(r => lowerText == null || r.Url.ToLower().Contains(lowerText))
                    .Where(r => createBy == null || (!excludeCreator && r.CreateBy == createBy) || (excludeCreator && r.CreateBy != createBy))
                    .OrderBy(r => sortColumn == KnowledgeWebsiteSortColumn.Url && isAsc ? r.Url : null)
                    .ThenByDescending(r => sortColumn == KnowledgeWebsiteSortColumn.Url && !isAsc ? r.Url : null)
                    .ThenBy(r => sortColumn == KnowledgeWebsiteSortColumn.Creator && isAsc ? (Guid?)r.CreateBy : null)
                    .ThenByDescending(r => sortColumn == KnowledgeWebsiteSortColumn.Creator && !isAsc ? (Guid?)r.CreateBy : null)
                    .ThenBy(r => sortColumn == KnowledgeWebsiteSortColumn.Created && isAsc ? (DateTime?)r.CreateOn : null)
                    .ThenByDescending(r => sortColumn == KnowledgeWebsiteSortColumn.Created && !isAsc ? (DateTime?)r.CreateOn : null)
                    .ThenBy(r => isAsc ? r.Id : 0)
                    .ThenByDescending(r => isAsc ? 0 : r.Id)
                    .Skip(offset)
                    .Take(count));

    public static readonly Func<FilesDbContext, int, int, string, Guid?, bool, Task<int>> KnowledgeWebsitesTotalAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, string lowerText, Guid? createBy, bool excludeCreator) =>
                ctx.KnowledgeWebsites
                    .Where(r => r.TenantId == tenantId && r.RoomId == roomId)
                    .Where(r => lowerText == null || r.Url.ToLower().Contains(lowerText))
                    .Count(r => createBy == null || (!excludeCreator && r.CreateBy == createBy) || (excludeCreator && r.CreateBy != createBy)));
}
