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
/// A task handed to the workers can publish its state at once: a worker may start the job, and end it, before the
/// enqueue goes on. Whatever the order, the record ends as the job left it.
/// </summary>
public sealed class DistributedTaskQueueEnqueueTests : IDisposable
{
    private readonly FusionCache _cache = new(new FusionCacheOptions());

    public void Dispose()
    {
        _cache.Dispose();
    }

    [Fact]
    public async Task EnqueueTask_WorkerPublishesTheMomentTheTaskIsInTheChannel_ThePublishSucceeds()
    {
        var worker = new WorkerThatStartsAtOnce();
        var queue = new ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTask>(
            worker,
            new MemoryCacheNotify<DistributedTaskCancelation>(),
            _cache,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTask>>.Instance,
            new InMemoryLockProvider())
        {
            Name = "enqueue-test"
        };
        var task = new ASC.Common.Threading.DistributedTask();

        await queue.EnqueueTask(task);

        worker.Failure.Should().BeNull();
        worker.Published.Should().Be(1);
        (await queue.PeekTask(task.Id)).Should().BeSameAs(task);
    }

    [Fact]
    public async Task EnqueueTask_JobEndsTheMomentTheTaskIsInTheChannel_TheFinalStateStays()
    {
        // the worker reads the record as another process does, from the distributed level, not the object in memory
        var distributed = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        using var cacheOfEnqueue = ServiceHybridCache.Create(distributed);
        using var cacheOfWorker = ServiceHybridCache.Create(distributed);
        var worker = new WorkerThatEndsAtOnce();
        var queue = CreateQueue(worker, cacheOfEnqueue);
        worker.Reader = CreateQueue(Channel.CreateUnbounded<ASC.Common.Threading.DistributedTaskProgress>().Writer, cacheOfWorker);
        var task = new ASC.Common.Threading.DistributedTaskProgress();

        await queue.EnqueueTask(task);

        worker.RecordAtTheStart.Should().Be(DistributedTaskStatus.Running, "the task is seen as running before a worker can take it");
        worker.KeysAtTheStart.Should().Equal([task.Id]);
        task.Status.Should().Be(DistributedTaskStatus.Completed, "the enqueue writes nothing over a job that has ended");
    }

    [Fact]
    public async Task EnqueueTask_ReaderTookTheFinalStateMeanwhile_TheRecordDoesNotComeBack()
    {
        var worker = new WorkerThatEndsAtOnce { RecordIsRead = true };
        var queue = CreateQueue(worker, _cache);
        var task = new ASC.Common.Threading.DistributedTaskProgress();

        await queue.EnqueueTask(task);

        (await queue.PeekTask(task.Id)).Should().BeNull();
    }

    [Fact]
    public async Task EnqueueTask_PublicationFails_TheCallerIsToldAndTheWorkerStillGetsTheTask()
    {
        var channel = Channel.CreateUnbounded<ASC.Common.Threading.DistributedTaskProgress>();
        var queue = CreateQueue(channel.Writer, _cache, new FailingLockProvider());
        var task = new ASC.Common.Threading.DistributedTaskProgress();

        var enqueue = async () => await queue.EnqueueTask(task);

        await enqueue.Should().ThrowAsync<TimeoutException>();
        channel.Reader.TryRead(out var taken).Should().BeTrue();
        taken.Should().BeSameAs(task);
    }

    [Fact]
    public async Task PublishChanges_AnEarlierPublicationIsStillBeingWritten_AnotherProcessReadsTheLaterState()
    {
        // the first write of the record reaches the distributed level only after the second one had its chance to
        var distributed = new SlowFirstWriteCache();
        using var cacheOfWorker = ServiceHybridCache.Create(distributed);
        using var cacheOfReader = ServiceHybridCache.Create(distributed);
        var queue = CreateQueue(Channel.CreateUnbounded<ASC.Common.Threading.DistributedTaskProgress>().Writer, cacheOfWorker);
        var task = new ASC.Common.Threading.DistributedTaskProgress();

        var publish = queue.PublishTask(task);
        await distributed.FirstWriteStarted;
        task.IsCompleted = true;
        await task.PublishChanges();
        await publish;

        var read = await CreateQueue(Channel.CreateUnbounded<ASC.Common.Threading.DistributedTaskProgress>().Writer, cacheOfReader).PeekTask(task.Id);
        read.IsCompleted.Should().BeTrue("the job has ended and publishes nothing more");
    }

