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

namespace ASC.Core.Common.Tests;

public sealed class KnowledgeSearchEngineTests : IDisposable
{
    private const int PortalId = 7;

    private const int OtherPortalId = 8;

    private const int RoomId = 31;

    private const int SecondRoomId = 32;

    private const int OtherRoomId = 33;

    private const string SearchRoute = "/_search";

    private static readonly string _fileIndex = ASC.Files.Core.Vectorization.Data.Chunk.IndexName;

    private static readonly string _websiteIndex = KnowledgeWebsiteVectors.IndexName;

    private readonly List<StoredChunk> _stored = [];

    private readonly HttpStub _openSearch;

    private readonly OpenAiEmbeddings _embeddings = new();

    private readonly FusionCache _cache = new(new FusionCacheOptions());

    public KnowledgeSearchEngineTests()
    {
        _openSearch = HttpStub.AtRoot(AnswerOpenSearch);
    }

    public void Dispose()
    {
        _openSearch.Dispose();
        _embeddings.Dispose();
        _cache.Dispose();
    }

    [Fact]
    public async Task SearchAsync_SameRoomIdInAnotherPortal_ItsFileAndPageAreLeftOut()
    {
        StoreFile(PortalId, RoomId, 61, "own.docx");
        StorePage(PortalId, RoomId, "https://example.com/own", "Own page");
        StoreFile(OtherPortalId, RoomId, 62, "foreign.docx");
        StorePage(OtherPortalId, RoomId, "https://example.com/foreign", "Foreign page");

        var found = await SearchAsync([RoomId]);

        found.Select(r => r.Title).Should().BeEquivalentTo("own.docx", "Own page");
    }

    [Fact]
    public async Task SearchAsync_RoomThatWasNotAsked_ItsFileAndPageAreLeftOut()
    {
        StoreFile(PortalId, RoomId, 61, "first.docx");
        StorePage(PortalId, SecondRoomId, "https://example.com/second", "Second page");
        StoreFile(PortalId, OtherRoomId, 62, "other.docx");
        StorePage(PortalId, OtherRoomId, "https://example.com/other", "Other page");

        var found = await SearchAsync([RoomId, SecondRoomId]);

        found.Select(r => r.Title).Should().BeEquivalentTo("first.docx", "Second page");
    }

    [Fact]
    public async Task SearchAsync_NoRooms_FindsNothing()
    {
        StoreFile(PortalId, RoomId, 61, "own.docx");
        StorePage(PortalId, RoomId, "https://example.com/own", "Own page");

        var found = await SearchAsync([]);

        found.Should().BeEmpty();
    }

    [Fact]
    public async Task SearchAsync_File_LinksToTheEditor()
    {
        StoreFile(PortalId, RoomId, 61, "own.docx");

        var found = await SearchAsync([RoomId]);

        var file = found.Should().ContainSingle().Subject;
        file.Url.Should().Be("/doceditor?fileid=61");
        file.FileId.Should().Be(61);
        file.Text.Should().Be("text of own.docx");
    }

    [Fact]
    public async Task SearchAsync_Page_LinksToItsAddress()
    {
        StorePage(PortalId, RoomId, "https://example.com/own", "Own page");

        var found = await SearchAsync([RoomId]);

        var page = found.Should().ContainSingle().Subject;
        page.Url.Should().Be("https://example.com/own");
        page.FileId.Should().BeNull();
        page.Text.Should().Be("text of Own page");
    }

    private void StoreFile(int tenantId, int roomId, int fileId, string title)
    {
        _stored.Add(new StoredChunk(_fileIndex, new JsonObject
        {
            ["tenantId"] = tenantId,
            ["roomId"] = roomId,
            ["title"] = title,
            ["textEmbedding"] = $"text of {title}",
            ["fileId"] = fileId
        }));
    }

    private void StorePage(int tenantId, int roomId, string url, string title)
    {
        _stored.Add(new StoredChunk(_websiteIndex, new JsonObject
        {
            ["tenantId"] = tenantId,
            ["roomId"] = roomId,
            ["title"] = title,
            ["textEmbedding"] = $"text of {title}",
            ["url"] = url
        }));
    }

