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

public sealed class KnowledgeWebsiteVectorizationTaskIndexTests : IDisposable
{
    private const int RoomId = 5;
    private static readonly TimeSpan _almostTheLease = TimeSpan.FromSeconds(570);
    private static int _lastId = 4_000_000;

    private readonly StoredKnowledgeWebsite _website = new() { Id = Interlocked.Increment(ref _lastId), RoomId = RoomId };
    private readonly FusionCache _cache = new(new FusionCacheOptions());
    private readonly ASC.Common.Threading.DistributedTaskQueue<KnowledgeWebsiteVectorizationTask> _queue;

    public KnowledgeWebsiteVectorizationTaskIndexTests()
    {
        _queue = new ASC.Common.Threading.DistributedTaskQueue<KnowledgeWebsiteVectorizationTask>(
            Channel.CreateUnbounded<KnowledgeWebsiteVectorizationTask>().Writer,
            new MemoryCacheNotify<DistributedTaskCancelation>(),
            _cache,
            NullLogger<ASC.Common.Threading.DistributedTaskQueue<KnowledgeWebsiteVectorizationTask>>.Instance,
            new InMemoryLockProvider())
        {
            Name = nameof(KnowledgeWebsiteVectorizationTaskIndexTests)
        };
    }

    public void Dispose()
    {
        _cache.Dispose();
    }

