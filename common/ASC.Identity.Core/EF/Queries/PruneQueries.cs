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

// The pruning in batches: the ids of a batch, then their delete, which checks the rows once more, so that a row that
// came into use in between stays.
public partial class IdentityDbContext
{
    /// <summary>
    /// Up to <paramref name="count"/> ids of the tokens created before <paramref name="cutoff"/> that are no longer of use:
    /// redeemed or revoked, or expired by <paramref name="now"/>. OpenIddict's own token pruning, whose batched delete
    /// MySQL refuses; the tokens of an authorization that is no longer valid go with it in the authorization pruning.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<string> UnusedTokenIdsAsync(DateTime cutoff, DateTime now, int count)
    {
        return PruneQueries.UnusedTokenIdsAsync(this, cutoff, now, count);
    }

    [PreCompileQuery]
    public Task<int> DeleteUnusedTokenBatchAsync(string[] ids, DateTime cutoff, DateTime now)
    {
        return PruneQueries.DeleteUnusedTokenBatchAsync(this, ids, cutoff, now);
    }

    /// <summary>
    /// Up to <paramref name="count"/> ids of the authorizations created before <paramref name="cutoff"/> that are no longer
    /// valid, and of the ad-hoc ones no token valid since then, or without an end, keeps alive. Not OpenIddict's
    /// PruneAsync: it keeps an authorization while it has a token row, a revoked one included.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<string> UnusedAuthorizationIdsAsync(DateTime cutoff, int count)
    {
        return PruneQueries.UnusedAuthorizationIdsAsync(this, cutoff, count);
    }

    /// <summary>Deletes those of the authorizations that are still unused; their tokens go by cascade.</summary>
    [PreCompileQuery]
    public Task<int> DeleteUnusedAuthorizationBatchAsync(string[] ids, DateTime cutoff)
    {
        return PruneQueries.DeleteUnusedAuthorizationBatchAsync(this, ids, cutoff);
    }

    /// <summary>
    /// Up to <paramref name="count"/> ids of the consents unchanged since <paramref name="cutoff"/> for which the user holds
    /// no token of the client valid since then, or without an end. The tokens rest on authorizations of their own, one per
    /// code or developer token.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<string> UnusedConsentIdsAsync(DateTime cutoff, int count)
    {
        return PruneQueries.UnusedConsentIdsAsync(this, cutoff, count);
    }

    [PreCompileQuery]
    public Task<int> DeleteUnusedConsentBatchAsync(string[] ids, DateTime cutoff)
    {
        return PruneQueries.DeleteUnusedConsentBatchAsync(this, ids, cutoff);
    }
}

static file class PruneQueries
{
    // The values of OpenIddictConstants.Statuses and AuthorizationTypes: a compiled query takes constants.
    private const string Inactive = "inactive";
    private const string Valid = "valid";
    private const string Permanent = "permanent";
    private const string AdHoc = "ad-hoc";

    public static readonly Func<IdentityDbContext, DateTime, DateTime, int, IAsyncEnumerable<string>> UnusedTokenIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, DateTime cutoff, DateTime now, int count) =>
                ctx.Tokens
                    .Where(t => t.CreationDate < cutoff
                        && ((t.Status != Inactive && t.Status != Valid) || t.ExpirationDate < now))
                    .OrderBy(t => t.Id)
                    .Select(t => t.Id)
                    .Take(count));

    public static readonly Func<IdentityDbContext, string[], DateTime, DateTime, Task<int>> DeleteUnusedTokenBatchAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, string[] ids, DateTime cutoff, DateTime now) =>
                ctx.Tokens
                    .Where(t => ids.Contains(t.Id)
                        && t.CreationDate < cutoff
                        && ((t.Status != Inactive && t.Status != Valid) || t.ExpirationDate < now))
                    .ExecuteDelete());

    public static readonly Func<IdentityDbContext, DateTime, int, IAsyncEnumerable<string>> UnusedAuthorizationIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, DateTime cutoff, int count) =>
                ctx.Authorizations
                    .Where(r => r.CreationDate < cutoff
                        && (r.Status != Valid
                            || (r.Type == AdHoc && !r.Tokens.Any(t => t.ExpirationDate == null || t.ExpirationDate >= cutoff))))
                    .OrderBy(r => r.Id)
                    .Select(r => r.Id)
                    .Take(count));

    public static readonly Func<IdentityDbContext, string[], DateTime, Task<int>> DeleteUnusedAuthorizationBatchAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, string[] ids, DateTime cutoff) =>
                ctx.Authorizations
                    .Where(r => ids.Contains(r.Id)
                        && r.CreationDate < cutoff
                        && (r.Status != Valid
                            || (r.Type == AdHoc && !r.Tokens.Any(t => t.ExpirationDate == null || t.ExpirationDate >= cutoff))))
                    .ExecuteDelete());

    public static readonly Func<IdentityDbContext, DateTime, int, IAsyncEnumerable<string>> UnusedConsentIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, DateTime cutoff, int count) =>
                ctx.Authorizations
                    .Where(r => r.Type == Permanent
                        && r.ModifiedOn < cutoff
                        && !ctx.Tokens.Any(t => t.ApplicationId == r.ApplicationId
                            && t.Subject == r.Subject
                            && (t.ExpirationDate == null || t.ExpirationDate >= cutoff)))
                    .OrderBy(r => r.Id)
                    .Select(r => r.Id)
                    .Take(count));

    public static readonly Func<IdentityDbContext, string[], DateTime, Task<int>> DeleteUnusedConsentBatchAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, string[] ids, DateTime cutoff) =>
                ctx.Authorizations
                    .Where(r => ids.Contains(r.Id)
                        && r.Type == Permanent
                        && r.ModifiedOn < cutoff
                        && !ctx.Tokens.Any(t => t.ApplicationId == r.ApplicationId
                            && t.Subject == r.Subject
                            && (t.ExpirationDate == null || t.ExpirationDate >= cutoff)))
                    .ExecuteDelete());
}
