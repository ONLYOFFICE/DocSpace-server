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
/// A task that waits in the channel for a free worker thread keeps its record: the process that holds it renews the
/// record on each pass of its cleaner. A task a thread has taken and a record that was removed are treated as before.
/// </summary>
public sealed class DistributedTaskWaitingRecordTests : IDisposable
{
    private const string QueueName = "waiting-record-test";
    private const int Lifetime = 60;

    private readonly FusionCache _cache = ServiceHybridCache.Create();
    private readonly Channel<ASC.Common.Threading.DistributedTask> _channel = Channel.CreateUnbounded<ASC.Common.Threading.DistributedTask>();
    private readonly ASC.Common.Threading.DistributedTaskWaitList<ASC.Common.Threading.DistributedTask> _waiting = new();
    private readonly InMemoryLockProvider _locks = new();

    public void Dispose()
    {
        _cache.Dispose();
    }

    [Fact]
    public async Task Sweep_TaskStillWaitsForAThread_KeepsItsRecord()
    {
        var queue = CreateQueue();
        var task = new ASC.Common.Threading.DistributedTask { Id = Guid.NewGuid().ToString() };
        await queue.EnqueueTask(task);
        await MakeRecordOldAsync(queue, task);

        await CreateWorker().SweepAsync(queue, TestContext.Current.CancellationToken);

        (await queue.PeekTask(task.Id)).Should().NotBeNull("the task has not run yet, and its caller asks for its state");
        (await queue.LoadKeysFromCache()).Should().Contain(task.Id);
    }

    [Fact]
    public async Task Sweep_TaskAThreadHasTaken_NothingPublishedForTheLifetime_DropsItsRecord()
    {
        var queue = CreateQueue();
        var task = new ASC.Common.Threading.DistributedTask { Id = Guid.NewGuid().ToString() };
        await queue.EnqueueTask(task);
        _waiting.Remove(task);
        await MakeRecordOldAsync(queue, task);

        await CreateWorker().SweepAsync(queue, TestContext.Current.CancellationToken);

        (await queue.PeekTask(task.Id)).Should().BeNull();
        (await queue.LoadKeysFromCache()).Should().NotContain(task.Id);
    }

    [Fact]
    public async Task KeepWaitingTasks_RecordWasRemoved_WritesNoneBack()
    {
        var queue = CreateQueue();
        var task = new ASC.Common.Threading.DistributedTask { Id = Guid.NewGuid().ToString() };
        await queue.EnqueueTask(task);
        await queue.DequeueTask(task.Id);

        await queue.KeepWaitingTasksAsync();

        (await queue.PeekTask(task.Id)).Should().BeNull();
    }

