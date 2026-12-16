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

using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;

using ASC.Identity.Clients;
using ASC.Identity.Core.EF.Model;

using FluentAssertions;

namespace ASC.Identity.Tests.Stores;

/// <summary>The client table of DynamoDB local through <see cref="DynamoClients"/>: lists, counts, deletes and the cache.</summary>
public sealed class DynamoClientsTests : IAsyncLifetime
{
    // With a fraction, as clients are made: a whole minute is written without its seconds and sorts as the later string.
    private static readonly DateTime _start = new DateTime(2026, 12, 14, 10, 0, 0, DateTimeKind.Utc).AddTicks(1_234_560);

    // A portal id no other class of the run writes.
    private readonly int _tenantId = Random.Shared.Next(1_000_000, int.MaxValue);
    private IAmazonDynamoDB? _client;
    private string _tableName = "";

    private IAmazonDynamoDB Client => _client!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        if (string.IsNullOrEmpty(IdentityDynamoDb.ServiceUrl))
        {
            return;
        }

        _client = IdentityDynamoDb.CreateClient();
        _tableName = await IdentityDynamoDb.CreateTableAsync(_client, Ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (_client == null)
        {
            return;
        }

        await _client.DeleteTableAsync(_tableName, Ct);
        _client.Dispose();
    }

    [Fact]
    public async Task Page_IsNewestFirst_ThroughThePortalIndex_AndGoesOnAfterTheLastClient()
    {
        IdentityDynamoDb.SkipWithoutDynamoDb();
        var clients = NewClients();
        var ids = await PutAsync(clients, 5, Guid.NewGuid());
        await PutAsync(clients, 1, Guid.NewGuid(), tenantId: _tenantId + 1);

        var first = await clients.PageAsync(_tenantId, null, null, null, 2, Ct);
        var last = JavaClientItem.FromItem(first[^1]);
        var second = await clients.PageAsync(_tenantId, null, last.CreatedOn, last.ClientId, 2, Ct);
        var third = await clients.PageAsync(_tenantId, null, JavaClientItem.FromItem(second[^1]).CreatedOn, JavaClientItem.FromItem(second[^1]).ClientId, 2, Ct);

        first.Concat(second).Concat(third).Select(i => i["client_id"].S).Should().Equal(ids.AsEnumerable().Reverse());
    }

    [Fact]
    public async Task Page_OfACreator_GoesThroughTheCreatorIndex()
    {
        IdentityDynamoDb.SkipWithoutDynamoDb();
        var clients = NewClients();
        var creator = Guid.NewGuid();
        var mine = await PutAsync(clients, 3, creator);
        await PutAsync(clients, 2, Guid.NewGuid());

        var page = await clients.PageAsync(_tenantId, creator, null, null, 10, Ct);

        page.Select(i => i["client_id"].S).Should().Equal(mine.AsEnumerable().Reverse());
    }

    /// <summary>The Java service may write nanoseconds; the cursor read from them is cut to the tick and still passes the client.</summary>
    [Fact]
    public async Task Page_AfterAClientTheJavaServiceWroteInNanoseconds_DoesNotRepeatIt()
    {
        IdentityDynamoDb.SkipWithoutDynamoDb();
        var clients = NewClients();
        var older = await PutAsync(clients, 1, Guid.NewGuid());
        var java = Item(Guid.NewGuid().ToString(), _tenantId, Guid.NewGuid(), _start.AddHours(1));
        java["created_on"] = new AttributeValue { S = "2026-12-14T11:00:00.123456789Z[UTC]" };
        await clients.PutAsync(java, create: true, cancellationToken: Ct);

        var cursor = JavaClientItem.FromItem(java);
        var next = await clients.PageAsync(_tenantId, null, cursor.CreatedOn, cursor.ClientId, 10, Ct);

        next.Select(i => i["client_id"].S).Should().Equal(older);
    }

    /// <summary>Clients made in the same microsecond are told apart by the client id of the cursor.</summary>
    [Fact]
    public async Task Page_AfterAClient_KeepsTheOtherClientOfTheSameMoment()
    {
        IdentityDynamoDb.SkipWithoutDynamoDb();
        var clients = NewClients();
        var creator = Guid.NewGuid();
        string[] ids = [Guid.NewGuid().ToString(), Guid.NewGuid().ToString()];
        foreach (var id in ids)
        {
            await clients.PutAsync(Item(id, _tenantId, creator, _start), create: true, cancellationToken: Ct);
        }

        var first = JavaClientItem.FromItem((await clients.PageAsync(_tenantId, null, null, null, 1, Ct)).Single());
        var second = await clients.PageAsync(_tenantId, null, first.CreatedOn, first.ClientId, 1, Ct);

        second.Select(i => i["client_id"].S).Should().Equal(ids.Where(id => id != first.ClientId));
    }

    [Fact]
    public async Task CountAndIds_AreThePortalsOrTheCreators()
    {
        IdentityDynamoDb.SkipWithoutDynamoDb();
        var clients = NewClients();
        var creator = Guid.NewGuid();
        var mine = await PutAsync(clients, 2, creator);
        var others = await PutAsync(clients, 3, Guid.NewGuid());

        (await clients.CountAsync(_tenantId, null, Ct)).Should().Be(5);
        (await clients.CountAsync(_tenantId, creator, Ct)).Should().Be(2);
        (await clients.IdsAsync(_tenantId, null, Ct)).Should().BeEquivalentTo(mine.Concat(others));
        (await clients.IdsAsync(_tenantId, creator, Ct)).Should().BeEquivalentTo(mine);
    }