    [Fact]
    public async Task RunJob_WaitedInTheQueueForAlmostTheLease_IndexesWithAFullOne()
    {
        using var openSearch = new WebsiteChunksStub();
        var aged = DateTime.MinValue;
        var atTheIndexing = DateTime.MinValue;

        await RunAsync(openSearch.Vectors, new Steps
        {
            BeforeTheRun = task => aged = Age(task),
            IndexingStarted = async task => atTheIndexing = await LastPublishedAsync(task)
        });

        atTheIndexing.Should().BeAfter(aged + _almostTheLease - TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task IndexPage_ReadingThePageTookAlmostTheLease_EmbedsWithAFullOne()
    {
        using var openSearch = new WebsiteChunksStub();
        var aged = DateTime.MinValue;
        var atTheEmbedding = DateTime.MinValue;

        await RunAsync(openSearch.Vectors, new Steps
        {
            PageRead = task =>
            {
                aged = Age(task);

                return new WebCrawlResult.Ok([new WebPage(_website.Url, "Pricing", "The text of the page.")]);
            },
            EmbeddingStarted = async task => atTheEmbedding = await LastPublishedAsync(task)
        });

        atTheEmbedding.Should().BeAfter(aged + _almostTheLease - TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task IndexPage_OpenSearchIsNotConfigured_DoesNotReadThePage()
    {
        await ShouldFailBeforeThePageIsReadAsync<InvalidOperationException>(WebsiteChunksStub.NotConfigured());
    }

    [Fact]
    public async Task IndexPage_OpenSearchCannotBeReached_DoesNotReadThePage()
    {
        await ShouldFailBeforeThePageIsReadAsync<InvalidOperationException>(WebsiteChunksStub.Unreachable());
    }

    [Fact]
    public async Task IndexPage_OpenSearchAnswersWithAnError_DoesNotReadThePage()
    {
        using var openSearch = new WebsiteChunksStub(HttpStatusCode.ServiceUnavailable);

        await ShouldFailBeforeThePageIsReadAsync<VectorStoreException>(openSearch.Vectors);
    }

    [Fact]
    public async Task IndexPage_OpenSearchAnswers_DeletesTheEarlierChunksBeforeThePageIsRead()
    {
        using var openSearch = new WebsiteChunksStub();
        var deletesAtTheRead = -1;

        await RunAsync(openSearch.Vectors, new Steps
        {
            PageRead = _ =>
            {
                deletesAtTheRead = openSearch.Deletes;

                return new WebCrawlResult.NotConfigured();
            }
        });

        deletesAtTheRead.Should().Be(1);
    }

    private async Task ShouldFailBeforeThePageIsReadAsync<TException>(KnowledgeWebsiteVectors vectors) where TException : Exception
    {
        var reads = 0;

        var failure = await RunAsync(vectors, new Steps
        {
            PageRead = _ =>
            {
                reads++;

                return new WebCrawlResult.Ok([new WebPage(_website.Url, "Pricing", "The text of the page.")]);
            }
        });

        failure.Should().BeOfType<TException>();
        reads.Should().Be(0);
    }

    private static DateTime Age(KnowledgeWebsiteVectorizationTask task)
    {
        return task.LastModifiedOn = DateTime.UtcNow - _almostTheLease;
    }

    private async Task<DateTime> LastPublishedAsync(KnowledgeWebsiteVectorizationTask task)
    {
        return (await _queue.PeekTask(task.Id)).LastModifiedOn;
    }

    private async Task<Exception?> RunAsync(KnowledgeWebsiteVectors vectors, Steps steps)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ai:vectorization:modelId"] = "test",
            ["ai:vectorization:dimension"] = "3",
            ["ai:vectorization:maxContentLengthBytes"] = "1000"
        }).Build();

        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IHeartBeatFactory, InMemoryHeartBeatFactory>()
            .AddSingleton(vectors)
            .AddSingleton(new ASC.Files.Core.Vectorization.Settings.VectorizationGlobalSettings(configuration))
            .AddSingleton<TokenizerFactory>()
            .AddScoped(_ => new AiProjectRoomDao(new StoredKnowledgeWebsites(_website), null!))
            .BuildServiceProvider();

        var task = new ReplacedServices(services.GetRequiredService<IServiceScopeFactory>(), steps);
        task.Init(StoredKnowledgeWebsites.TenantId, Guid.NewGuid(), RoomId, _website.Id);

        await _queue.EnqueueTask(task);
        steps.BeforeTheRun(task);

        await task.RunJob(TestContext.Current.CancellationToken);

        return task.Failure;
    }

    private sealed class Steps
    {
        public Action<KnowledgeWebsiteVectorizationTask> BeforeTheRun { get; init; } = _ => { };
        public Func<KnowledgeWebsiteVectorizationTask, Task> IndexingStarted { get; init; } = _ => Task.CompletedTask;
        public Func<KnowledgeWebsiteVectorizationTask, WebCrawlResult> PageRead { get; init; } = _ => new WebCrawlResult.NotConfigured();
        public Func<KnowledgeWebsiteVectorizationTask, Task> EmbeddingStarted { get; init; } = _ => Task.CompletedTask;
    }

    private sealed class EmbeddingStoppedException : Exception;

    private sealed class ReplacedServices(IServiceScopeFactory scopes, Steps steps) : KnowledgeWebsiteVectorizationTask(scopes)
    {
        public Exception? Failure { get; private set; }

        protected override async Task<Outcome> IndexAsync(KnowledgeWebsite website, IServiceProvider services, AiProjectRoomDao websiteDao,
            KnowledgeWebsiteVectors vectors, ILogger<KnowledgeWebsiteVectorizationTask> logger)
        {
            await steps.IndexingStarted(this);

            var generator = StubProxy<Microsoft.Extensions.AI.IEmbeddingGenerator<string, Microsoft.Extensions.AI.Embedding<float>>>.Create(new()
            {
                ["GenerateAsync"] = _ => EmbedAsync()
            });

            Failure = await Record.ExceptionAsync(() =>
                IndexPageAsync(website, () => Task.FromResult(steps.PageRead(this)), generator, services, websiteDao, vectors, logger));

            return Outcome.Deleted;
        }

        private async Task<Microsoft.Extensions.AI.GeneratedEmbeddings<Microsoft.Extensions.AI.Embedding<float>>> EmbedAsync()
        {
            await steps.EmbeddingStarted(this);

            throw new EmbeddingStoppedException();
        }
    }
}
