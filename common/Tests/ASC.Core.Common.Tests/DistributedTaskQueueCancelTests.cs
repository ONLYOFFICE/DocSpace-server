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
/// The cancel of a task in each of its states: while it waits for a thread, once a thread has taken it, while its job runs.
/// </summary>
public sealed class DistributedTaskQueueCancelTests
{
    private static readonly TimeSpan _deadline = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task DequeueTask_WaitingTask_ItDoesNotRunAndItsRecordIsNotWritten()
    {
        var logger = new RecordingLogger<ASC.Common.Threading.DistributedTaskQueueService<DelegateTask>>();
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1, workerLogger: logger, timeUntilUnregisterInSeconds: 1);
        await using var holder = await HoldThreadAsync(running);
        var waiting = new Job();
        await running.Queue.EnqueueTask(waiting.Task);

        await running.Queue.DequeueTask(waiting.Task.Id);
        await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        (await running.Queue.PeekTask(waiting.Task.Id)).Should().BeNull("the refresh of the record has stopped");
        await ReleaseAndPassTheChannelAsync(running, holder);

        waiting.TokensAtStart.Should().BeEmpty();
        (await running.Queue.PeekTask(waiting.Task.Id)).Should().BeNull();
        logger.Information.Should().ContainSingle(message => message.Contains(waiting.Task.Id));
    }

    [Fact]
    public async Task DequeueTask_WaitingTask_TheNextTaskUnderItsIdRuns()
    {
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1);
        await using var holder = await HoldThreadAsync(running);
        var dequeued = new Job();
        var next = new Job();
        next.Task.Id = dequeued.Task.Id;
        await running.Queue.EnqueueTask(dequeued.Task);

        await running.Queue.DequeueTask(dequeued.Task.Id);
        await running.Queue.EnqueueTask(next.Task);
        await ReleaseAndPassTheChannelAsync(running, holder);

        dequeued.TokensAtStart.Should().BeEmpty();
        next.TokensAtStart.Should().Equal(false);
        next.Task.Status.Should().Be(DistributedTaskStatus.Completed);
    }

    [Fact]
    public async Task RemoveExpiredRecords_WaitingTaskWithAnExpiredRecord_ItStaysListedAndRuns()
    {
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1);
        await using var holder = await HoldThreadAsync(running);
        var waiting = new Job();
        await running.Queue.EnqueueTask(waiting.Task);
        running.Queue.TimeUntilUnregisterInSeconds = 1;
        await Task.Delay(TimeSpan.FromMilliseconds(1200), TestContext.Current.CancellationToken);

        await running.Worker.RemoveExpiredRecords(running.Queue, TestContext.Current.CancellationToken);

        (await running.Queue.PeekTask(waiting.Task.Id)).Should().NotBeNull();
        (await running.Queue.LoadKeysFromCache()).Should().Contain(waiting.Task.Id);
        await ReleaseAndPassTheChannelAsync(running, holder);
        waiting.TokensAtStart.Should().Equal(false);
        waiting.Task.Status.Should().Be(DistributedTaskStatus.Completed);
    }

    [Fact]
    public async Task DeliverCancel_OfAnExpiredRecordFromAnotherProcess_TheWaitingTaskRuns()
    {
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1);
        await using var holder = await HoldThreadAsync(running);
        var waiting = new Job();
        await running.Queue.EnqueueTask(waiting.Task);

        await running.DeliverCancelAsync(new DistributedTaskCancelation { Id = waiting.Task.Id, Generation = waiting.Task.Generation, Expired = true });
        await ReleaseAndPassTheChannelAsync(running, holder);

        waiting.TokensAtStart.Should().Equal(false);
        waiting.Task.Status.Should().Be(DistributedTaskStatus.Completed);
    }

    [Fact]
    public async Task DeliverCancel_OfAnExpiredRecordAndAThreadHasJustTakenTheTask_ItIsNotCancelled()
    {
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1);
        await using var taken = await HoldThreadAsync(running);

        await running.DeliverCancelAsync(new DistributedTaskCancelation { Id = taken.Task.Id, Generation = taken.Task.Generation, Expired = true });
        await ReleaseAndPassTheChannelAsync(running, taken);

        taken.Task.Status.Should().Be(DistributedTaskStatus.Completed);
    }

    [Fact]
    public async Task RemoveExpiredRecords_RunningTaskSilentForLongerThanItsRecordIsKept_ItsTokenIsCancelled()
    {
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1, timeUntilUnregisterInSeconds: 1);
        await using var silent = await HoldThreadAsync(running);
        await Task.Delay(TimeSpan.FromMilliseconds(1200), TestContext.Current.CancellationToken);

        await running.Worker.RemoveExpiredRecords(running.Queue, TestContext.Current.CancellationToken);
        silent.Release();

        (await running.WaitForEndAsync(silent.Task)).Should().Equal(DistributedTaskStatus.Canceled);
    }

    [Fact]
    public async Task RemoveExpiredRecords_OfAnotherProcess_TheRecordOfATakenTaskIsKeptFromTheTakeAndASilentTaskIsCancelled()
    {
        var cluster = new ServiceCacheCluster(new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())));
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1, cache: cluster.CreateDefaultCache(), timeUntilUnregisterInSeconds: 3);
        using var cacheOfAnotherProcess = cluster.CreateDefaultCache();
        var another = running.CreateAnotherProcess(cacheOfAnotherProcess);
        await using var holder = await HoldThreadAsync(running);
        await using var taken = new Holder(publishesItsEnd: false);
        await running.Queue.EnqueueTask(taken.Task);
        var publication = taken.Task.Publication;
        taken.Task.Publication = _ => Task.CompletedTask; // the refreshes do not arrive, so the record is as old as the enqueue
        await Task.Delay(TimeSpan.FromMilliseconds(2800), TestContext.Current.CancellationToken);
        taken.Task.Publication = publication;
        holder.Release();
        await taken.Started.WaitAsync(_deadline, TestContext.Current.CancellationToken);

        await Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);
        await another.RemoveExpiredRecordsAsync();
        (await another.HasRecordAsync(taken.Task.Id)).Should().BeTrue("a thread took the task half a second ago and a record is kept for 3");

        await Task.Delay(TimeSpan.FromMilliseconds(2800), TestContext.Current.CancellationToken);
        await another.RemoveExpiredRecordsAsync();
        (await another.HasRecordAsync(taken.Task.Id)).Should().BeFalse("the job has been silent for longer than a record is kept");
        taken.Release();
        (await running.WaitForEndAsync(taken.Task)).Should().Equal(DistributedTaskStatus.Canceled);
    }

    [Fact]
    public async Task ExecuteAsync_TheDistributedLevelIsDownWhenAThreadTakesTheTask_TheCacheLogsTheFailedWriteAndTheTaskRunsAsUsual()
    {
        var level = new SwitchableDistributedCache();
        var cacheLogger = new RecordingLogger<FusionCache>();
        var workerLogger = new RecordingLogger<ASC.Common.Threading.DistributedTaskQueueService<DelegateTask>>();
        var cache = new FusionCache(ServiceCollectionExtension.CreateHybridCacheOptions(), logger: cacheLogger);
        cache.SetupDistributedCache(level, new FusionCacheSystemTextJsonSerializer(ServiceCollectionExtension.CreateHybridCacheJsonOptions()));
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1, workerLogger: workerLogger, cache: cache);
        await using var holder = await HoldThreadAsync(running);
        var id = Guid.NewGuid().ToString();
        var atStart = new TaskCompletionSource<(bool Cancelled, int FailedWrites, int Warnings)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiting = new DelegateTask(token =>
        {
            atStart.SetResult((token.IsCancellationRequested, level.FailedWrites.Count(key => key.EndsWith(id)), cacheLogger.Warnings.Count(message => message.Contains(id) && !message.Contains("cancelrequested"))));

            return Task.CompletedTask;
        })
        { Id = id };
        await running.Queue.EnqueueTask(waiting);
        level.IsDown = true;

        holder.Release();

        (await atStart.Task.WaitAsync(_deadline, TestContext.Current.CancellationToken)).Should().Be((false, 1, 1), "the write at the take has failed before the job starts");
        (await running.WaitForEndAsync(waiting)).Should().Equal(DistributedTaskStatus.Completed);
        workerLogger.Warnings.Should().BeEmpty("the cache keeps the failure to itself");
        workerLogger.Errors.Should().BeEmpty();
    }

    [Fact]
    public async Task ExecuteAsync_TheRecordCannotBeWrittenWhenAThreadTakesTheTask_TheTaskRunsAsUsual()
    {
        var logger = new RecordingLogger<ASC.Common.Threading.DistributedTaskQueueService<DelegateTask>>();
        var waiting = new Job();
        var enqueued = false;
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1, workerLogger: logger, cache: InterceptedCache.Create(onWrite: key =>
        {
            if (Volatile.Read(ref enqueued) && waiting.TokensAtStart.IsEmpty && key.EndsWith(waiting.Task.Id))
            {
                throw new TimeoutException("the cache does not answer");
            }
        }));
        await using var holder = await HoldThreadAsync(running);
        await running.Queue.EnqueueTask(waiting.Task);
        Volatile.Write(ref enqueued, true);

        holder.Release();

        (await running.WaitForEndAsync(waiting.Task)).Should().Equal(DistributedTaskStatus.Completed);
        waiting.TokensAtStart.Should().Equal(false);
        logger.Warnings.Should().ContainSingle(message => message.Contains(waiting.Task.Id));
    }

    [Fact]
    public async Task DequeueTask_OfACancelledTaskAndTheMessagesAreLost_TheThreadDoesNotPutTheRecordBackBeforeTheJob()
    {
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1);
        await using var holder = await HoldThreadAsync(running);
        var atStart = new TaskCompletionSource<(bool Cancelled, bool HasRecord)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiting = NewTaskThatLooksForItsRecord(running, atStart);
        await running.Queue.EnqueueTask(waiting);
        await running.CreateQueueWithLostMessages().CancelTask(waiting.Id);
        await running.CreateQueueWithLostMessages().DequeueTask(waiting.Id, cancelRequested: true);

        holder.Release();

        (await atStart.Task.WaitAsync(_deadline, TestContext.Current.CancellationToken)).Should().Be((true, false));
    }

    [Fact]
    public async Task CancelTask_WaitingTask_ItsJobEndsItAtOnceWithACancelledToken()
    {
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1);
        await using var holder = await HoldThreadAsync(running);
        var waiting = new Job();
        await running.Queue.EnqueueTask(waiting.Task);

        await running.Queue.CancelTask(waiting.Task.Id);

        (await running.WaitForEndAsync(waiting.Task)).Should().Equal([DistributedTaskStatus.Canceled], "the only thread is still held");
        await ReleaseAndPassTheChannelAsync(running, holder);
        waiting.TokensAtStart.Should().Equal([true], "the thread leaves out the task the cancel has ended");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancelTask_BeforeOrAfterTheEnqueue_ItsJobSeesTheContextOfTheServiceAndNotOfTheCaller(bool cancelledBeforeTheEnqueue)
    {
        var context = new AsyncLocal<string?> { Value = "the service" };
        await using var running = await RunningTaskQueue<ContextTask>.StartAsync(maxThreadsCount: 1);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var holder = new ContextTask(context, release.Task);
        var ended = new ContextTask(context, Task.CompletedTask);

        try
        {
            context.Value = "the request that enqueues";
            await running.Queue.EnqueueTask(holder);
            (await holder.SeenAsync()).Should().Be("the service", "a thread of the queue runs it");

            if (cancelledBeforeTheEnqueue)
            {
                await running.Queue.CancelTask(ended.Id);
                await running.Queue.EnqueueTask(ended);
            }
            else
            {
                await running.Queue.EnqueueTask(ended);
                context.Value = "the request that cancels";
                await running.Queue.CancelTask(ended.Id);
            }

            (await ended.SeenAsync()).Should().Be("the service", "the only thread is still held");
        }
        finally
        {
            release.SetResult();
        }
    }

    [Fact]
    public async Task CancelTask_TheMessageIsLost_TheThreadRunsTheTaskWithACancelledToken()
    {
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1);
        await using var holder = await HoldThreadAsync(running);
        var waiting = new Job();
        await running.Queue.EnqueueTask(waiting.Task);

        await running.CreateQueueWithLostMessages().CancelTask(waiting.Task.Id);
        waiting.TokensAtStart.Should().BeEmpty();
        holder.Release();

        (await running.WaitForEndAsync(waiting.Task)).Should().Equal(DistributedTaskStatus.Canceled);
        waiting.TokensAtStart.Should().Equal(true);
    }

    [Fact]
    public async Task EnqueueTask_CancelledBetweenItsPublicationAndItsEnqueue_ItsJobEndsItAtOnceWithACancelledToken()
    {
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1);
        await using var holder = await HoldThreadAsync(running);
        var enqueued = new Job();
        await running.Queue.PublishTask(new DelegateTask(_ => Task.CompletedTask) { Id = enqueued.Task.Id });
        await running.Queue.CancelTask(enqueued.Task.Id);

        await running.Queue.EnqueueTask(enqueued.Task);

        (await running.WaitForEndAsync(enqueued.Task)).Should().Equal([DistributedTaskStatus.Canceled], "the only thread is still held");
        await ReleaseAndPassTheChannelAsync(running, holder);
        enqueued.TokensAtStart.Should().Equal([true], "the thread leaves out the task the enqueue has ended");
    }

    [Fact]
    public async Task EnqueueTask_UnderACancelledIdBeforeTheServiceStarts_AThreadRunsItWithACancelledToken()
    {
        var context = new AsyncLocal<string?> { Value = "the service" };
        var enqueued = new EarlyTask(context);

        await using var running = await RunningTaskQueue<EarlyTask>.StartAsync(maxThreadsCount: 1, beforeStart: async queue =>
        {
            context.Value = "the request that enqueues";
            await queue.CancelTask(enqueued.Id);
            await queue.EnqueueTask(enqueued);
        });

        (await enqueued.SeenAsync()).Should().Be("the service");
        (await running.WaitForEndAsync(enqueued)).Should().Equal(DistributedTaskStatus.Canceled);
    }

    [Fact]
    public async Task EnqueueTask_UnderACancelledIdAndItsPublicationFails_TheCallerIsToldAndItsJobEndsItAtOnce()
    {
        var enqueued = new Job();
        var writes = 0;
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1, cache: InterceptedCache.Create(onWrite: key =>
        {
            if (key.EndsWith(enqueued.Task.Id) && !InterceptedCache.IsMark(key) && Interlocked.Increment(ref writes) == 1)
            {
                throw new TimeoutException("the cache does not answer");
            }
        }));
        await using var holder = await HoldThreadAsync(running);
        await running.Queue.CancelTask(enqueued.Task.Id);

        var enqueue = async () => await running.Queue.EnqueueTask(enqueued.Task);

        await enqueue.Should().ThrowAsync<TimeoutException>();
        (await running.WaitForEndAsync(enqueued.Task)).Should().Equal([DistributedTaskStatus.Canceled], "the only thread is still held");
        enqueued.TokensAtStart.Should().Equal(true);
    }

    [Fact]
    public async Task EnqueueTask_UnderACancelledIdAndTheMarkCannotBeRead_ItIsNotReadAgainUntilAThreadTakesTheTask()
    {
        var enqueued = new Job();
        var reads = 0;
        var holding = false;
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1, cache: InterceptedCache.Create(onMarkRead: () =>
        {
            if (Volatile.Read(ref holding) && Interlocked.Increment(ref reads) == 1)
            {
                throw new TimeoutException("the cache does not answer");
            }
        }));
        await using var holder = await HoldThreadAsync(running);
        await running.Queue.CancelTask(enqueued.Task.Id);
        Volatile.Write(ref holding, true);

        await running.Queue.EnqueueTask(enqueued.Task);
        await Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken);

        Volatile.Read(ref reads).Should().Be(1);
        enqueued.TokensAtStart.Should().BeEmpty("the task waits for the thread as one without the mark");
        holder.Release();
        (await running.WaitForEndAsync(enqueued.Task)).Should().Equal(DistributedTaskStatus.Canceled);
        enqueued.TokensAtStart.Should().Equal(true);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task EnqueueTask_TheTaskWaits_ItsMarkIsReadOnceAndOnlyIfItKeepsARecord(bool keepsRecord, int expectedReads)
    {
        var reads = 0;
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1, cache: InterceptedCache.Create(onMarkRead: () => Interlocked.Increment(ref reads)));
        await using var holder = await HoldThreadAsync(running);
        var ended = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiting = new DelegateTask(token =>
        {
            ended.SetResult(token.IsCancellationRequested);

            return Task.CompletedTask;
        }, keepsRecord);
        var before = Volatile.Read(ref reads);

        await running.Queue.EnqueueTask(waiting);
        await Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken);

        (Volatile.Read(ref reads) - before).Should().Be(expectedReads);
        ended.Task.IsCompleted.Should().BeFalse("the only thread is still held");
        holder.Release();
        (await ended.Task.WaitAsync(_deadline, TestContext.Current.CancellationToken)).Should().BeFalse();
    }

    [Fact]
    public async Task EnqueueTask_UnderCancelledIdsWhileThreadsAreFree_EachJobRunsOnceWithACancelledToken()
    {
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 4);
        Job[] jobs = [.. Enumerable.Range(0, 200).Select(_ => new Job())];

        await Parallel.ForEachAsync(jobs, TestContext.Current.CancellationToken, async (job, _) =>
        {
            await running.Queue.CancelTask(job.Task.Id);
            await running.Queue.EnqueueTask(job.Task);
        });

        (await running.WaitForEndAsync([.. jobs.Select(job => job.Task)])).Should().OnlyContain(status => status == DistributedTaskStatus.Canceled);
        await PassTheChannelAsync(running);
        jobs.Should().OnlyContain(job => job.TokensAtStart.SequenceEqual(new[] { true }));
    }

    [Fact]
    public async Task DequeueTask_AThreadHasTakenTheTaskButNotStartedItsJob_TheJobGetsACancelledToken()
    {
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1, timeUntilUnregisterInSeconds: 1);
        await using var holder = await HoldThreadAsync(running);
        var atStart = new TaskCompletionSource<(bool Cancelled, bool HasRecord)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var taken = NewTaskThatLooksForItsRecord(running, atStart);
        await running.Queue.EnqueueTask(taken);
        var publication = taken.Publication;
        var writing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var written = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        taken.Publication = async _ =>
        {
            writing.TrySetResult();
            await written.Task;
        };

        try
        {
            await writing.Task.WaitAsync(_deadline, TestContext.Current.CancellationToken);
            holder.Release();
            await WaitUntilAsync(() => holder.Task.Status == DistributedTaskStatus.Completed);
            await Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken);

            await running.Queue.DequeueTask(taken.Id);
            atStart.Task.IsCompleted.Should().BeFalse("the thread waits for the refresh in progress");
            taken.Publication = publication;
        }
        finally
        {
            written.SetResult();
        }

        await WaitUntilAsync(() => taken.Status == DistributedTaskStatus.Canceled);
        (await atStart.Task).Should().Be((true, false), "the thread does not put back the record the dequeue has removed");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancelOrDequeueTask_RunningTask_ItsTokenIsCancelled(bool keepRecord)
    {
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var task = new DelegateTask(async token =>
        {
            started.SetResult();
            await Task.Delay(_deadline, token);
        });
        await running.Queue.EnqueueTask(task);
        await started.Task.WaitAsync(_deadline, TestContext.Current.CancellationToken);

        await (keepRecord ? running.Queue.CancelTask(task.Id) : running.Queue.DequeueTask(task.Id));

        (await running.WaitForEndAsync(task)).Should().Equal(DistributedTaskStatus.Canceled);
    }

    [Fact]
    public async Task DeliverCancel_OfAnEarlierRunUnderTheId_TheRunningTaskIsNotCancelled()
    {
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1);
        var earlier = new Job();
        await running.Queue.EnqueueTask(earlier.Task);
        await running.WaitForEndAsync(earlier.Task);
        await using var next = await HoldThreadAsync(running, earlier.Task.Id);

        await running.DeliverCancelAsync(new DistributedTaskCancelation { Id = earlier.Task.Id, Generation = earlier.Task.Generation });
        await ReleaseAndPassTheChannelAsync(running, next);

        next.Task.Status.Should().Be(DistributedTaskStatus.Completed);
    }

    [Fact]
    public async Task DeliverCancel_OfAnEarlierRunUnderTheId_TheWaitingTaskRuns()
    {
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1);
        await using var earlier = await HoldThreadAsync(running);
        var next = new Job();
        next.Task.Id = earlier.Task.Id;
        await running.Queue.EnqueueTask(next.Task);

        await running.DeliverCancelAsync(new DistributedTaskCancelation { Id = earlier.Task.Id, Generation = earlier.Task.Generation });
        await ReleaseAndPassTheChannelAsync(running, earlier);

        next.TokensAtStart.Should().Equal(false);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task DeliverCancel_WithoutAGeneration_TheTaskUnderTheIdIsCancelled(string? generation)
    {
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1);
        await using var task = await HoldThreadAsync(running);

        await running.DeliverCancelAsync(new DistributedTaskCancelation { Id = task.Task.Id, Generation = generation });
        await ReleaseAndPassTheChannelAsync(running, task);

        task.Task.Status.Should().Be(DistributedTaskStatus.Canceled);
    }

    /// <summary>
    /// The replaced job publishes its end itself, as the jobs of the product do, and the queue publishes it once more.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EnqueueTask_UnderTheIdOfARunningTask_TheEndOfTheReplacedTaskIsNotWrittenOverTheNewRecord(bool newTaskHasEnded)
    {
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 2);
        await using var replaced = await HoldThreadAsync(running, publishesItsEnd: true);
        await using var next = await HoldThreadAsync(running, replaced.Task.Id);
        if (newTaskHasEnded)
        {
            next.Release();
            (await running.WaitForEndAsync(next.Task)).Should().Equal(DistributedTaskStatus.Completed);
        }

        await using var other = newTaskHasEnded ? await HoldThreadAsync(running) : null;
        await ReleaseAndPassTheChannelAsync(running, replaced);

        replaced.Task.Status.Should().Be(DistributedTaskStatus.Completed);
        var record = await running.Queue.PeekTask(next.Task.Id);
        record.Generation.Should().Be(next.Task.Generation);
        record.Status.Should().Be(newTaskHasEnded ? DistributedTaskStatus.Completed : DistributedTaskStatus.Running);
    }

    [Fact]
    public async Task CancelTask_WaitingTaskAndTheMarkCannotBeRead_ItsJobEndsItAtOnceWithACancelledToken()
    {
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1, cache: InterceptedCache.Create(onMarkRead: () => throw new TimeoutException("the cache does not answer")));
        await using var holder = await HoldThreadAsync(running);
        var waiting = new Job();
        await running.Queue.EnqueueTask(waiting.Task);

        await running.Queue.CancelTask(waiting.Task.Id);

        (await running.WaitForEndAsync(waiting.Task)).Should().Equal([DistributedTaskStatus.Canceled], "the only thread is still held");
        waiting.TokensAtStart.Should().Equal(true);
    }

    [Fact]
    public async Task DequeueTask_OfACancelledTaskBeforeTheMessageOfItsCancelAndTheMarkCannotBeRead_ItsJobEndsItWithACancelledToken()
    {
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1, cache: InterceptedCache.Create(onMarkRead: () => throw new TimeoutException("the cache does not answer")));
        await using var holder = await HoldThreadAsync(running);
        var waiting = new Job();
        await running.Queue.EnqueueTask(waiting.Task);
        await running.CreateQueueWithLostMessages().CancelTask(waiting.Task.Id);

        await running.Queue.DequeueTask(waiting.Task.Id, cancelRequested: true);

        (await running.WaitForEndAsync(waiting.Task)).Should().Equal([DistributedTaskStatus.Canceled], "the only thread is still held");
        waiting.TokensAtStart.Should().Equal(true);
    }

    [Fact]
    public async Task DeliverCancel_OfThePreviousVersion_TheMarkTellsThatTheWaitingTaskIsCancelled()
    {
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1);
        await using var holder = await HoldThreadAsync(running);
        var waiting = new Job();
        await running.Queue.EnqueueTask(waiting.Task);
        await running.CreateQueueWithLostMessages().CancelTask(waiting.Task.Id);

        await running.DeliverCancelAsync(new DistributedTaskCancelation { Id = waiting.Task.Id, Generation = waiting.Task.Generation });

        (await running.WaitForEndAsync(waiting.Task)).Should().Equal([DistributedTaskStatus.Canceled], "the only thread is still held");
        waiting.TokensAtStart.Should().Equal(true);
    }

    [Fact]
    public async Task DequeueTask_WaitingTaskAndTheMarkCannotBeRead_TheTaskDoesNotRun()
    {
        var logger = new RecordingLogger<ASC.Common.Threading.DistributedTaskQueueService<DelegateTask>>();
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1, workerLogger: logger, cache: InterceptedCache.Create(onMarkRead: () => throw new TimeoutException("the cache does not answer")));
        await using var holder = await HoldThreadAsync(running);
        var waiting = new Job();
        await running.Queue.EnqueueTask(waiting.Task);

        await running.Queue.DequeueTask(waiting.Task.Id);
        await ReleaseAndPassTheChannelAsync(running, holder);

        waiting.TokensAtStart.Should().BeEmpty();
        logger.Information.Should().ContainSingle(message => message.Contains(waiting.Task.Id));
        logger.Warnings.Should().ContainSingle("the repeats within a minute are not logged");
    }

    [Fact]
    public async Task ExecuteAsync_TheMarkCannotBeRead_TheTaskRunsAsUsual()
    {
        var logger = new RecordingLogger<ASC.Common.Threading.DistributedTaskQueueService<DelegateTask>>();
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1, workerLogger: logger, cache: InterceptedCache.Create(onMarkRead: () => throw new TimeoutException("the cache does not answer")));
        var job = new Job();

        await running.Queue.EnqueueTask(job.Task);

        (await running.WaitForEndAsync(job.Task)).Should().Equal(DistributedTaskStatus.Completed);
        job.TokensAtStart.Should().Equal(false);
        logger.Warnings.Should().ContainSingle(message => message.Contains(job.Task.Id));
    }

    [Fact]
    public async Task CancelTask_TheFinalStateOfAWaitingTaskCannotBeWritten_TheErrorIsLoggedAndTheQueueGoesOn()
    {
        var logger = new RecordingLogger<ASC.Common.Threading.DistributedTaskQueueService<DelegateTask>>();
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 1, workerLogger: logger);
        await using var holder = await HoldThreadAsync(running);
        var failing = new Job();
        await running.Queue.EnqueueTask(failing.Task);
        var failure = new TimeoutException("the cache does not answer");
        failing.Task.Publication = _ => throw failure;

        await running.Queue.CancelTask(failing.Task.Id);

        await WaitUntilAsync(() => logger.ErrorExceptions.Count > 0);
        logger.ErrorExceptions.Should().Equal(failure);
        await ReleaseAndPassTheChannelAsync(running, holder);
        failing.TokensAtStart.Should().Equal(true);
    }

    [Fact]
    public async Task CancelTask_ThreadsTakeTheTasksAtTheSameMoment_EachJobRunsOnce()
    {
        await using var running = await RunningTaskQueue<DelegateTask>.StartAsync(maxThreadsCount: 4);
        Job[] jobs = [.. Enumerable.Range(0, 200).Select(_ => new Job())];

        await Parallel.ForEachAsync(jobs, TestContext.Current.CancellationToken, async (job, _) =>
        {
            var enqueue = running.Queue.EnqueueTask(job.Task);
            await running.Queue.CancelTask(job.Task.Id);
            await enqueue;
            await running.Queue.CancelTask(job.Task.Id);
        });

        (await running.WaitForEndAsync([.. jobs.Select(job => job.Task)])).Should().NotContain(status => status == null || status == DistributedTaskStatus.Running);
        await PassTheChannelAsync(running);
        jobs.Should().OnlyContain(job => job.TokensAtStart.Count == 1);
    }

    /// <summary>
    /// Gives a thread of the queue a job that keeps it until the job is released or disposed.
    /// </summary>
    private static async Task<Holder> HoldThreadAsync(RunningTaskQueue<DelegateTask> running, string? id = null, bool publishesItsEnd = false)
    {
        var holder = new Holder(publishesItsEnd);
        holder.Task.Id = id ?? holder.Task.Id;
        await running.Queue.EnqueueTask(holder.Task);
        await holder.Started.WaitAsync(_deadline, TestContext.Current.CancellationToken);

        return holder;
    }

    private static async Task ReleaseAndPassTheChannelAsync(RunningTaskQueue<DelegateTask> running, Holder holder)
    {
        holder.Release();
        await PassTheChannelAsync(running);
    }

    /// <summary>
    /// A task that ends at once and tells what its job finds at its start: a cancelled token, its own record.
    /// </summary>
    private static DelegateTask NewTaskThatLooksForItsRecord(RunningTaskQueue<DelegateTask> running, TaskCompletionSource<(bool Cancelled, bool HasRecord)> atStart)
    {
        var id = Guid.NewGuid().ToString();

        return new DelegateTask(async token => atStart.SetResult((token.IsCancellationRequested, await running.Queue.PeekTask(id) != null))) { Id = id };
    }

    /// <summary>
    /// Waits until one more task has gone through the channel: with one thread, everything enqueued before it has ended.
    /// </summary>
    private static async Task PassTheChannelAsync(RunningTaskQueue<DelegateTask> running)
    {
        var last = new DelegateTask(_ => Task.CompletedTask);
        await running.Queue.EnqueueTask(last);
        (await running.WaitForEndAsync(last)).Should().Equal(DistributedTaskStatus.Completed);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var elapsed = Stopwatch.StartNew();

        while (!condition() && elapsed.Elapsed < _deadline)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        condition().Should().BeTrue("it was waited for up to the deadline");
    }

    /// <summary>
    /// A task that ends at once and remembers, for each start of its job, whether the token was already cancelled.
    /// </summary>
    private sealed class Job
    {
        public Job()
        {
            Task = new DelegateTask(token =>
            {
                TokensAtStart.Enqueue(token.IsCancellationRequested);

                return System.Threading.Tasks.Task.CompletedTask;
            });
        }

        public DelegateTask Task { get; }

        public ConcurrentQueue<bool> TokensAtStart { get; } = new();
    }

    /// <summary>
    /// A task that remembers the value its job sees. The context of a service is kept per task type, so a type of its own
    /// keeps the tests of other classes out.
    /// </summary>
    private class ContextTask(AsyncLocal<string?> context, Task end) : ASC.Common.Threading.DistributedTask
    {
        private readonly TaskCompletionSource<string?> _seen = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<string?> SeenAsync()
        {
            return _seen.Task.WaitAsync(_deadline, TestContext.Current.CancellationToken);
        }

        protected override Task DoJob()
        {
            _seen.SetResult(context.Value);

            return end;
        }
    }

    /// <summary>The type of one test only: no service of it has started in this process before.</summary>
    private sealed class EarlyTask(AsyncLocal<string?> context) : ContextTask(context, Task.CompletedTask);

    private sealed class Holder : IAsyncDisposable
    {
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Holder(bool publishesItsEnd)
        {
            Task = new DelegateTask(async _ =>
            {
                _started.SetResult();
                await _release.Task;

                if (publishesItsEnd)
                {
                    await Task!.PublishChanges();
                }
            });
        }

        public DelegateTask Task { get; }

        public Task Started => _started.Task;

        public void Release()
        {
            _release.TrySetResult();
        }

        public ValueTask DisposeAsync()
        {
            Release();

            return ValueTask.CompletedTask;
        }
    }

    /// <summary>A distributed level that can be switched off, as a Redis that stopped answering.</summary>
    private sealed class SwitchableDistributedCache : IDistributedCache
    {
        private readonly MemoryDistributedCache _inner = new(Options.Create(new MemoryDistributedCacheOptions()));
        private volatile bool _isDown;

        public bool IsDown
        {
            get => _isDown;
            set => _isDown = value;
        }

        public ConcurrentQueue<string> FailedWrites { get; } = new();

        private MemoryDistributedCache Inner => IsDown ? throw new InvalidOperationException("the distributed level does not answer") : _inner;

        public byte[]? Get(string key) => Inner.Get(key);

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => Inner.GetAsync(key, token);

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => Inner.Set(key, value, options);

        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
        {
            if (IsDown)
            {
                FailedWrites.Enqueue(key);
            }

            return Inner.SetAsync(key, value, options, token);
        }

        public void Refresh(string key) => Inner.Refresh(key);

        public Task RefreshAsync(string key, CancellationToken token = default) => Inner.RefreshAsync(key, token);

        public void Remove(string key) => Inner.Remove(key);

        public Task RemoveAsync(string key, CancellationToken token = default) => Inner.RemoveAsync(key, token);
    }

    /// <summary>The cache of the services; a delegate that throws fails the read of a mark or the write.</summary>
    public class InterceptedCache : DispatchProxy
    {
        private FusionCache _cache = null!;
        private Action? _onMarkRead;
        private Action<string>? _onWrite;

        public static IFusionCache Create(Action? onMarkRead = null, Action<string>? onWrite = null)
        {
            var proxy = Create<IFusionCache, InterceptedCache>();
            var intercepted = (InterceptedCache)(object)proxy;
            intercepted._cache = ServiceHybridCache.Create();
            intercepted._onMarkRead = onMarkRead;
            intercepted._onWrite = onWrite;

            return proxy;
        }

        public static bool IsMark(string key)
        {
            return key.Contains("cancelrequested");
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod!.Name == nameof(IFusionCache.TryGetAsync) && IsMark((string)args![0]!))
            {
                _onMarkRead?.Invoke();
            }
            else if (targetMethod.Name == nameof(IFusionCache.SetAsync))
            {
                _onWrite?.Invoke((string)args![0]!);
            }

            return targetMethod.Invoke(_cache, BindingFlags.DoNotWrapExceptions, null, args, null);
        }
    }
}
