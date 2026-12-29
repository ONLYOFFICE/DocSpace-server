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
/// The key list of a task queue: the list a reader got from the cache stays as it was when a task is published, and
/// listing the queue does not wait for the lock a publisher holds, and a publish keeps the keys another process added.
/// A real FusionCache with its memory level, which hands the stored instance to every reader of the process.
/// </summary>
public sealed class DistributedTaskQueueKeysTests : IDisposable
{
    private readonly FusionCache _cache = ServiceHybridCache.Create();

    public void Dispose()
    {
        _cache.Dispose();
    }

    [Fact]
    public async Task PublishTask_LeavesTheKeyListAReaderHoldsAsItWas()
    {
        var queue = CreateQueue();
        await queue.PublishTask(new ASC.Common.Threading.DistributedTask());
        var held = await queue.LoadKeysFromCache();
        var before = held.ToList();

        var published = await queue.PublishTask(new ASC.Common.Threading.DistributedTask());

        held.Should().Equal(before);
        (await queue.LoadKeysFromCache()).Should().Equal([.. before, published]);
    }

    [Fact]
    public async Task CancelTask_LeavesTheRecordAndTellsTheWorker()
    {
        var notify = new MemoryCacheNotify<DistributedTaskCancelation>();
        var told = new List<string>();
        notify.Subscribe(c => told.Add(c.Id), CacheNotifyAction.Remove);
        var queue = CreateQueue(notify: notify);
        var id = await queue.PublishTask(new ASC.Common.Threading.DistributedTask());

        await queue.CancelTask(id);

        (await queue.PeekTask(id)).Id.Should().Be(id, "the worker writes the final state over the record");
        told.Should().Equal([id]);
    }

    [Fact]
    public async Task CancelTask_MarksTheTaskAsCancelled_AndNoOther()
    {
        var queue = CreateQueue();
        var cancelled = await queue.PublishTask(new ASC.Common.Threading.DistributedTask());
        var running = await queue.PublishTask(new ASC.Common.Threading.DistributedTask());

        await queue.CancelTask(cancelled);

        (await queue.IsCancelRequested(cancelled)).Should().BeTrue();
        (await queue.IsCancelRequested(running)).Should().BeFalse();
    }

    [Fact]
    public async Task LockAndCheckRunning_OperationCancelledByAProcessThatDoesNotRegisterTheQueue_LetsANewOneStart()
    {
        // Arrange - the worker keeps the record of the operation; the API process cancels it and starts the next one,
        // and its queue comes from the factory without a registration, as that of a download or a builder script does
        var owner = Guid.NewGuid();
        var distributed = new SwitchableDistributedCache();
        using var cacheOfWorker = CreateCacheOver(distributed);
        using var cacheOfApi = CreateCacheOver(distributed);
        var operation = new FileDownloadOperation { Owner = owner, Status = DistributedTaskStatus.Running };
        await CreateFactory(cacheOfWorker).CreateQueue<FileDownloadOperation>().PublishTask(operation);

        var factoryOfApi = CreateFactory(cacheOfApi);
        factoryOfApi.CreateQueue<FileDownloadOperation>().TimeUntilUnregisterInSeconds.Should().Be(0, "the queue is registered in the worker only");
        var holder = CreateHolder(factoryOfApi);
        var start = async () =>
        {
            await using var _ = await holder.LockAndCheckRunning(owner, FileOperationType.Download, "too many downloads");
        };

        await start.Should().ThrowAsync<InvalidOperationException>("the operation still runs");

        // Act
        await holder.CancelOperations(owner, operation.Id);

        // Assert
        await start.Should().NotThrowAsync("the owner cancelled it, though its record still says that it runs");
        distributed.ExpirationOf("cancelrequested" + operation.Id).Should().BeOnOrAfter(distributed.ExpirationOf("_v2_" + typeof(FileDownloadOperation).FullName + operation.Id),
            "a mark gone before the record would make the cancelled operation stand in the way again");
    }

