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
