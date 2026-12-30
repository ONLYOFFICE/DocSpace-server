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
/// The removal of the data of an account between the three calls that share it: the start of a removal, the deletion of
/// the account, which relies on the removal it finds waiting, and the cancel. Each process has a cache of its own over one
/// distributed level; no message about a change passes between them, as when it is lost or still on its way.
/// </summary>
public sealed class QueueWorkerRemoveTests
{
    private const int Portal = 1;

    private readonly IDistributedCache _level = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
    private readonly InMemoryLockProvider _locks = new();
    private readonly UserInfo _user = new() { Id = Guid.NewGuid() };

    [Fact]
    public async Task CancelAsync_RemovalWaitsAndTheAccountStays_ItsRecordIsRemoved()
    {
        using var process = CreateProcess();
        await StartRemovalAsync(process);

        await process.Worker.CancelAsync(Portal, _user.Id);

        (await GetRecordAsync()).Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancelAsync_TheDeletionOfTheAccountTookOverTheRemoval_ItIsLeftAlone(bool inAnotherProcess)
    {
        using var process = CreateProcess();
        using var another = CreateProcess();
        var removal = await StartRemovalAsync(process);
        var taken = await DeleteAccountAsync(inAnotherProcess ? another : process);
        taken.Generation.Should().Be(removal.Generation, "premise: the deletion queues no other removal");

        // the process that holds the task goes on refreshing its record
        await removal.PublishChanges();
        await process.Worker.CancelAsync(Portal, _user.Id);
        await another.Worker.CancelAsync(Portal, _user.Id);

        ((await GetRecordAsync())?.Generation).Should().Be(removal.Generation, "no other call queues a removal for a deleted account");
    }

    [Fact]
    public async Task CancelAsync_TheDeletionOfTheAccountQueuedTheRemoval_ItIsLeftAlone()
    {
        using var process = CreateProcess();
        var removal = await DeleteAccountAsync(process);

        await process.Worker.CancelAsync(Portal, _user.Id);

        ((await GetRecordAsync())?.Generation).Should().Be(removal.Generation);
    }

    /// <summary>
    /// The deletion of the account failed after it had taken the removal over, that removal ended, and a new one waits:
    /// nothing relies on the new one.
    /// </summary>
    [Fact]
    public async Task CancelAsync_TheRemovalTheDeletionTookOverHasEnded_TheNextOneIsCancelled()
    {
        using var process = CreateProcess();
        var removal = await StartRemovalAsync(process);
        await DeleteAccountAsync(process);
        removal.IsCompleted = true;
        await removal.PublishChanges();
        var next = await StartRemovalAsync(process);
        next.Generation.Should().NotBe(removal.Generation, "premise: a new removal is queued");

        await process.Worker.CancelAsync(Portal, _user.Id);

        (await GetRecordAsync()).Should().BeNull();
    }

    /// <summary>
    /// Another process cancelled the removal, and the memory of this one still has a copy of its record: the deletion of
    /// the account must not rely on a removal that will not run.
    /// </summary>
    [Fact]
    public async Task StartAsync_TheRemovalWasCancelledInAnotherProcess_TheDeletionOfTheAccountQueuesItsOwn()
    {
        using var process = CreateProcess();
        using var another = CreateProcess();
        var cancelled = await StartRemovalAsync(process);
        await another.Worker.CancelAsync(Portal, _user.Id);
        (await GetRecordAsync()).Should().BeNull("premise: the removal is cancelled");
        (await process.Worker.GetProgressItemStatus(Portal, _user.Id)).Should().NotBeNull("premise: the copy in the memory of the process stays");

        var removal = await DeleteAccountAsync(process);

        removal.Generation.Should().NotBe(cancelled.Generation);
        ((await GetRecordAsync())?.Generation).Should().Be(removal.Generation);
    }

    /// <summary>The cancel waits for a start or a deletion in progress, so that it decides on what they leave.</summary>
    [Fact]
    public async Task CancelAsync_AStartHoldsTheLockOfTheQueue_ItDecidesAfterIt()
    {
        using var process = CreateProcess();
        await StartRemovalAsync(process);
        Task cancel;

        await using (await _locks.TryAcquireLockAsync($"lock_{process.Queue.Name}", cancellationToken: TestContext.Current.CancellationToken))
        {
            cancel = process.Worker.CancelAsync(Portal, _user.Id);
            await Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken);

            (await GetRecordAsync()).Should().NotBeNull("the lock is held");
        }

        await cancel;
        (await GetRecordAsync()).Should().BeNull();
    }

    private Task<RemoveProgressItem> StartRemovalAsync(Process process)
    {
        return process.Worker.StartAsync(Portal, _user, Guid.NewGuid(), notify: true, deleteProfile: true, isGuest: false);
    }

    private Task<RemoveProgressItem> DeleteAccountAsync(Process process)
    {
        return process.Worker.StartAsync(Portal, _user, Guid.NewGuid(), notify: false, deleteProfile: false, isGuest: false);
    }

    /// <summary>The record as a process without a copy of it reads it.</summary>
    private async Task<RemoveProgressItem?> GetRecordAsync()
    {
        using var process = CreateProcess();

        return await process.Worker.GetProgressItemStatus(Portal, _user.Id);
    }

    private Process CreateProcess()
    {
        return new Process(ServiceHybridCache.Create(_level), _locks);
    }

    private sealed class Process : ASC.Common.Threading.IDistributedTaskQueueFactory, IDisposable
    {
        private readonly IFusionCache _cache;
        private readonly ServiceProvider _provider;

        public Process(IFusionCache cache, IDistributedLockProvider locks)
        {
            _cache = cache;
            Queue = new ASC.Common.Threading.DistributedTaskQueue<RemoveProgressItem>(
                Channel.CreateUnbounded<RemoveProgressItem>(),
                new MemoryCacheNotify<DistributedTaskCancelation>(),
                cache,
                NullLogger<ASC.Common.Threading.DistributedTaskQueue<RemoveProgressItem>>.Instance,
                locks)
            {
                Name = nameof(RemoveProgressItem)
            };
            _provider = new ServiceCollection().AddTransient(_ => new RemoveProgressItem()).BuildServiceProvider();

            // without a request the portal address is not asked for
            Worker = new QueueWorkerRemove(new HttpContextAccessor(), _provider, this, locks, baseCommonLinkUtility: null, cache);
        }

        public ASC.Common.Threading.DistributedTaskQueue<RemoveProgressItem> Queue { get; }

        public QueueWorkerRemove Worker { get; }

        public ASC.Common.Threading.DistributedTaskQueue<T> CreateQueue<T>() where T : ASC.Common.Threading.DistributedTask
        {
            return (ASC.Common.Threading.DistributedTaskQueue<T>)(object)Queue;
        }

        public void Dispose()
        {
            _provider.Dispose();
            _cache.Dispose();
        }
    }
}
