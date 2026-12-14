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
/// The client table of DynamoDB in the Java format (decision 25). A client's portal is its <c>tenant_id</c> alone, as the
/// Java service has it. Lookups by client id are cached for <see cref="CacheDuration"/> on each node.
/// </summary>
public sealed class DynamoClients(IAmazonDynamoDB dynamoDb, string tableName, IFusionCache cache)
{
    /// <summary>The Java service's IDENTITY_AUTHORIZATION_CLIENT_CACHE_TTL default.</summary>
    public static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);

    // DynamoDB takes at most 25 requests in one BatchWriteItem.
    private const int BatchSize = 25;

    /// <summary>The item of the client, null when there is none.</summary>
    public async Task<IReadOnlyDictionary<string, AttributeValue>> GetAsync(string clientId, CancellationToken cancellationToken = default)
    {
        return await cache.GetOrSetAsync<IReadOnlyDictionary<string, AttributeValue>>(
            GetClientCacheKey(clientId),
            async (_, token) =>
            {
                var response = await dynamoDb.GetItemAsync(new GetItemRequest
                {
                    TableName = tableName,
                    Key = Key(clientId),
                    ConsistentRead = true
                }, token);

                return response.IsItemSet ? response.Item : null;
            },
            CacheDuration,
            cancellationToken);
    }

    /// <summary>Writes the item: a new client when <paramref name="create"/>, else one that must still be there.</summary>
    /// <exception cref="ConditionalCheckFailedException">The client is already there, or is gone.</exception>
    public async Task PutAsync(Dictionary<string, AttributeValue> item, bool create, CancellationToken cancellationToken = default)
    {
        await dynamoDb.PutItemAsync(new PutItemRequest
        {
            TableName = tableName,
            Item = item,
            ConditionExpression = create ? "attribute_not_exists(client_id)" : "attribute_exists(client_id)"
        }, cancellationToken);

        await cache.RemoveAndNotifyAsync(GetClientCacheKey(item[JavaClientItem.ClientId].S), cancellationToken);
    }

    /// <exception cref="ConditionalCheckFailedException">The client is gone.</exception>
    public async Task DeleteAsync(string clientId, CancellationToken cancellationToken = default)
    {
        await dynamoDb.DeleteItemAsync(new DeleteItemRequest
        {
            TableName = tableName,
            Key = Key(clientId),
            ConditionExpression = "attribute_exists(client_id)"
        }, cancellationToken);

        await cache.RemoveAndNotifyAsync(GetClientCacheKey(clientId), cancellationToken);
    }

    /// <summary>
    /// Up to <paramref name="count"/> clients of a portal, or of one creator when <paramref name="createdBy"/> is given, newest
    /// first by the Java <c>created_on</c> string. The last client of the previous page starts the next one.
    /// </summary>
    public async Task<List<IReadOnlyDictionary<string, AttributeValue>>> PageAsync(
        int tenantId, Guid? createdBy, DateTime? lastCreatedOn, string lastClientId, int count, CancellationToken cancellationToken = default)
    {
        var request = IndexQuery(tenantId, createdBy);
        request.ScanIndexForward = false;

        if (lastCreatedOn.HasValue && !string.IsNullOrEmpty(lastClientId))
        {
            request.ExclusiveStartKey = new Dictionary<string, AttributeValue>
            {
                [JavaClientItem.ClientId] = new() { S = lastClientId },
                [JavaClientItem.CreatedOn] = new() { S = JavaClientItem.FormatDate(lastCreatedOn.Value) },
                [createdBy.HasValue ? JavaClientItem.CreatedBy : JavaClientItem.TenantId] = request.ExpressionAttributeValues[":key"]
            };
        }
        else if (lastCreatedOn.HasValue)
        {
            request.KeyConditionExpression += " AND created_on < :last";
            request.ExpressionAttributeValues[":last"] = new AttributeValue { S = JavaClientItem.FormatDate(lastCreatedOn.Value) };
        }

        var items = new List<IReadOnlyDictionary<string, AttributeValue>>(count);
        do
        {
            // A page of the index ends at 1 MB as well: the logos are large.
            request.Limit = count - items.Count;
            var response = await dynamoDb.QueryAsync(request, cancellationToken);
            items.AddRange(response.Items ?? []);
            request.ExclusiveStartKey = response.LastEvaluatedKey;
        }
        while (items.Count < count && request.ExclusiveStartKey is { Count: > 0 });

        return items;
    }

    /// <summary>The number of clients of a portal, or of one creator.</summary>
    public async Task<int> CountAsync(int tenantId, Guid? createdBy, CancellationToken cancellationToken = default)
    {
        var request = IndexQuery(tenantId, createdBy);
        request.Select = Select.COUNT;

        var count = 0;
        do
        {
            var response = await dynamoDb.QueryAsync(request, cancellationToken);
            count += response.Count ?? 0;
            request.ExclusiveStartKey = response.LastEvaluatedKey;
        }
        while (request.ExclusiveStartKey is { Count: > 0 });

        return count;
    }

    /// <summary>The ids of the clients of a portal, or of one creator.</summary>
    public async Task<List<string>> IdsAsync(int tenantId, Guid? createdBy, CancellationToken cancellationToken = default)
    {
        var request = IndexQuery(tenantId, createdBy);
        request.ProjectionExpression = JavaClientItem.ClientId;

        var ids = new List<string>();
        do
        {
            var response = await dynamoDb.QueryAsync(request, cancellationToken);
            ids.AddRange((response.Items ?? []).Select(i => i[JavaClientItem.ClientId].S));
            request.ExclusiveStartKey = response.LastEvaluatedKey;
        }
        while (request.ExclusiveStartKey is { Count: > 0 });

        return ids;
    }

    /// <summary>Deletes the clients named by their ids, those already gone included.</summary>
    public async Task DeleteManyAsync(IReadOnlyCollection<string> clientIds, CancellationToken cancellationToken = default)
    {
        foreach (var batch in clientIds.Chunk(BatchSize))
        {
            var requests = batch.Select(id => new WriteRequest { DeleteRequest = new DeleteRequest { Key = Key(id) } }).ToList();

            // DynamoDB may leave part of a batch undone under load; what it leaves is sent again.
            for (var attempt = 0; requests.Count > 0; attempt++)
            {
                if (attempt > 0)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(50 * Math.Min(attempt, 20)), cancellationToken);
                }

                var response = await dynamoDb.BatchWriteItemAsync(new BatchWriteItemRequest
                {
                    RequestItems = new Dictionary<string, List<WriteRequest>> { [tableName] = requests }
                }, cancellationToken);

                requests = response.UnprocessedItems?.GetValueOrDefault(tableName) ?? [];
            }

            foreach (var id in batch)
            {
                await cache.RemoveAndNotifyAsync(GetClientCacheKey(id), cancellationToken);
            }
        }
    }

    // A client id is unique across every portal, and a token request does not know the portal: the key holds no tenant.
    public static string GetClientCacheKey(string clientId)
    {
        return "identityclient" + clientId;
    }

    // The creator index for one member, as the Java service lists a member's clients; the portal index otherwise.
    private QueryRequest IndexQuery(int tenantId, Guid? createdBy)
    {
        return new QueryRequest
        {
            TableName = tableName,
            IndexName = createdBy.HasValue ? DynamoClientTable.CreatorIndex : DynamoClientTable.TenantIndex,
            KeyConditionExpression = createdBy.HasValue ? "created_by = :key" : "tenant_id = :key",
            ExpressionAttributeValues = new Dictionary<string, AttributeValue>
            {
                [":key"] = createdBy.HasValue
                    ? new AttributeValue { S = createdBy.Value.ToString() }
                    : new AttributeValue { N = tenantId.ToString(CultureInfo.InvariantCulture) }
            }
        };
    }

    private static Dictionary<string, AttributeValue> Key(string clientId)
    {
        return new Dictionary<string, AttributeValue> { [JavaClientItem.ClientId] = new() { S = clientId } };
    }
}