    [Theory]
    [InlineData(DistributedTaskStatus.Created, false, true)]
    [InlineData(DistributedTaskStatus.Running, false, true)]
    [InlineData(DistributedTaskStatus.Created, true, false)]
    [InlineData(DistributedTaskStatus.Running, true, false)]
    [InlineData(DistributedTaskStatus.Completed, false, false)]
    [InlineData(DistributedTaskStatus.Canceled, false, false)]
    [InlineData(DistributedTaskStatus.Failted, false, false)]
    public void CountsAsRunning_AnOperationThatHasNotEnded_UnlessItsOwnerCancelledIt(DistributedTaskStatus status, bool cancelRequested, bool counted)
    {
        FileDownloadOperationsHolder.CountsAsRunning(status, cancelRequested).Should().Be(counted);
    }

    [Fact]
    public async Task DequeueTask_RemovesTheRecordAndTellsTheWorker()
    {
        var notify = new MemoryCacheNotify<DistributedTaskCancelation>();
        var told = new List<string>();
        notify.Subscribe(c => told.Add(c.Id), CacheNotifyAction.Remove);
        var queue = CreateQueue(notify: notify);
        var id = await queue.PublishTask(new ASC.Common.Threading.DistributedTask());

        await queue.DequeueTask(id);

        (await queue.PeekTask(id)).Should().BeNull();
        told.Should().Equal([id]);
    }

    [Theory]
    [InlineData(DistributedTaskStatus.Created, true)]
    [InlineData(DistributedTaskStatus.Running, true)]
    [InlineData(DistributedTaskStatus.Completed, false)]
    [InlineData(DistributedTaskStatus.Canceled, false)]
    [InlineData(DistributedTaskStatus.Failted, false)]
    public void KeepsRecordWhenCancelled_OnlyAnOperationThatHasNotEnded(DistributedTaskStatus status, bool kept)
    {
        FileDownloadOperationsHolder.KeepsRecordWhenCancelled(status).Should().Be(kept);
    }

    [Fact]
    public void LeftAfterCancel_OperationToldToStopAndNotEnded_IsNotInTheAnswer()
    {
        List<FileOperationResult> results =
        [
            new() { Id = "stopping", Status = DistributedTaskStatus.Running },
            new() { Id = "ended", Status = DistributedTaskStatus.Canceled },
            new() { Id = "other", Status = DistributedTaskStatus.Running }
        ];

        var left = FileDownloadOperationsHolder
            .LeftAfterCancel(results, new HashSet<string> { "stopping", "ended" });

        left.Select(r => r.Id).Should().Equal("ended", "other");
    }

    [Fact]
    public void LeftAfterCancel_OperationToldToStopWhoseJobHasSetItsEnd_IsInTheAnswer()
    {
        // the closing read of the cancel has marked such an operation as reported, so the list does not carry it again
        List<FileOperationResult> results =
        [
            new() { Id = "ending", Status = DistributedTaskStatus.Running, Finished = true },
            new() { Id = "stopping", Status = DistributedTaskStatus.Running }
        ];

        var left = FileDownloadOperationsHolder
            .LeftAfterCancel(results, new HashSet<string> { "ending", "stopping" });

        left.Select(r => r.Id).Should().Equal("ending");
    }

    [Fact]
    public async Task PublishTask_TaskAlreadyListed_KeepsOneKey()
    {
        var queue = CreateQueue();
        var task = new ASC.Common.Threading.DistributedTask();

        await queue.PublishTask(task);
        await queue.PublishTask(task);

        (await queue.LoadKeysFromCache()).Should().Equal([task.Id]);
    }

