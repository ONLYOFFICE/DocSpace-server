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
namespace ASC.Identity.Tests.Stores;

/// <summary>
/// The conditional writes of <see cref="DynamoClients"/> over the real SDK client and <see cref="StubDynamoDb"/>: a write
/// whose answer was lost and that the SDK sent again is the caller's own, not another request's change; and what the
/// class reads past its cache. No DynamoDB is needed.
/// </summary>
public class DynamoClientsWriteTests
{
    private const string Table = "clients";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public enum Write
    {
        Create,
        Update,
        UpdateOfAnItemWithoutModifiedOn,
        Delete
    }

    /// <summary>The table applied the first send, its answer was lost, the SDK's second send is refused: the write succeeded.</summary>
    [Theory]
    [InlineData(Write.Create)]
    [InlineData(Write.Update)]
    [InlineData(Write.UpdateOfAnItemWithoutModifiedOn)]
    [InlineData(Write.Delete)]
    public async Task AWrite_WhoseAnswerWasLost_AndThatIsRefusedWhenSentAgain_Succeeds(Write write)
    {
        // Arrange
        JsonElement? stored = null;
        var stub = new StubDynamoDb
        {
            Answer = (operation, body, send) =>
            {
                if (operation == "GetItem")
                {
                    return StubDynamoDb.Item(stored);
                }

                if (send == 1)
                {
                    stored = body.GetProperty("Item");

                    throw StubDynamoDb.LostAnswer();
                }

                return StubDynamoDb.ConditionRefused();
            }
        };
        using var client = stub.CreateClient();
        var clients = NewClients(client);

        // Act
        await WriteAsync(clients, write);

        // Assert
        stub.Sends.Select(s => s.Operation).Should().Equal("PutItem", "PutItem", "GetItem");
        stub.Sends[2].Body.GetProperty("ConsistentRead").GetBoolean().Should().BeTrue();
    }

    /// <summary>The table holds another item, or none: the refusal is another request's change and reaches the caller.</summary>
    [Theory]
    [InlineData(Write.Create, true)]
    [InlineData(Write.Update, true)]
    [InlineData(Write.UpdateOfAnItemWithoutModifiedOn, true)]
    [InlineData(Write.Delete, true)]
    [InlineData(Write.Update, false)]
    [InlineData(Write.Delete, false)]
    public async Task AWrite_RefusedWhileTheTableHoldsSomethingElse_IsRefused(Write write, bool itemThere)
    {
        // Arrange
        using var other = JsonDocument.Parse("""{"client_id":{"S":"a"},"name":{"S":"changed by another request"}}""");
        var stub = new StubDynamoDb
        {
            Answer = (operation, _, _) => operation == "GetItem"
                ? StubDynamoDb.Item(itemThere ? other.RootElement : null)
                : StubDynamoDb.ConditionRefused()
        };
        using var client = stub.CreateClient();
        var clients = NewClients(client);

        // Act
        var act = () => WriteAsync(clients, write);

        // Assert
        await act.Should().ThrowAsync<ConditionalCheckFailedException>();
    }

    /// <summary>The read back did not answer: the outcome is unknown, which is not the refusal.</summary>
    [Fact]
    public async Task AWrite_Refused_WhoseReadBackFails_IsNeitherRefusedNorDone()
    {
        // Arrange
        var stub = new StubDynamoDb
        {
            Answer = (operation, _, _) => operation == "GetItem" ? StubDynamoDb.ServerError() : StubDynamoDb.ConditionRefused()
        };
        using var client = stub.CreateClient(maxRetries: 0);
        var clients = NewClients(client);

        // Act
        var act = () => WriteAsync(clients, Write.Update);

        // Assert
        (await act.Should().ThrowAsync<AmazonDynamoDBException>()).Which.Should().NotBeOfType<ConditionalCheckFailedException>();
    }

    /// <summary>An update is refused for a record of a removal, whichever of its two conditions it carries.</summary>
    [Theory]
    [InlineData(Write.Update)]
    [InlineData(Write.UpdateOfAnItemWithoutModifiedOn)]
    [InlineData(Write.Delete)]
    public async Task AnUpdateOrADelete_AsksThatTheItemIsNotARecordOfARemoval(Write write)
    {
        // Arrange
        var stub = new StubDynamoDb { Answer = (_, _, _) => StubDynamoDb.Json("{}") };
        using var client = stub.CreateClient();

        // Act
        await WriteAsync(NewClients(client), write);

        // Assert
        var condition = stub.Sends.Single().Body.GetProperty("ConditionExpression").GetString();
        condition.Should().Contain("attribute_exists(client_id)");
        (condition!.Contains("attribute_not_exists(removed_on)", StringComparison.Ordinal) || condition.Contains("modified_on = :read", StringComparison.Ordinal))
            .Should().BeTrue("a record of a removal has removed_on and no modified_on");
    }

    /// <summary>
    /// A lookup that found no client is cached; <see cref="DynamoClients.RecordAsync"/> reads the table, so a client
    /// written since is found, and with it <see cref="RemovedClientCleaner.MayClean"/> keeps its grants.
    /// </summary>
    [Fact]
    public async Task Record_ReadsPastTheCachedAnswerThatThereIsNoClient()
    {
        // Arrange
        using var item = JsonDocument.Parse(ItemJson());
        JsonElement? stored = null;
        var stub = new StubDynamoDb { Answer = (_, _, _) => StubDynamoDb.Item(stored) };
        using var client = stub.CreateClient();
        var clients = NewClients(client);
        (await clients.GetAsync("a", Ct)).Should().BeNull();
        stored = item.RootElement;

        // Act
        var cached = await clients.GetAsync("a", Ct);
        var record = await clients.RecordAsync("a", Ct);

        // Assert
        cached.Should().BeNull("the answer is kept for DynamoClients.CacheDuration");
        record.Should().Be(ClientRecord.Present);
        RemovedClientCleaner.MayClean(record, removedHere: false).Should().BeFalse();
        stub.Sends.Should().HaveCount(2);
    }