    [Fact]
    public async Task DeleteMany_DeletesMoreThanOneBatch()
    {
        IdentityDynamoDb.SkipWithoutDynamoDb();
        var clients = NewClients();
        var ids = await PutAsync(clients, 30, Guid.NewGuid());
        var kept = await PutAsync(clients, 1, Guid.NewGuid(), tenantId: _tenantId + 2);

        await clients.DeleteManyAsync(ids, Ct);

        (await clients.CountAsync(_tenantId, null, Ct)).Should().Be(0);
        (await clients.GetAsync(kept[0], Ct)).Should().NotBeNull();
    }

    /// <summary>DynamoDB reads at most 100 keys in one BatchGetItem: more ids go in more requests.</summary>
    [Fact]
    public async Task GetMany_ReadsMoreThanOneRequestHolds_AndLeavesOutTheIdsThatAreGone()
    {
        IdentityDynamoDb.SkipWithoutDynamoDb();
        var clients = NewClients();
        var ids = await PutAsync(clients, 101, Guid.NewGuid());
        var gone = Guid.NewGuid().ToString();

        var items = await clients.GetManyAsync([.. ids, gone, ids[0]], Ct);

        items.Select(i => JavaClientItem.FromItem(i).ClientId).Should().BeEquivalentTo(ids);
    }

    [Fact]
    public async Task Writes_AreRefused_ForAClientThatIsThere_OrGone()
    {
        IdentityDynamoDb.SkipWithoutDynamoDb();
        var clients = NewClients();
        var item = Item(Guid.NewGuid().ToString(), _tenantId, Guid.NewGuid(), _start);
        await clients.PutAsync(item, create: true, cancellationToken: Ct);

        await FluentActions.Awaiting(() => clients.PutAsync(item, create: true, cancellationToken: Ct)).Should().ThrowAsync<ConditionalCheckFailedException>();
        await clients.DeleteAsync(item["client_id"].S, Ct);
        await FluentActions.Awaiting(() => clients.PutAsync(item, create: false, item["modified_on"].S, Ct)).Should().ThrowAsync<ConditionalCheckFailedException>();
        await FluentActions.Awaiting(() => clients.DeleteAsync(item["client_id"].S, Ct)).Should().ThrowAsync<ConditionalCheckFailedException>();
    }

    [Fact]
    public async Task Lookup_IsCached_AndAWriteThroughTheTableEvictsIt()
    {
        IdentityDynamoDb.SkipWithoutDynamoDb();
        var clients = NewClients();
        var item = Item(Guid.NewGuid().ToString(), _tenantId, Guid.NewGuid(), _start);
        await clients.PutAsync(item, create: true, cancellationToken: Ct);
        (await clients.GetAsync(item["client_id"].S, Ct))!["name"].S.Should().Be("client");

        // Behind the cache's back: the cached item is still answered.
        item["name"] = new AttributeValue { S = "renamed" };
        await Client.PutItemAsync(_tableName, item, Ct);
        (await clients.GetAsync(item["client_id"].S, Ct))!["name"].S.Should().Be("client");

        var read = item["modified_on"].S;
        item["name"] = new AttributeValue { S = "renamed again" };
        await clients.PutAsync(item, create: false, read, Ct);
        (await clients.GetAsync(item["client_id"].S, Ct))!["name"].S.Should().Be("renamed again");
    }

    /// <summary>An update of an item read before another update changed it is refused, as a concurrency token is in the database.</summary>
    [Fact]
    public async Task Update_OfAnItemChangedSinceItWasRead_IsRefused()
    {
        IdentityDynamoDb.SkipWithoutDynamoDb();
        var clients = NewClients();
        var item = Item(Guid.NewGuid().ToString(), _tenantId, Guid.NewGuid(), _start);
        await clients.PutAsync(item, create: true, cancellationToken: Ct);
        var read = item["modified_on"].S;

        item["modified_on"] = new AttributeValue { S = JavaClientItem.FormatDate(_start.AddSeconds(1)) };
        await clients.PutAsync(item, create: false, read, Ct);

        item["modified_on"] = new AttributeValue { S = JavaClientItem.FormatDate(_start.AddSeconds(2)) };
        await FluentActions.Awaiting(() => clients.PutAsync(item, create: false, read, Ct)).Should().ThrowAsync<ConditionalCheckFailedException>();
    }

    private DynamoClients NewClients()
    {
        return new DynamoClients(Client, _tableName, IdentityDynamoDb.NewCache());
    }

    // Clients a second apart, in the order made.
    private async Task<List<string>> PutAsync(DynamoClients clients, int count, Guid creator, int? tenantId = null)
    {
        var ids = new List<string>();
        for (var i = 0; i < count; i++)
        {
            var id = Guid.NewGuid().ToString();
            await clients.PutAsync(Item(id, tenantId ?? _tenantId, creator, _start.AddSeconds(i)), create: true, cancellationToken: Ct);
            ids.Add(id);
        }

        return ids;
    }

    private static Dictionary<string, AttributeValue> Item(string clientId, int tenantId, Guid creator, DateTime createdOn)
    {
        return JavaClientItem.ToItem(new OAuthApplication
        {
            ClientId = clientId,
            TenantId = tenantId,
            DisplayName = "client",
            RedirectUris = """["https://a.example/cb"]""",
            Permissions = """["scp:files:read"]""",
            IsPublic = true,
            Enabled = true,
            CreatedOn = createdOn,
            CreatedBy = creator
        });
    }
}
