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
/// The record of a task that waits for a thread: the queue refreshes it from the enqueue until a thread takes the task.
/// </summary>
public sealed class DistributedTaskQueueWaitingTests
{
    private static readonly TimeSpan _deadline = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task EnqueueTask_TheTaskWaitsLongerThanItsRecordIsKept_TheRecordAndItsKeyStay()
    {
        await using var running = await RunningTaskQueue<QueuedTask>.StartAsync(maxThreadsCount: 1, timeUntilUnregisterInSeconds: 3);
        await using var holder = await HoldThreadAsync(running);
        await using var waiting = new QueuedTask();
        await running.Queue.EnqueueTask(waiting);
        var enqueuedOn = waiting.LastModifiedOn;
        await Task.Delay(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);

        await running.Worker.RemoveExpiredRecords(running.Queue, TestContext.Current.CancellationToken);

        var record = await running.Queue.PeekTask(waiting.Id);
        record.Should().NotBeNull("the task still waits for a thread");
        record.LastModifiedOn.Should().BeAfter(enqueuedOn, "the cleaners of the other processes go by the time of the last change");
        (await running.Queue.LoadKeysFromCache()).Should().Contain(waiting.Id).And.NotContain(holder.Id, "the record of the silent running task has expired, the one of the waiting task has not");
        waiting.Started.IsCompleted.Should().BeFalse();
    }

