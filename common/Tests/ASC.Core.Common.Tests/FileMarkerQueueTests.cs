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
/// The queue of the "new" marks keeps no record of its tasks: nothing reads their state, and the key list of the queue
/// and its lock are shared by all portals, so every new file of the installation waited there for the ones before it.
/// </summary>
public sealed class FileMarkerQueueTests : IDisposable
{
    private readonly FusionCache _cache = ServiceHybridCache.Create();
    private readonly Channel<FileMarkerTask> _channel = Channel.CreateUnbounded<FileMarkerTask>();
    private readonly CountingLockProvider _locks = new();
    private readonly ASC.Common.Threading.DistributedTaskWaitList<FileMarkerTask> _waiting = new();

    public void Dispose()
    {
        _cache.Dispose();
    }

    [Fact]
    public async Task EnqueueTask_Mark_ReachesTheWorkerWithoutALockOrARecord()
    {
        var task = new FileMarkerTask();
        var queue = CreateQueue();

        await queue.EnqueueTask(task);

        _channel.Reader.TryRead(out var taken).Should().BeTrue();
        taken.Should().BeSameAs(task);
        await ShouldLeaveNoTrace(queue, task);
    }

    [Fact]
    public async Task Worker_RunsAMarkToItsEnd_WithoutALockOrARecord()
    {
        var first = CreateRunnableTask();
        var second = CreateRunnableTask();
        var queue = CreateQueue();
        var errors = new ErrorCounter();
        await using var provider = new ServiceCollection().AddSingleton<ASC.Common.Threading.IDistributedTaskQueueFactory>(new SingleQueueFactory(queue)).BuildServiceProvider();
        using var worker = new ASC.Common.Threading.DistributedTaskQueueService<FileMarkerTask>(
            provider, _channel.Reader, _locks, new MemoryCacheNotify<DistributedTaskCancelation>(), errors, _waiting);

        await worker.StartAsync(TestContext.Current.CancellationToken);
        await queue.EnqueueTask(first);
        await queue.EnqueueTask(second);

        // one thread runs the marks in turn: when the second has ended, everything the worker does after the first is done
        var deadline = Stopwatch.StartNew();
        while (second.Status != DistributedTaskStatus.Completed && deadline.Elapsed < TimeSpan.FromSeconds(10))
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        await worker.StopAsync(TestContext.Current.CancellationToken);

        first.Status.Should().Be(DistributedTaskStatus.Completed);
        second.Status.Should().Be(DistributedTaskStatus.Completed);
        errors.Count.Should().Be(0);
        await ShouldLeaveNoTrace(queue, first);
    }

    [Fact]
    public void RegisterFileMarkerQueues_GivesTheMarksSeveralThreads()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        ASC.Web.Files.Utils.FileMarkerQueueExtension.RegisterFileMarkerQueues(services);
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptionsMonitor<DistributedTaskQueueFactoryOptions>>();

        options.Get(typeof(FileMarkerTask).FullName).MaxThreadsCount.Should().Be(5);
        options.Get(typeof(ASC.Web.Files.Utils.AsyncTaskData<string>).FullName).MaxThreadsCount.Should().Be(5);
    }

    /// <summary>
    /// A process that hosts several services registers the queue once for each of them: the options are configured in
    /// the order of the registrations, so the last one decides.
    /// </summary>
    [Fact]
    public void RegisterQueue_TwiceWithDifferentThreads_TheLastRegistrationDecides()
    {
        ThreadsOfMarks([], services => ASC.Common.Threading.DefaultDistributedTaskQueueFactoryExtension.RegisterQueue<FileMarkerTask>(services, 7)).Should().Be(7);
    }

    /// <summary>The configuration key of the queue wins over the registered number.</summary>
    [Fact]
    public void RegisterFileMarkerQueues_ThreadsOfTheConfiguration_AreUsed()
    {
        ThreadsOfMarks(new() { ["core:queue:AsyncTaskData`1:maxThreadsCount"] = "8" }, _ => { }).Should().Be(8);
    }

    private static int ThreadsOfMarks(Dictionary<string, string?> configuration, Action<IServiceCollection> registerMore)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(configuration).Build());
        ASC.Web.Files.Utils.FileMarkerQueueExtension.RegisterFileMarkerQueues(services);
        registerMore(services);
        using var provider = services.BuildServiceProvider();

        return provider.GetRequiredService<IOptionsMonitor<DistributedTaskQueueFactoryOptions>>().Get(typeof(FileMarkerTask).FullName).MaxThreadsCount;
    }

    private async Task ShouldLeaveNoTrace(ASC.Common.Threading.DistributedTaskQueue<FileMarkerTask> queue, FileMarkerTask task)
    {
        _locks.Taken.Should().Be(0);
        (await queue.LoadKeysFromCache()).Should().BeEmpty();
        (await queue.PeekTask(task.Id)).Should().BeNull();
    }

    /// <summary>A mark whose job fails on the empty scope; the job logs that itself and ends.</summary>
    private static FileMarkerTask CreateRunnableTask()
    {
        var scopes = new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();

        return new FileMarkerTask(scopes, NullLogger<FileMarkerTask>.Instance);
    }

    private ASC.Common.Threading.DistributedTaskQueue<FileMarkerTask> CreateQueue()
    {
        return new ASC.Common.Threading.DistributedTaskQueue<FileMarkerTask>(
            _channel.Writer,
            new MemoryCacheNotify<DistributedTaskCancelation>(),
            _cache,
            NullLogger<ASC.Common.Threading.DistributedTaskQueue<FileMarkerTask>>.Instance,
            _locks, _waiting)
        {
            Name = "marker-queue-test"
        };
    }

    private sealed class SingleQueueFactory(object queue) : ASC.Common.Threading.IDistributedTaskQueueFactory
    {
        public ASC.Common.Threading.DistributedTaskQueue<T> CreateQueue<T>() where T : ASC.Common.Threading.DistributedTask
        {
            return (ASC.Common.Threading.DistributedTaskQueue<T>)queue;
        }
    }

    private sealed class CountingLockProvider : IDistributedLockProvider
    {
        private readonly InMemoryLockProvider _inner = new();
        private int _taken;

        public int Taken => _taken;

        public Task<IDistributedLockHandle> TryAcquireFairLockAsync(string resource, TimeSpan timeout = default, bool throwIfNotAcquired = true, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _taken);

            return _inner.TryAcquireFairLockAsync(resource, timeout, throwIfNotAcquired, cancellationToken);
        }

        public Task<IDistributedLockHandle> TryAcquireLockAsync(string resource, TimeSpan timeout = default, bool throwIfNotAcquired = true, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _taken);

            return _inner.TryAcquireLockAsync(resource, timeout, throwIfNotAcquired, cancellationToken);
        }
    }

    private sealed class ErrorCounter : ILogger<ASC.Common.Threading.DistributedTaskQueueService<FileMarkerTask>>
    {
        private int _count;

        public int Count => _count;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Error)
            {
                Interlocked.Increment(ref _count);
            }
        }
    }
}
