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

namespace ASC.Identity.Tests.Clients;

/// <summary>
/// Every test of <see cref="ClientsApiTests"/> with the clients in the DynamoDB table (identity:clients:store dynamodb):
/// DynamoDB local in IDENTITY_TESTS_DYNAMODB, the grants in the database of IDENTITY_TESTS_MYSQL. A table of its own per
/// class; the nodes a test starts share one cache, as the nodes of a service share their invalidations.
/// </summary>
[Collection(IdentityDatabase.Collection)]
public sealed class ClientsApiDynamoDbTests : ClientsApiTests
{
    private const string JavaSecret = "clients-api-tests-encryption-secret";

    private IAmazonDynamoDB? _dynamoDb;
    private DynamoClients? _clients;
    private string _tableName = "";

    /// <summary>The run is on the table: a client the API creates is an item there, with the secret the Java service reads.</summary>
    [Fact]
    public async Task CreatedClient_IsAnItemOfTheTable_WithTheJavaEncryptedSecret()
    {
        SkipWithoutStores();
        var (id, secret) = await CreateAsync(NewUser());

        var item = await _dynamoDb!.GetItemAsync(_tableName, new() { ["client_id"] = new() { S = id } }, TestContext.Current.CancellationToken);

        item.IsItemSet.Should().BeTrue();
        JavaCiphertext.Decrypt(item.Item["client_secret"].S, JavaSecret).Should().Be(secret);
    }