    [Fact]
    public async Task RemoveExpiredRecords_AnotherProcessHasRemovedTheRecordsAndTheKeys_TheRefreshAndOnePassPutThemBack()
    {
        await using var running = await RunningTaskQueue<QueuedTask>.StartAsync(maxThreadsCount: 1, timeUntilUnregisterInSeconds: 1);
        await using var holder = await HoldThreadAsync(running);
        await using var first = new QueuedTask();
        await using var second = new QueuedTask();
        await running.Queue.EnqueueTask(first);
        await running.Queue.EnqueueTask(second);

        await running.CreateQueueWithLostMessages().DequeueTask(first.Id);
        await running.CreateQueueWithLostMessages().DequeueTask(second.Id);
        await running.Queue.SaveKeysToCache([]);
        first.CountPublications();
        second.CountPublications();
        await WaitForPublicationsAsync(first, 2);
        await WaitForPublicationsAsync(second, 2);
        await running.Worker.RemoveExpiredRecords(running.Queue, TestContext.Current.CancellationToken);

        (await running.Queue.PeekTask(first.Id)).Should().NotBeNull();
        (await running.Queue.PeekTask(second.Id)).Should().NotBeNull();
        (await running.Queue.LoadKeysFromCache()).Should().Contain([first.Id, second.Id]).And.OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task EnqueueTask_AThreadHasTakenTheTask_ItsRecordIsNotRefreshedAnyMore()
    {
        await using var running = await RunningTaskQueue<QueuedTask>.StartAsync(maxThreadsCount: 1, timeUntilUnregisterInSeconds: 1);
        await using var holder = await HoldThreadAsync(running);
        await using var taken = new QueuedTask();
        await running.Queue.EnqueueTask(taken);
        taken.CountPublications();
        await WaitForPublicationsAsync(taken, 1);

        holder.Release();
        await taken.Started.WaitAsync(_deadline, TestContext.Current.CancellationToken);
        var published = taken.Publications;
        await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

        taken.Publications.Should().Be(published, "the task publishes for itself once a thread has taken it");
    }

    [Fact]
    public async Task EnqueueTask_AThreadIsFreeWhileTheRecordIsBeingRefreshed_TheJobStartsAfterTheWrite()
    {
        await using var running = await RunningTaskQueue<QueuedTask>.StartAsync(maxThreadsCount: 1, timeUntilUnregisterInSeconds: 1);
        await using var holder = await HoldThreadAsync(running);
        await using var waiting = new QueuedTask();
        await running.Queue.EnqueueTask(waiting);
        var writing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var written = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        waiting.Publication = async _ =>
        {
            writing.TrySetResult();
            await written.Task;
        };

        try
        {
            await writing.Task.WaitAsync(_deadline, TestContext.Current.CancellationToken);
            holder.Release();
            await Task.WhenAny(waiting.Started, Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken));

            waiting.Started.IsCompleted.Should().BeFalse("the write of the refresh would land over what the job publishes");
        }
        finally
        {
            written.SetResult();
        }

        await waiting.Started.WaitAsync(_deadline, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task EnqueueTask_ATaskWithoutARecord_IsNotRefreshed()
    {
        await using var running = await RunningTaskQueue<QueuedTask>.StartAsync(maxThreadsCount: 1, timeUntilUnregisterInSeconds: 1);
        await using var holder = await HoldThreadAsync(running);
        await using var withoutRecord = new QueuedTask(keepsRecord: false);
        await using var withRecord = new QueuedTask();
        withoutRecord.CountPublications();
        await running.Queue.EnqueueTask(withoutRecord);
        await running.Queue.EnqueueTask(withRecord);
        withRecord.CountPublications();

        await WaitForPublicationsAsync(withRecord, 2);

        withoutRecord.Publications.Should().Be(0);
        (await running.Queue.PeekTask(withoutRecord.Id)).Should().BeNull();
    }

    [Fact]
    public async Task EnqueueTask_TheRefreshFails_ItIsRepeatedOnTheNextTickAndOtherTasksAreRefreshed()
    {
        var logger = new RecordingLogger<ASC.Common.Threading.DistributedTaskQueueService<QueuedTask>>();
        await using var running = await RunningTaskQueue<QueuedTask>.StartAsync(maxThreadsCount: 1, workerLogger: logger, timeUntilUnregisterInSeconds: 1);
        await using var holder = await HoldThreadAsync(running);
        await using var failing = new QueuedTask();
        await using var healthy = new QueuedTask();
        await running.Queue.EnqueueTask(failing);
        await running.Queue.EnqueueTask(healthy);
        failing.CountPublications(new TimeoutException("the cache does not answer"));
        healthy.CountPublications();

        await WaitForPublicationsAsync(failing, 2);
        await WaitForPublicationsAsync(healthy, 2);

        logger.Warnings.Should().ContainSingle("the repeats within a minute are not logged").Which.Should().Contain(failing.Id);
    }

    /// <summary>
    /// One loop refreshes the waiting tasks of a queue, a limited number of them at a time: a long queue does not write to
    /// the cache with all of its tasks at once.
    /// </summary>
    [Fact]
    public async Task EnqueueTask_ManyTasksWait_ALimitedNumberOfThemIsRefreshedAtATimeAndEachIsRefreshed()
    {
        const int limit = ASC.Common.Threading.DistributedTaskQueueService<QueuedTask>.MaxParallelRefreshes;
        await using var running = await RunningTaskQueue<QueuedTask>.StartAsync(maxThreadsCount: 1, timeUntilUnregisterInSeconds: 3);
        await using var holder = await HoldThreadAsync(running);
        QueuedTask[] tasks = [.. Enumerable.Range(0, limit * 4).Select(_ => new QueuedTask())];
        var refreshed = new ConcurrentDictionary<string, bool>();
        var writing = 0;
        var most = 0;

        foreach (var task in tasks)
        {
            await running.Queue.EnqueueTask(task);
            task.Publication = async published =>
            {
                InterlockedMax(ref most, Interlocked.Increment(ref writing));
                await Task.Delay(50, TestContext.Current.CancellationToken);
                Interlocked.Decrement(ref writing);
                refreshed.TryAdd(published.Id, true);
            };
        }

        var elapsed = Stopwatch.StartNew();
        while (refreshed.Count < tasks.Length && elapsed.Elapsed < _deadline)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        refreshed.Should().HaveCount(tasks.Length);
        most.Should().BeInRange(2, limit);

        foreach (var task in tasks)
        {
            await task.DisposeAsync();
        }
    }

    private static void InterlockedMax(ref int target, int value)
    {
        var current = Volatile.Read(ref target);

        while (value > current)
        {
            var seen = Interlocked.CompareExchange(ref target, value, current);
            if (seen == current)
            {
                return;
            }

            current = seen;
        }
    }

    [Fact]
    public async Task ExecuteAsync_OneThread_TheTasksStartInTheOrderTheyWereEnqueued()
    {
        await using var running = await RunningTaskQueue<QueuedTask>.StartAsync(maxThreadsCount: 1);
        await using var holder = await HoldThreadAsync(running);
        var order = new ConcurrentQueue<int>();
        QueuedTask[] tasks = [.. Enumerable.Range(0, 5).Select(number => new QueuedTask(onStart: () => order.Enqueue(number)))];

        foreach (var task in tasks)
        {
            task.Release();
            await running.Queue.EnqueueTask(task);
        }

        holder.Release();

        (await running.WaitForEndAsync(tasks)).Should().OnlyContain(status => status == DistributedTaskStatus.Completed);
        order.Should().Equal(0, 1, 2, 3, 4);
    }

    /// <summary>
    /// Gives a thread of the queue a task that keeps it until the task is released or disposed.
    /// </summary>
    private static async Task<QueuedTask> HoldThreadAsync(RunningTaskQueue<QueuedTask> running)
    {
        var holder = new QueuedTask();
        await running.Queue.EnqueueTask(holder);
        await holder.Started.WaitAsync(_deadline, TestContext.Current.CancellationToken);

        return holder;
    }

    private static async Task WaitForPublicationsAsync(QueuedTask task, int count)
    {
        var elapsed = Stopwatch.StartNew();

        while (task.Publications < count && elapsed.Elapsed < _deadline)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        task.Publications.Should().BeGreaterThanOrEqualTo(count, "the record of a task that waits for a thread is refreshed");
    }

    /// <summary>
    /// A task whose job says that it has started and then runs until the task is released or disposed.
    /// </summary>
    private sealed class QueuedTask(bool keepsRecord = true, Action? onStart = null) : ASC.Common.Threading.DistributedTask, IAsyncDisposable
    {
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _publications;

        protected internal override bool KeepsRecord => keepsRecord;

        [System.Text.Json.Serialization.JsonIgnore]
        public Task Started => _started.Task;

        [System.Text.Json.Serialization.JsonIgnore]
        public int Publications => Volatile.Read(ref _publications);

        /// <summary>
        /// Counts the publications from here on; with a failure, each of them ends with it.
        /// </summary>
        public void CountPublications(Exception? failure = null)
        {
            var publication = Publication;
            Publication = async task =>
            {
                Interlocked.Increment(ref _publications);

                if (failure != null)
                {
                    throw failure;
                }

                await publication(task);
            };
        }

        public void Release()
        {
            _release.TrySetResult();
        }

        public ValueTask DisposeAsync()
        {
            Release();

            return ValueTask.CompletedTask;
        }

        protected override Task DoJob()
        {
            onStart?.Invoke();
            _started.TrySetResult();

            return _release.Task;
        }
    }
}
