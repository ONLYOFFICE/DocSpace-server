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
/// A queue with its worker running, for a test of what <see cref="ASC.Common.Threading.DistributedTaskQueueService{T}"/>
/// does: the registrations of the product over a cache, a cancel notify and locks in the memory of this process.
/// </summary>
internal sealed class RunningTaskQueue<T> : IAsyncDisposable where T : ASC.Common.Threading.DistributedTask
{
    private static readonly TimeSpan _deadline = TimeSpan.FromSeconds(10);

    private readonly ServiceProvider _provider;

    private RunningTaskQueue(ServiceProvider provider)
    {
        _provider = provider;
        Worker = (ASC.Common.Threading.DistributedTaskQueueService<T>)provider.GetServices<IHostedService>().Single();
        Queue = provider.GetRequiredService<ASC.Common.Threading.IDistributedTaskQueueFactory>().CreateQueue<T>();
    }

    public ASC.Common.Threading.DistributedTaskQueue<T> Queue { get; }

    /// <summary>The service that runs the tasks, for a test that calls the pass of its cleaner without waiting for the timer.</summary>
    public ASC.Common.Threading.DistributedTaskQueueService<T> Worker { get; }

    public static async Task<RunningTaskQueue<T>> StartAsync(
        int maxThreadsCount,
        ILogger<ASC.Common.Threading.DistributedTaskQueue<T>>? logger = null,
        ILogger<ASC.Common.Threading.DistributedTaskQueueService<T>>? workerLogger = null,
        IFusionCache? cache = null,
        Func<ASC.Common.Threading.DistributedTaskQueue<T>, Task>? beforeStart = null,
        int timeUntilUnregisterInSeconds = 60)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        if (logger != null)
        {
            services.AddSingleton(logger);
        }

        if (workerLogger != null)
        {
            services.AddSingleton(workerLogger);
        }

        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddSingleton(_ => cache ?? ServiceHybridCache.Create());
        services.AddSingleton<ICacheNotify<DistributedTaskCancelation>, MemoryCacheNotify<DistributedTaskCancelation>>();
        services.AddSingleton<IDistributedLockProvider, InMemoryLockProvider>();
        services.AddSingleton<ASC.Common.Threading.IDistributedTaskQueueFactory, DefaultDistributedTaskQueueFactory>();

        var diHelper = new DIHelper();
        diHelper.Configure(services);
        diHelper.RegisterDistributedTask<T>();
        ASC.Common.Threading.DefaultDistributedTaskQueueFactoryExtension.RegisterQueue<T>(services, maxThreadsCount, timeUntilUnregisterInSeconds);

        var running = new RunningTaskQueue<T>(services.BuildServiceProvider());
        if (beforeStart != null)
        {
            await beforeStart(running.Queue);
        }

        await running.Worker.StartAsync(CancellationToken.None);

