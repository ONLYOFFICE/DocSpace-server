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
    /// Deletes the tokens created before <paramref name="cutoff"/> that are no longer of use: redeemed or revoked, or
    /// expired by <paramref name="now"/>. OpenIddict's own token pruning, whose batched delete MySQL refuses; the tokens
    /// of an authorization that is no longer valid go with it in the authorization pruning.
    /// </summary>
    [PreCompileQuery]
    public Task<int> DeleteUnusedTokensAsync(DateTime cutoff, DateTime now)
    {
        return TokenQueries.DeleteUnusedTokensAsync(this, cutoff, now);
    }

    /// <summary>Deletes the tokens of the applications, those without an authorization included.</summary>
    [PreCompileQuery]
    public Task<int> DeleteApplicationTokensAsync(string[] applicationIds)
    {
        return TokenQueries.DeleteApplicationTokensAsync(this, applicationIds);
    }

    /// <summary>When a token of the application was last created, null when it has none.</summary>
    [PreCompileQuery]
    public Task<DateTime?> LastApplicationTokenWriteAsync(string applicationId)
    {
        return TokenQueries.LastApplicationTokenWriteAsync(this, applicationId);
    }

    /// <summary>One token by its id, tracked, with its authorization. No portal: OpenIddict has none.</summary>
    [PreCompileQuery]
    public Task<OAuthToken> TokenAsync(string id)
    {
        return TokenQueries.TokenAsync(this, id);
    }

    /// <summary>One token by its reference id, tracked, with its authorization.</summary>
    [PreCompileQuery]
    public Task<OAuthToken> TokenByReferenceIdAsync(string referenceId)
    {
        return TokenQueries.TokenByReferenceIdAsync(this, referenceId);
    }

    /// <summary>The tokens matching every filter that is not null, tracked, with their authorizations.</summary>
    [PreCompileQuery]
    public IAsyncEnumerable<OAuthToken> TokensAsync(string subject, string applicationId, string authorizationId, string status, string type)
    {
        return TokenQueries.TokensAsync(this, subject, applicationId, authorizationId, status, type);
    }

    /// <summary>
    /// Revokes the tokens matching every filter that is not null; <paramref name="skipRevoked"/> leaves the revoked ones
    /// as they are. Not precompiled on purpose: EF Core does not compile ExecuteUpdate.
    /// </summary>
    public Task<int> RevokeTokensAsync(string subject, string applicationId, string authorizationId, string status, string type, bool skipRevoked, string concurrencyToken, CancellationToken cancellationToken)
    {
        return Tokens
            .Where(t => (subject == null || t.Subject == subject)
                && (applicationId == null || t.ApplicationId == applicationId)
                && (authorizationId == null || Microsoft.EntityFrameworkCore.EF.Property<string>(t, "AuthorizationId") == authorizationId)
                && (status == null || t.Status == status)
                && (type == null || t.Type == type)
                && (!skipRevoked || t.Status != TokenQueries.Revoked))
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.Status, TokenQueries.Revoked)
                .SetProperty(t => t.ConcurrencyToken, concurrencyToken), cancellationToken);
    }
}

static file class TokenQueries
{
    // The values of OpenIddictConstants.Statuses: a compiled query takes constants.
    private const string Inactive = "inactive";
    private const string Valid = "valid";
    public const string Revoked = "revoked";

    public static readonly Func<IdentityDbContext, DateTime, DateTime, Task<int>> DeleteUnusedTokensAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, DateTime cutoff, DateTime now) =>
                ctx.Tokens
                    .Where(t => t.CreationDate < cutoff
                        && ((t.Status != Inactive && t.Status != Valid) || t.ExpirationDate < now))
                    .ExecuteDelete());

    public static readonly Func<IdentityDbContext, string[], Task<int>> DeleteApplicationTokensAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, string[] applicationIds) =>
                ctx.Tokens
                    .Where(t => applicationIds.Contains(t.ApplicationId))
                    .ExecuteDelete());

    public static readonly Func<IdentityDbContext, string, Task<DateTime?>> LastApplicationTokenWriteAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, string applicationId) =>
                ctx.Tokens
                    .Where(t => t.ApplicationId == applicationId)
                    .Max(t => t.CreationDate));

    public static readonly Func<IdentityDbContext, string, Task<OAuthToken>> TokenAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, string id) =>
                ctx.Tokens.AsTracking().Include(t => t.Authorization).FirstOrDefault(t => t.Id == id));

    public static readonly Func<IdentityDbContext, string, Task<OAuthToken>> TokenByReferenceIdAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, string referenceId) =>
                ctx.Tokens.AsTracking().Include(t => t.Authorization).FirstOrDefault(t => t.ReferenceId == referenceId));

    public static readonly Func<IdentityDbContext, string, string, string, string, string, IAsyncEnumerable<OAuthToken>> TokensAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, string subject, string applicationId, string authorizationId, string status, string type) =>
                ctx.Tokens
                    .AsTracking()
                    .Include(t => t.Authorization)
                    .Where(t => (subject == null || t.Subject == subject)
                        && (applicationId == null || t.ApplicationId == applicationId)
                        && (authorizationId == null || Microsoft.EntityFrameworkCore.EF.Property<string>(t, "AuthorizationId") == authorizationId)
                        && (status == null || t.Status == status)
                        && (type == null || t.Type == type)));
}