    /// <summary>
    /// A client of a portal of another region is an item of the shared table this region has no portal or user for:
    /// its public information, the consent, the code and the token exchange, the consents list and the revocation go
    /// by its client id, as the Java service serves it from its replica; its portal's operations stay out of reach.
    /// </summary>
    [Fact]
    public async Task ClientOfAnotherRegion_IsServed_ByItsClientId()
    {
        SkipWithoutStores();
        const string secret = "secret-of-another-region";
        var id = Guid.NewGuid().ToString();
        _foreignClientIds.Add(id);
        await _clients!.PutAsync(JavaClientItem.ToItem(new OAuthApplication
        {
            ClientId = id,
            // No portal of this database has the id or the creator.
            TenantId = int.MaxValue - Random.Shared.Next(1000),
            CreatedBy = Guid.NewGuid(),
            CreatedOn = DateTime.UtcNow,
            DisplayName = "Client of another region",
            ClientSecret = JavaCiphertext.Encrypt(secret, JavaSecret),
            RedirectUris = $"[\"{RedirectUri}\"]",
            Permissions = $"[\"scp:{_scope}\"]",
            IsPublic = true,
            Enabled = true
        }), create: true, cancellationToken: TestContext.Current.CancellationToken);
        var user = NewUser();
        var query = $"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_scope}&state=abc";

        using var info = await Send(HttpMethod.Get, $"{Clients}/{id}/public/info", null);
        using var consented = await Consent(id, await StateAsync(query, user), user, _scope);
        var code = QueryHelpers.ParseQuery(new Uri(Location(consented)).Query)["code"].ToString();
        using var token = await Token(CodeGrant(id, secret, code));
        using var listed = await Send(HttpMethod.Get, $"{Clients}/consents?limit=10", user);
        using var asAdmin = await Send(HttpMethod.Get, $"{Clients}/{id}", NewUser(), isAdmin: true);
        using var revoked = await Send(HttpMethod.Delete, $"{Clients}/{id}/revoke", user);
        using var listedAfter = await Send(HttpMethod.Get, $"{Clients}/consents?limit=10", user);

        info.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(info)).GetProperty("name").GetString().Should().Be("Client of another region");
        Location(consented).Should().StartWith($"{RedirectUri}?code=");
        token.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(token)).GetProperty("access_token").GetString().Should().NotBeNullOrEmpty();
        (await Json(listed)).GetProperty("data").EnumerateArray().Select(c => c.GetProperty("client").GetProperty("client_id").GetString()).Should().Equal(id);
        asAdmin.StatusCode.Should().Be(HttpStatusCode.NotFound, "the client is not of the admin's portal");
        revoked.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(listedAfter)).GetProperty("data").EnumerateArray().Should().BeEmpty();
    }

    /// <summary>Another region deleted the client: a token request for it removes the grants it left here.</summary>
    [Fact]
    public async Task TokenRequest_ForAClientGone_RemovesItsGrantsOlderThanTheGrace()
    {
        SkipWithoutStores();
        // Arrange
        var (clientId, secret) = await CreateAsync(NewUser());
        await ConsentAsync(NewUser(), clientId, DateTime.UtcNow.AddHours(-1), _scope);
        var applicationId = await RemoveBehindTheServiceAsync(clientId);

        // Act
        using var response = await Token(new()
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = "unknown",
            ["client_id"] = clientId,
            ["client_secret"] = secret
        });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await GrantsRemovedAsync(applicationId)).Should().BeTrue();
    }

    /// <summary>Another region deleted the client: an authorization request for it removes the grants it left here.</summary>
    [Fact]
    public async Task AuthorizationRequest_ForAClientGone_RemovesItsGrantsOlderThanTheGrace()
    {
        SkipWithoutStores();
        // Arrange
        var member = NewUser();
        var (clientId, _) = await CreateAsync(NewUser());
        await ConsentAsync(member, clientId, DateTime.UtcNow.AddHours(-1), _scope);
        var applicationId = await RemoveBehindTheServiceAsync(clientId);

        // Act
        using var response = await Authorize($"response_type=code&client_id={clientId}&redirect_uri={RedirectUri}&scope={_scope}", member);

        // Assert
        Location(response).Should().Contain("error=client_not_found_error");
        (await GrantsRemovedAsync(applicationId)).Should().BeTrue();
    }

    /// <summary>
    /// A table that is not the one the grants were written for has none of their clients and no record of a removal: a
    /// lookup that finds no client there leaves the grants alone.
    /// </summary>
    [Fact]
    public async Task Lookups_ForAClientTheTableHasNoRecordOf_KeepItsGrants()
    {
        SkipWithoutStores();
        // Arrange
        var member = NewUser();
        var (clientId, secret) = await CreateAsync(NewUser());
        await ConsentAsync(member, clientId, DateTime.UtcNow.AddHours(-1), _scope);
        await _clients!.GetAsync(clientId, TestContext.Current.CancellationToken);
        await _dynamoDb!.DeleteItemAsync(_tableName, new() { ["client_id"] = new() { S = clientId } }, TestContext.Current.CancellationToken);
        _foreignClientIds.Add(clientId);

        // Act
        using var listed = await Send(HttpMethod.Get, $"{Clients}/consents?limit=50", member);
        using var token = await Token(new()
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = "unknown",
            ["client_id"] = clientId,
            ["client_secret"] = secret
        });
        await CleanAsync(clientId, removedHere: false);

        // Assert
        listed.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(listed)).GetProperty("data").GetArrayLength().Should().Be(0);
        (await GrantCountAsync(clientId)).Should().Be(1);
    }

    /// <summary>
    /// The last check before the grants go reads the table, not the cached answer: a client written after a node cached
    /// that there is none keeps its grants.
    /// </summary>
    [Fact]
    public async Task Cleanup_KeepsTheGrantsOfAClientWrittenAfterACachedAnswerThatThereIsNone()
    {
        SkipWithoutStores();
        // Arrange
        var (clientId, _) = await CreateAsync(NewUser());
        await ConsentAsync(NewUser(), clientId, DateTime.UtcNow.AddHours(-1), _scope);
        var key = new Dictionary<string, AttributeValue> { ["client_id"] = new() { S = clientId } };
        var item = (await _dynamoDb!.GetItemAsync(_tableName, key, TestContext.Current.CancellationToken)).Item;
        await _clients!.DeleteAsync(clientId, TestContext.Current.CancellationToken);
        (await _clients.GetAsync(clientId, TestContext.Current.CancellationToken)).Should().BeNull();
        await _dynamoDb.PutItemAsync(_tableName, item, TestContext.Current.CancellationToken);

        // Act
        (await _clients.GetAsync(clientId, TestContext.Current.CancellationToken)).Should().BeNull("the nodes still hold the answer that the client is gone");
        await CleanAsync(clientId, removedHere: false);

        // Assert
        (await GrantCountAsync(clientId)).Should().Be(1);
    }

    private protected override bool StoreKeepsRemovalRecords => true;

    /// <summary>The table keeps the secret as the Java service did: one value, encrypted with its secret, for the check and the API.</summary>
    private protected override void StoredSecretShouldBe(OAuthApplication application, string secret)
    {
        application.EncryptedSecret.Should().Be(application.ClientSecret);
        JavaCiphertext.Decrypt(application.ClientSecret!, JavaSecret).Should().Be(secret);
    }

    /// <summary>The table has one secret attribute; the write goes through the service's own client, which drops its cached copy.</summary>
    private protected override async Task SetStoredSecretBehindTheServiceAsync(string clientId, string? value)
    {
        var item = new Dictionary<string, AttributeValue>(await _clients!.GetAsync(clientId, TestContext.Current.CancellationToken));
        if (value == null)
        {
            item.Remove(JavaClientItem.ClientSecret);
        }
        else
        {
            item[JavaClientItem.ClientSecret] = new AttributeValue { S = value };
        }

        await _clients.PutAsync(item, create: false, item.TryGetValue(JavaClientItem.ModifiedOn, out var modifiedOn) ? modifiedOn.S : null, TestContext.Current.CancellationToken);
    }

    private protected override async Task<string> RemoveBehindTheServiceAsync(string clientId)
    {
        // The application id of a client in the table is its client id. The delete leaves the record of the removal, as
        // the delete of another region does.
        await _clients!.DeleteAsync(clientId, TestContext.Current.CancellationToken);
        _foreignClientIds.Add(clientId);

        return clientId;
    }

    protected override bool StoresAvailable => base.StoresAvailable && !string.IsNullOrEmpty(IdentityDynamoDb.ServiceUrl);

    protected override Dictionary<string, string?> StoreSettings => new()
    {
        ["identity:clients:store"] = "dynamodb",
        ["identity:dynamodb:table"] = _tableName,
        ["identity:dynamodb:serviceUrl"] = IdentityDynamoDb.ServiceUrl,
        ["identity:dynamodb:accessKey"] = "local",
        ["identity:dynamodb:secretKey"] = "local",
        ["identity:dynamodb:encryptionSecret"] = JavaSecret
    };

    protected override void SkipWithoutStores()
    {
        base.SkipWithoutStores();
        IdentityDynamoDb.SkipWithoutDynamoDb();
    }

    protected override async ValueTask PrepareStoreAsync()
    {
        _dynamoDb = IdentityDynamoDb.CreateClient();
        _tableName = await IdentityDynamoDb.CreateTableAsync(_dynamoDb, TestContext.Current.CancellationToken);
        _clients = new DynamoClients(_dynamoDb, _tableName, IdentityDynamoDb.NewCache(), NullLogger.Instance);
    }

    protected override async ValueTask DisposeStoreAsync()
    {
        if (_dynamoDb == null)
        {
            return;
        }

        await _dynamoDb.DeleteTableAsync(_tableName, TestContext.Current.CancellationToken);
        _dynamoDb.Dispose();
    }

    protected override void AddStoreServices(IServiceCollection services)
    {
        services.AddSingleton(_clients!);
    }
}