    [Fact]
    public async Task GetAllTasks_QueueLockHeldByAPublisher_AnswersWithoutWaitingForIt()
    {
        var locks = new InMemoryLockProvider();
        var queue = CreateQueue(locks);
        var first = await queue.PublishTask(new ASC.Common.Threading.DistributedTask());
        var second = await queue.PublishTask(new ASC.Common.Threading.DistributedTask());

        await using (await locks.TryAcquireFairLockAsync(queue.LockKey, cancellationToken: TestContext.Current.CancellationToken))
        {
            var listing = queue.GetAllTasks();
            var finished = await Task.WhenAny(listing, Task.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));

            finished.Should().BeSameAs(listing, "listing the queue takes no lock of the queue");
            (await listing).Select(t => t.Id).Should().Equal([first, second]);
        }
    }

    [Fact]
    public async Task PublishTask_KeyListSavedByAnotherProcessMeanwhile_KeepsTheKeysItAdded()
    {
        // two processes: each has its own memory level, both share the distributed one, and no notification passes
        // between them, as in the time before a notification arrives
        var distributed = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        using var cacheOfFirst = CreateCacheOver(distributed);
        using var cacheOfSecond = CreateCacheOver(distributed);
        using var cacheOfReader = CreateCacheOver(distributed);
        var first = CreateQueue(cache: cacheOfFirst);
        var second = CreateQueue(cache: cacheOfSecond);

        var a1 = await first.PublishTask(new ASC.Common.Threading.DistributedTask());
        var b1 = await second.PublishTask(new ASC.Common.Threading.DistributedTask());
        var a2 = await first.PublishTask(new ASC.Common.Threading.DistributedTask());

        (await CreateQueue(cache: cacheOfReader).LoadKeysFromCache()).Should().Equal([a1, b1, a2]);
    }

    [Fact]
    public async Task ReadDistributedLevel_MemoryHoldsAnOlderList_AnswersWhatTheDistributedLevelHolds()
    {
        var distributed = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        using var reader = CreateCacheOver(distributed);
        using var writer = CreateCacheOver(distributed);
        await reader.SetAsync<List<string>>("list", ["old"], token: TestContext.Current.CancellationToken);
        await writer.SetAsync<List<string>>("list", ["old", "new"], token: TestContext.Current.CancellationToken);

        var fromMemory = await reader.GetOrDefaultAsync<List<string>>("list", token: TestContext.Current.CancellationToken);
        var fromDistributed = await reader.GetOrDefaultAsync<List<string>>("list",
            setupAction: ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTask>.ReadDistributedLevel,
            token: TestContext.Current.CancellationToken);

        fromMemory.Should().Equal(["old"]);
        fromDistributed.Should().Equal(["old", "new"]);
    }

    [Fact]
    public async Task PublishTask_DistributedLevelCannotBeRead_KeepsTheKeysThisProcessKnows()
    {
        var distributed = new SwitchableDistributedCache();
        using var cache = CreateCacheOver(distributed);
        var queue = CreateQueue(cache: cache);
        var first = await queue.PublishTask(new ASC.Common.Threading.DistributedTask());

        distributed.FailReads = true;
        var second = await queue.PublishTask(new ASC.Common.Threading.DistributedTask());

        (await queue.LoadKeysFromCache()).Should().Equal([first, second]);
    }

    [Fact]
    public async Task GetAllTasks_DistributedLevelCannotBeRead_AnswersAnEmptyQueue()
    {
        // the reader is another process: nothing of the queue is in its memory
        var distributed = new SwitchableDistributedCache();
        using var cacheOfWriter = CreateCacheOver(distributed);
        using var cacheOfReader = CreateCacheOver(distributed);
        var id = await CreateQueue(cache: cacheOfWriter).PublishTask(new ASC.Common.Threading.DistributedTask());
        var reader = CreateQueue(cache: cacheOfReader);

        distributed.FailReads = true;
        var duringOutage = await reader.GetAllTasks();
        distributed.FailReads = false;
        var afterOutage = await reader.GetAllTasks();

        duringOutage.Should().BeEmpty("the cache takes a failed read for a missing value and does not throw");
        afterOutage.Select(t => t.Id).Should().Equal([id]);
    }

    [Fact]
    public async Task GetAllTasks_RecordCannotBeDeserialized_Throws()
    {
        var distributed = new SwitchableDistributedCache();
        using var cacheOfWriter = CreateCacheOver(distributed);
        using var cacheOfReader = CreateCacheOver(distributed);
        var id = await CreateQueue(cache: cacheOfWriter).PublishTask(new ASC.Common.Threading.DistributedTask());

        distributed.UnreadableKeyEnd = id;
        var read = async () => await CreateQueue(cache: cacheOfReader).GetAllTasks();

        await read.Should().ThrowAsync<Exception>("a record that cannot be read reaches the caller of the queue, unlike an outage");
    }

    internal static DefaultDistributedTaskQueueFactory CreateFactory(FusionCache cache)
    {
        var services = new ServiceCollection();
        services.AddOptions();
        services.AddTransient(_ => new ASC.Common.Threading.DistributedTaskQueue<FileDownloadOperation>(
            System.Threading.Channels.Channel.CreateUnbounded<FileDownloadOperation>().Writer,
            new MemoryCacheNotify<DistributedTaskCancelation>(),
            cache,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ASC.Common.Threading.DistributedTaskQueue<FileDownloadOperation>>.Instance,
            new InMemoryLockProvider()));
        var provider = services.BuildServiceProvider();

        return new DefaultDistributedTaskQueueFactory(provider, provider.GetRequiredService<IOptionsMonitor<DistributedTaskQueueFactoryOptions>>());
    }

    /// <summary>
    /// The holder without its constructor, which registers the notification engine of the whole process.
    /// </summary>
    internal static FileDownloadOperationsHolder CreateHolder(DefaultDistributedTaskQueueFactory factory)
    {
        var holder = (FileDownloadOperationsHolder)RuntimeHelpers.GetUninitializedObject(typeof(FileDownloadOperationsHolder));
        Set("_tasks", factory.CreateQueue<FileDownloadOperation>());
        Set("_distributedLockProvider", new InMemoryLockProvider());

        return holder;

        void Set(string field, object value)
        {
            typeof(FileDownloadOperationsHolder).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(holder, value);
        }
    }

    internal static FusionCache CreateCacheOver(IDistributedCache distributed)
    {
        return ServiceHybridCache.Create(distributed);
    }

    private ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTask> CreateQueue(InMemoryLockProvider? locks = null, FusionCache? cache = null, MemoryCacheNotify<DistributedTaskCancelation>? notify = null)
    {
        return new ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTask>(
            System.Threading.Channels.Channel.CreateUnbounded<ASC.Common.Threading.DistributedTask>().Writer,
            notify ?? new MemoryCacheNotify<DistributedTaskCancelation>(),
            cache ?? _cache,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTask>>.Instance,
            locks ?? new InMemoryLockProvider())
        {
            Name = "keys-test"
        };
    }

    /// <summary>
    /// A distributed level whose reads can be made to fail, as a Redis that stopped answering.
    /// </summary>
    private sealed class SwitchableDistributedCache : IDistributedCache
    {
        private readonly MemoryDistributedCache _inner = new(Options.Create(new MemoryDistributedCacheOptions()));

        private readonly ConcurrentDictionary<string, DateTimeOffset> _expirations = new();

        public bool FailReads { get; set; }

        /// <summary>The end of the key whose value is answered as bytes no serializer reads.</summary>
        public string? UnreadableKeyEnd { get; set; }

        public DateTimeOffset ExpirationOf(string keyEnd)
        {
            return _expirations.Single(e => e.Key.EndsWith(keyEnd, StringComparison.Ordinal)).Value;
        }

        public byte[]? Get(string key)
        {
            return FailReads ? throw new InvalidOperationException("the distributed level does not answer") : _inner.Get(key);
        }

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default)
        {
            if (UnreadableKeyEnd is not null && key.EndsWith(UnreadableKeyEnd, StringComparison.Ordinal))
            {
                return Task.FromResult<byte[]?>([0xFF, 0xFE, 0xFD]);
            }

            return FailReads ? throw new InvalidOperationException("the distributed level does not answer") : _inner.GetAsync(key, token);
        }

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
        {
            _inner.Set(key, value, options);
        }

        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
        {
            _expirations[key] = options.AbsoluteExpiration ?? DateTimeOffset.UtcNow + options.AbsoluteExpirationRelativeToNow!.Value;

            return _inner.SetAsync(key, value, options, token);
        }

        public void Refresh(string key)
        {
            _inner.Refresh(key);
        }

        public Task RefreshAsync(string key, CancellationToken token = default)
        {
            return _inner.RefreshAsync(key, token);
        }

        public void Remove(string key)
        {
            _inner.Remove(key);
        }

        public Task RemoveAsync(string key, CancellationToken token = default)
        {
            return _inner.RemoveAsync(key, token);
        }
    }
}
