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
/// The OpenIddict EF store of authorizations with the application held by its id: in SaaS the applications are not
/// kept in this database, so no method joins or loads one (design decision 25). Every method of the base store that
/// does is overridden here.
/// </summary>
public sealed class IdentityAuthorizationStore(
    IMemoryCache cache,
    IOpenIddictEntityFrameworkCoreContext storeContext,
    IOptionsMonitor<OpenIddictEntityFrameworkCoreOptions> options)
    : OpenIddictEntityFrameworkCoreAuthorizationStore<OAuthAuthorization, OAuthApplication, OAuthToken, string>(cache, storeContext, options)
{
    public override async IAsyncEnumerable<OAuthAuthorization> FindAsync(string subject, string client, string status, string type,
        ImmutableArray<string>? scopes, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var context = await DbContextAsync(cancellationToken);

        await foreach (var authorization in context.AuthorizationsAsync(Filter(subject), Filter(client), Filter(status), Filter(type)).WithCancellation(cancellationToken))
        {
            if (scopes is null || (await GetScopesAsync(authorization, cancellationToken)).ToHashSet(StringComparer.Ordinal).IsSupersetOf(scopes))
            {
                yield return authorization;
            }
        }
    }

    public override IAsyncEnumerable<OAuthAuthorization> FindByApplicationIdAsync(string identifier, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);

        return FindAsync(null, identifier, cancellationToken);
    }

    public override IAsyncEnumerable<OAuthAuthorization> FindBySubjectAsync(string subject, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(subject);

        return FindAsync(subject, null, cancellationToken);
    }

    public override async ValueTask<OAuthAuthorization> FindByIdAsync(string identifier, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);

        var context = await DbContextAsync(cancellationToken);

        return context.ChangeTracker.Entries<OAuthAuthorization>().FirstOrDefault(e => e.Entity.Id == identifier)?.Entity
            ?? await context.AuthorizationAsync(identifier);
    }

    public override ValueTask<string> GetApplicationIdAsync(OAuthAuthorization authorization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(authorization);

        return ValueTask.FromResult(authorization.ApplicationId);
    }

    /// <summary>Takes the id as it is: no application is looked up, since it may be kept outside this database.</summary>
    public override ValueTask SetApplicationIdAsync(OAuthAuthorization authorization, string identifier, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(authorization);

        authorization.ApplicationId = string.IsNullOrEmpty(identifier) ? null : identifier;

        return ValueTask.CompletedTask;
    }

    public override async ValueTask<TResult> GetAsync<TState, TResult>(Func<IQueryable<OAuthAuthorization>, TState, IQueryable<TResult>> query, TState state, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var context = await DbContextAsync(cancellationToken);

        // Not precompiled on purpose: the query is the caller's.
        return await query(context.Authorizations.AsTracking(), state).FirstOrDefaultAsync(cancellationToken);
    }

    public override IAsyncEnumerable<TResult> ListAsync<TState, TResult>(Func<IQueryable<OAuthAuthorization>, TState, IQueryable<TResult>> query, TState state, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        return ExecuteAsync();

        async IAsyncEnumerable<TResult> ExecuteAsync()
        {
            var context = await DbContextAsync(cancellationToken);

            // Not precompiled on purpose: the query is the caller's.
            await foreach (var result in query(context.Authorizations.AsTracking(), state).AsAsyncEnumerable().WithCancellation(cancellationToken))
            {
                yield return result;
            }
        }
    }

    public override async IAsyncEnumerable<OAuthAuthorization> ListAsync(int? count, int? offset, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var context = await DbContextAsync(cancellationToken);

        // Not precompiled on purpose: OpenIddict's paging for administration tools, which no request of the service takes.
        IQueryable<OAuthAuthorization> query = context.Authorizations.AsTracking().OrderBy(r => r.Id);
        query = offset.HasValue ? query.Skip(offset.Value) : query;
        query = count.HasValue ? query.Take(count.Value) : query;

        await foreach (var authorization in query.AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            yield return authorization;
        }
    }

    public override async ValueTask<long> RevokeAsync(string subject, string client, string status, string type, CancellationToken cancellationToken)
    {
        var context = await DbContextAsync(cancellationToken);

        return await context.RevokeAuthorizationsAsync(Filter(subject), Filter(client), Filter(status), Filter(type), Guid.NewGuid().ToString(), cancellationToken);
    }

    public override ValueTask<long> RevokeByApplicationIdAsync(string identifier, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);

        return RevokeAsync(null, identifier, null, null, cancellationToken);
    }

    public override ValueTask<long> RevokeBySubjectAsync(string subject, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(subject);

        return RevokeAsync(subject, null, null, null, cancellationToken);
    }

    private IAsyncEnumerable<OAuthAuthorization> FindAsync(string subject, string applicationId, CancellationToken cancellationToken)
    {
        return FindAsync(subject, applicationId, status: null, type: null, scopes: null, cancellationToken);
    }

    private async ValueTask<IdentityDbContext> DbContextAsync(CancellationToken cancellationToken)
    {
        return (IdentityDbContext)await Context.GetDbContextAsync(cancellationToken);
    }

    /// <summary>The base store applies a filter only when it is not empty.</summary>
    internal static string Filter(string value)
    {
        return string.IsNullOrEmpty(value) ? null : value;
    }
}
