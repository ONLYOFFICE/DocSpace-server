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
/// The cancel and the clear of the data import while the parse of the portal still waits for a thread, over a queue
/// with one thread that is taken.
/// </summary>
public sealed class MigrationCancelWaitingParseTests
{
    private const int Portal = 1;
    private const int OtherPortal = 2;
    private const int PortalOfHolder = 3;

    private static readonly TimeSpan _deadline = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task Stop_ParseWaitsForAThread_ItIsRemovedAndOnlyTheOneOfTheOtherPortalRuns()
    {
        using var cache = ServiceHybridCache.Create();
        await using var running = await RunningTaskQueue<MigrationOperation>.StartAsync(maxThreadsCount: 1, cache: cache);
        await using var provider = new ServiceCollection().AddSingleton<IFusionCache>(cache).BuildServiceProvider();
        var worker = CreateWorker(running.Queue, provider);
        using var holder = await HoldThreadAsync(running);
        var waiting = await EnqueueParseAsync(running, Portal);
        var other = await EnqueueParseAsync(running, OtherPortal);

        await worker.Stop(Portal);

        (await worker.GetStatusAsync(Portal)).Should().BeNull();
        (await worker.GetStatusAsync(OtherPortal)).Should().BeSameAs(other);
        holder.Release();
        (await running.WaitForEndAsync(other)).Should().Equal(DistributedTaskStatus.Completed);
        other.HasRun.Should().BeTrue();
        waiting.HasRun.Should().BeFalse("the only thread has passed it by the time the parse enqueued after it has ended");
        (await worker.GetStatusAsync(Portal)).Should().BeNull();
    }

    [Fact]
    public async Task Clear_ParseWaitsForAThread_ItStaysAndRuns()
    {
        using var cache = ServiceHybridCache.Create();
        await using var running = await RunningTaskQueue<MigrationOperation>.StartAsync(maxThreadsCount: 1, cache: cache);
        await using var provider = new ServiceCollection().AddSingleton<IFusionCache>(cache).BuildServiceProvider();
        var worker = CreateWorker(running.Queue, provider);
        using var holder = await HoldThreadAsync(running);
        var waiting = await EnqueueParseAsync(running, Portal);

        await worker.Clear(Portal);

        (await worker.GetStatusAsync(Portal)).Should().BeSameAs(waiting);
        holder.Release();
        (await running.WaitForEndAsync(waiting)).Should().Equal(DistributedTaskStatus.Completed);
        waiting.HasRun.Should().BeTrue();
    }

    /// <summary>
    /// The limit of a cancel: it removes the record, and only its message tells the process that holds the job.
    /// </summary>
    [Fact]
    public async Task Stop_ParseWaitsAndTheMessageOfTheCancelIsLost_ItStillRuns()
    {
        using var cache = ServiceHybridCache.Create();
        await using var running = await RunningTaskQueue<MigrationOperation>.StartAsync(maxThreadsCount: 1, cache: cache);
        await using var provider = new ServiceCollection().AddSingleton<IFusionCache>(cache).BuildServiceProvider();
        var worker = CreateWorker(running.CreateQueueWithLostMessages(), provider);
        using var holder = await HoldThreadAsync(running);
        var waiting = await EnqueueParseAsync(running, Portal);

        await worker.Stop(Portal);

        (await worker.GetStatusAsync(Portal)).Should().BeNull();
        holder.Release();
        (await running.WaitForEndAsync(waiting)).Should().Equal(DistributedTaskStatus.Completed);
        waiting.HasRun.Should().BeTrue();
    }

    private static MigrationWorker CreateWorker(ASC.Common.Threading.DistributedTaskQueue<MigrationOperation> queue, IServiceProvider provider)
    {
        return new MigrationWorker(new FactoryOf(queue), provider, NullLogger<MigrationWorker>.Instance);
    }

    private static async Task<Parse> HoldThreadAsync(RunningTaskQueue<MigrationOperation> running)
    {
        var holder = new Parse(PortalOfHolder, released: false);
        await running.Queue.EnqueueTask(holder);
        await holder.Started.WaitAsync(_deadline, TestContext.Current.CancellationToken);

        return holder;
    }

    private static async Task<Parse> EnqueueParseAsync(RunningTaskQueue<MigrationOperation> running, int tenantId)
    {
        var parse = new Parse(tenantId, released: true);
        await running.Queue.EnqueueTask(parse);

        return parse;
    }

    /// <summary>A parse as the worker starts it, whose job only waits until the test releases it.</summary>
    private sealed class Parse : MigrationOperation, IDisposable
    {
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Parse(int tenantId, bool released)
        {
            InitParse(tenantId, Guid.Empty, "Nextcloud");

            if (released)
            {
                Release();
            }
        }

        public Task Started => _started.Task;

        public bool HasRun => _started.Task.IsCompleted;

        public void Release()
        {
            _released.TrySetResult();
        }

        /// <summary>A failed test must not leave the thread taken: the queue waits for the job when it stops.</summary>
        public void Dispose()
        {
            Release();
        }

        protected override Task DoJob()
        {
            _started.TrySetResult();

            return _released.Task;
        }
    }

    private sealed class FactoryOf(ASC.Common.Threading.DistributedTaskQueue<MigrationOperation> queue) : ASC.Common.Threading.IDistributedTaskQueueFactory
    {
        public ASC.Common.Threading.DistributedTaskQueue<T> CreateQueue<T>() where T : ASC.Common.Threading.DistributedTask
        {
            return (ASC.Common.Threading.DistributedTaskQueue<T>)(object)queue;
        }
    }
}
