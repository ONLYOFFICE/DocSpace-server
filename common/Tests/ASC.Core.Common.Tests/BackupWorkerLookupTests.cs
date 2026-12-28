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
            Worker = new BackupWorker(new FactoryOf(running.Queue), _provider, new TempPath(null, configuration), new InMemoryLockProvider(), NullLogger<BackupWorker>.Instance);
        }

        public BackupWorker Worker { get; }

        public List<Job> Jobs { get; } = [];

        public static async Task<Stand> StartAsync(int maxThreadsCount = 3)
        {
            return new Stand(await RunningTaskQueue<BackupProgressItem>.StartAsync(maxThreadsCount));
        }

        public async Task<Job> StartBackupAsync(bool dump)
        {
            var job = await EnqueueBackupAsync(dump);
            await job.Started.WaitAsync(_deadline, TestContext.Current.CancellationToken);

            return job;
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
