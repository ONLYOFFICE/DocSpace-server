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

using IDistributedLockProvider = ASC.Common.Threading.DistributedLock.Abstractions.IDistributedLockProvider;

namespace ASC.Common.Threading;

[Transient]
public class DistributedTaskQueue<T>(
    ChannelWriter<T> channelWriter,
    ICacheNotify<DistributedTaskCancelation> cancelTaskNotify,
    IFusionCache hybridCache,
    ILogger<DistributedTaskQueue<T>> logger,
    IDistributedLockProvider distributedLockProvider) where T : DistributedTask
{
    public const string QUEUE_DEFAULT_PREFIX = "asc_distributed_task_queue_v2_";
    public static readonly int INSTANCE_ID = HashCode.Combine(Environment.MachineName, Environment.ProcessId);

    // how long the cache keeps the record of a task after its last change, and the marks next to it
    private static readonly TimeSpan _recordDuration = TimeSpan.FromDays(1);

    private static readonly WarningThrottle _cancelMarkWarnings = new();

    private string _name;
    public string LockKey => $"{Name}_lock";
    public int TimeUntilUnregisterInSeconds { get; set; }

    public string Name
    {
        get => _name;
        set => _name = QUEUE_DEFAULT_PREFIX + value;
    }

    public int MaxThreadsCount
    {
        get;

        set
        {
            if (value > 0)
            {
                field = value;
            }
        }
    } = 1;

    public async Task EnqueueTask(T distributedTask)
    {
        distributedTask.InstanceId = INSTANCE_ID;
        distributedTask.Generation = Guid.NewGuid().ToString();

        if (distributedTask.LastModifiedOn.Equals(DateTime.MinValue))
        {
            distributedTask.LastModifiedOn = DateTime.UtcNow;
        }

        distributedTask.Status = DistributedTaskStatus.Running;

        if (!distributedTask.KeepsRecord)
        {
            await WriteToChannel(distributedTask);
            logger.TraceEnqueueTask(distributedTask.Id, INSTANCE_ID);

            return;
        }

        // Everything the enqueue writes comes before the task is in the channel: a worker can run a short job to its end
        // before this method goes on, and a state written after that would replace the final one, which nothing
        // publishes again. A failed publication reaches the caller and still leaves the task to run.
        try
        {
            await PublishTask(distributedTask);
        }
        finally
        {
            await WriteToChannel(distributedTask);
            await DistributedTaskQueueService<T>.EndIfCancelRequested(distributedTask, this, _cancelMarkWarnings, logger);
        }

        logger.TraceEnqueueTask(distributedTask.Id, INSTANCE_ID);
    }

    private async Task WriteToChannel(T distributedTask)
    {
        DistributedTaskQueueService<T>.Track(distributedTask);
        await channelWriter.WriteAsync(distributedTask);
    }

    public async Task<List<T>> GetAllTasks(int? instanceId = null)
    {
        // No lock of the queue: the key list is stored whole under one key and is not changed in place (PublishTask and
        // the cleaner save a new list), so this read sees it as it was before or after a publish that runs next to it.
        var keys = await LoadKeysFromCache();

        // The records are asked for together: a task another process runs is not in the memory of this one, and a
        // caller that lists the queue reads the record of every task of every portal.
        var tasks = await Task.WhenAll(keys.Select(PeekTask));

        List<T> result = [];

        foreach (var task in tasks)
        {
            if (task == null)
            {
                continue;
            }

            if (instanceId == null || task.InstanceId == instanceId.Value)
            {
                result.Add(task);
            }

            task.Publication ??= GetPublication();
        }

        return result;
    }

    /// <summary>
    /// The tasks <paramref name="predicate"/> accepts, as the processes share them, for a decision a copy in the memory of
    /// this process is not good enough for: the key list is read as in <see cref="LoadKeysForUpdate"/>, the record of each
    /// accepted task as in <see cref="PeekSharedTask"/>, and a task whose record is gone is left out. The predicate is also
    /// asked about a copy, to read past the memory only for the tasks it accepts, so it may use only what does not change
    /// while a task lives (its portal, its kind), never its state.
    /// </summary>
    public async Task<List<T>> GetSharedTasks(Func<T, bool> predicate)
    {
        var keys = await LoadKeysForUpdate();
        var tasks = await Task.WhenAll(keys.Select(PeekAcceptedTask));

        List<T> result = [];

        foreach (var task in tasks)
        {
            if (task == null)
            {
                continue;
            }

            task.Publication ??= GetPublication();
            result.Add(task);
        }

        return result;

        async Task<T> PeekAcceptedTask(string id)
        {
            var copy = await PeekTask(id);

            return copy != null && predicate(copy) ? await PeekSharedTask(id) : null;
        }
    }

    public async Task<T> PeekTask(string id)
    {
        return await hybridCache.GetOrDefaultAsync<T>(_name + id);
    }

    /// <summary>
    /// Cancels a task that has not ended and keeps its record, so that the job writes its own outcome there. A running job
    /// has its token cancelled; the job of a waiting task is run at once with a cancelled token.
    /// The cancel is meant for the run whose record is read here (<see cref="DistributedTask.Generation"/>), but it is also
    /// kept as a mark (<see cref="IsCancelRequested"/>), and the mark goes by id: a task enqueued under the id while the
    /// mark is kept is ended as a waiting one, so do not reuse the id of a cancelled task.
    /// </summary>
    public async Task CancelTask(string id)
    {
        var generation = (await PeekTask(id))?.Generation;

        await hybridCache.SetAsync(GetCancelRequestedKey(id), true, _recordDuration);
        await cancelTaskNotify.PublishAsync(new DistributedTaskCancelation { Id = id, Generation = generation, CancelRequested = true }, CacheNotifyAction.Remove);
    }

    /// <summary>
    /// Whether <see cref="CancelTask"/> was called for the task. The mark is kept as long as the cache keeps a record,
    /// not by <see cref="TimeUntilUnregisterInSeconds"/>: the process that cancels may not be the one that registers
    /// the queue, and then that value is 0 there, while the cleaner of the worker keeps the record for minutes.
    /// </summary>
    public async Task<bool> IsCancelRequested(string id)
    {
        return (await hybridCache.TryGetAsync<bool>(GetCancelRequestedKey(id))).HasValue;
    }

    private string GetCancelRequestedKey(string id)
    {
        return _name + "cancelrequested" + id;
    }

    /// <summary>
    /// Marks the task as one whose end a read of the queue has reported. A mark next to the record, not a field of it:
    /// the worker writes its own copy over the record, the final state more than once. It is a shared value of the
    /// cache (<see cref="CacheExtention.SetSharedAsync"/>): the process that reads it is not always the one that wrote
    /// it. It is kept as long as the cache keeps a record; <see cref="DequeueTask"/> and the cleaner remove it after
    /// the record. The mark goes by id, as the one of <see cref="CancelTask"/> does: it is for a queue whose tasks
    /// do not reuse an id.
    /// </summary>
    public async Task MarkReported(string id)
    {
        await hybridCache.SetSharedAsync(GetReportedKey(id), true, _recordDuration);
    }

    /// <summary>
    /// Marks each of the tasks as <see cref="MarkReported(string)"/> does, all together.
    /// </summary>
    public async Task MarkReported(IEnumerable<string> ids)
    {
        await Task.WhenAll(ids.Select(MarkReported));
    }

    /// <summary>
    /// Whether <see cref="MarkReported(string)"/> was called for the task.
    /// </summary>
    public async Task<bool> IsReported(string id)
    {
        return (await hybridCache.TryGetSharedAsync<bool>(GetReportedKey(id))).HasValue;
    }

    /// <summary>
    /// Of the given tasks, those <see cref="MarkReported(string)"/> was called for. The marks are asked for together,
    /// as <see cref="GetAllTasks"/> asks for the records: a caller that lists a queue has one per ended task.
    /// </summary>
    public async Task<HashSet<string>> GetReported(IEnumerable<string> ids)
    {
        string[] asked = [.. ids];
        var reported = await Task.WhenAll(asked.Select(IsReported));

        return asked.Where((_, i) => reported[i]).ToHashSet();
    }

    private string GetReportedKey(string id)
    {
        return _name + "reported" + id;
    }

    /// <summary>
    /// Removes the record of a task and cancels the task. A waiting task is not run, unless it was cancelled before
    /// (<paramref name="cancelRequested"/>, or the mark of <see cref="CancelTask"/>): its job is then run with a cancelled
    /// token. The job of a task a thread has taken has its token cancelled. A job that is run writes its final state, so
    /// the task has a record again.
    /// The cancel is meant for the run whose record is read here (<see cref="DistributedTask.Generation"/>); without a
    /// record, or with one that has no generation, it is for whatever task stands under the id when the message arrives.
    /// </summary>
    /// <param name="id">The id of the task.</param>
    /// <param name="cancelRequested">Whether the task was cancelled before: the two messages can arrive in any order.</param>
    public async Task DequeueTask(string id, bool cancelRequested = false)
    {
        var generation = (await PeekTask(id))?.Generation;

        // the record goes first: a worker that reacts to the notify writes its final state after this removal,
        // never before it - in the other order the removal could wipe the record the cancelled task had just written
        await hybridCache.RemoveAsync(_name + id);

        await cancelTaskNotify.PublishAsync(new DistributedTaskCancelation { Id = id, Generation = generation, CancelRequested = cancelRequested }, CacheNotifyAction.Remove);

        // after the record: a record without its mark would be listed again. And after the cancel, which does not
        // depend on a mark only the list of file operations reads
        await hybridCache.RemoveSharedAsync(GetReportedKey(id));

        logger.TraceEnqueueTask(id, INSTANCE_ID);
    }

    /// <summary>
    /// Removes the expired record of a task for the cleaner. Unlike <see cref="DequeueTask"/>, it cancels only a running
    /// job: a task that still waits for a thread, in whatever process, runs in its turn.
    /// </summary>
    internal async Task RemoveExpiredTask(T record)
    {
        await hybridCache.RemoveAsync(_name + record.Id);

        await cancelTaskNotify.PublishAsync(new DistributedTaskCancelation { Id = record.Id, Generation = record.Generation, Expired = true }, CacheNotifyAction.Remove);

        // after the record and the cancel, as in DequeueTask
        await hybridCache.RemoveSharedAsync(GetReportedKey(record.Id));
    }

    public async Task<string> PublishTask(T distributedTask)
    {
        distributedTask.Publication ??= GetPublication();
        await distributedTask.PublishChanges();

        await using (await distributedLockProvider.TryAcquireFairLockAsync(LockKey))
        {
            var tasks = await LoadKeysForUpdate();
            if (!tasks.Contains(distributedTask.Id))
            {
                // a new list, not an Add: the list read from the cache is the instance its memory level hands to every
                // reader of this process, and the cleaner enumerates it outside this lock
                await SaveKeysToCache([.. tasks, distributedTask.Id]);
            }
        }

        return distributedTask.Id;
    }

    private Func<DistributedTask, Task> GetPublication()
    {
        // One publication of a task object at a time. Two writes of its record can reach the distributed level in the
        // other order, and then the other processes read the older state: for good, when the later one was the final.
        var gate = new SemaphoreSlim(1, 1);

        return async task =>
        {
            await gate.WaitAsync();

            try
            {
                var fromCache = task as T ?? await PeekTask(task.Id);

                fromCache.LastModifiedOn = DateTime.UtcNow;

                await SaveToCache(fromCache);
                logger.TracePublicationDistributedTask(task.Id, task.InstanceId);
            }
            finally
            {
                gate.Release();
            }
        };
    }

    private async Task SaveToCache(T queueTask)
    {
        await hybridCache.SetAsync(_name + queueTask.Id, queueTask, _recordDuration);
    }

    public async Task SaveKeysToCache(List<string> queueTasks)
    {
        await hybridCache.SetAsync(_name, queueTasks, TimeSpan.FromDays(1));
    }

    public async Task<List<string>> LoadKeysFromCache()
    {
        return await hybridCache.GetOrDefaultAsync<List<string>>(_name) ?? [];
    }

    /// <summary>
    /// The key list for a caller that holds the lock of the queue and is about to save a changed list, or that decides on
    /// what the processes share (<see cref="GetSharedTasks"/>): read from the distributed level when the cache has one. The
    /// copy in the memory of this process lags behind a list another process has just saved until its notification arrives,
    /// and a list built from that copy drops the keys the other process added.
    /// </summary>
    public async Task<List<string>> LoadKeysForUpdate()
    {
        if (!hybridCache.HasDistributedCache)
        {
            return await LoadKeysFromCache();
        }

        // No answer of the distributed level (no entry there, or the level could not be read) is not an empty queue:
        // the copy in the memory of this process stands in, as it did before this read existed.
        return await hybridCache.GetOrDefaultAsync<List<string>>(_name, setupAction: ReadDistributedLevel) ?? await LoadKeysFromCache();
    }

    /// <summary>
    /// The record of a task as the processes share it, for a decision the copy in the memory of this process is not good
    /// enough for: that copy stays at an older state when the message of a later change is lost. While the distributed
    /// level cannot be read, the copy stands in.
    /// </summary>
    public async Task<T> PeekSharedTask(string id)
    {
        return (await hybridCache.TryGetSharedAsync<T>(_name + id)).GetValueOrDefault();
    }

    /// <summary>
    /// Entry options of <see cref="LoadKeysForUpdate"/>: the memory of the process is not asked.
    /// </summary>
    public static void ReadDistributedLevel(FusionCacheEntryOptions options)
    {
        options.SetSkipMemoryCacheRead(true);
    }
}