        return running;
    }

    /// <summary>
    /// The queue as a caller has it whose cancel messages do not reach the worker: the same records, another notify.
    /// </summary>
    public ASC.Common.Threading.DistributedTaskQueue<T> CreateQueueWithLostMessages()
    {
        return new ASC.Common.Threading.DistributedTaskQueue<T>(
            _provider.GetRequiredService<ChannelWriter<T>>(),
            new MemoryCacheNotify<DistributedTaskCancelation>(),
            _provider.GetRequiredService<IFusionCache>(),
            _provider.GetRequiredService<ILogger<ASC.Common.Threading.DistributedTaskQueue<T>>>(),
            _provider.GetRequiredService<IDistributedLockProvider>())
        {
            Name = typeof(T).FullName ?? typeof(T).Name
        };
    }

    /// <summary>
    /// Another process that has the queue but none of its tasks in memory: the cache given here, the same notify and locks.
    /// </summary>
    public AnotherProcess CreateAnotherProcess(IFusionCache cache)
    {
        var notify = _provider.GetRequiredService<ICacheNotify<DistributedTaskCancelation>>();
        var locks = _provider.GetRequiredService<IDistributedLockProvider>();
        var channel = Channel.CreateUnbounded<TaskOfAnotherProcess>();
        var queue = new ASC.Common.Threading.DistributedTaskQueue<TaskOfAnotherProcess>(
            channel.Writer,
            notify,
            cache,
            NullLogger<ASC.Common.Threading.DistributedTaskQueue<TaskOfAnotherProcess>>.Instance,
            locks)
        {
            Name = typeof(T).FullName ?? typeof(T).Name,
            TimeUntilUnregisterInSeconds = Queue.TimeUntilUnregisterInSeconds
        };
        var worker = new ASC.Common.Threading.DistributedTaskQueueService<TaskOfAnotherProcess>(
            _provider,
            channel.Reader,
            locks,
            notify,
            NullLogger<ASC.Common.Threading.DistributedTaskQueueService<TaskOfAnotherProcess>>.Instance);

        return new AnotherProcess(queue, worker);
    }

    /// <summary>
    /// Hands the worker a cancel message as it arrives from another process, whatever the records say by then.
    /// </summary>
    public Task DeliverCancelAsync(DistributedTaskCancelation message)
    {
        return _provider.GetRequiredService<ICacheNotify<DistributedTaskCancelation>>().PublishAsync(message, CacheNotifyAction.Remove);
    }

    /// <summary>The cancel messages sent from now on.</summary>
    public ConcurrentQueue<DistributedTaskCancelation> RecordCancels()
    {
        var sent = new ConcurrentQueue<DistributedTaskCancelation>();
        _provider.GetRequiredService<ICacheNotify<DistributedTaskCancelation>>().Subscribe(sent.Enqueue, CacheNotifyAction.Remove);

        return sent;
    }

    /// <summary>
    /// Waits until the queue has recorded an end of every task, or 10 seconds, and returns the last recorded statuses.
    /// </summary>
    public async Task<DistributedTaskStatus?[]> WaitForEndAsync(params T[] tasks)
    {
        var elapsed = Stopwatch.StartNew();

        while (true)
        {
            var records = await Task.WhenAll(tasks.Select(task => Queue.PeekTask(task.Id)));
            var statuses = records.Select(record => record?.Status).ToArray();

            if (elapsed.Elapsed > _deadline
                || statuses.All(status => status is DistributedTaskStatus.Completed or DistributedTaskStatus.Canceled or DistributedTaskStatus.Failted))
            {
                return statuses;
            }

            await Task.Delay(20);
        }
    }

    /// <summary>
    /// Stops the worker. A job that still runs is waited for 10 seconds at most, so a failed test cannot hang on it.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        using var timeout = new CancellationTokenSource(_deadline);
        await Worker.StopAsync(timeout.Token);
        await _provider.DisposeAsync();
    }
}

/// <summary>
/// The queue as a process has it that runs none of its tasks: it sees their records only.
/// </summary>
internal sealed class AnotherProcess(
    ASC.Common.Threading.DistributedTaskQueue<TaskOfAnotherProcess> queue,
    ASC.Common.Threading.DistributedTaskQueueService<TaskOfAnotherProcess> worker)
{
    /// <summary>One pass of the cleaner of this process.</summary>
    public Task RemoveExpiredRecordsAsync()
    {
        return worker.RemoveExpiredRecords(queue, TestContext.Current.CancellationToken);
    }

    public async Task<bool> HasRecordAsync(string id)
    {
        return await queue.PeekTask(id) != null;
    }
}

/// <summary>
/// The record of a task as another process reads it. The tasks of a process are kept per type, so a type of its own
/// keeps the tasks of the worker under test out of the memory of that process.
/// </summary>
internal sealed class TaskOfAnotherProcess : ASC.Common.Threading.DistributedTask;

/// <summary>
/// A task whose job is the delegate of the test.
/// </summary>
internal sealed class DelegateTask(Func<CancellationToken, Task> job, bool keepsRecord = true) : ASC.Common.Threading.DistributedTask
{
    protected internal override bool KeepsRecord => keepsRecord;

    protected override Task DoJob()
    {
        return job(CancellationToken);
    }
}
