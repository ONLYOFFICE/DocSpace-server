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
    IDistributedLockProvider distributedLockProvider,
    DistributedTaskWaitList<T> waitList) where T : DistributedTask
{
    public const string QUEUE_DEFAULT_PREFIX = "asc_distributed_task_queue_v2_";
    public static readonly int INSTANCE_ID = Environment.ProcessId;

    // how long the cache keeps the record of a task after its last change, and the mark of its cancel
    private static readonly TimeSpan _recordDuration = TimeSpan.FromDays(1);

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

        if (distributedTask.LastModifiedOn.Equals(DateTime.MinValue))
        {
            distributedTask.LastModifiedOn = DateTime.UtcNow;
        }

        distributedTask.Status = DistributedTaskStatus.Running;

        if (!distributedTask.KeepsRecord)
        {
            await channelWriter.WriteAsync(distributedTask);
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
            waitList.Add(distributedTask);
            await channelWriter.WriteAsync(distributedTask);
        }

        logger.TraceEnqueueTask(distributedTask.Id, INSTANCE_ID);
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


    public async Task<T> PeekTask(string id)
    {
        return await hybridCache.GetOrDefaultAsync<T>(_name + id);
    }

    /// <summary>
    /// Asks the worker that runs the task to stop it and leaves the record of the task in place. Only a task a worker
    /// thread has taken hears it: one that still waits for a thread runs when it gets one (the open defect F16 of the
    /// file-operations spec). The worker writes the
    /// final state over the record, and the read that hands that state out removes it (<see cref="DequeueTask"/>).
    /// For a task that has not ended: with its record removed first, the task had no record until the worker wrote the
    /// final state, so a read in between answered that there was no such task and a later one listed it again. A
    /// record whose worker is gone is removed by the cleaner on its first pass (one every 10 seconds) later than
    /// <see cref="TimeUntilUnregisterInSeconds"/> after its last change. The cancel is also kept as a mark next to the record (<see cref="IsCancelRequested"/>): the
    /// record itself still says that the task runs, and the worker writes its own copy over it.
    /// </summary>
    public async Task CancelTask(string id)
    {
        await hybridCache.SetAsync(GetCancelRequestedKey(id), true, _recordDuration);
        await cancelTaskNotify.PublishAsync(new DistributedTaskCancelation { Id = id }, CacheNotifyAction.Remove);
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

    public async Task DequeueTask(string id)
    {
        // the record goes first: a worker that reacts to the notify writes its final state after this removal,
        // never before it - in the other order the removal could wipe the record the cancelled task had just written
        await hybridCache.RemoveAsync(_name + id);

        await cancelTaskNotify.PublishAsync(new DistributedTaskCancelation { Id = id }, CacheNotifyAction.Remove);

        logger.TraceEnqueueTask(id, INSTANCE_ID);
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

    /// <summary>
    /// Renews the records of the tasks this process has put into its channel and no worker thread has taken yet, so
    /// that the cleaner of no process takes such a task for an abandoned one and drops its record: a task that waits
    /// for a thread publishes nothing by itself. A task whose record is gone (removed by <see cref="DequeueTask"/>)
    /// gets none back here, and a task a thread has taken meanwhile publishes for itself.
    /// </summary>
    public async Task KeepWaitingTasksAsync()
    {
        foreach (var task in waitList.Snapshot())
        {
            if (await PeekTask(task.Id) == null || !waitList.Contains(task))
            {
                continue;
            }

            task.Publication ??= GetPublication();
            await task.PublishChanges();
        }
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
    /// The key list for a caller that holds the lock of the queue and is about to save a changed list: read from the
    /// distributed level when the cache has one. The copy in the memory of this process lags behind a list another
    /// process has just saved until its notification arrives, and a list built from that copy drops the keys the
    /// other process added.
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
    ILogger<DistributedTaskQueueService<T>> logger,
    DistributedTaskWaitList<T> waitList
) : BackgroundService where T : DistributedTask
{
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _cancellations = new();
    private readonly PeriodicTimer _timer = new(TimeSpan.FromSeconds(10));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // a Redis timeout while the process starts is retried; if every attempt fails, the host stops with exit code 1 (HostExtension)
        await cancelTaskNotify.SubscribeWithRetryAsync(c =>
        {
            if (_cancellations.TryGetValue(c.Id, out var s))
            {
                s.Cancel();
            }
        }, CacheNotifyAction.Remove, logger, CacheNotifyExtensions.SubscribeRetryDelay, stoppingToken);

        var scope = serviceProvider.CreateAsyncScope();
        var queueFactory = scope.ServiceProvider.GetRequiredService<IDistributedTaskQueueFactory>();
        var queue = queueFactory.CreateQueue<T>();
        var maxDegreeOfParallelism = queue.MaxThreadsCount;

        // Every thread of the queue reads the one channel, so a task starts on the first thread that gets free. With a
        // channel per thread, filled in turn, a short task waited behind a long one while other threads stood idle.
        var readers = Enumerable.Repeat(channelReader, Math.Max(1, maxDegreeOfParallelism));

        var tasks = readers.Select(reader1 => Task.Run(async () =>
        {
            await foreach (var distributedTask in reader1.ReadAllAsync(stoppingToken))
            {
                // a thread has the task now: from here on the task publishes its own state
                waitList.Remove(distributedTask);

                // a failure of one task (including transient Redis/cache errors while publishing its
                // status) must not fault the reader loop: that would stop the host process itself
                try
                {
                    // not disposed: the cancel notify may still hold it after the task is removed from the dictionary
                    var cancellation = new CancellationTokenSource();
                    var token = cancellation.Token;
                    _cancellations[distributedTask.Id] = cancellation;

                    try
                    {
                        var task = distributedTask.RunJob(token);
                        await task.ContinueWith(async t => await OnCompleted(t, distributedTask, queue, token), CancellationToken.None).Unwrap().ConfigureAwait(false);
                    }
                    finally
                    {
                        // ids are reused (a report is restarted under the same id), so only this run's entry goes
                        _cancellations.TryRemove(new KeyValuePair<string, CancellationTokenSource>(distributedTask.Id, cancellation));
                    }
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
                    await SweepAsync(queue, stoppingToken);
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

        await Task.WhenAll(tasks);
    }

    /// <summary>
    /// One pass of the cleaner over the queue: renews the records of the tasks that wait in the channel of this process
    /// for a thread, then drops the keys that have no record and the records nothing has changed for
    /// <see cref="DistributedTaskQueue{T}.TimeUntilUnregisterInSeconds"/>, telling the worker of each to stop.
    /// </summary>
    public async Task SweepAsync(DistributedTaskQueue<T> queue, CancellationToken stoppingToken)
    {
        // first, so that this pass does not take a task that only waits for a thread for an abandoned one
        await queue.KeepWaitingTasksAsync();

        var now = DateTime.UtcNow;
        var queueTasks = await queue.LoadKeysFromCache();
        var toRemove = new List<string>();

        foreach (var q in queueTasks)
        {
            var task = await queue.PeekTask(q);
            if (task == null)
            {
                toRemove.Add(q);
            }
            else if (task.LastModifiedOn.AddSeconds(queue.TimeUntilUnregisterInSeconds) < now)
            {
                toRemove.Add(q);
                await queue.DequeueTask(q);
            }
        }

        if (toRemove.Count > 0)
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
                await queue.SaveKeysToCache(queueTasksFromCache.Except(stillGone).ToList());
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

        // a cancel of a task that has ended and the read of a final state remove the record, and the cleaner may already
        // have dropped its id from the key list, after which
        // the final state would sit where no listing finds it: the key is put back then. Only then, so that an ordinary
        // finish does not take the queue's lock
        if (!(await queue.LoadKeysFromCache()).Contains(distributedTask.Id))
        {
            await queue.PublishTask((T)distributedTask);
        }
    }
}
