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

using ASC.Identity.Clients;
using ASC.Identity.Core.Migration;
using ASC.Identity.Tests.Stores;

using FluentAssertions;

using Microsoft.Extensions.DependencyInjection;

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
        _clients = new DynamoClients(_dynamoDb, _tableName, IdentityDynamoDb.NewCache());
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
