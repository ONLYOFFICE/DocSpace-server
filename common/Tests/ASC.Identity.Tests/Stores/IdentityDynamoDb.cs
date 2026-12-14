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
using Amazon.Runtime;

using ASC.Identity.Clients;

using ZiggyCreatures.Caching.Fusion;

namespace ASC.Identity.Tests.Stores;

/// <summary>
/// A DynamoDB local for the client table, its address in IDENTITY_TESTS_DYNAMODB
/// (docker run -p 8000:8000 amazon/dynamodb-local:3.0.0 -jar DynamoDBLocal.jar -inMemory -sharedDb).
/// </summary>
public static class IdentityDynamoDb
{
    public static readonly string? ServiceUrl = Environment.GetEnvironmentVariable("IDENTITY_TESTS_DYNAMODB");

    public static void SkipWithoutDynamoDb()
    {
        Assert.SkipWhen(string.IsNullOrEmpty(ServiceUrl), "IDENTITY_TESTS_DYNAMODB is not set");
    }

    public static IAmazonDynamoDB CreateClient()
    {
        return new AmazonDynamoDBClient(new BasicAWSCredentials("local", "local"),
            new AmazonDynamoDBConfig { ServiceURL = ServiceUrl, AuthenticationRegion = "us-east-1" });
    }

    /// <summary>A table of its own for a test class, with the Java schema.</summary>
    public static async Task<string> CreateTableAsync(IAmazonDynamoDB client, CancellationToken cancellationToken)
    {
        var tableName = "identity-tests-" + Guid.NewGuid().ToString("N");
        await DynamoClientTable.EnsureAsync(client, tableName, cancellationToken);

        return tableName;
    }

    public static IFusionCache NewCache()
    {
        return new FusionCache(new FusionCacheOptions());
    }
}
