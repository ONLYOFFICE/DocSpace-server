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
using ASC.Identity.Settings;

using FluentAssertions;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace ASC.Identity.Tests.Stores;

/// <summary>
/// The client table on a DynamoDB local, whose address is in IDENTITY_TESTS_DYNAMODB
/// (docker run -p 8000:8000 amazon/dynamodb-local:3.0.0 -jar DynamoDBLocal.jar -inMemory -sharedDb).
/// </summary>
public sealed class DynamoClientTableTests : IAsyncLifetime
{
    private static readonly string? _serviceUrl = Environment.GetEnvironmentVariable("IDENTITY_TESTS_DYNAMODB");

    private readonly string _tableName = "identity-tests-" + Guid.NewGuid().ToString("N");
    private IAmazonDynamoDB? _client;

    private IAmazonDynamoDB Client => _client!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        if (!string.IsNullOrEmpty(_serviceUrl))
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["identity:dynamodb:serviceUrl"] = _serviceUrl,
                    ["identity:dynamodb:accessKey"] = "local",
                    ["identity:dynamodb:secretKey"] = "local"
                })
                .Build();

            _client = IdentitySettings.Read(configuration, NullLogger.Instance).DynamoDb.CreateClient();
        }

        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        if (_client == null)
        {
            return;
        }

        try
        {
            await _client.DeleteTableAsync(_tableName, Ct);
        }
        catch (ResourceNotFoundException)
        {
        }

        _client.Dispose();
    }

    [Fact]
    public async Task Ensure_CreatesTheJavaSchema_AndASecondCallLeavesTheTableAsItIs()
    {
        SkipWithoutDynamoDb();

        await DynamoClientTable.EnsureAsync(Client, _tableName, Ct);
        await DynamoClientTable.EnsureAsync(Client, _tableName, Ct);

        var table = (await Client.DescribeTableAsync(_tableName, Ct)).Table;
        table.TableStatus.Should().Be(TableStatus.ACTIVE);
        table.KeySchema.Should().ContainSingle(k => k.AttributeName == "client_id" && k.KeyType == KeyType.HASH);
        table.AttributeDefinitions.ToDictionary(a => a.AttributeName, a => a.AttributeType.Value).Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["client_id"] = "S",
            ["tenant_id"] = "N",
            ["created_by"] = "S",
            ["created_on"] = "S"
        });
        table.GlobalSecondaryIndexes.ToDictionary(i => i.IndexName, i => string.Join(",", i.KeySchema.Select(k => $"{k.AttributeName}:{k.KeyType.Value}")))
            .Should().BeEquivalentTo(new Dictionary<string, string>
            {
                [DynamoClientTable.TenantIndex] = "tenant_id:HASH,created_on:RANGE",
                [DynamoClientTable.CreatorIndex] = "created_by:HASH,created_on:RANGE"
            });
        table.GlobalSecondaryIndexes.Should().OnlyContain(i => i.Projection.ProjectionType == ProjectionType.ALL);
    }

    /// <summary>What EnsureAsync relies on when another node created the table first.</summary>
    [Fact]
    public async Task CreatingATableThatExists_ThrowsResourceInUse()
    {
        SkipWithoutDynamoDb();
        await Client.CreateTableAsync(DynamoClientTable.CreateRequest(_tableName), Ct);

        var again = () => Client.CreateTableAsync(DynamoClientTable.CreateRequest(_tableName), Ct);

        await again.Should().ThrowAsync<ResourceInUseException>();
    }

    private static void SkipWithoutDynamoDb()
    {
        Assert.SkipWhen(string.IsNullOrEmpty(_serviceUrl), "IDENTITY_TESTS_DYNAMODB is not set");
    }
}
