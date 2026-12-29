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

namespace ASC.Files.Tests.Tests._05_Features.SearchIndex;

/// <summary>
/// The hybrid search of the vector store on the OpenSearch of the stack, whose image keeps the plugins the first test
/// names. The stack has no embedding provider, so no API call reaches that search: the test writes through
/// <c>VectorStoreCollection</c> and searches through <c>VectorSearchView</c> itself, with the client and the pipeline
/// the services register and the record the product stores, on a collection of its own.
/// </summary>
[Trait("Category", "Search")]
[Trait("Feature", "Files")]
public class HybridSearchEngineTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task ImageOfTheTestRuns_KeepsOnlyThePluginsTheServicesCall()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var engine = Fixture.CreateSearchEngineClient();

        // Act
        using var answer = await engine.GetAsync("_cat/plugins?format=json&h=component", ct);
        var plugins = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(ct)).RootElement
            .EnumerateArray()
            .Select(plugin => plugin.GetProperty("component").GetString())
            .ToList();

        // Assert
        answer.StatusCode.Should().Be(HttpStatusCode.OK);
        plugins.Should().BeEquivalentTo("ingest-attachment", "opensearch-knn", "opensearch-neural-search");
    }

    [Fact]
    public async Task HybridSearch_OnTheImageOfTheTestRuns_RanksFirstTheChunkBothQueriesFind()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var engine = Fixture.CreateSearchEngineClient();
        var address = engine.BaseAddress!;

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:0:name"] = "default",
                ["elastic:Scheme"] = address.Scheme,
                ["elastic:Host"] = address.Host,
                ["elastic:Port"] = address.Port.ToString(CultureInfo.InvariantCulture)
            })
            .Build();
        var client = new ASC.ElasticSearch.Client(
            NullLogger<ASC.ElasticSearch.Client>.Instance,
            new ASC.ElasticSearch.Service.Settings(new ASC.Common.Utils.ConfigurationExtension(configuration)));

        var name = "autotest_hybrid_" + Guid.NewGuid().ToString("N");
        var store = new ASC.ElasticSearch.VectorData.VectorStore(client);
        var collection = store.GetCollection<ASC.Files.Core.Vectorization.Data.Chunk>(
            name,
            new ASC.ElasticSearch.VectorData.VectorCollectionOptions { Dimension = 3, ModelId = "autotest" });
        var view = store.GetSearchView<ASC.Files.Core.Vectorization.Data.Chunk>([name]);

        var byBoth = Chunk("alpha report", [1f, 0f, 0f]);
        var byTheVector = Chunk("beta notes", [0.9f, 0.1f, 0f]);
        var byTheText = Chunk("alpha summary", [0f, 0f, 1f]);

        try
        {
            await collection.EnsureCollectionExistsAsync(ct);
            await collection.UpsertAsync([byBoth, byTheVector, byTheText], ct);

            var query = new ASC.ElasticSearch.VectorData.HybridSearchQuery<ASC.Files.Core.Vectorization.Data.Chunk>
            {
                VectorField = chunk => chunk.Embedding,
                Vector = [1f, 0f, 0f],
                LexicalQuery = "alpha",
                LexicalFields = [chunk => chunk.TextEmbedding],
                Top = 3
            };

            // Act: a search sees the chunks after the next refresh of the index
            var deadline = DateTime.UtcNow.AddSeconds(30);
            List<Guid> found;

            while (true)
            {
                found = [];

                await foreach (var chunk in view.HybridSearchAsync(query, ct))
                {
                    found.Add(chunk.Id);
                }

                if (found.Count == 3 || DateTime.UtcNow >= deadline)
                {
                    break;
                }

                await Task.Delay(500, ct);
            }

            // Assert
            found.Should().BeEquivalentTo([byBoth.Id, byTheVector.Id, byTheText.Id]);
            found[0].Should().Be(byBoth.Id);
        }
        finally
        {
            await engine.DeleteAsync(name, ct);
        }
    }

    private ASC.Files.Core.Vectorization.Data.Chunk Chunk(string text, float[] embedding)
    {
        return new ASC.Files.Core.Vectorization.Data.Chunk
        {
            Id = Guid.NewGuid(),
            TenantId = TenantId,
            RoomId = 1,
            FileId = 1,
            Title = "Autotest chunk",
            TextEmbedding = text,
            Embedding = embedding
        };
    }
}
