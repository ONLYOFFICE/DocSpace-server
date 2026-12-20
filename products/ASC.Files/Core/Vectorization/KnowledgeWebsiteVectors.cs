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

namespace ASC.Files.Core.Vectorization;

/// <summary>
/// The index of the chunks of the pages of Knowledge room websites: its name, its collection, the deletes of
/// the chunks and the heartbeat key of the indexing of one website.
/// </summary>
[Singleton]
public class KnowledgeWebsiteVectors(VectorStore vectorStore)
{
    public const string IndexName = "knowledge_website_embeddings";

    public VectorStoreCollection<WebsiteChunk> GetCollection(VectorCollectionOptions options)
    {
        return vectorStore.GetCollection<WebsiteChunk>(IndexName, options);
    }

    public static string GetHeartBeatKey(int websiteId)
    {
        return $"knowledge_website_vectorization_{websiteId}";
    }

    public async Task DeleteByWebsiteAsync(int tenantId, int websiteId, CancellationToken cancellationToken = default)
    {
        var collection = GetCollection(null);
        if (!await collection.ExistsAsync(cancellationToken))
        {
            return;
        }

        await collection.DeleteAsync(
            new VectorSearchOptions<WebsiteChunk>
            {
                Filter = x => x.TenantId == tenantId && x.WebsiteId == websiteId
            },
            cancellationToken);
    }

    public async Task DeleteByRoomsAsync(int tenantId, IReadOnlyCollection<int> roomIds, CancellationToken cancellationToken = default)
    {
        if (roomIds.Count == 0)
        {
            return;
        }

        var collection = GetCollection(null);
        if (!await collection.ExistsAsync(cancellationToken))
        {
            return;
        }

        await collection.DeleteAsync(
            new VectorSearchOptions<WebsiteChunk>
            {
                Filter = x => x.TenantId == tenantId && roomIds.Contains(x.RoomId)
            },
            cancellationToken);
    }
}