    [Fact]
    public async Task KeepWaitingTasks_RenewsTheRecordOfAWaitingTask()
    {
        var queue = CreateQueue();
        var task = new ASC.Common.Threading.DistributedTask { Id = Guid.NewGuid().ToString() };
        await queue.EnqueueTask(task);
        await MakeRecordOldAsync(queue, task);

        await queue.KeepWaitingTasksAsync();

        (await queue.PeekTask(task.Id)).LastModifiedOn.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(Lifetime / 2));
    }

    [Fact]
    public async Task KeepWaitingTasks_OneRecordCannotBeRenewed_TheOthersAreRenewedAndThePassEnds()
    {
        // the pass takes the waiting tasks in no particular order: with several tasks around the broken one some of
        // them come after it, whatever the order is
        var queue = CreateQueue();
        var broken = new ASC.Common.Threading.DistributedTask { Id = Guid.NewGuid().ToString() };
        var others = Enumerable.Range(0, 8).Select(_ => new ASC.Common.Threading.DistributedTask { Id = Guid.NewGuid().ToString() }).ToList();

        foreach (var task in others.Take(4).Append(broken).Concat(others.Skip(4)))
        {
            await queue.EnqueueTask(task);
            await MakeRecordOldAsync(queue, task);
        }

        broken.Publication = _ => throw new InvalidOperationException("the cache does not answer");

        await queue.KeepWaitingTasksAsync();

        foreach (var task in others)
        {
            (await queue.PeekTask(task.Id)).LastModifiedOn.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(Lifetime / 2));
        }
    }

    /// <summary>
    /// A publication stamps the task with the time of the write before it writes. When the write fails, the record
    /// is as old as it was, so the next pass has to try again and must not take the task for one written just now.
    /// </summary>
    [Fact]
    public async Task KeepWaitingTasks_ARenewalThatFailed_IsTriedAgainOnTheNextPass()
    {
        var queue = CreateQueue();
        var task = new ASC.Common.Threading.DistributedTask { Id = Guid.NewGuid().ToString() };
        await queue.EnqueueTask(task);
        await MakeRecordOldAsync(queue, task);
        var publish = task.Publication;
        var failed = false;
        task.Publication = async published =>
        {
            if (!failed)
            {
                failed = true;
                published.LastModifiedOn = DateTime.UtcNow;

                throw new InvalidOperationException("the cache does not answer");
            }

            await publish(published);
        };

        await queue.KeepWaitingTasksAsync();
        (await queue.PeekTask(task.Id)).LastModifiedOn.Should().BeBefore(DateTime.UtcNow.AddSeconds(-Lifetime), "the write of the first pass failed");

        await queue.KeepWaitingTasksAsync();

        (await queue.PeekTask(task.Id)).LastModifiedOn.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(Lifetime / 2));
    }

    [Fact]
    public async Task KeepWaitingTasks_RecordIsYoungerThanTheRenewalAge_IsNotWritten()
    {
        var queue = CreateQueue();
        var task = new ASC.Common.Threading.DistributedTask { Id = Guid.NewGuid().ToString() };
        await queue.EnqueueTask(task);
        var written = DateTime.UtcNow.AddSeconds(-5);
        task.LastModifiedOn = written;

        await queue.KeepWaitingTasksAsync();

        (await queue.PeekTask(task.Id)).LastModifiedOn.Should().Be(written);
    }

    [Fact]
    public async Task KeepWaitingTasks_RecordWrittenSinceByAnEarlierTaskWithTheSameId_IsLeftAlone()
    {
        var queue = CreateQueue();
        var waiting = new ASC.Common.Threading.DistributedTask { Id = "report" };
        await queue.EnqueueTask(waiting);
        waiting.LastModifiedOn = DateTime.UtcNow.AddSeconds(-(Lifetime + 1));

        // the earlier task with that id ended after the later one was put into the queue: its final state is the record
        var ended = new ASC.Common.Threading.DistributedTask { Id = "report", Status = DistributedTaskStatus.Completed, LastModifiedOn = DateTime.UtcNow.AddSeconds(-30) };
        await _cache.SetAsync(ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTask>.QUEUE_DEFAULT_PREFIX + QueueName + ended.Id, ended, TimeSpan.FromDays(1), token: TestContext.Current.CancellationToken);

        await queue.KeepWaitingTasksAsync();

        var record = await queue.PeekTask("report");

        record.Status.Should().Be(DistributedTaskStatus.Completed);
        record.LastModifiedOn.Should().Be(ended.LastModifiedOn);
    }

    [Theory]
    [InlineData(60, 19, false)]
    [InlineData(60, 20, true)]
    [InlineData(600, 289, false)]
    [InlineData(600, 290, true)]
    [InlineData(20, 0, true)]
    [InlineData(0, 0, true)]
    public void IsDueForRenewal_HalfTheLifetimeLessOnePassOfTheCleaner(int lifetimeInSeconds, int ageInSeconds, bool due)
    {
        var now = new DateTime(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);

        ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTask>.IsDueForRenewal(now.AddSeconds(-ageInSeconds), now, lifetimeInSeconds).Should().Be(due);
    }

    [Fact]
    public async Task Worker_TakesTheTask_TheTaskNoLongerWaits()
    {
        var queue = CreateQueue();
        var task = new ASC.Common.Threading.DistributedTask { Id = Guid.NewGuid().ToString() };
        await using var provider = new ServiceCollection().AddSingleton<ASC.Common.Threading.IDistributedTaskQueueFactory>(new SingleQueueFactory(queue)).BuildServiceProvider();
        using var worker = CreateWorker(provider);

        await queue.EnqueueTask(task);
        _waiting.Contains(task).Should().BeTrue();

        await worker.StartAsync(TestContext.Current.CancellationToken);

        var deadline = Stopwatch.StartNew();
        while (_waiting.Contains(task) && deadline.Elapsed < TimeSpan.FromSeconds(10))
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        await worker.StopAsync(TestContext.Current.CancellationToken);

        _waiting.Contains(task).Should().BeFalse();
    }

    [Fact]
    public void WaitList_RemoveOfAnEarlierTaskWithTheSameId_KeepsTheLaterOne()
    {
        var earlier = new ASC.Common.Threading.DistributedTask { Id = "report" };
        var later = new ASC.Common.Threading.DistributedTask { Id = "report" };
        _waiting.Add(earlier);
        _waiting.Add(later);

        _waiting.Remove(earlier);

        _waiting.Contains(later).Should().BeTrue();
        _waiting.Contains(earlier).Should().BeFalse();
        _waiting.Snapshot().Should().ContainSingle().Which.Should().BeSameAs(later);
    }

    /// <summary>
    /// The record as it is when nothing has changed the task for longer than the queue keeps an unchanged one.
    /// </summary>
    private async Task MakeRecordOldAsync(ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTask> queue, ASC.Common.Threading.DistributedTask task)
    {
        task.LastModifiedOn = DateTime.UtcNow.AddSeconds(-(Lifetime + 1));
        await _cache.SetAsync(ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTask>.QUEUE_DEFAULT_PREFIX + QueueName + task.Id, task, TimeSpan.FromDays(1), token: TestContext.Current.CancellationToken);

        (await queue.PeekTask(task.Id)).LastModifiedOn.Should().BeBefore(DateTime.UtcNow.AddSeconds(-Lifetime));
    }

    private ASC.Common.Threading.DistributedTaskQueueService<ASC.Common.Threading.DistributedTask> CreateWorker(IServiceProvider? provider = null)
    {
        return new ASC.Common.Threading.DistributedTaskQueueService<ASC.Common.Threading.DistributedTask>(
            provider ?? new ServiceCollection().BuildServiceProvider(),
            _channel.Reader,
            _locks,
            new MemoryCacheNotify<DistributedTaskCancelation>(),
            NullLogger<ASC.Common.Threading.DistributedTaskQueueService<ASC.Common.Threading.DistributedTask>>.Instance,
            _waiting);
    }

    private ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTask> CreateQueue()
    {
        return new ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTask>(
            _channel.Writer,
            new MemoryCacheNotify<DistributedTaskCancelation>(),
            _cache,
            NullLogger<ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTask>>.Instance,
            _locks,
            _waiting)
        {
            Name = QueueName,
            TimeUntilUnregisterInSeconds = Lifetime
        };
    }

    private sealed class SingleQueueFactory(object queue) : ASC.Common.Threading.IDistributedTaskQueueFactory
    {
        public ASC.Common.Threading.DistributedTaskQueue<T> CreateQueue<T>() where T : ASC.Common.Threading.DistributedTask
        {
            return (ASC.Common.Threading.DistributedTaskQueue<T>)queue;
        }
    }
}
