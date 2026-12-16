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

/// <summary>
/// The Java service's client table as its schema_v2.json describes it: the key client_id, the indexes
/// tenant-created-index and creator-created-index, newest last by created_on.
/// </summary>
public static class DynamoClientTable
{
    public const string TenantIndex = "tenant-created-index";
    public const string CreatorIndex = "creator-created-index";

    private const int ActiveChecks = 60;
    private static readonly TimeSpan _activeCheckDelay = TimeSpan.FromMilliseconds(500);

    /// <summary>Creates the table when it is missing and waits until it is active; another node creating it at the same time is fine.</summary>
    public static async Task EnsureAsync(IAmazonDynamoDB client, string tableName, CancellationToken cancellationToken)
    {
        try
        {
            await client.CreateTableAsync(CreateRequest(tableName), cancellationToken);
        }
        catch (ResourceInUseException)
        {
            // The table is there already.
        }

        for (var check = 1; ; check++)
        {
            var table = await client.DescribeTableAsync(tableName, cancellationToken);
            if (table.Table.TableStatus == TableStatus.ACTIVE)
            {
                return;
            }

            if (check == ActiveChecks)
            {
                throw new TimeoutException($"The DynamoDB table {tableName} is not active after {ActiveChecks} checks.");
            }

            await Task.Delay(_activeCheckDelay, cancellationToken);
        }
    }

    internal static CreateTableRequest CreateRequest(string tableName)
    {
        return new CreateTableRequest
        {
            TableName = tableName,
            BillingMode = BillingMode.PAY_PER_REQUEST,
            KeySchema = [new KeySchemaElement("client_id", KeyType.HASH)],
            AttributeDefinitions =
            [
                new AttributeDefinition("client_id", ScalarAttributeType.S),
                new AttributeDefinition("tenant_id", ScalarAttributeType.N),
                new AttributeDefinition("created_by", ScalarAttributeType.S),
                new AttributeDefinition("created_on", ScalarAttributeType.S)
            ],
            GlobalSecondaryIndexes =
            [
                Index(TenantIndex, "tenant_id"),
                Index(CreatorIndex, "created_by")
            ]
        };
    }

    private static GlobalSecondaryIndex Index(string name, string hashKey)
    {
        return new GlobalSecondaryIndex
        {
            IndexName = name,
            KeySchema = [new KeySchemaElement(hashKey, KeyType.HASH), new KeySchemaElement("created_on", KeyType.RANGE)],
            Projection = new Projection { ProjectionType = ProjectionType.ALL }
        };
    }
}
