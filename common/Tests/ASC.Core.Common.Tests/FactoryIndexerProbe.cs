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
/// What the tests of <c>FactoryIndexer</c> share: an indexer of a probe entry over the real OpenSearch client, with a stub in
/// place of OpenSearch. The test answers the requests to the index of the probe and the bulk requests; a HEAD and every
/// other request outside the index (the ping and the pipelines of the client) is acknowledged.
/// </summary>
public sealed class FactoryIndexerProbe : IDisposable
{
    private readonly HttpStub _openSearch;
    private readonly ServiceProvider _services;
    private readonly BaseIndexer _baseIndexer;
    private readonly RecordingLoggerFactory _log = new();

    /// <param name="answer">The answer to a request to the index of the probe that is not a HEAD, and to a bulk request.</param>
    /// <param name="listRetryDelay">What stands in for the wait before a refused list is sent again; the real wait when null.</param>
    public FactoryIndexerProbe(Func<StubRequest, StubResponse> answer, Func<TimeSpan, Task>? listRetryDelay = null)
    {
        _openSearch = HttpStub.AtRoot(request => request.Method == HttpMethod.Head || !(request.Path.StartsWith("/probe/", StringComparison.Ordinal) || request.Path == "/_bulk")
            ? StubResponse.Json(HttpStatusCode.OK, """{"acknowledged":true}""")
            : answer(request));

        var services = new ServiceCollection();
        services.AddTransient<Item>();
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

        _baseIndexer = new BaseIndexer(
            client,
            new Logger<BaseIndexer>(_log),
            tenantManager,
            new ASC.ElasticSearch.BaseIndexerHelper(new MemoryCacheNotify<ASC.ElasticSearch.ClearIndexAction>()),
            settings,
            _services);

        var factory = new ASC.ElasticSearch.FactoryIndexer(client, _log, _services.GetRequiredService<IFusionCacheProvider>());

        Indexer = listRetryDelay == null
            ? new ItemIndexer(_log, tenantManager, factory, _baseIndexer, _services)
            : new ItemIndexer(_log, tenantManager, factory, _baseIndexer, _services) { ListRetryDelay = listRetryDelay };
    }

    public ItemIndexer Indexer { get; }

    /// <summary>How many times an entry was prepared for the index.</summary>
    public int Prepared => _baseIndexer.Prepared;

    /// <summary>What the indexer logged as a warning or an error, in order.</summary>
    public IReadOnlyCollection<LogEntry> Log => _log.Entries;

    public void Dispose()
    {
        _openSearch.Dispose();
        _services.Dispose();
    }

    public sealed record LogEntry(LogLevel Level, string Message, Exception? Exception);

    public sealed class Item : ASC.ElasticSearch.ISearchItem
    {
        public int Id { get; set; } = 5;

        public int TenantId { get; set; } = 1;

        public string Title { get; set; } = "title";

        public List<int> Folders { get; set; } = [7];

        [OpenSearch.Client.Ignore]
        public string IndexName => "probe";

        public System.Linq.Expressions.Expression<Func<ASC.ElasticSearch.ISearchItem, object[]>> GetSearchContentFields(ASC.ElasticSearch.Core.SearchSettingsHelper searchSettings)
        {
            return item => new object[] { ((Item)item).Title };
        }
    }

    public sealed class BaseIndexer(
        ElasticClient client,
        ILogger<BaseIndexer> logger,
        TenantManager tenantManager,
        ASC.ElasticSearch.BaseIndexerHelper helper,
        ElasticSettings settings,
        IServiceProvider services)
        : ASC.ElasticSearch.BaseIndexer<Item>(client, logger, null!, tenantManager, helper, settings, services)
    {
        public int Prepared { get; private set; }

        protected override Task<bool> BeforeIndexAsync(Item data)
        {
            Prepared++;

            return base.BeforeIndexAsync(data);
        }
    }

    public sealed class ItemIndexer(
        ILoggerFactory loggerFactory,
        TenantManager tenantManager,
        ASC.ElasticSearch.FactoryIndexer factoryIndexer,
        BaseIndexer baseIndexer,
        IServiceProvider services)
        : ASC.ElasticSearch.FactoryIndexer<Item>(loggerFactory, tenantManager, null!, factoryIndexer, baseIndexer, services);

    private sealed class RecordingLoggerFactory : ILoggerFactory
    {
        private readonly ConcurrentQueue<LogEntry> _entries = new();

        public IReadOnlyCollection<LogEntry> Entries => _entries;

        public ILogger CreateLogger(string categoryName)
        {
            return new RecordingLogger(_entries);
        }

        public void AddProvider(ILoggerProvider provider)
        {
        }

        public void Dispose()
        {
        }
    }

    private sealed class RecordingLogger(ConcurrentQueue<LogEntry> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return logLevel >= LogLevel.Warning;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                entries.Enqueue(new LogEntry(logLevel, formatter(state, exception), exception));
            }
        }
    }
}
