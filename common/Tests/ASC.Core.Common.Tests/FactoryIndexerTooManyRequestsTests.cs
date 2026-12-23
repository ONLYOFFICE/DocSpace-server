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
/// How often the writes of <c>FactoryIndexer</c> ask an OpenSearch that answers 429, a stub behind the real client. A caller
/// may be a request of a user or hold a lock, so a write asks once unless its caller passes the retry. The index of a list
/// is not among them: it waits and asks again on its own.
/// </summary>
public class FactoryIndexerTooManyRequestsTests
{
    private const string TooManyRequests = """{"error":{"type":"cluster_block_exception","reason":"disk usage exceeded flood-stage watermark"},"status":429}""";

    private const string Written = """{"_index":"probe","_id":"5","_version":1,"result":"updated","_shards":{"total":1,"successful":1,"failed":0}}""";

    // The writes of FactoryIndexer except the one of a list, by the name the theories pass.
    private static readonly Dictionary<string, Func<ProbeIndexer, Task>> _writes = new()
    {
        ["index"] = indexer => indexer.IndexAsync(new ProbeItem()),
        ["index with a result"] = indexer => indexer.Index(new ProbeItem()),
        ["update of fields"] = indexer => indexer.UpdateAsync(new ProbeItem(), true, item => item.Title),
        ["update of a list"] = indexer => indexer.UpdateAsync(new ProbeItem(), ASC.ElasticSearch.UpdateAction.Replace, item => item.Folders),
        ["update by a query"] = indexer => indexer.UpdateAsync(new ProbeItem(), selector => selector, true, item => item.Title),
        ["delete by a query"] = indexer => indexer.DeleteAsync(selector => selector),
        ["delete of a portal"] = indexer => indexer.DeleteAsync(tenantId: 1)
    };

    // The writes by id take the retry; the ones by a query have no parameter for it.
    private static readonly Dictionary<string, Func<ProbeIndexer, ASC.ElasticSearch.TooManyRequestsRetry, Task>> _writesWithRetry = new()
    {
        ["index"] = (indexer, retry) => indexer.IndexAsync(new ProbeItem(), true, retry),
        ["update of fields"] = (indexer, retry) => indexer.UpdateAsync(new ProbeItem(), true, retry, item => item.Title),
        ["update of a list"] = (indexer, retry) => indexer.UpdateAsync(new ProbeItem(), ASC.ElasticSearch.UpdateAction.Replace, item => item.Folders, true, retry)
    };

    public static TheoryData<string> Writes => [.. _writes.Keys];

    public static TheoryData<string> WritesWithRetry => [.. _writesWithRetry.Keys];

    [Theory]
    [MemberData(nameof(Writes))]
    public async Task Write_WithoutTheRetry_AsksOnce(string write)
    {
        using var stand = new Stand(429, 200);

        await _writes[write](stand.Indexer);

        stand.Writes.Should().ContainSingle();
    }

    [Theory]
    [MemberData(nameof(WritesWithRetry))]
    public async Task Write_WithTheRetry_AsksUntilItIsWritten(string write)
    {
        using var stand = new Stand(429, 429, 200);
        var waited = new List<TimeSpan>();

        await _writesWithRetry[write](stand.Indexer, Retry(waited));

        stand.Writes.Should().HaveCount(3);
        waited.Should().Equal(ASC.ElasticSearch.TooManyRequestsRetry.Pauses);
    }

    [Fact]
    public async Task Index_AskedAgain_PreparesTheEntryOnce()
    {
        // the preparation of a file reads it from the storage and encodes it
        using var stand = new Stand(429, 429, 200);

        await stand.Indexer.IndexAsync(new ProbeItem(), true, Retry([]));

        stand.Writes.Should().HaveCount(3);
        stand.Prepared.Should().Be(1);
    }

    private static ASC.ElasticSearch.TooManyRequestsRetry Retry(List<TimeSpan> waited)
    {
        return new ASC.ElasticSearch.TooManyRequestsRetry(NullLogger<ASC.ElasticSearch.TooManyRequestsRetry>.Instance, new StoppedClock(), pause =>
        {
            waited.Add(pause);

            return Task.CompletedTask;
        });
    }

    // The window of the pauses stays open, however long the run stalls between two requests.
    private sealed class StoppedClock : TimeProvider
    {
        public override long GetTimestamp() => 0;
    }

    private sealed class Stand : IDisposable
    {
        private readonly HttpStub _openSearch;
        private readonly ServiceProvider _services;
        private readonly ProbeBaseIndexer _baseIndexer;
        private readonly ConcurrentQueue<string> _writes = new();

        /// <param name="statuses">The answers to the writes in turn, the last one for the writes after it.</param>
        public Stand(params int[] statuses)
        {
            _openSearch = HttpStub.AtRoot(request =>
            {
                if (request.Method == HttpMethod.Head || !request.Path.StartsWith("/probe/", StringComparison.Ordinal))
                {
                    return StubResponse.Json(HttpStatusCode.OK, """{"acknowledged":true}""");
                }

                _writes.Enqueue(request.Path);
                var status = statuses[Math.Min(_writes.Count, statuses.Length) - 1];

                return StubResponse.Json((HttpStatusCode)status, status == 200 ? Written : TooManyRequests);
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

            _baseIndexer = new ProbeBaseIndexer(client, tenantManager, new ASC.ElasticSearch.BaseIndexerHelper(new MemoryCacheNotify<ASC.ElasticSearch.ClearIndexAction>()), settings, _services);

            Indexer = new ProbeIndexer(
                tenantManager,
                new ASC.ElasticSearch.FactoryIndexer(
                    _services,
                    new ASC.ElasticSearch.FactoryIndexerHelper(new MemoryCacheNotify<ASC.ElasticSearch.IndexAction>()),
                    client,
                    NullLoggerFactory.Instance,
                    new CoreBaseSettings(configuration),
                    _services.GetRequiredService<IFusionCacheProvider>()),
                _baseIndexer,
                _services);
        }

        public ProbeIndexer Indexer { get; }

        /// <summary>The paths of the writes that arrived.</summary>
        public IReadOnlyCollection<string> Writes => _writes;

        /// <summary>How many times an entry was prepared for the index.</summary>
        public int Prepared => _baseIndexer.Prepared;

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

        public List<int> Folders { get; set; } = [7];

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
        : ASC.ElasticSearch.BaseIndexer<ProbeItem>(client, NullLogger<ProbeBaseIndexer>.Instance, null!, tenantManager, helper, settings, services)
    {
        public int Prepared { get; private set; }

        protected override Task<bool> BeforeIndexAsync(ProbeItem data)
        {
            Prepared++;

            return base.BeforeIndexAsync(data);
        }
    }

    private sealed class ProbeIndexer(
        TenantManager tenantManager,
        ASC.ElasticSearch.FactoryIndexer factoryIndexer,
        ProbeBaseIndexer baseIndexer,
        IServiceProvider services)
        : ASC.ElasticSearch.FactoryIndexer<ProbeItem>(NullLoggerFactory.Instance, tenantManager, null!, factoryIndexer, baseIndexer, services);
}