    [Theory]
    [InlineData("{}", ClientRecord.None)]
    [InlineData("""{"Item":{"client_id":{"S":"a"}}}""", ClientRecord.Present)]
    [InlineData("""{"Item":{"client_id":{"S":"a"},"removed_on":{"S":"2026-12-20T10:00Z[UTC]"}}}""", ClientRecord.Removed)]
    public async Task Record_TellsAClient_ARecordOfItsRemoval_AndNothing_Apart(string answer, ClientRecord expected)
    {
        var stub = new StubDynamoDb { Answer = (_, _, _) => StubDynamoDb.Json(answer) };
        using var client = stub.CreateClient();

        (await NewClients(client).RecordAsync("a", Ct)).Should().Be(expected);
    }

    /// <summary>A record of a removal is no client: the lookup answers as for an id the table does not hold.</summary>
    [Fact]
    public async Task Lookup_OfARecordOfARemoval_FindsNoClient()
    {
        var stub = new StubDynamoDb
        {
            Answer = (_, _, _) => StubDynamoDb.Json("""{"Item":{"client_id":{"S":"a"},"removed_on":{"S":"2026-12-20T10:00Z[UTC]"},"removal_id":{"S":"x"}}}""")
        };
        using var client = stub.CreateClient();

        (await NewClients(client).GetAsync("a", Ct)).Should().BeNull();
    }

    /// <summary>A delete writes the record in place of the client, in one conditional write; a portal's delete writes one per id.</summary>
    [Fact]
    public async Task Delete_WritesTheRecordOfTheRemoval_InPlaceOfTheClient()
    {
        // Arrange
        var stub = new StubDynamoDb { Answer = (_, _, _) => StubDynamoDb.Json("{}") };
        using var client = stub.CreateClient();
        var clients = NewClients(client);

        // Act
        await clients.DeleteAsync("a", Ct);
        await clients.DeleteManyAsync(["b"], Ct);

        // Assert
        stub.Sends.Select(s => s.Operation).Should().Equal("PutItem", "BatchWriteItem");
        var one = stub.Sends[0].Body.GetProperty("Item");
        one.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo("client_id", "removed_on", "removal_id");
        var many = stub.Sends[1].Body.GetProperty("RequestItems").GetProperty(Table)[0].GetProperty("PutRequest").GetProperty("Item");
        many.GetProperty("client_id").GetProperty("S").GetString().Should().Be("b");
        many.TryGetProperty("removed_on", out _).Should().BeTrue();
    }

    [Fact]
    public void SameItem_ComparesEveryAttribute_AndSetsWithoutOrder()
    {
        var written = Item();
        var same = Item();
        same["redirect_uris"] = new AttributeValue { SS = ["https://b.example/cb", "https://a.example/cb"] };
        var otherSecret = Item();
        otherSecret["client_secret"] = new AttributeValue { S = "another" };
        var disabled = Item();
        disabled["enabled"] = new AttributeValue { BOOL = false };
        var otherPortal = Item();
        otherPortal["tenant_id"] = new AttributeValue { N = "2" };
        var more = Item();
        more["logo"] = new AttributeValue { S = "data:" };
        var fewer = Item();
        fewer.Remove("name");
        var otherSet = Item();
        otherSet["redirect_uris"] = new AttributeValue { SS = ["https://a.example/cb"] };

        DynamoClients.SameItem(written, same).Should().BeTrue();
        DynamoClients.SameItem(written, otherSecret).Should().BeFalse();
        DynamoClients.SameItem(written, disabled).Should().BeFalse();
        DynamoClients.SameItem(written, otherPortal).Should().BeFalse();
        DynamoClients.SameItem(written, more).Should().BeFalse();
        DynamoClients.SameItem(written, fewer).Should().BeFalse();
        DynamoClients.SameItem(written, otherSet).Should().BeFalse();
    }

    private static Task WriteAsync(DynamoClients clients, Write write)
    {
        var item = Item();

        return write switch
        {
            Write.Create => clients.PutAsync(item, create: true, cancellationToken: Ct),
            Write.Update => clients.PutAsync(item, create: false, "2026-12-01T10:00Z[UTC]", Ct),
            Write.UpdateOfAnItemWithoutModifiedOn => clients.PutAsync(item, create: false, readModifiedOn: null, Ct),
            _ => clients.DeleteAsync("a", Ct)
        };
    }

    private static DynamoClients NewClients(IAmazonDynamoDB client)
    {
        return new DynamoClients(client, Table, IdentityDynamoDb.NewCache(), NullLogger.Instance);
    }

    private static Dictionary<string, AttributeValue> Item()
    {
        return new Dictionary<string, AttributeValue>
        {
            ["client_id"] = new() { S = "a" },
            ["tenant_id"] = new() { N = "1" },
            ["name"] = new() { S = "client" },
            ["client_secret"] = new() { S = "secret" },
            ["enabled"] = new() { BOOL = true },
            ["redirect_uris"] = new() { SS = ["https://a.example/cb", "https://b.example/cb"] },
            ["modified_on"] = new() { S = "2026-12-20T10:00Z[UTC]" }
        };
    }

    private static string ItemJson()
    {
        return """{"client_id":{"S":"a"},"tenant_id":{"N":"1"},"name":{"S":"client"}}""";
    }
}
