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
    /// One page of a user's consents (valid permanent authorizations), last changed first.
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
    public Task<int> DeleteAuthorizationsAsync(int tenantId, string subject, string applicationId)
    {
        return AuthorizationQueries.DeleteAuthorizationsAsync(this, tenantId, subject, applicationId);
    }

    /// <summary>
    /// Deletes the authorizations of the applications, in whatever portal their users are; their tokens go by cascade.
    /// </summary>
    [PreCompileQuery]
    public Task<int> DeleteApplicationAuthorizationsAsync(string[] applicationIds)
    {
        return AuthorizationQueries.DeleteApplicationAuthorizationsAsync(this, applicationIds);
    }

    /// <summary>One authorization by its id, tracked: OpenIddict changes what its store reads. No portal: OpenIddict has none.</summary>
    [PreCompileQuery]
    public Task<OAuthAuthorization> AuthorizationAsync(string id)
    {
        return AuthorizationQueries.AuthorizationAsync(this, id);
    }

    /// <summary>The authorizations matching every filter that is not null, tracked, as the OpenIddict store looks them up.</summary>
    [PreCompileQuery]
    public IAsyncEnumerable<OAuthAuthorization> AuthorizationsAsync(string subject, string applicationId, string status, string type)
    {
        return AuthorizationQueries.AuthorizationsAsync(this, subject, applicationId, status, type);
    }

    /// <summary>
    /// Revokes the authorizations matching every filter that is not null. Not precompiled on purpose: EF Core does not
    /// compile ExecuteUpdate.
    /// </summary>
    public Task<int> RevokeAuthorizationsAsync(string subject, string applicationId, string status, string type, string concurrencyToken, CancellationToken cancellationToken)
    {
        return Authorizations
            .Where(r => (subject == null || r.Subject == subject)
                && (applicationId == null || r.ApplicationId == applicationId)
                && (status == null || r.Status == status)
                && (type == null || r.Type == type))
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.Status, AuthorizationQueries.Revoked)
                .SetProperty(r => r.ConcurrencyToken, concurrencyToken), cancellationToken);
    }

    /// <summary>Deletes every authorization a user holds in their portal, consents included; their tokens go by cascade.</summary>
    [PreCompileQuery]
    public Task<int> DeleteSubjectAuthorizationsAsync(int tenantId, string subject)
    {
        return AuthorizationQueries.DeleteSubjectAuthorizationsAsync(this, tenantId, subject);
    }

    /// <summary>
    /// Deletes every authorization the users of a portal hold, to the clients of any portal, consents included; their
    /// tokens go by cascade.
    /// </summary>
    [PreCompileQuery]
    public Task<int> DeleteTenantAuthorizationsAsync(int tenantId)
    {
        return AuthorizationQueries.DeleteTenantAuthorizationsAsync(this, tenantId);
    }

    /// <summary>
    /// Deletes the consents unchanged since <paramref name="cutoff"/> for which the user holds no token of the client valid
    /// since then, or without an end. The tokens rest on authorizations of their own, one per code or developer token.
    /// </summary>
    [PreCompileQuery]
    public Task<int> DeleteUnusedConsentsAsync(DateTime cutoff)
    {
        return AuthorizationQueries.DeleteUnusedConsentsAsync(this, cutoff);
    }

    /// <summary>
    /// Deletes the authorizations created before <paramref name="cutoff"/> that are no longer valid, and the ad-hoc ones
    /// no token valid since then, or without an end, keeps alive; their tokens go by cascade. Not OpenIddict's PruneAsync:
    /// it removes an old ad-hoc authorization with its refresh token still valid.
    /// </summary>
    [PreCompileQuery]
    public Task<int> DeleteUnusedAuthorizationsAsync(DateTime cutoff)
    {
        return AuthorizationQueries.DeleteUnusedAuthorizationsAsync(this, cutoff);
    }

    /// <summary>When an authorization of the application was last written, null when it has none.</summary>
    [PreCompileQuery]
    public Task<DateTime?> LastApplicationAuthorizationWriteAsync(string applicationId)
    {
        return AuthorizationQueries.LastApplicationAuthorizationWriteAsync(this, applicationId);
    }
}

static file class AuthorizationQueries
{
    public static readonly Func<IdentityDbContext, string, Task<DateTime?>> LastApplicationAuthorizationWriteAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, string applicationId) =>
                ctx.Authorizations
                    .Where(r => r.ApplicationId == applicationId)
                    .Max(r => (DateTime?)r.ModifiedOn));

    // The values of OpenIddictConstants.AuthorizationTypes.Permanent and Statuses.Valid: a compiled query takes constants.
    private const string Permanent = "permanent";
    private const string AdHoc = "ad-hoc";
    private const string Valid = "valid";
    public const string Revoked = "revoked";

    public static readonly Func<IdentityDbContext, int, string, DateTime?, int, IAsyncEnumerable<OAuthAuthorization>> ConsentsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, int tenantId, string subject, DateTime? lastModifiedOn, int limit) =>
                ctx.Authorizations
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
            (IdentityDbContext ctx, int tenantId, string subject, string applicationId) =>
                ctx.Authorizations
                    .Where(r => r.TenantId == tenantId && r.Subject == subject && r.ApplicationId == applicationId)
                    .ExecuteDelete());

    public static readonly Func<IdentityDbContext, string[], Task<int>> DeleteApplicationAuthorizationsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, string[] applicationIds) =>
                ctx.Authorizations
                    .Where(r => applicationIds.Contains(r.ApplicationId))
                    .ExecuteDelete());

    public static readonly Func<IdentityDbContext, string, Task<OAuthAuthorization>> AuthorizationAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, string id) =>
                ctx.Authorizations.AsTracking().FirstOrDefault(r => r.Id == id));

    public static readonly Func<IdentityDbContext, string, string, string, string, IAsyncEnumerable<OAuthAuthorization>> AuthorizationsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, string subject, string applicationId, string status, string type) =>
                ctx.Authorizations
                    .AsTracking()
                    .Where(r => (subject == null || r.Subject == subject)
                        && (applicationId == null || r.ApplicationId == applicationId)
                        && (status == null || r.Status == status)
                        && (type == null || r.Type == type)));

    public static readonly Func<IdentityDbContext, int, string, Task<int>> DeleteSubjectAuthorizationsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, int tenantId, string subject) =>
                ctx.Authorizations
                    .Where(r => r.TenantId == tenantId && r.Subject == subject)
                    .ExecuteDelete());

    public static readonly Func<IdentityDbContext, int, Task<int>> DeleteTenantAuthorizationsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, int tenantId) =>
                ctx.Authorizations
                    .Where(r => r.TenantId == tenantId)
                    .ExecuteDelete());

    public static readonly Func<IdentityDbContext, DateTime, Task<int>> DeleteUnusedAuthorizationsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, DateTime cutoff) =>
                ctx.Authorizations
                    .Where(r => r.CreationDate < cutoff
                        && (r.Status != Valid
                            || (r.Type == AdHoc && !r.Tokens.Any(t => t.ExpirationDate == null || t.ExpirationDate >= cutoff))))
                    .ExecuteDelete());

    public static readonly Func<IdentityDbContext, DateTime, Task<int>> DeleteUnusedConsentsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, DateTime cutoff) =>
                ctx.Authorizations
                    .Where(r => r.Type == Permanent
                        && r.ModifiedOn < cutoff
                        && !ctx.Tokens.Any(t => t.ApplicationId == r.ApplicationId
                            && t.Subject == r.Subject
                            && (t.ExpirationDate == null || t.ExpirationDate >= cutoff)))
                    .ExecuteDelete());
}
