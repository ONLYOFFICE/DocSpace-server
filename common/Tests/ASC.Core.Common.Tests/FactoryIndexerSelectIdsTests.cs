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

/// <summary>
/// What a search for ids asks OpenSearch for. The stored document of a file holds the whole text of the file, and OpenSearch
/// reads and parses all of it to answer with one field of <c>_source</c>, so the ids are read from the index instead.
/// </summary>
public class FactoryIndexerSelectIdsTests
{
    private const string Found = """
        {"took":1,"timed_out":false,"_shards":{"total":1,"successful":1,"skipped":0,"failed":0},
         "hits":{"total":{"value":2,"relation":"eq"},"max_score":null,"hits":[
           {"_index":"probe","_score":null,"fields":{"id":[7]}},
           {"_index":"probe","_score":null,"fields":{"id":[5]}}]}}
        """;

    private const string NothingFound = """
        {"took":1,"timed_out":false,"_shards":{"total":1,"successful":1,"skipped":0,"failed":0},
         "hits":{"total":{"value":0,"relation":"eq"},"max_score":null,"hits":[]}}
        """;

    private const string Refused = """{"error":{"type":"search_phase_execution_exception","reason":"all shards failed"},"status":503}""";

    [Fact]
    public async Task SelectIds_ReadsTheIdsFromTheIndex_NotFromTheStoredDocuments()
    {
        using var stand = new Stand(HttpStatusCode.OK, Found);

        var (success, ids) = await stand.Indexer.TrySelectIdsAsync(selector => selector.Limit(0, 10));

        success.Should().BeTrue();
        ids.Should().Equal(7, 5);

        var request = JsonDocument.Parse(stand.Searches.Should().ContainSingle().Which).RootElement;
        request.GetProperty("_source").ValueKind.Should().Be(JsonValueKind.False);
        request.GetProperty("stored_fields").ToString().Should().Contain("_none_");
        request.GetProperty("docvalue_fields").EnumerateArray().Select(field => field.ToString()).Should().ContainSingle().Which.Should().Contain("id");
    }

    [Fact]
    public async Task SelectIds_NothingFound_IsAnAnswer()
    {
        using var stand = new Stand(HttpStatusCode.OK, NothingFound);

        var (success, ids) = await stand.Indexer.TrySelectIdsAsync(selector => selector);

        success.Should().BeTrue();
        ids.Should().BeEmpty();
    }

    [Fact]
    public async Task SelectIds_ARefusedSearch_SendsTheCallerToTheDatabase()
    {
        using var stand = new Stand(HttpStatusCode.ServiceUnavailable, Refused);

        var (success, ids) = await stand.Indexer.TrySelectIdsAsync(selector => selector);

        success.Should().BeFalse();
        ids.Should().BeEmpty();
    }

    private sealed class Stand : IDisposable
    {
        private readonly HttpStub _openSearch;
        private readonly ServiceProvider _services;
        private readonly ConcurrentQueue<string> _searches = new();

        public Stand(HttpStatusCode status, string answer)
        {
            _openSearch = HttpStub.AtRoot(request =>
            {
                if (!request.Path.StartsWith("/probe/_search", StringComparison.Ordinal))
                {
                    return StubResponse.Json(HttpStatusCode.OK, """{"acknowledged":true}""");
                }

                _searches.Enqueue(request.Body!);

                return StubResponse.Json(status, answer);
            });

            var services = new ServiceCollection();
            services.AddTransient<ProbeItem>();
            services.AddFusionCache("memory");
            _services = services.BuildServiceProvider();

            var url = new Uri(_openSearch.Url);
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:0:name"] = "default",
                    ["elastic:Scheme"] = url.Scheme,
                    ["elastic:Host"] = url.Host,
                    ["elastic:Port"] = url.Port.ToString(CultureInfo.InvariantCulture)
                })
                .Build();
            var settings = new ElasticSettings(new ConfigurationExtension(configuration));
            var client = new ElasticClient(NullLogger<ElasticClient>.Instance, settings);

            var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);
            tenantManager.SetCurrentTenant(new Tenant { Id = 1 });

            var baseIndexer = new ProbeBaseIndexer(client, tenantManager, new ASC.ElasticSearch.BaseIndexerHelper(new MemoryCacheNotify<ASC.ElasticSearch.ClearIndexAction>()), settings, _services);

            Indexer = new ProbeIndexer(
                tenantManager,
                new ASC.ElasticSearch.FactoryIndexer(
                    client,
                    NullLoggerFactory.Instance,
                    _services.GetRequiredService<IFusionCacheProvider>()),
                baseIndexer,
                _services);
        }

        public ProbeIndexer Indexer { get; }

        /// <summary>The bodies of the searches that arrived.</summary>
        public IReadOnlyCollection<string> Searches => _searches;

        public void Dispose()
        {
            _openSearch.Dispose();
            _services.Dispose();
        }
    }

    public sealed class ProbeItem : ASC.ElasticSearch.ISearchItem
    {
        public int Id { get; set; } = 5;

        public int TenantId { get; set; } = 1;

        public string Title { get; set; } = "title";

        [OpenSearch.Client.Ignore]
        public string IndexName => "probe";

        public System.Linq.Expressions.Expression<Func<ASC.ElasticSearch.ISearchItem, object[]>> GetSearchContentFields(ASC.ElasticSearch.Core.SearchSettingsHelper searchSettings)
        {
            return item => new object[] { ((ProbeItem)item).Title };
        }
    }

    private sealed class ProbeBaseIndexer(
        ElasticClient client,
        TenantManager tenantManager,
        ASC.ElasticSearch.BaseIndexerHelper helper,
        ElasticSettings settings,
        IServiceProvider services)
        : ASC.ElasticSearch.BaseIndexer<ProbeItem>(client, NullLogger<ProbeBaseIndexer>.Instance, null!, tenantManager, helper, settings, services);

    private sealed class ProbeIndexer(
        TenantManager tenantManager,
        ASC.ElasticSearch.FactoryIndexer factoryIndexer,
        ProbeBaseIndexer baseIndexer,
        IServiceProvider services)
        : ASC.ElasticSearch.FactoryIndexer<ProbeItem>(NullLoggerFactory.Instance, tenantManager, null!, factoryIndexer, baseIndexer, services);
}
