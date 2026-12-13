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
    /// <summary>
    /// One page of a user's consents (valid permanent authorizations) with their applications, last changed first.
    /// <paramref name="lastModifiedOn"/> is the last row of the previous page.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<OAuthAuthorization> ConsentsAsync(int tenantId, string subject, DateTime? lastModifiedOn, int limit)
    {
        return AuthorizationQueries.ConsentsAsync(this, tenantId, subject, lastModifiedOn, limit);
    }

    /// <summary>
    /// Deletes every authorization a user holds for one application, the consent included; their tokens go by cascade.
    /// </summary>
    [PreCompileQuery]
    public Task<int> DeleteAuthorizationsAsync(int tenantId, string subject, string clientId)
    {
        return AuthorizationQueries.DeleteAuthorizationsAsync(this, tenantId, subject, clientId);
    }

    /// <summary>Deletes every authorization a user holds in their portal, consents included; their tokens go by cascade.</summary>
    [PreCompileQuery]
    public Task<int> DeleteSubjectAuthorizationsAsync(int tenantId, string subject)
    {
        return AuthorizationQueries.DeleteSubjectAuthorizationsAsync(this, tenantId, subject);
    }

    /// <summary>
    /// Deletes the consents unchanged since <paramref name="cutoff"/> that no token valid since then, or without an end,
    /// keeps alive; their remaining tokens go by cascade.
    /// </summary>
    [PreCompileQuery]
    public Task<int> DeleteUnusedConsentsAsync(DateTime cutoff)
    {
        return AuthorizationQueries.DeleteUnusedConsentsAsync(this, cutoff);
    }
}

static file class AuthorizationQueries
{
    // The values of OpenIddictConstants.AuthorizationTypes.Permanent and Statuses.Valid: a compiled query takes constants.
    private const string Permanent = "permanent";
    private const string Valid = "valid";

    public static readonly Func<IdentityDbContext, int, string, DateTime?, int, IAsyncEnumerable<OAuthAuthorization>> ConsentsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, int tenantId, string subject, DateTime? lastModifiedOn, int limit) =>
                ctx.Authorizations
                    .Include(r => r.Application)
                    .Where(r => r.TenantId == tenantId
                        && r.Subject == subject
                        && r.Type == Permanent
                        && r.Status == Valid
                        && (lastModifiedOn == null || r.ModifiedOn < lastModifiedOn))
                    .OrderByDescending(r => r.ModifiedOn)
                    .ThenByDescending(r => r.Id)
                    .Take(limit));

    public static readonly Func<IdentityDbContext, int, string, string, Task<int>> DeleteAuthorizationsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, int tenantId, string subject, string clientId) =>
                ctx.Authorizations
                    .Where(r => r.TenantId == tenantId && r.Subject == subject && r.Application.ClientId == clientId)
                    .ExecuteDelete());

    public static readonly Func<IdentityDbContext, int, string, Task<int>> DeleteSubjectAuthorizationsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, int tenantId, string subject) =>
                ctx.Authorizations
                    .Where(r => r.TenantId == tenantId && r.Subject == subject)
                    .ExecuteDelete());

    public static readonly Func<IdentityDbContext, DateTime, Task<int>> DeleteUnusedConsentsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, DateTime cutoff) =>
                ctx.Authorizations
                    .Where(r => r.Type == Permanent
                        && r.ModifiedOn < cutoff
                        && !r.Tokens.Any(t => t.ExpirationDate == null || t.ExpirationDate >= cutoff))
                    .ExecuteDelete());
}
