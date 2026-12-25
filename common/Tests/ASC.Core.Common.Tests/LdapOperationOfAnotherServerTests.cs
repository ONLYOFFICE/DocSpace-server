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
/// The LDAP jobs of several servers in the one queue they share: the poll of the status on one server and a job
/// on another server, of another portal or of the same one.
/// </summary>
public sealed class LdapOperationOfAnotherServerTests : IDisposable
{
    /// <summary>A process id this machine does not have, as the id of a process of another server is.</summary>
    private const int ProcessOfAnotherServer = int.MaxValue;

    private readonly FusionCache _cache = ServiceHybridCache.Create();

    public void Dispose()
    {
        _cache.Dispose();
    }

    [Fact]
    public async Task ToLdapOperationStatus_AnotherPortalsJobIsOnAnotherServer_LeavesItInTheQueue()
    {
        var queue = CreateQueue();
        var job = new LdapOperationJob { TenantId = 2 };
        await queue.EnqueueTask(job);
        job.InstanceId = ProcessOfAnotherServer;
        await job.PublishChanges();

        await new LdapSaveSyncOperation(null!, new SingleQueueFactory(queue)).ToLdapOperationStatus(1);

        (await queue.PeekTask(job.Id)).Should().NotBeNull("the status of portal 1 has nothing to do with the job of portal 2");
    }

    [Fact]
    public async Task ToLdapOperationStatus_JobOfThePortalIsOnAnotherServer_LeavesItInTheQueueAndTellsItsProgress()
    {
        var queue = CreateQueue();
        var job = await EnqueueOnAnotherServerAsync(queue, DistributedTaskStatus.Running);

        var status = await new LdapSaveSyncOperation(null!, new SingleQueueFactory(queue)).ToLdapOperationStatus(1);

        (await queue.PeekTask(job.Id)).Should().NotBeNull("the job goes on on the other server");
        status.Id.Should().Be(job.Id);
        status.Completed.Should().BeFalse();
        status.Percents.Should().Be(40);
    }

    [Fact]
    public async Task SaveLdapSettingsAsync_JobOfThePortalIsOnAnotherServerAndItsStatusWasPolled_IsRefused()
    {
        var queue = CreateQueue();
        var job = await EnqueueOnAnotherServerAsync(queue, DistributedTaskStatus.Running);
        var operation = new LdapSaveSyncOperation(null!, new SingleQueueFactory(queue));
        await operation.ToLdapOperationStatus(1);

        var save = () => operation.SaveLdapSettingsAsync(new LdapSettings().GetDefault(), new Tenant(1, "portal"), null!);

        var status = (await save.Should().NotThrowAsync("a refused save starts no job, and this test has no services to create one")).Subject;
        status.Error.Should().Be(Resource.LdapSettingsTooManyOperations);
        (await queue.GetAllTasks()).Select(t => t.Id).Should().Equal(job.Id);
    }

    [Fact]
    public async Task ToLdapOperationStatus_JobOfThePortalHasEndedOnAnotherServer_TellsTheOutcomeAndRemovesIt()
    {
        var queue = CreateQueue();
        var job = await EnqueueOnAnotherServerAsync(queue, DistributedTaskStatus.Completed);

        var status = await new LdapSaveSyncOperation(null!, new SingleQueueFactory(queue)).ToLdapOperationStatus(1);

        status.Id.Should().Be(job.Id);
        status.Percents.Should().Be(100);
        (await queue.PeekTask(job.Id)).Should().BeNull("the outcome has been read");
    }

    private static async Task<LdapOperationJob> EnqueueOnAnotherServerAsync(ASC.Common.Threading.DistributedTaskQueue<LdapOperationJob> queue, DistributedTaskStatus status)
    {
        var job = new LdapOperationJob { TenantId = 1, Percentage = 40 };
        await queue.EnqueueTask(job);
        job.InstanceId = ProcessOfAnotherServer;
        job.Status = status;
        await job.PublishChanges();

        return job;
    }

    private ASC.Common.Threading.DistributedTaskQueue<LdapOperationJob> CreateQueue()
    {
        return new ASC.Common.Threading.DistributedTaskQueue<LdapOperationJob>(
            Channel.CreateUnbounded<LdapOperationJob>(),
            new MemoryCacheNotify<DistributedTaskCancelation>(),
            _cache,
            NullLogger<ASC.Common.Threading.DistributedTaskQueue<LdapOperationJob>>.Instance,
            new InMemoryLockProvider())
        {
            Name = nameof(LdapOperationJob)
        };
    }

    private sealed class SingleQueueFactory(object queue) : ASC.Common.Threading.IDistributedTaskQueueFactory
    {
        public ASC.Common.Threading.DistributedTaskQueue<T> CreateQueue<T>() where T : ASC.Common.Threading.DistributedTask
        {
            return (ASC.Common.Threading.DistributedTaskQueue<T>)queue;
        }
    }
}