    private static ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTaskProgress> CreateQueue(
        ChannelWriter<ASC.Common.Threading.DistributedTaskProgress> writer, FusionCache cache, IDistributedLockProvider? locks = null)
    {
        var queue = new ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTaskProgress>(
            writer,
            new MemoryCacheNotify<DistributedTaskCancelation>(),
            cache,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTaskProgress>>.Instance,
            locks ?? new InMemoryLockProvider())
        {
            Name = "enqueue-test"
        };

        if (writer is WorkerThatEndsAtOnce worker)
        {
            worker.Queue = queue;
        }

        return queue;
    }

    /// <summary>
    /// The channel and a worker quicker than the enqueue: the write runs the job to its end.
    /// </summary>
    private sealed class WorkerThatEndsAtOnce : ChannelWriter<ASC.Common.Threading.DistributedTaskProgress>
    {
        public ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTaskProgress>? Queue { get; set; }

        /// <summary>The queue the state at the start is read through; the queue of the enqueue when not set.</summary>
        public ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTaskProgress>? Reader { get; set; }

        /// <summary>A client reads the final state and removes the record, as a status endpoint does for a task whose result is not kept.</summary>
        public bool RecordIsRead { get; init; }

        public DistributedTaskStatus? RecordAtTheStart { get; private set; }

        public List<string> KeysAtTheStart { get; private set; } = [];

        public override bool TryWrite(ASC.Common.Threading.DistributedTaskProgress item)
        {
            return false;
        }

        public override ValueTask<bool> WaitToWriteAsync(CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult(true);
        }

        public override async ValueTask WriteAsync(ASC.Common.Threading.DistributedTaskProgress item, CancellationToken cancellationToken = default)
        {
            var reader = Reader ?? Queue!;
            RecordAtTheStart = (await reader.PeekTask(item.Id))?.Status;
            KeysAtTheStart = await reader.LoadKeysFromCache();

            item.IsCompleted = true;
            item.Status = DistributedTaskStatus.Completed;
            await item.PublishChanges();

            if (RecordIsRead)
            {
                await Queue!.DequeueTask(item.Id);
            }
        }
    }

    private sealed class FailingLockProvider : IDistributedLockProvider
    {
        public Task<IDistributedLockHandle> TryAcquireFairLockAsync(string resource, TimeSpan timeout = default, bool throwIfNotAcquired = true, CancellationToken cancellationToken = default)
        {
            throw new TimeoutException("the lock of the queue does not answer");
        }

        public Task<IDistributedLockHandle> TryAcquireLockAsync(string resource, TimeSpan timeout = default, bool throwIfNotAcquired = true, CancellationToken cancellationToken = default)
        {
            throw new TimeoutException("the lock of the queue does not answer");
        }
    }

    /// <summary>
    /// A distributed level whose first write lands after the second one, or after a second when no other write comes.
    /// </summary>
    private sealed class SlowFirstWriteCache : IDistributedCache
    {
        private readonly MemoryDistributedCache _inner = new(Options.Create(new MemoryDistributedCacheOptions()));
        private readonly TaskCompletionSource _firstStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _secondWritten = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _writes;

        public Task FirstWriteStarted => _firstStarted.Task;

        public byte[]? Get(string key) => _inner.Get(key);

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => _inner.GetAsync(key, token);

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => _inner.Set(key, value, options);

        public async Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
        {
            var write = Interlocked.Increment(ref _writes);
            if (write == 1)
            {
                _firstStarted.SetResult();
                await Task.WhenAny(_secondWritten.Task, Task.Delay(TimeSpan.FromSeconds(1), token));
            }

            await _inner.SetAsync(key, value, options, token);

            if (write == 2)
            {
                _secondWritten.SetResult();
            }
        }

        public void Refresh(string key) => _inner.Refresh(key);

        public Task RefreshAsync(string key, CancellationToken token = default) => _inner.RefreshAsync(key, token);

        public void Remove(string key) => _inner.Remove(key);

        public Task RemoveAsync(string key, CancellationToken token = default) => _inner.RemoveAsync(key, token);
    }

    /// <summary>
    /// The channel and its reader in one: the write does what the first step of a job does, publishes the state of
    /// the task, before it returns to the enqueue.
    /// </summary>
    private sealed class WorkerThatStartsAtOnce : System.Threading.Channels.ChannelWriter<ASC.Common.Threading.DistributedTask>
    {
        public Exception? Failure { get; private set; }

        public int Published { get; private set; }

        public override bool TryWrite(ASC.Common.Threading.DistributedTask item)
        {
            return false;
        }

        public override ValueTask<bool> WaitToWriteAsync(CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult(true);
        }

        public override async ValueTask WriteAsync(ASC.Common.Threading.DistributedTask item, CancellationToken cancellationToken = default)
        {
            try
            {
                await item.PublishChanges();
                Published++;
            }
            catch (InvalidOperationException e)
            {
                Failure = e;
            }
        }
    }
}