public class DistributedTaskQueueService<T>(
    IServiceProvider serviceProvider,
    ChannelReader<T> channelReader,
    IDistributedLockProvider distributedLockProvider,
    ICacheNotify<DistributedTaskCancelation> cancelTaskNotify,
    ILogger<DistributedTaskQueueService<T>> logger
) : BackgroundService where T : DistributedTask
{
    /// <summary>How many records of the waiting tasks of a queue one process refreshes at a time.</summary>
    public const int MaxParallelRefreshes = 16;

    private static readonly ConcurrentDictionary<string, T> _tasks = new();

    // what the threads of the queue inherit, for the tasks that end outside them; null until the service has started
    private static ExecutionContext _threadsContext;

    private readonly WarningThrottle _cancelMarkWarnings = new();
    private readonly WarningThrottle _refreshWarnings = new();
    private readonly WarningThrottle _takenTaskWarnings = new();
    private readonly PeriodicTimer _timer = new(TimeSpan.FromSeconds(10));

    /// <summary>
    /// Lets a cancel find the task from its enqueue until it has ended: one set for the process, as its channel is. What
    /// a task replaced here under the same id publishes from then on is dropped: the record is the one of the new task.
    /// </summary>
    internal static void Track(T distributedTask)
    {
        distributedTask.StartWaiting();
        _tasks.AddOrUpdate(distributedTask.Id, distributedTask, (_, replaced) =>
        {
            if (replaced != distributedTask)
            {
                replaced.Publication = _ => Task.CompletedTask;
            }

            return distributedTask;
        });
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var scope = serviceProvider.CreateAsyncScope();
        var queueFactory = scope.ServiceProvider.GetRequiredService<IDistributedTaskQueueFactory>();
        var queue = queueFactory.CreateQueue<T>();

        // before the subscription: its first message can already end a task
        _threadsContext = ExecutionContext.Capture();

        // a Redis timeout while the process starts is retried; if every attempt fails, the host stops with exit code 1 (HostExtension)
        await cancelTaskNotify.SubscribeWithRetryAsync(c => Cancel(c, queue), CacheNotifyAction.Remove, logger, CacheNotifyExtensions.SubscribeRetryDelay, stoppingToken);

        var tasks = Enumerable.Range(0, queue.MaxThreadsCount).Select(_ => Task.Run(async () =>
        {
            await foreach (var distributedTask in channelReader.ReadAllAsync(stoppingToken))
            {
                if (!distributedTask.TryTake())
                {
                    continue;
                }

                // a failure of one task (including transient Redis/cache errors while publishing its
                // status) must not fault the reader loop: that would stop the host process itself
                try
                {
                    await distributedTask.WaitForRefresh();

                    if (await IsCancelRequested(distributedTask, queue, _cancelMarkWarnings, logger))
                    {
                        await distributedTask.Cancellation.CancelAsync();
                    }

                    await PublishTakenTask(distributedTask);
                    await Run(distributedTask, queue);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception e)
                {
                    logger.ErrorWithException(e);
                }
            }
        }, stoppingToken)).ToList();

        var cleanerTask = Task.Run(async () =>
        {
            while (await _timer.WaitForNextTickAsync(stoppingToken) && !stoppingToken.IsCancellationRequested)
            {
                // a failed sweep (e.g. Redis connection blip in DequeueTask) is retried on the next
                // tick; letting it fault would take down the whole host process via StopHost
                try
                {
                    await RemoveExpiredRecords(queue, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception e)
                {
                    logger.ErrorWithException(e);
                }
            }
        }, stoppingToken);

        tasks.Add(cleanerTask);
        tasks.Add(Task.Run(() => RefreshWaitingTasks(queue, stoppingToken), stoppingToken));

        await Task.WhenAll(tasks);
    }

    /// <summary>
    /// Keeps the records of the waiting tasks from expiring: one loop for the queue, apart from the cleaner, whose pass
    /// can wait for the lock of the queue. A record that was not written is tried again on the next tick.
    /// </summary>
    private async Task RefreshWaitingTasks(DistributedTaskQueue<T> queue, CancellationToken stoppingToken)
    {
        // registered without a time its records are kept for
        if (queue.TimeUntilUnregisterInSeconds <= 0)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(queue.TimeUntilUnregisterInSeconds / 3.0));
        var options = new ParallelOptions { MaxDegreeOfParallelism = MaxParallelRefreshes, CancellationToken = stoppingToken };

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await Parallel.ForEachAsync(_tasks.Values.Where(task => task.KeepsRecord), options, async (task, _) =>
            {
                try
                {
                    await task.Refresh();
                }
                catch (Exception e)
                {
                    if (_refreshWarnings.ShouldLog())
                    {
                        logger.WarningRefreshWaitingTask(task.Id, e);
                    }
                }
            });
        }
    }

    /// <summary>
    /// Cancels the token of a task a thread has taken; a waiting one is taken here and ended outside the threads of the
    /// queue, but in their context and not in the one of the caller, which can be the request that cancels. A message for
    /// another run under the id is left out; one without a generation does not say which run it is for and goes by id.
    /// A message of the cleaner is left out too while the task lives by the memory of this process (<see cref="IsAlive"/>).
    /// </summary>
    private void Cancel(DistributedTaskCancelation cancelation, DistributedTaskQueue<T> queue)
    {
        if (!_tasks.TryGetValue(cancelation.Id, out var distributedTask))
        {
            return;
        }

        if (!string.IsNullOrEmpty(cancelation.Generation) && cancelation.Generation != distributedTask.Generation)
        {
            return;
        }

        if (cancelation.Expired && IsAlive(distributedTask, queue))
        {
            return;
        }

        if (!distributedTask.TryTake())
        {
            distributedTask.Cancellation.Cancel();

            return;
        }

        EndWaitingTask(
            distributedTask,
            queue,
            () => cancelation.CancelRequested ? Task.FromResult(true) : IsCancelRequested(distributedTask, queue, _cancelMarkWarnings, logger),
            logger);
    }

    /// <summary>
    /// Whether an expired record says nothing about the task: it waits for a thread, or was taken too recently for its
    /// job to have been silent for as long as a record is kept.
    /// </summary>
    private static bool IsAlive(T distributedTask, DistributedTaskQueue<T> queue)
    {
        return !distributedTask.IsTakenFor(TimeSpan.FromSeconds(queue.TimeUntilUnregisterInSeconds));
    }

    /// <summary>
    /// Ends a task cancelled before its enqueue. Called after <see cref="Track"/>: the message of a later cancel finds the
    /// task. Until the service has started the task is left to its threads, which read the mark themselves.
    /// </summary>
    internal static async Task EndIfCancelRequested(T distributedTask, DistributedTaskQueue<T> queue, WarningThrottle cancelMarkWarnings, ILogger logger)
    {
        if (_threadsContext != null && await IsCancelRequested(distributedTask, queue, cancelMarkWarnings, logger) && distributedTask.TryTake())
        {
            EndWaitingTask(distributedTask, queue, () => Task.FromResult(true), logger);
        }
    }

    private static void EndWaitingTask(T distributedTask, DistributedTaskQueue<T> queue, Func<Task<bool>> isCancelRequested, ILogger logger)
    {
        // Task.Run hands the job the context it is called in
        ExecutionContext.Run(_threadsContext, _ =>
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await distributedTask.WaitForRefresh();

                    if (await isCancelRequested())
                    {
                        await distributedTask.Cancellation.CancelAsync();
                        await Run(distributedTask, queue);
                    }
                    else
                    {
                        Untrack(distributedTask);
                        logger.InformationWaitingTaskDequeued(distributedTask.Id);
                    }
                }
                catch (Exception e)
                {
                    logger.ErrorWithException(e);
                }
            });
        }, null);
    }

    /// <summary>
    /// Counts the time the record of a taken task is kept from the take, as <see cref="IsAlive"/> does: the last refresh
    /// is older, so the cleaner of another process could remove the record while its message is still left out here.
    /// Called after the read of the cancel mark, and does nothing for a task cancelled by then: its record may have been
    /// removed. A removal whose message is still on its way is not seen here; the record is then back until the job ends,
    /// and its final state would have put it back anyway. The job runs when the write fails: a distributed level that
    /// does not answer is logged by the cache, which does not pass that failure on, any other exception is logged here.
    /// </summary>
    private async Task PublishTakenTask(T distributedTask)
    {
        if (!distributedTask.KeepsRecord || distributedTask.Cancellation.IsCancellationRequested)
        {
            return;
        }

        try
        {
            await distributedTask.PublishChanges();
        }
        catch (Exception e)
        {
            if (_takenTaskWarnings.ShouldLog())
            {
                logger.WarningTakenTaskNotPublished(distributedTask.Id, e);
            }
        }
    }

    private static async Task<bool> IsCancelRequested(T distributedTask, DistributedTaskQueue<T> queue, WarningThrottle cancelMarkWarnings, ILogger logger)
    {
        if (!distributedTask.KeepsRecord)
        {
            return false;
        }

        try
        {
            return await queue.IsCancelRequested(distributedTask.Id);
        }
        catch (Exception e)
        {
            if (cancelMarkWarnings.ShouldLog())
            {
                logger.WarningCancelMarkNotRead(distributedTask.Id, e);
            }

            return false;
        }
    }

    private static async Task Run(T distributedTask, DistributedTaskQueue<T> queue)
    {
        var token = distributedTask.Cancellation.Token;

        try
        {
            var task = distributedTask.RunJob(token);
            await task.ContinueWith(async t => await OnCompleted(t, distributedTask, queue, token), CancellationToken.None).Unwrap().ConfigureAwait(false);
        }
        finally
        {
            Untrack(distributedTask);
        }
    }

    private static void Untrack(T distributedTask)
    {
        // ids are reused (a report is restarted under the same id), so only this task goes, not the next one under its id
        _tasks.TryRemove(new KeyValuePair<string, T>(distributedTask.Id, distributedTask));
    }

    /// <summary>
    /// One pass of the cleaner: removes the expired records and the listed ids without a record. The tasks this process
    /// still has to run are left to their refresh, and those whose keys another process has removed are listed again,
    /// all in one write of the list.
    /// </summary>
    public async Task RemoveExpiredRecords(DistributedTaskQueue<T> queue, CancellationToken stoppingToken)
    {
        var now = DateTime.UtcNow;
        var alive = _tasks.Where(pair => pair.Value.KeepsRecord && IsAlive(pair.Value, queue)).Select(pair => pair.Key).ToHashSet();
        var queueTasks = await queue.LoadKeysFromCache();
        var toRemove = new List<string>();

        foreach (var q in queueTasks.Where(id => !alive.Contains(id)))
        {
            var task = await queue.PeekTask(q);
            if (task == null)
            {
                toRemove.Add(q);
            }
            else if (task.LastModifiedOn.AddSeconds(queue.TimeUntilUnregisterInSeconds) < now)
            {
                toRemove.Add(q);
                await queue.RemoveExpiredTask(task);
            }
        }

        if (toRemove.Count > 0 || alive.Except(queueTasks).Any())
        {
            await using (await distributedLockProvider.TryAcquireFairLockAsync(queue.LockKey, cancellationToken: stoppingToken))
            {
                // a task that finished after the sweep looked at it (a cancelled one republishes its final
                // state) has a record again and keeps its key; under the lock, as OnCompleted adds keys under it
                var stillGone = new List<string>();
                foreach (var id in toRemove)
                {
                    if (await queue.PeekTask(id) == null)
                    {
                        stillGone.Add(id);
                    }
                }

                var queueTasksFromCache = await queue.LoadKeysForUpdate();
                await queue.SaveKeysToCache([.. queueTasksFromCache.Except(stillGone).Union(alive)]);
            }
        }
    }

    private static async Task OnCompleted(Task task, DistributedTask distributedTask, DistributedTaskQueue<T> queue, CancellationToken token)
    {
        if (distributedTask.Status is not (DistributedTaskStatus.Failted or DistributedTaskStatus.Canceled))
        {
            // a job that swallows its cancellation still ends normally; the token tells a cancelled one from a finished one
            distributedTask.Status = token.IsCancellationRequested ? DistributedTaskStatus.Canceled : DistributedTaskStatus.Completed;
        }

        if (task.Exception != null)
        {
            distributedTask.Exception = task.Exception;
        }

        if (task.IsFaulted)
        {
            distributedTask.Status = DistributedTaskStatus.Failted;
        }

        if (task.IsCanceled)
        {
            distributedTask.Status = DistributedTaskStatus.Canceled;
        }

        if (!distributedTask.KeepsRecord)
        {
            return;
        }

        await distributedTask.PublishChanges();

        // a cancel of a task that has ended, and the read of the final state of one that is not to be reported, remove
        // the record, and the cleaner may already have dropped its id from the key list, after which
        // the final state would sit where no listing finds it: the key is put back then. Only then, so that an ordinary
        // finish does not take the queue's lock
        if (!(await queue.LoadKeysFromCache()).Contains(distributedTask.Id))
        {
            await queue.PublishTask((T)distributedTask);
        }
    }
}
