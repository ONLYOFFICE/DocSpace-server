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
/// A start that finds a job of the portal running leaves its record alone. Two processes over one Redis: the job runs
/// in the first, the start comes to the second, whose memory still holds the state of the job from before it ended.
/// Written back, that copy would replace the final state, which nothing publishes again.
/// </summary>
public sealed class DistributedTaskStartWhileRunningTests : IDisposable
{
    private const int Portal = 7;

    private readonly MemoryDistributedCache _distributed = new(Options.Create(new MemoryDistributedCacheOptions()));
    private readonly FusionCache _cacheOfWorker;
    private readonly FusionCache _cacheOfStart;
    private readonly FusionCache _cacheOfReader;

    public DistributedTaskStartWhileRunningTests()
    {
        _cacheOfWorker = ServiceHybridCache.Create(_distributed);
        _cacheOfStart = ServiceHybridCache.Create(_distributed);
        _cacheOfReader = ServiceHybridCache.Create(_distributed);
    }

    public void Dispose()
    {
        _cacheOfWorker.Dispose();
        _cacheOfStart.Dispose();
        _cacheOfReader.Dispose();
    }

    [Fact]
    public async Task StartParse_MigrationJobEndedInAnotherProcess_ItsFinalStateStays()
    {
        var job = new MigrationOperation { TenantId = Portal };

        var read = await EndWhileAnotherProcessStartsAsync(job, factory =>
            new MigrationWorker(factory, new ServiceCollection().BuildServiceProvider(), NullLogger<MigrationWorker>.Instance).StartParse(Portal, Guid.NewGuid(), "Nextcloud"));

        read.IsCompleted.Should().BeTrue();
    }

    [Fact]
    public async Task StartAsync_RemovalOfThePortalEndedInAnotherProcess_ItsFinalStateStays()
    {
        var job = new RemovePortalOperation { TenantId = Portal };

        var read = await EndWhileAnotherProcessStartsAsync(job, factory =>
            new ASC.Web.Core.RemovePortal.RemovePortalWorker(factory, new ServiceCollection().BuildServiceProvider(), new InMemoryLockProvider()).StartAsync(Portal));

        read.IsCompleted.Should().BeTrue();
    }

    private async Task<T> EndWhileAnotherProcessStartsAsync<T>(T job, Func<DefaultDistributedTaskQueueFactory, Task> start) where T : ASC.Common.Threading.DistributedTaskProgress
    {
        await CreateFactory<T>(_cacheOfWorker).CreateQueue<T>().PublishTask(job);
        var factoryOfStart = CreateFactory<T>(_cacheOfStart);
        (await factoryOfStart.CreateQueue<T>().GetAllTasks()).Should().ContainSingle().Which.IsCompleted.Should().BeFalse();

        job.IsCompleted = true;
        await job.PublishChanges();
        await start(factoryOfStart);

        return (await CreateFactory<T>(_cacheOfReader).CreateQueue<T>().GetAllTasks()).Should().ContainSingle().Which;
    }

    private static DefaultDistributedTaskQueueFactory CreateFactory<T>(FusionCache cache) where T : ASC.Common.Threading.DistributedTask
    {
        var services = new ServiceCollection();
        services.AddOptions();
        services.AddTransient(_ => new ASC.Common.Threading.DistributedTaskQueue<T>(
            Channel.CreateUnbounded<T>().Writer,
            new MemoryCacheNotify<DistributedTaskCancelation>(),
            cache,
            NullLogger<ASC.Common.Threading.DistributedTaskQueue<T>>.Instance,
            new InMemoryLockProvider(), new()));
        var provider = services.BuildServiceProvider();

        return new DefaultDistributedTaskQueueFactory(provider, provider.GetRequiredService<IOptionsMonitor<DistributedTaskQueueFactoryOptions>>());
    }
}
