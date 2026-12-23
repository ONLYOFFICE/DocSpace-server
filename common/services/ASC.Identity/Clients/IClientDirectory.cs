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

namespace ASC.Identity.Clients;

/// <summary>What a store holds under an application id.</summary>
public enum ClientRecord
{
    /// <summary>Neither the client nor a record of its removal: a client never there, or a store that is not the one the grants were written for.</summary>
    None,

    Present,

    /// <summary>A record that the client was removed.</summary>
    Removed
}

/// <summary>What the client API asks of the clients beyond the OpenIddict store: a portal's clients and their counts.</summary>
public interface IClientDirectory
{
    /// <summary>The client of the portal, null when the portal has none with the id.</summary>
    Task<OAuthApplication> FindAsync(int tenantId, string clientId);

    /// <summary>The clients with these application ids, of any portal, by application id; one that is gone is left out.</summary>
    Task<Dictionary<string, OAuthApplication>> FindManyAsync(IReadOnlyCollection<string> ids);

    /// <summary>
    /// What the store holds under the application id, read past any cache. The database keeps no record of a removal:
    /// its answer is <see cref="ClientRecord.Present"/> or <see cref="ClientRecord.None"/>.
    /// </summary>
    Task<ClientRecord> RecordAsync(string id, CancellationToken cancellationToken);

    /// <summary>
    /// Up to <paramref name="count"/> clients of a portal, or of one creator in it, newest first, after the last client of
    /// the previous page.
    /// </summary>
    Task<List<OAuthApplication>> PageAsync(int tenantId, Guid? createdBy, DateTime? lastCreatedOn, string lastClientId, int count);

    Task<int> CountAsync(int tenantId, Guid? createdBy);

    /// <summary>The application ids of a portal's clients, or of one creator's in it.</summary>
    Task<string[]> IdsAsync(int tenantId, Guid? createdBy);

    /// <summary>
    /// Deletes the clients named by their application ids, as <see cref="IdsAsync"/> gave them for the portal: the database
    /// store deletes only the portal's among them, the DynamoDB one leaves a record of removal for each id it is given.
    /// </summary>
    Task DeleteAsync(int tenantId, string[] ids);
}

/// <summary>The clients in the region's database.</summary>
public sealed class DatabaseClientDirectory(IDbContextFactory<IdentityDbContext> dbContextFactory) : IClientDirectory
{
    public async Task<OAuthApplication> FindAsync(int tenantId, string clientId)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync();

        return await context.ApplicationAsync(tenantId, clientId);
    }

    public async Task<Dictionary<string, OAuthApplication>> FindManyAsync(IReadOnlyCollection<string> ids)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync();

        return await context.ApplicationsByIdAsync([.. ids]).ToDictionaryAsync(a => a.Id, StringComparer.Ordinal);
    }

    public async Task<ClientRecord> RecordAsync(string id, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await context.ApplicationsByIdAsync([id]).AnyAsync(cancellationToken) ? ClientRecord.Present : ClientRecord.None;
    }

    public async Task<List<OAuthApplication>> PageAsync(int tenantId, Guid? createdBy, DateTime? lastCreatedOn, string lastClientId, int count)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync();

        return await context.ApplicationsAsync(tenantId, createdBy, lastCreatedOn, lastClientId, count).ToListAsync();
    }

    public async Task<int> CountAsync(int tenantId, Guid? createdBy)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync();

        return await context.ApplicationsCountAsync(tenantId, createdBy);
    }

    public async Task<string[]> IdsAsync(int tenantId, Guid? createdBy)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync();

        return [.. await context.ApplicationIdsAsync(tenantId, createdBy).ToListAsync()];
    }

    public async Task DeleteAsync(int tenantId, string[] ids)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync();

        await context.DeleteApplicationsAsync(tenantId, ids);
    }
}

/// <summary>The clients in the DynamoDB table; the application id of a client is its client id.</summary>
public sealed class DynamoClientDirectory(DynamoClients clients) : IClientDirectory
{
    public async Task<OAuthApplication> FindAsync(int tenantId, string clientId)
    {
        var item = await clients.GetAsync(clientId);
        if (item == null)
        {
            return null;
        }

        var application = JavaClientItem.FromItem(item);

        return application.TenantId == tenantId ? application : null;
    }

    public async Task<Dictionary<string, OAuthApplication>> FindManyAsync(IReadOnlyCollection<string> ids)
    {
        var items = await clients.GetManyAsync(ids);

        return items.Select(JavaClientItem.FromItem).ToDictionary(a => a.ClientId, StringComparer.Ordinal);
    }

    public Task<ClientRecord> RecordAsync(string id, CancellationToken cancellationToken)
    {
        return clients.RecordAsync(id, cancellationToken);
    }

    public async Task<List<OAuthApplication>> PageAsync(int tenantId, Guid? createdBy, DateTime? lastCreatedOn, string lastClientId, int count)
    {
        var items = await clients.PageAsync(tenantId, createdBy, lastCreatedOn, lastClientId, count);

        return [.. items.Select(JavaClientItem.FromItem)];
    }

    public Task<int> CountAsync(int tenantId, Guid? createdBy)
    {
        return clients.CountAsync(tenantId, createdBy);
    }

    public async Task<string[]> IdsAsync(int tenantId, Guid? createdBy)
    {
        return [.. await clients.IdsAsync(tenantId, createdBy)];
    }

    public Task DeleteAsync(int tenantId, string[] ids)
    {
        return clients.DeleteManyAsync(ids);
    }
}
