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
/// The threads of a queue take their tasks from one channel: a task starts on the first thread that gets free, and
/// does not wait behind a long task while another thread of the queue stands idle.
/// </summary>
public sealed class DistributedTaskQueueThreadsTests : IDisposable
{
    private readonly FusionCache _cache = ServiceHybridCache.Create();
    private readonly Channel<ASC.Common.Threading.DistributedTask> _channel = Channel.CreateUnbounded<ASC.Common.Threading.DistributedTask>();
    private readonly ASC.Common.Threading.DistributedTaskWaitList<ASC.Common.Threading.DistributedTask> _waiting = new();
    private readonly InMemoryLockProvider _locks = new();

    public void Dispose()
    {
        _cache.Dispose();
    }

    [Fact]
    public async Task TwoThreads_OneHeldByALongTask_TheOtherRunsEveryShortTask()
    {
        var queue = CreateQueue(threads: 2);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var longTask = new GateTask(release.Task) { Id = "long" };
        var shortTasks = Enumerable.Range(0, 4).Select(i => new GateTask(Task.CompletedTask) { Id = "short" + i }).ToList();
        await using var provider = new ServiceCollection().AddSingleton<ASC.Common.Threading.IDistributedTaskQueueFactory>(new SingleQueueFactory(queue)).BuildServiceProvider();
        using var worker = new ASC.Common.Threading.DistributedTaskQueueService<ASC.Common.Threading.DistributedTask>(
            provider, _channel.Reader, _locks, new MemoryCacheNotify<DistributedTaskCancelation>(),
            NullLogger<ASC.Common.Threading.DistributedTaskQueueService<ASC.Common.Threading.DistributedTask>>.Instance, _waiting);

        await worker.StartAsync(TestContext.Current.CancellationToken);

        try
        {
            await queue.EnqueueTask(longTask);
            foreach (var task in shortTasks)
            {
                await queue.EnqueueTask(task);
            }

            var deadline = Stopwatch.StartNew();
            while (shortTasks.Any(t => !t.Ran) && deadline.Elapsed < TimeSpan.FromSeconds(10))
            {
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }

            shortTasks.Where(t => !t.Ran).Select(t => t.Id).Should().BeEmpty("one thread of the two is free for them");
            longTask.Ran.Should().BeFalse();
        }
        finally
        {
            release.SetResult();
            await worker.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task OneThread_RunsTheTasksInTheOrderTheyWereQueued()
    {
        var queue = CreateQueue(threads: 1);
        var order = new ConcurrentQueue<string>();
        var tasks = Enumerable.Range(0, 20).Select(i => new GateTask(Task.CompletedTask, order) { Id = "t" + i }).ToList();
        await using var provider = new ServiceCollection().AddSingleton<ASC.Common.Threading.IDistributedTaskQueueFactory>(new SingleQueueFactory(queue)).BuildServiceProvider();
        using var worker = new ASC.Common.Threading.DistributedTaskQueueService<ASC.Common.Threading.DistributedTask>(
            provider, _channel.Reader, _locks, new MemoryCacheNotify<DistributedTaskCancelation>(),
            NullLogger<ASC.Common.Threading.DistributedTaskQueueService<ASC.Common.Threading.DistributedTask>>.Instance, _waiting);

        foreach (var task in tasks)
        {
            await queue.EnqueueTask(task);
        }

        await worker.StartAsync(TestContext.Current.CancellationToken);

        var deadline = Stopwatch.StartNew();
        while (order.Count < tasks.Count && deadline.Elapsed < TimeSpan.FromSeconds(10))
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        await worker.StopAsync(TestContext.Current.CancellationToken);

        order.Should().Equal(tasks.Select(t => t.Id));
    }

    private ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTask> CreateQueue(int threads)
    {
        return new ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTask>(
            _channel.Writer,
            new MemoryCacheNotify<DistributedTaskCancelation>(),
            _cache,
            NullLogger<ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTask>>.Instance,
            _locks,
            _waiting)
        {
            Name = "queue-threads-test",
            MaxThreadsCount = threads,
            TimeUntilUnregisterInSeconds = 60
        };
    }

    private sealed class GateTask(Task gate, ConcurrentQueue<string>? order = null) : ASC.Common.Threading.DistributedTask
    {
        private volatile bool _ran;

        public bool Ran => _ran;

        public override async Task RunJob(CancellationToken cancellationToken)
        {
            await gate.WaitAsync(cancellationToken);
            order?.Enqueue(Id);
            _ran = true;
        }
    }

    private sealed class SingleQueueFactory(object queue) : ASC.Common.Threading.IDistributedTaskQueueFactory
    {
        public ASC.Common.Threading.DistributedTaskQueue<T> CreateQueue<T>() where T : ASC.Common.Threading.DistributedTask
        {
            return (ASC.Common.Threading.DistributedTaskQueue<T>)queue;
        }
    }
}