    private async Task<List<ASC.AI.Core.Knowledge.KnowledgeSearchResult>> SearchAsync(int[] roomIds)
    {
        var address = new Uri(_openSearch.Url);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:0:name"] = "default",
            ["elastic:Scheme"] = address.Scheme,
            ["elastic:Host"] = address.Host,
            ["elastic:Port"] = address.Port.ToString(CultureInfo.InvariantCulture),
            ["core:machinekey"] = "test-machine-key",
            ["ai:vectorization:ModelId"] = "text-embedding-3-small",
            ["ai:vectorization:Dimension"] = "3"
        }).Build();

        var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);
        tenantManager.SetCurrentTenant(new Tenant(PortalId, "portal"));

        var crypto = new InstanceCrypto(new MachinePseudoKeys(configuration));
        var settings = new ASC.Files.Core.Vectorization.Settings.EncryptedVectorizationSettings
        {
            ProviderType = ASC.Files.Core.Vectorization.Settings.EmbeddingProviderType.OpenAi,
            Key = await crypto.EncryptAsync("test-key"),
            IsConfigured = true
        };
        await _cache.SetAsync($"{ASC.Files.Core.Vectorization.Settings.EncryptedVectorizationSettings.ID}{PortalId}{Guid.Empty}", settings,
            TimeSpan.FromMinutes(5), token: TestContext.Current.CancellationToken);

        var coreBaseSettings = new CoreBaseSettings(configuration);
        var settingsManager = new SettingsManager(null!, NullLogger<SettingsManager>.Instance, null!, tenantManager, null!, _cache);
        var gateway = new ASC.Core.Common.AI.AiGateway(new ASC.Core.Common.AI.AiGatewayConfiguration(configuration, coreBaseSettings),
            _embeddings, tenantManager, null!, null!, null!, settingsManager, _cache);
        var generatorFactory = new ASC.Files.Core.Vectorization.Embedding.EmbeddingGeneratorFactory(_embeddings, gateway, settingsManager, crypto,
            new ASC.Files.Core.Vectorization.Settings.VectorizationGlobalSettings(configuration));

        var client = new ElasticClient(NullLogger<ElasticClient>.Instance, new ElasticSettings(new ConfigurationExtension(configuration)));
        var links = new FilesLinkUtility(null!, null!, coreBaseSettings, null!, configuration, tenantManager);
        var engine = new ASC.AI.Core.Knowledge.KnowledgeSearchEngine(tenantManager, new VectorStore(client), generatorFactory, links);

        return await engine.SearchAsync(new Folder<int>(null!) { Id = 90, FolderType = FolderType.AiProjectRoom }, roomIds, "price");
    }

    private StubResponse AnswerOpenSearch(StubRequest request)
    {
        if (!request.Path.EndsWith(SearchRoute, StringComparison.Ordinal))
        {
            return StubResponse.Json(HttpStatusCode.OK, """{"acknowledged":true}""");
        }

        var indexes = Uri.UnescapeDataString(request.Path[1..^SearchRoute.Length]).Split(',');
        var query = JsonNode.Parse(request.Body!)!["query"]!;

        var hits = _stored
            .Where(c => indexes.Contains(c.Index) && Matches(query, c.Document))
            .Select((c, i) => new JsonObject
            {
                ["_index"] = c.Index,
                ["_id"] = i.ToString(CultureInfo.InvariantCulture),
                ["_score"] = 1.0,
                ["_source"] = c.Document.DeepClone()
            })
            .ToArray<JsonNode?>();

        var answer = new JsonObject
        {
            ["took"] = 1,
            ["timed_out"] = false,
            ["hits"] = new JsonObject
            {
                ["total"] = new JsonObject { ["value"] = hits.Length, ["relation"] = "eq" },
                ["max_score"] = 1.0,
                ["hits"] = new JsonArray(hits)
            }
        };

        return StubResponse.Json(HttpStatusCode.OK, answer.ToJsonString());
    }

    private static bool Matches(JsonNode query, JsonObject document)
    {
        var (kind, body) = query.AsObject().Single();

        return kind switch
        {
            "hybrid" => body!["queries"]!.AsArray().Any(q => Matches(q!, document)),
            "bool" => body!.AsObject().All(clause => MatchesClause(clause.Key, clause.Value!.AsArray(), document)),
            "knn" => body!.AsObject().Single().Value!["filter"] is not { } filter || Matches(filter, document),
            "multi_match" => true,
            "match" => MatchesValue(body!, document, (condition, value) => condition["query"]!.ToString() == value),
            "terms" => MatchesValue(body!, document, (condition, value) => condition.AsArray().Any(term => term!.ToString() == value)),
            _ => throw new NotSupportedException($"The query {kind} was not expected by the test")
        };
    }

    private static bool MatchesClause(string occurrence, JsonArray queries, JsonObject document)
    {
        return occurrence is "must" or "filter"
            ? queries.All(q => Matches(q!, document))
            : throw new NotSupportedException($"The clause {occurrence} was not expected by the test");
    }

    private static bool MatchesValue(JsonNode body, JsonObject document, Func<JsonNode, string, bool> matches)
    {
        var (field, condition) = body.AsObject().Single();

        return document[field] is { } value && matches(condition!, value.ToString());
    }

    private sealed record StoredChunk(string Index, JsonObject Document);

    private sealed class OpenAiEmbeddings : HttpMessageHandler, IHttpClientFactory
    {
        private const string Answer =
            """{"object":"list","data":[{"object":"embedding","index":0,"embedding":[0.1,0.2,0.3]}],"model":"text-embedding-3-small","usage":{"prompt_tokens":1,"total_tokens":1}}""";

        public HttpClient CreateClient(string name)
        {
            return new HttpClient(this, disposeHandler: false);
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method != HttpMethod.Post || request.RequestUri?.AbsoluteUri != "https://api.openai.com/v1/embeddings")
            {
                throw new InvalidOperationException($"{request.Method} {request.RequestUri} was not expected by the test");
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(Answer, Encoding.UTF8, "application/json")
            });
        }
    }
}
