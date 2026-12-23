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

namespace ASC.Identity.Stores;

/// <summary>
/// The OpenIddict EF store of tokens with the application held by its id, for the reason given on
/// <see cref="IdentityAuthorizationStore"/>. The authorization of a token stays a relationship of this database.
/// </summary>
public sealed class IdentityTokenStore(
    IMemoryCache cache,
    IOpenIddictEntityFrameworkCoreContext storeContext,
    IOptionsMonitor<OpenIddictEntityFrameworkCoreOptions> options)
    : OpenIddictEntityFrameworkCoreTokenStore<OAuthToken, OAuthApplication, OAuthAuthorization, string>(cache, storeContext, options)
{
    public override IAsyncEnumerable<OAuthToken> FindAsync(string subject, string client, string status, string type, CancellationToken cancellationToken)
    {
        return FindAsync(subject, client, authorizationId: null, status, type, cancellationToken);
    }

    public override IAsyncEnumerable<OAuthToken> FindByApplicationIdAsync(string identifier, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);

        return FindAsync(null, identifier, null, null, null, cancellationToken);
    }

    public override IAsyncEnumerable<OAuthToken> FindByAuthorizationIdAsync(string identifier, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);

        return FindAsync(null, null, identifier, null, null, cancellationToken);
    }

    public override IAsyncEnumerable<OAuthToken> FindBySubjectAsync(string subject, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(subject);

        return FindAsync(subject, null, null, null, null, cancellationToken);
    }

    public override async ValueTask<OAuthToken> FindByIdAsync(string identifier, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);

        var context = await DbContextAsync(cancellationToken);

        return context.ChangeTracker.Entries<OAuthToken>().FirstOrDefault(e => e.Entity.Id == identifier)?.Entity
            ?? await context.TokenAsync(identifier);
    }

    public override async ValueTask<OAuthToken> FindByReferenceIdAsync(string identifier, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);

        var context = await DbContextAsync(cancellationToken);

        return context.ChangeTracker.Entries<OAuthToken>().FirstOrDefault(e => string.Equals(e.Entity.ReferenceId, identifier, StringComparison.Ordinal))?.Entity
            ?? await context.TokenByReferenceIdAsync(identifier);
    }

    public override ValueTask<string> GetApplicationIdAsync(OAuthToken token, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(token);

        return ValueTask.FromResult(token.ApplicationId);
    }

    /// <summary>Takes the id as it is: no application is looked up, since it may be kept outside this database.</summary>
    public override ValueTask SetApplicationIdAsync(OAuthToken token, string identifier, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(token);

        token.ApplicationId = string.IsNullOrEmpty(identifier) ? null : identifier;

        return ValueTask.CompletedTask;
    }

    public override async ValueTask<TResult> GetAsync<TState, TResult>(Func<IQueryable<OAuthToken>, TState, IQueryable<TResult>> query, TState state, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var context = await DbContextAsync(cancellationToken);

        // Not precompiled on purpose: the query is the caller's.
        return await query(context.Tokens.Include(t => t.Authorization).AsTracking(), state).FirstOrDefaultAsync(cancellationToken);
    }

    public override IAsyncEnumerable<TResult> ListAsync<TState, TResult>(Func<IQueryable<OAuthToken>, TState, IQueryable<TResult>> query, TState state, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        return ExecuteAsync();

        async IAsyncEnumerable<TResult> ExecuteAsync()
        {
            var context = await DbContextAsync(cancellationToken);

            // Not precompiled on purpose: the query is the caller's.
            await foreach (var result in query(context.Tokens.Include(t => t.Authorization).AsTracking(), state).AsAsyncEnumerable().WithCancellation(cancellationToken))
            {
                yield return result;
            }
        }
    }

    public override async IAsyncEnumerable<OAuthToken> ListAsync(int? count, int? offset, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var context = await DbContextAsync(cancellationToken);

        // Not precompiled on purpose: OpenIddict's paging for administration tools, which no request of the service takes.
        IQueryable<OAuthToken> query = context.Tokens.Include(t => t.Authorization).AsTracking().OrderBy(t => t.Id);
        query = offset.HasValue ? query.Skip(offset.Value) : query;
        query = count.HasValue ? query.Take(count.Value) : query;

        await foreach (var token in query.AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            yield return token;
        }
    }

    public override ValueTask<long> RevokeAsync(string subject, string client, string status, string type, CancellationToken cancellationToken)
    {
        return RevokeAsync(subject, client, null, status, type, skipRevoked: false, cancellationToken);
    }

    public override ValueTask<long> RevokeByApplicationIdAsync(string identifier, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);

        return RevokeAsync(null, identifier, null, null, null, skipRevoked: true, cancellationToken);
    }

    public override ValueTask<long> RevokeByAuthorizationIdAsync(string identifier, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);

        return RevokeAsync(null, null, identifier, null, null, skipRevoked: true, cancellationToken);
    }

    public override ValueTask<long> RevokeBySubjectAsync(string subject, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(subject);

        return RevokeAsync(subject, null, null, null, null, skipRevoked: true, cancellationToken);
    }

    private async IAsyncEnumerable<OAuthToken> FindAsync(string subject, string applicationId, string authorizationId, string status, string type,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var context = await DbContextAsync(cancellationToken);
        var tokens = context.TokensAsync(
            IdentityAuthorizationStore.Filter(subject),
            IdentityAuthorizationStore.Filter(applicationId),
            IdentityAuthorizationStore.Filter(authorizationId),
            IdentityAuthorizationStore.Filter(status),
            IdentityAuthorizationStore.Filter(type));

        await foreach (var token in tokens.WithCancellation(cancellationToken))
        {
            yield return token;
        }
    }

    // The base store skips the revoked tokens in its RevokeBy* methods, not in RevokeAsync.
    private async ValueTask<long> RevokeAsync(string subject, string applicationId, string authorizationId, string status, string type, bool skipRevoked,
        CancellationToken cancellationToken)
    {
        var context = await DbContextAsync(cancellationToken);

        return await context.RevokeTokensAsync(
            IdentityAuthorizationStore.Filter(subject),
            IdentityAuthorizationStore.Filter(applicationId),
            IdentityAuthorizationStore.Filter(authorizationId),
            IdentityAuthorizationStore.Filter(status),
            IdentityAuthorizationStore.Filter(type),
            skipRevoked, Guid.NewGuid().ToString(), cancellationToken);
    }

    private async ValueTask<IdentityDbContext> DbContextAsync(CancellationToken cancellationToken)
    {
        return (IdentityDbContext)await Context.GetDbContextAsync(cancellationToken);
    }
}
