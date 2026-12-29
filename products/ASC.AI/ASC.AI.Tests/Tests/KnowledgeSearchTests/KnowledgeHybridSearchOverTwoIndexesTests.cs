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

namespace ASC.AI.Tests.Tests.KnowledgeSearchTests;

[Trait("Category", "AI")]
[Trait("Feature", "AI/KnowledgeSearch")]
public class KnowledgeHybridSearchOverTwoIndexesTests : IAsyncLifetime
{
    private const int TenantId = 1;
    private const int RoomId = 10;
    private const int RoomWithoutDocuments = 11;
    private const int OtherRoom = 12;
    private const int OtherTenant = 2;
    private const int ResultCount = 5;
    private const int SemanticCandidates = 100;

    private static readonly VectorCollectionOptions _options = new() { Dimension = 4, ModelId = "test" };

    private static readonly float[] _query = [1, 0, 0, 0];
    private static readonly float[] _near = [0.9f, 0.1f, 0, 0];
    private static readonly float[] _far = [0, 0, 1, 0];

    private readonly string _filesIndex = $"test-files-embeddings-{Guid.NewGuid():N}";
    private readonly string _websitesIndex = $"test-knowledge-website-embeddings-{Guid.NewGuid():N}";

    private OpenSearchClient _client = null!;

    public ValueTask InitializeAsync()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:0:name"] = "default",
                ["elastic:Scheme"] = "http",
                ["elastic:Host"] = IPAddress.Loopback.ToString(),
                ["elastic:Port"] = HostPorts.Of(AppHostConstants.OpensearchPort).ToString(CultureInfo.InvariantCulture)
            })
            .Build();

        _client = new ElasticClient(NullLogger<ElasticClient>.Instance, new ElasticSettings(new ConfigurationExtension(configuration))).Instance;
        _client.Should().NotBeNull("the stand's OpenSearch answers on its published port");

        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await _client.Indices.DeleteAsync($"{_filesIndex},{_websitesIndex}", d => d.IgnoreUnavailable(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task HybridSearch_PageNearerToTheQueryThanTheFile_ReturnsThePageThenTheFileInOneList()
    {
        var file = File(1, _far);
        var page = Page(1, _near);
        await IndexFilesAsync(file);
        await IndexPagesAsync(page);

        var hits = await SearchAsync([RoomId]);

        hits.Should().Equal([(null, page.Url), (file.FileId, null)]);
    }

    [Fact]
    public async Task HybridSearch_FileNearerToTheQueryThanThePage_ReturnsTheFileThenThePageInOneList()
    {
        var file = File(1, _near);
        var page = Page(1, _far);
        await IndexFilesAsync(file);
        await IndexPagesAsync(page);

        var hits = await SearchAsync([RoomId]);

        hits.Should().Equal([(file.FileId, null), (null, page.Url)]);
    }

    [Fact]
    public async Task HybridSearch_DocumentsOfAnotherRoomOrTenant_AreLeftOut()
    {
        var file = File(1, _far);
        var page = Page(1, _far);
        await IndexFilesAsync(file, File(2, _query, roomId: OtherRoom), File(3, _query, tenantId: OtherTenant));
        await IndexPagesAsync(page, Page(2, _query, roomId: OtherRoom), Page(3, _query, tenantId: OtherTenant));

        var hits = await SearchAsync([RoomId, RoomWithoutDocuments]);

        hits.Should().BeEquivalentTo(new (int?, string?)[] { (file.FileId, null), (null, page.Url) });
    }

    [Fact]
    public async Task HybridSearch_WebsitesIndexMissing_ReturnsTheFilesHitsWithoutAnError()
    {
        var file = File(1, _near);
        await IndexFilesAsync(file);

        var hits = await SearchAsync([RoomId]);

        hits.Should().Equal([(file.FileId, null)]);
    }

    [Fact]
    public async Task HybridSearch_FilesIndexMissing_ReturnsThePagesHitsWithoutAnError()
    {
        var page = Page(1, _near);
        await IndexPagesAsync(page);

        var hits = await SearchAsync([RoomId]);

        hits.Should().Equal([(null, page.Url)]);
    }

    private static Chunk File(int fileId, float[] embedding, int tenantId = TenantId, int roomId = RoomId)
    {
        return new Chunk
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            RoomId = roomId,
            Title = $"Report {fileId}.docx",
            FileId = fileId,
            TextEmbedding = $"Text of the report {fileId}",
            Embedding = embedding
        };
    }

    private static WebsiteChunk Page(int websiteId, float[] embedding, int tenantId = TenantId, int roomId = RoomId)
    {
        return new WebsiteChunk
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            RoomId = roomId,
            WebsiteId = websiteId,
            Url = $"https://example.com/{websiteId}",
            Title = $"Page {websiteId}",
            TextEmbedding = $"Text of the page {websiteId}",
            Embedding = embedding
        };
    }

    private Task IndexFilesAsync(params Chunk[] chunks)
    {
        return IndexAsync(new VectorStoreCollection<Chunk>(_client, _options, _filesIndex), _filesIndex, chunks);
    }

    private Task IndexPagesAsync(params WebsiteChunk[] chunks)
    {
        return IndexAsync(new VectorStoreCollection<WebsiteChunk>(_client, _options, _websitesIndex), _websitesIndex, chunks);
    }

    private async Task IndexAsync<TRecord>(VectorStoreCollection<TRecord> collection, string index, TRecord[] records) where TRecord : class
    {
        await collection.EnsureCollectionExistsAsync(TestContext.Current.CancellationToken);
        await collection.UpsertAsync([.. records], TestContext.Current.CancellationToken);
        await _client.Indices.RefreshAsync(index, ct: TestContext.Current.CancellationToken);
    }

    private async Task<List<(int? FileId, string? Url)>> SearchAsync(IReadOnlyCollection<int> roomIds)
    {
        var searchQuery = new HybridSearchQuery<KnowledgeChunk>
        {
            VectorField = x => x.Embedding!,
            Vector = _query,
            LexicalQuery = "quarterly budget",
            LexicalFields = [x => x.Title, x => x.TextEmbedding],
            Top = ResultCount,
            K = SemanticCandidates,
            Filter = x => x.TenantId == TenantId && roomIds.Contains(x.RoomId)
        };

        return await new VectorSearchView<KnowledgeChunk>(_client, [_filesIndex, _websitesIndex])
            .HybridSearchAsync(searchQuery, TestContext.Current.CancellationToken)
            .Select(x => (x.FileId, x.Url))
            .ToListAsync(TestContext.Current.CancellationToken);
    }
}
