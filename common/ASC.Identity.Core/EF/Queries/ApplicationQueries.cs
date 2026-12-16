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

namespace ASC.Identity.Core.EF;

public partial class IdentityDbContext
{
    [PreCompileQuery]
    public Task<OAuthApplication> ApplicationAsync(int tenantId, string clientId)
    {
        return ApplicationQueries.ApplicationAsync(this, tenantId, clientId);
    }

    /// <summary>The applications with these ids, of any portal.</summary>
    [PreCompileQuery]
    public IAsyncEnumerable<OAuthApplication> ApplicationsByIdAsync(string[] ids)
    {
        return ApplicationQueries.ApplicationsByIdAsync(this, ids);
    }

    /// <summary>
    /// One page of a portal's applications, newest first. <paramref name="createdBy"/> narrows it to one creator;
    /// <paramref name="lastCreatedOn"/> and <paramref name="lastClientId"/> are the last row of the previous page.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<OAuthApplication> ApplicationsAsync(int tenantId, Guid? createdBy, DateTime? lastCreatedOn, string lastClientId, int limit)
    {
        return ApplicationQueries.ApplicationsAsync(this, tenantId, createdBy, lastCreatedOn, lastClientId, limit);
    }

    [PreCompileQuery]
    public Task<int> ApplicationsCountAsync(int tenantId, Guid? createdBy)
    {
        return ApplicationQueries.ApplicationsCountAsync(this, tenantId, createdBy);
    }

    /// <summary>The ids of a portal's applications, or of one creator's in it.</summary>
    [PreCompileQuery]
    public IAsyncEnumerable<string> ApplicationIdsAsync(int tenantId, Guid? createdBy)
    {
        return ApplicationQueries.ApplicationIdsAsync(this, tenantId, createdBy);
    }

    /// <summary>
    /// Deletes the applications of a portal named by their ids, and nothing else: their authorizations and tokens hold
    /// them by id and are deleted on their own.
    /// </summary>
    [PreCompileQuery]
    public Task<int> DeleteApplicationsAsync(int tenantId, string[] ids)
    {
        return ApplicationQueries.DeleteApplicationsAsync(this, tenantId, ids);
    }
}

static file class ApplicationQueries
{
    public static readonly Func<IdentityDbContext, int, string, Task<OAuthApplication>> ApplicationAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, int tenantId, string clientId) =>
                ctx.Applications.FirstOrDefault(r => r.TenantId == tenantId && r.ClientId == clientId));

    public static readonly Func<IdentityDbContext, string[], IAsyncEnumerable<OAuthApplication>> ApplicationsByIdAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, string[] ids) =>
                ctx.Applications.Where(r => ids.Contains(r.Id)));

    public static readonly Func<IdentityDbContext, int, Guid?, DateTime?, string, int, IAsyncEnumerable<OAuthApplication>> ApplicationsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, int tenantId, Guid? createdBy, DateTime? lastCreatedOn, string lastClientId, int limit) =>
                ctx.Applications
                    .Where(r => r.TenantId == tenantId
                        && (createdBy == null || r.CreatedBy == createdBy)
                        && (lastCreatedOn == null
                            || r.CreatedOn < lastCreatedOn
                            || (r.CreatedOn == lastCreatedOn && lastClientId != null && r.ClientId.CompareTo(lastClientId) < 0)))
                    .OrderByDescending(r => r.CreatedOn)
                    .ThenByDescending(r => r.ClientId)
                    .Take(limit));

    public static readonly Func<IdentityDbContext, int, Guid?, Task<int>> ApplicationsCountAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, int tenantId, Guid? createdBy) =>
                ctx.Applications.Count(r => r.TenantId == tenantId && (createdBy == null || r.CreatedBy == createdBy)));

    public static readonly Func<IdentityDbContext, int, Guid?, IAsyncEnumerable<string>> ApplicationIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, int tenantId, Guid? createdBy) =>
                ctx.Applications
                    .Where(r => r.TenantId == tenantId && (createdBy == null || r.CreatedBy == createdBy))
                    .Select(r => r.Id));

    public static readonly Func<IdentityDbContext, int, string[], Task<int>> DeleteApplicationsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, int tenantId, string[] ids) =>
                ctx.Applications
                    .Where(r => r.TenantId == tenantId && ids.Contains(r.Id))
                    .ExecuteDelete());
}
