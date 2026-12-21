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

namespace ASC.AI.Core.Knowledge;

[Scope]
public class KnowledgeSearchEngine(
    TenantManager tenantManager,
    VectorStore vectorStore,
    EmbeddingGeneratorFactory embeddingGeneratorFactory,
    FilesLinkUtility filesLinkUtility)
{
    private const int ResultCount = 5;
    private const int SemanticCandidates = 100;

    private static readonly string[] _indexNames = [Chunk.IndexName, KnowledgeWebsiteVectors.IndexName];

    public async Task<List<KnowledgeSearchResult>> SearchAsync(Folder<int> chatFolder, IReadOnlyCollection<int> roomIds, string query)
    {
        query = query.Trim();

        ArgumentException.ThrowIfNullOrEmpty(query);

        if (roomIds.Count == 0)
        {
            return [];
        }

        var tenantId = tenantManager.GetCurrentTenantId();

        var generator = await embeddingGeneratorFactory.CreateAsync(chatFolder);
        var embedding = await generator.GenerateAsync(query);

        var searchQuery = new HybridSearchQuery<KnowledgeChunk>
        {
            VectorField = x => x.Embedding!,
            Vector = embedding.Vector.ToArray(),
            LexicalQuery = query,
            LexicalFields = [x => x.Title, x => x.TextEmbedding],
            Top = ResultCount,
            K = SemanticCandidates,
            Filter = x => x.TenantId == tenantId && roomIds.Contains(x.RoomId)
        };

        return await vectorStore.GetSearchView<KnowledgeChunk>(_indexNames)
            .HybridSearchAsync(searchQuery)
            .Select(x => new KnowledgeSearchResult
            {
                Title = x.Title,
                Text = x.TextEmbedding,
                Url = x.Url ?? filesLinkUtility.GetFileWebEditorUrl(x.FileId!.Value),
                FileId = x.FileId
            })
            .ToListAsync();
    }
}

public class KnowledgeSearchResult
{
    public required string Title { get; init; }
    public required string Text { get; init; }
    public required string Url { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? FileId { get; init; }
}
