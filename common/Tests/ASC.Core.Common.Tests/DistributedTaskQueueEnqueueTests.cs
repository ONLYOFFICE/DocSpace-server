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
/// A task handed to the workers can publish its state at once: a worker may start the job before the enqueue goes on.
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
