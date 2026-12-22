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
/// The OpenIddict store of applications over the DynamoDB client table (decision 25). The getters and setters of the EF store
/// work on the entity alone and are kept; what reads or writes the table is replaced. Authorizations and tokens stay in the
/// region's database and hold the application by its id, which is the client id.
/// </summary>
public sealed class DynamoApplicationStore(
    IMemoryCache cache,
    IOpenIddictEntityFrameworkCoreContext storeContext,
    IOptionsMonitor<OpenIddictEntityFrameworkCoreOptions> options,
    DynamoClients clients)
    : OpenIddictEntityFrameworkCoreApplicationStore<OAuthApplication, OAuthAuthorization, OAuthToken, string>(cache, storeContext, options)
{
    public override async ValueTask CreateAsync(OAuthApplication application, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(application);
        application.Id = application.ClientId;

        await WriteAsync(() => clients.PutAsync(JavaClientItem.ToItem(application), create: true, cancellationToken: cancellationToken));
    }

    public override async ValueTask UpdateAsync(OAuthApplication application, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(application);

        var item = JavaClientItem.ToItem(application);
        await WriteAsync(() => clients.PutAsync(item, create: false, application.ConcurrencyToken, cancellationToken));

        // A second update of the same instance compares the value just written.
        application.ConcurrencyToken = item[JavaClientItem.ModifiedOn].S;
    }

    /// <summary>
    /// Deletes the tokens and authorizations of the application in one transaction, then replaces its item with the record
    /// of the removal: a failure in between leaves a client without grants, and the delete repeated removes it.
    /// </summary>
    public override async ValueTask DeleteAsync(OAuthApplication application, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(application);

        var context = (IdentityDbContext)await Context.GetDbContextAsync(cancellationToken);
        var strategy = context.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            string[] ids = [application.Id];

            await context.DeleteApplicationTokensAsync(ids);
            await context.DeleteApplicationAuthorizationsAsync(ids);
            await transaction.CommitAsync(cancellationToken);
        });

        await WriteAsync(() => clients.DeleteAsync(application.ClientId, cancellationToken));
    }

    public override async ValueTask<OAuthApplication> FindByClientIdAsync(string identifier, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);

        // The table compares keys by case and the grants' column does not: a client id in another form finds no item
        // here, while a cleanup of its grants would reach those of the client written in the usual form.
        if (!ClientService.IsCanonicalClientId(identifier))
        {
            return null;
        }

        var item = await clients.GetAsync(identifier, cancellationToken);

        return item == null ? null : JavaClientItem.FromItem(item);
    }

    public override ValueTask<OAuthApplication> FindByIdAsync(string identifier, CancellationToken cancellationToken)
    {
        return FindByClientIdAsync(identifier, cancellationToken);
    }

    // The table has no index for these; no endpoint of the service asks for them.
    public override ValueTask<long> CountAsync(CancellationToken cancellationToken)
    {
        throw NotKept();
    }

    public override ValueTask<long> CountAsync<TResult>(Func<IQueryable<OAuthApplication>, IQueryable<TResult>> query, CancellationToken cancellationToken)
    {
        throw NotKept();
    }

    public override IAsyncEnumerable<OAuthApplication> FindByPostLogoutRedirectUriAsync(string uri, CancellationToken cancellationToken)
    {
        throw NotKept();
    }

    public override IAsyncEnumerable<OAuthApplication> FindByRedirectUriAsync(string uri, CancellationToken cancellationToken)
    {
        throw NotKept();
    }

    public override ValueTask<TResult> GetAsync<TState, TResult>(
        Func<IQueryable<OAuthApplication>, TState, IQueryable<TResult>> query, TState state, CancellationToken cancellationToken)
    {
        throw NotKept();
    }

    public override IAsyncEnumerable<OAuthApplication> ListAsync(int? count, int? offset, CancellationToken cancellationToken)
    {
        throw NotKept();
    }

    public override IAsyncEnumerable<TResult> ListAsync<TState, TResult>(
        Func<IQueryable<OAuthApplication>, TState, IQueryable<TResult>> query, TState state, CancellationToken cancellationToken)
    {
        throw NotKept();
    }

    // The client was created, changed or deleted by another request in between, as a concurrency token tells in the database.
    private static async Task WriteAsync(Func<Task> write)
    {
        try
        {
            await write();
        }
        catch (ConditionalCheckFailedException e)
        {
            throw new OpenIddictExceptions.ConcurrencyException("The application was changed or deleted by another request.", e);
        }
    }

    private static NotSupportedException NotKept()
    {
        return new NotSupportedException("The DynamoDB client table answers lookups by client id and the lists of the application API only.");
    }
}
