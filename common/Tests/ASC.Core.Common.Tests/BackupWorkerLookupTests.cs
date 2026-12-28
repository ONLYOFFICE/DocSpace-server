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
/// The backup the worker finds next to a cancelled one or one of the other kind, and the messages of its cancel.
/// </summary>
public sealed class BackupWorkerLookupTests
{
    private const int Portal = 1;

    private static readonly TimeSpan _deadline = TimeSpan.FromSeconds(10);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetProgress_CancelledJobEndsWhileTheNextBackupRuns_TheRunningOneIsShown(bool dump)
    {
        await using var stand = await Stand.StartAsync();
        var (_, next) = await stand.StartNextAndEndCancelledAsync(dump);

        var progress = await stand.GetProgressAsync(dump);

        progress.TaskId.Should().Be(next.Id);
        progress.IsCompleted.Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetProgress_CancelledJobEndsAfterTheNextBackupHasEnded_TheNextOneIsShown(bool dump)
    {
        await using var stand = await Stand.StartAsync();
        var cancelled = await stand.StartBackupAsync(dump);
        await stand.Worker.CancelBackupAsync(Portal);
        var next = await stand.StartBackupAsync(dump);
        await stand.EndAsync(next, DistributedTaskStatus.Completed);
        await stand.EndAsync(cancelled, DistributedTaskStatus.Canceled);

        var progress = await stand.GetProgressAsync(dump);

        progress.TaskId.Should().Be(next.Id);
        progress.Status.Should().Be(DistributedTaskStatus.Completed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StartScheduledBackup_CancelledJobEndedWhileTheNextBackupRuns_NoOtherBackupIsMade(bool dump)
    {
        await using var stand = await Stand.StartAsync();
        var (cancelled, next) = await stand.StartNextAndEndCancelledAsync(dump);

        await stand.Worker.StartScheduledBackupAsync(new BackupSchedule { TenantId = Portal, Dump = dump, StorageParams = "{}" }, 0, default);

        stand.Jobs.Should().Equal(cancelled, next);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StartScheduledBackup_BackupOfTheOtherKindRuns_ItIsStarted(bool dump)
    {
        await using var stand = await Stand.StartAsync();
        var other = await stand.StartBackupAsync(!dump);

        await stand.Worker.StartScheduledBackupAsync(new BackupSchedule { TenantId = Portal, Dump = dump, StorageParams = "{}" }, 0, default);

        stand.Jobs.Should().HaveCount(2);
        stand.Jobs[1].Dump.Should().Be(dump);
        other.IsCompleted.Should().BeFalse();
    }

    [Fact]
    public async Task StartScheduledBackup_DumpStartedFromAnotherPortalRuns_NoOtherDumpIsMade()
    {
        await using var stand = await Stand.StartAsync();
        var running = await stand.StartBackupAsync(dump: true);

        await stand.Worker.StartScheduledBackupAsync(new BackupSchedule { TenantId = Portal + 1, Dump = true, StorageParams = "{}" }, 0, default);

        stand.Jobs.Should().Equal(running);
    }

    [Fact]
    public async Task CancelBackup_ItHasNotEnded_EachMessageSaysThatItIsCancelled()
    {
        await using var stand = await Stand.StartAsync();
        var job = await stand.StartBackupAsync(dump: false);
        var sent = stand.RecordCancels();

        await stand.Worker.CancelBackupAsync(Portal);

        sent.Should().HaveCount(2).And.OnlyContain(message => message.Id == job.Id && message.CancelRequested);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StartBackup_FromTheApiWhileTheNextBackupRuns_ItIsReturnedAndNothingIsPublished(bool dump)
    {
        await using var stand = await Stand.StartAsync();
        var (cancelled, next) = await stand.StartNextAndEndCancelledAsync(dump);

        var progress = await stand.Worker.StartBackupAsync(CreateRequest(dump), enqueueTask: false);

        progress.TaskId.Should().Be(next.Id);
        stand.Jobs.Should().Equal(cancelled, next);
    }

    [Theory]
    [InlineData(false, Portal)]
    [InlineData(true, Portal)]
    [InlineData(true, Portal + 1)]
    public async Task GetRunningBackup_BackupOfTheKindRuns_ItIsReturned(bool dump, int tenantId)
    {
        await using var stand = await Stand.StartAsync();
        var running = await stand.StartBackupAsync(dump);

        var found = await stand.Worker.GetRunningBackupAsync(tenantId, dump);

        found.Should().NotBeNull();
        found.TaskId.Should().Be(running.Id);
        found.Status.Should().Be(DistributedTaskStatus.Running);
        found.IsCompleted.Should().BeFalse();
    }

    [Fact]
    public async Task GetRunningBackup_BackupWaitsForAThread_ItIsReturned()
    {
        await using var stand = await Stand.StartAsync(maxThreadsCount: 1);
        await stand.StartBackupAsync(dump: true);
        var waiting = await stand.EnqueueBackupAsync(dump: false);

        var found = await stand.Worker.GetRunningBackupAsync(Portal, dump: false);

        waiting.Started.IsCompleted.Should().BeFalse("premise: the only thread is taken");
        found.Should().NotBeNull();
        found.TaskId.Should().Be(waiting.Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetRunningBackup_NoWorkerHasTakenTheRequest_NothingIsReturned(bool dump)
    {
        await using var stand = await Stand.StartAsync();
        var created = await stand.Worker.StartBackupAsync(CreateRequest(dump), enqueueTask: false);

        var found = await stand.Worker.GetRunningBackupAsync(Portal, dump);

        created.Status.Should().Be(DistributedTaskStatus.Created, "premise: no worker has queued the backup");
        found.Should().BeNull("a repeated start has to publish a lost request again");
    }

    [Theory]
    [InlineData(false, Portal)]
    [InlineData(true, Portal)]
    [InlineData(false, Portal + 1)]
    public async Task GetRunningBackup_OnlyABackupThatDoesNotBlockTheStartRuns_NothingIsReturned(bool dump, int tenantId)
    {
        await using var stand = await Stand.StartAsync();
        await stand.StartBackupAsync(dump: tenantId == Portal && !dump);

        (await stand.Worker.GetRunningBackupAsync(tenantId, dump)).Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetRunningBackup_TheBackupHasEnded_NothingIsReturned(bool dump)
    {
        await using var stand = await Stand.StartAsync();
        var ended = await stand.StartBackupAsync(dump);
        await stand.EndAsync(ended, DistributedTaskStatus.Completed);

        (await stand.Worker.GetRunningBackupAsync(Portal, dump)).Should().BeNull();
    }

    [Fact]
    public async Task GetRunningBackup_TheArchiveIsMadeAndTheStatusIsNotWrittenYet_NothingIsReturned()
    {
        await using var stand = await Stand.StartAsync();
        var ending = await stand.StartBackupAsync(dump: false);
        ending.IsCompleted = true;
        await ending.PublishChanges();

        var found = await stand.Worker.GetRunningBackupAsync(Portal, dump: false);

        (await stand.PeekAsync(ending)).Status.Should().Be(DistributedTaskStatus.Running, "premise: only the completion is written");
        found.Should().BeNull("a start makes a new backup then");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetRunningBackup_TheMessageOfItsEndWasLost_NothingIsReturned(bool dump)
    {
        var level = new SharedCacheLevel();
        using var workerCache = ServiceHybridCache.Create(level);
        using var apiCache = ServiceHybridCache.Create(level);
        await using var stand = await Stand.StartAsync(cache: workerCache);
        var api = stand.CreateWorkerOfAnotherProcess(apiCache);
        var running = await stand.StartBackupAsync(dump);
        (await api.GetRunningBackupAsync(Portal, dump)).Should().NotBeNull("premise: the other process sees the backup while it runs");

        await stand.EndAsync(running, DistributedTaskStatus.Completed);

        var copy = await (dump ? api.GetDumpBackupProgressAsync() : api.GetBackupProgressAsync(Portal));
        copy.IsCompleted.Should().BeFalse("premise: the memory of the other process holds the older state");
        (await api.GetRunningBackupAsync(Portal, dump)).Should().BeNull();
    }

    [Fact]
    public async Task GetRunningBackup_TheMessageOfItsCancelWasLost_NothingIsReturned()
    {
        var level = new SharedCacheLevel();
        using var workerCache = ServiceHybridCache.Create(level);
        using var apiCache = ServiceHybridCache.Create(level);
        await using var stand = await Stand.StartAsync(cache: workerCache);
        var api = stand.CreateWorkerOfAnotherProcess(apiCache);
        await stand.StartBackupAsync(dump: false);
        (await api.GetRunningBackupAsync(Portal, dump: false)).Should().NotBeNull("premise: the other process sees the backup while it runs");

        await stand.Worker.CancelBackupAsync(Portal);

        (await api.GetBackupProgressAsync(Portal)).Should().NotBeNull("premise: the memory of the other process holds the removed record");
        (await api.GetRunningBackupAsync(Portal, dump: false)).Should().BeNull();
    }

    [Fact]
    public async Task GetRunningBackup_TheDistributedLevelCannotBeRead_TheCopyOfTheProcessIsReturned()
    {
        var level = new SharedCacheLevel();
        using var workerCache = ServiceHybridCache.Create(level);
        using var apiCache = ServiceHybridCache.Create(level);
        await using var stand = await Stand.StartAsync(cache: workerCache);
        var api = stand.CreateWorkerOfAnotherProcess(apiCache);
        var running = await stand.StartBackupAsync(dump: false);
        (await api.GetRunningBackupAsync(Portal, dump: false)).Should().NotBeNull("premise: the other process sees the backup while it runs");

        level.Fails = true;
        var found = await api.GetRunningBackupAsync(Portal, dump: false);
        level.Fails = false;

        found.Should().NotBeNull();
        found.TaskId.Should().Be(running.Id);
    }

    [Fact]
    public async Task GetRunningBackup_TheMessageOfItsEnqueueWasLost_ItIsReturned()
    {
        var level = new SharedCacheLevel();
        using var workerCache = ServiceHybridCache.Create(level);
        using var apiCache = ServiceHybridCache.Create(level);
        await using var stand = await Stand.StartAsync(cache: workerCache);
        var api = stand.CreateWorkerOfAnotherProcess(apiCache);
        var created = await api.StartBackupAsync(CreateRequest(dump: false), enqueueTask: false);
        await stand.Worker.StartBackupAsync(CreateRequest(dump: false), taskId: created.TaskId);
        (await api.GetBackupProgressAsync(Portal)).Status.Should().Be(DistributedTaskStatus.Created, "premise: the memory of the other process holds the older state");

        var found = await api.GetRunningBackupAsync(Portal, dump: false);

        found.Should().NotBeNull("a start would open another payment session");
        found.TaskId.Should().Be(created.TaskId);
    }

    [Fact]
    public async Task GetRunningBackup_TheMessageOfTheListThatNamesItWasLost_ItIsReturned()
    {
        var level = new SharedCacheLevel();
        using var workerCache = ServiceHybridCache.Create(level);
        using var apiCache = ServiceHybridCache.Create(level);
        await using var stand = await Stand.StartAsync(cache: workerCache);
        var api = stand.CreateWorkerOfAnotherProcess(apiCache);
        await stand.StartBackupAsync(dump: true);
        (await api.GetDumpBackupProgressAsync()).Should().NotBeNull("premise: the other process has read the list of the queue");
        var running = await stand.StartBackupAsync(dump: false);
        (await api.GetBackupProgressAsync(Portal)).Should().BeNull("premise: the memory of the other process holds the older list");

        var found = await api.GetRunningBackupAsync(Portal, dump: false);

        found.Should().NotBeNull();
        found.TaskId.Should().Be(running.Id);
    }

    [Fact]
    public async Task StartBackup_TheMessageOfTheCancelWasLost_ANewBackupIsMadeAndRuns()
    {
        var level = new SharedCacheLevel();
        using var workerCache = ServiceHybridCache.Create(level);
        using var apiCache = ServiceHybridCache.Create(level);
        await using var stand = await Stand.StartAsync(cache: workerCache);
        var api = stand.CreateWorkerOfAnotherProcess(apiCache);
        var cancelled = await stand.StartBackupAsync(dump: false);
        (await api.GetBackupProgressAsync(Portal)).Should().NotBeNull("premise: the other process has read the backup");
        await stand.Worker.CancelBackupAsync(Portal);

        var started = await api.StartBackupAsync(CreateRequest(dump: false), enqueueTask: false);
        await stand.Worker.StartBackupAsync(CreateRequest(dump: false), taskId: started.TaskId);

        started.TaskId.Should().NotBe(cancelled.Id, "the mark of the cancel goes by the id and would end the new backup");
        var next = stand.Jobs[^1];
        await next.Started.WaitAsync(_deadline, TestContext.Current.CancellationToken);
        await stand.EndAsync(next, DistributedTaskStatus.Completed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StartBackup_TheMessageOfTheEndWasLost_ANewBackupIsMade(bool dump)
    {
        var level = new SharedCacheLevel();
        using var workerCache = ServiceHybridCache.Create(level);
        using var apiCache = ServiceHybridCache.Create(level);
        await using var stand = await Stand.StartAsync(cache: workerCache);
        var api = stand.CreateWorkerOfAnotherProcess(apiCache);
        var ended = await stand.StartBackupAsync(dump);
        (await api.GetRunningBackupAsync(Portal, dump)).Should().NotBeNull("premise: the other process has read the backup while it ran");
        await stand.EndAsync(ended, DistributedTaskStatus.Completed);

        var started = await api.StartBackupAsync(CreateRequest(dump), enqueueTask: false);

        started.TaskId.Should().NotBe(ended.Id, "the record of the history goes by the id");
        started.Status.Should().Be(DistributedTaskStatus.Created);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StartScheduledBackup_TheMessageOfTheEndWasLost_ANewBackupIsMade(bool dump)
    {
        var level = new SharedCacheLevel();
        using var firstCache = ServiceHybridCache.Create(level);
        using var secondCache = ServiceHybridCache.Create(level);
        await using var stand = await Stand.StartAsync(cache: firstCache);
        var secondWorker = stand.CreateWorkerOfAnotherProcess(secondCache);
        var ended = await stand.StartBackupAsync(dump);
        (await secondWorker.GetRunningBackupAsync(Portal, dump)).Should().NotBeNull("premise: the other worker has read the backup while it ran");
        await stand.EndAsync(ended, DistributedTaskStatus.Completed);

        await secondWorker.StartScheduledBackupAsync(new BackupSchedule { TenantId = Portal, Dump = dump, StorageParams = "{}" }, 0, default);

        stand.Jobs.Should().HaveCount(2, "without a job nothing closes the payment session of the run");
        stand.Jobs[1].Id.Should().NotBe(ended.Id);
    }

    [Fact]
    public async Task Stop_BackupsOfThisWorkerAndOfAnotherOne_OnlyItsOwnAreCancelled()
    {
        await using var stand = await Stand.StartAsync(maxThreadsCount: 1);
        var other = await stand.PublishBackupAsync(dump: false, ASC.Common.Threading.DistributedTaskQueue<BackupProgressItem>.INSTANCE_ID + 1);
        var running = await stand.StartBackupAsync(dump: true);
        var waiting = await stand.EnqueueBackupAsync(dump: false, Portal + 1);
        var sent = stand.RecordCancels();

        await stand.Worker.StopAsync(TestContext.Current.CancellationToken);

        sent.Should().OnlyContain(message => message.CancelRequested);
        sent.Select(message => message.Id).Distinct().Should().BeEquivalentTo(running.Id, waiting.Id);
        (await stand.PeekAsync(other)).Should().NotBeNull();
        (await stand.PeekAsync(waiting)).Should().BeNull();
    }

    [Fact]
    public void InstanceId_IsNotTheProcessIdAlone()
    {
        ASC.Common.Threading.DistributedTaskQueue<BackupProgressItem>.INSTANCE_ID.Should().NotBe(Environment.ProcessId, "two containers often have the same one");
    }

    private static StartBackupRequest CreateRequest(bool dump, int tenantId = Portal)
    {
        return new StartBackupRequest { TenantId = tenantId, Dump = dump, StorageParams = [] };
    }

    private sealed class Stand : IAsyncDisposable
    {
        private readonly RunningTaskQueue<BackupProgressItem> _running;
        private readonly ServiceProvider _provider;
        private readonly TempPath _tempPath;

        private Stand(RunningTaskQueue<BackupProgressItem> running)
        {
            _running = running;
            _provider = new ServiceCollection().AddTransient<BackupProgressItem>(_ =>
            {
                var job = new Job();
                Jobs.Add(job);

                return job;
            }).BuildServiceProvider();

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["web:temp"] = Path.GetTempPath() })
                .Build();
            _tempPath = new TempPath(null, configuration);
            Worker = CreateWorker(running.Queue);
        }

        public BackupWorker Worker { get; }

        public List<Job> Jobs { get; } = [];

        public static async Task<Stand> StartAsync(int maxThreadsCount = 3, IFusionCache? cache = null)
        {
            return new Stand(await RunningTaskQueue<BackupProgressItem>.StartAsync(maxThreadsCount, cache: cache));
        }

        public async Task<Job> StartBackupAsync(bool dump)
        {
            var job = await EnqueueBackupAsync(dump);
            await job.Started.WaitAsync(_deadline, TestContext.Current.CancellationToken);

            return job;
        }

        /// <summary>
        /// The lookups of another process, the API: the same records through a cache of its own, which no message of
        /// the one of the worker reaches.
        /// </summary>
        public BackupWorker CreateWorkerOfAnotherProcess(IFusionCache cache)
        {
            return CreateWorker(new ASC.Common.Threading.DistributedTaskQueue<BackupProgressItem>(
                Channel.CreateUnbounded<BackupProgressItem>().Writer,
                new MemoryCacheNotify<DistributedTaskCancelation>(),
                cache,
                NullLogger<ASC.Common.Threading.DistributedTaskQueue<BackupProgressItem>>.Instance,
                new InMemoryLockProvider())
            {
                Name = typeof(BackupProgressItem).FullName
            });
        }

        private BackupWorker CreateWorker(ASC.Common.Threading.DistributedTaskQueue<BackupProgressItem> queue)
        {
            return new BackupWorker(new FactoryOf(queue), _provider, _tempPath, new InMemoryLockProvider(), NullLogger<BackupWorker>.Instance);
        }

        /// <summary>Hands a backup to the worker and does not wait for a thread to take it.</summary>
        public async Task<Job> EnqueueBackupAsync(bool dump, int tenantId = Portal)
        {
            await Worker.StartBackupAsync(CreateRequest(dump, tenantId));

            return Jobs[^1];
        }

        /// <summary>The record of a backup that another process keeps: this one has no job for it.</summary>
        public async Task<Job> PublishBackupAsync(bool dump, int instanceId)
        {
            await Worker.StartBackupAsync(CreateRequest(dump), enqueueTask: false);
            var job = Jobs[^1];
            job.InstanceId = instanceId;
            await _running.Queue.PublishTask(job);

            return job;
        }

        public Task<BackupProgressItem> PeekAsync(Job job)
        {
            return _running.Queue.PeekTask(job.Id);
        }

        public async Task<(Job Cancelled, Job Next)> StartNextAndEndCancelledAsync(bool dump)
        {
            var cancelled = await StartBackupAsync(dump);
            await Worker.CancelBackupAsync(Portal);
            var next = await StartBackupAsync(dump);
            await EndAsync(cancelled, DistributedTaskStatus.Canceled);

            return (cancelled, next);
        }

        public async Task EndAsync(Job job, DistributedTaskStatus expected)
        {
            job.Release();
            (await _running.WaitForEndAsync(job)).Should().Equal(expected);

            // the end shows in the memory of the worker before it is written to the level the other processes read
            var deadline = DateTime.UtcNow + _deadline;
            while (await _running.Queue.PeekSharedTask(job.Id) is { IsCompleted: false } && DateTime.UtcNow < deadline)
            {
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }
        }

        public ConcurrentQueue<DistributedTaskCancelation> RecordCancels()
        {
            return _running.RecordCancels();
        }

        public Task<BackupProgress> GetProgressAsync(bool dump)
        {
            return dump ? Worker.GetDumpBackupProgressAsync() : Worker.GetBackupProgressAsync(Portal);
        }

        public async ValueTask DisposeAsync()
        {
            Jobs.ForEach(job => job.Release());
            await _running.DisposeAsync();
            await _provider.DisposeAsync();
        }
    }

    private sealed class Job : BackupProgressItem
    {
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Started => _started.Task;

        public void Release()
        {
            _released.TrySetResult();
        }

        protected override async Task DoJob()
        {
            _started.TrySetResult();
            await _released.Task;
            IsCompleted = true;
        }
    }

    private sealed class FactoryOf(ASC.Common.Threading.DistributedTaskQueue<BackupProgressItem> queue) : ASC.Common.Threading.IDistributedTaskQueueFactory
    {
        public ASC.Common.Threading.DistributedTaskQueue<T> CreateQueue<T>() where T : ASC.Common.Threading.DistributedTask
        {
            return (queue as ASC.Common.Threading.DistributedTaskQueue<T>)!;
        }
    }
}
