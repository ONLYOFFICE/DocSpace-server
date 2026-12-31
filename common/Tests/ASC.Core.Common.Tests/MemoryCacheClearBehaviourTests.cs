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
/// <c>CacheExtention.ClearAndNotifyAsync</c> on the "memory" cache that
/// <c>ServiceCollectionExtension.AddMemoryCache</c> registers: <c>RestorePortalTask</c> calls it once a restore on a
/// standalone installation has written its data, and rests on every kept entry being read again afterwards, tagged or
/// not, and on the cache keeping what is written after the clear.
/// </summary>
[Trait("Category", "Caching")]
public class MemoryCacheClearBehaviourTests
{
    private static readonly TimeSpan _duration = TimeSpan.FromMinutes(5);

    [Fact]
    public async Task ClearAndNotifyAsync_EntriesKeptBefore_AreReadAgain()
    {
        // Arrange
        await using var provider = CreateServices();
        var cache = provider.GetRequiredService<IFusionCacheProvider>().GetMemoryCache();
        var token = TestContext.Current.CancellationToken;
        await cache.SetAsync("plain", "old", _duration, token: token);
        await cache.SetAsync("tagged", "old", _duration, [CacheExtention.GetTenantTag(1)], token);
        await cache.GetOrSetAsync<string>("filled", _ => Task.FromResult("old"), _duration, token: token);

        // Act
        await cache.ClearAndNotifyAsync(token);

        // Assert
        (await cache.TryGetAsync<string>("plain", token: token)).HasValue.Should().BeFalse();
        (await cache.TryGetAsync<string>("tagged", token: token)).HasValue.Should().BeFalse();
        cache.TryGet<string>("plain", token: token).HasValue.Should().BeFalse("the synchronous read sees the clear too");
        (await cache.GetOrSetAsync<string>("filled", _ => Task.FromResult("new"), _duration, token: token)).Should().Be("new");
    }

    [Fact]
    public async Task ClearAndNotifyAsync_EntriesWrittenAfterIt_AreKept()
    {
        // Arrange
        await using var provider = CreateServices();
        var cache = provider.GetRequiredService<IFusionCacheProvider>().GetMemoryCache();
        var token = TestContext.Current.CancellationToken;
        await cache.SetAsync("plain", "old", _duration, token: token);
        await cache.ClearAndNotifyAsync(token);

        // Act
        await cache.SetAsync("plain", "new", _duration, token: token);
        await cache.SetAsync("tagged", "new", _duration, [CacheExtention.GetTenantTag(1)], token);

        // Assert
        (await cache.TryGetAsync<string>("plain", token: token)).GetValueOrDefault().Should().Be("new");
        (await cache.TryGetAsync<string>("tagged", token: token)).GetValueOrDefault().Should().Be("new");
        (await cache.GetOrSetAsync<string>("plain", _ => throw new InvalidOperationException("read"), _duration, token: token)).Should().Be("new");
    }

    [Fact]
    public async Task ClearAndNotifyAsync_WithoutRedis_AFillThatBeganBeforeIt_IsReadAgain()
    {
        // Arrange: a read of what a restore replaces begins before the clear and ends after it
        await using var provider = CreateServices();
        var cache = provider.GetRequiredService<IFusionCacheProvider>().GetMemoryCache();
        var token = TestContext.Current.CancellationToken;
        var began = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fill = cache.GetOrSetAsync<string>("tenant", async _ =>
        {
            began.SetResult();
            await release.Task;

            return "old";
        }, _duration, token: token).AsTask();
        await began.Task.WaitAsync(token);

        // Act
        await cache.ClearAndNotifyAsync(token);
        release.SetResult();
        (await fill).Should().Be("old", "the read that was under way gets what it read");

        // Assert
        (await cache.GetOrSetAsync<string>("tenant", _ => Task.FromResult("new"), _duration, token: token)).Should().Be("new");
    }

    [Fact]
    public async Task ClearAndNotifyAsync_ProcessesOverOneRedis_ClearsTheirMemoryCachesAndLeavesTheDefaultOnes()
    {
        // Arrange: two processes, each with its default cache and its "memory" cache, over one Redis. The default
        // cache holds what must outlive a clear of the memory one (tasks of the queues, editing sessions, marks).
        var cluster = new ServiceCacheCluster(new SharedCacheLevel());
        using var defaultOne = cluster.CreateDefaultCache();
        using var defaultTwo = cluster.CreateDefaultCache();
        using var memoryOne = cluster.CreateMemoryCache();
        using var memoryTwo = cluster.CreateMemoryCache();
        var token = TestContext.Current.CancellationToken;
        var tag = CacheExtention.GetTenantTag(1);
        await defaultOne.SetAsync("mark", "kept", _duration, token: token);
        (await defaultTwo.TryGetAsync<string>("mark", token: token)).GetValueOrDefault().Should().Be("kept", "control: the other process reads it");
        await memoryOne.SetAsync("tenant", "old", _duration, token: token);
        await memoryTwo.SetAsync("tenant", "old", _duration, [tag], token);
        await memoryTwo.SetAsync("user", "old", _duration, token: token);

        // Act
        await memoryOne.ClearAndNotifyAsync(token);

        // Assert: the memory caches of both processes are empty
        (await memoryOne.TryGetAsync<string>("tenant", token: token)).HasValue.Should().BeFalse();
        (await memoryTwo.TryGetAsync<string>("tenant", token: token)).HasValue.Should().BeFalse();
        (await memoryTwo.TryGetAsync<string>("user", token: token)).HasValue.Should().BeFalse();

        // the default caches keep their entries: of the running processes and of one started after the clear
        (await defaultOne.TryGetAsync<string>("mark", token: token)).GetValueOrDefault().Should().Be("kept");
        (await defaultTwo.TryGetAsync<string>("mark", token: token)).GetValueOrDefault().Should().Be("kept");
        using var defaultThree = cluster.CreateDefaultCache();
        (await defaultThree.TryGetAsync<string>("mark", token: token)).GetValueOrDefault().Should().Be("kept");

        // what a process writes after the clear is kept, and a removal by tag still reaches it
        await memoryTwo.SetAsync("tenant", "new", _duration, [tag], token);
        (await memoryTwo.TryGetAsync<string>("tenant", token: token)).GetValueOrDefault().Should().Be("new");
        await memoryOne.RemoveByTagAndNotifyAsync(tag, token);
        (await memoryTwo.TryGetAsync<string>("tenant", token: token)).HasValue.Should().BeFalse();
    }

    [Fact]
    public async Task ClearAsync_OfTheMemoryCacheWithNoOptionsOfItsOwn_DropsTheEntriesOfTheDefaultCacheToo()
    {
        // Arrange: why the clear goes through ClearAndNotifyAsync. A bare ClearAsync writes its mark to the
        // distributed level, under the key the default cache reads its own mark from.
        var cluster = new ServiceCacheCluster(new SharedCacheLevel());
        using var defaultOne = cluster.CreateDefaultCache();
        using var memoryOne = cluster.CreateMemoryCache();
        var token = TestContext.Current.CancellationToken;
        await defaultOne.SetAsync("mark", "kept", _duration, token: token);

        // Act
        await memoryOne.ClearAsync(false, token: token);

        // Assert: the default cache takes its entry for cleared, in a running process and in one started afterwards
        (await defaultOne.TryGetAsync<string>("mark", token: token)).HasValue.Should().BeFalse();
        using var defaultTwo = cluster.CreateDefaultCache();
        (await defaultTwo.TryGetAsync<string>("mark", token: token)).HasValue.Should().BeFalse();
    }

    [Fact]
    public async Task ClearAndNotifyAsync_ProcessesWithoutRedis_ClearsTheMemoryCacheOfThisProcessOnly()
    {
        // Arrange: Redis:Enabled=false, nothing joins the caches of two processes
        await using var one = CreateServices();
        await using var other = CreateServices();
        var memoryOne = one.GetRequiredService<IFusionCacheProvider>().GetMemoryCache();
        var memoryOther = other.GetRequiredService<IFusionCacheProvider>().GetMemoryCache();
        var token = TestContext.Current.CancellationToken;
        await memoryOne.SetAsync("tenant", "old", _duration, token: token);
        await memoryOther.SetAsync("tenant", "old", _duration, token: token);

        // Act
        await memoryOne.ClearAndNotifyAsync(token);

        // Assert
        (await memoryOne.TryGetAsync<string>("tenant", token: token)).HasValue.Should().BeFalse();
        (await memoryOther.TryGetAsync<string>("tenant", token: token)).GetValueOrDefault().Should().Be("old");
    }

    [Fact]
    public async Task ClearAndNotifyAsync_OfTheMemoryCacheWithoutRedis_LeavesTheDefaultCacheAlone()
    {
        // Arrange: the default cache holds what must outlive a clear of the memory one (editing sessions, marks)
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHybridCache(null);
        services.AddMemoryCache((IConnectionMultiplexer)null!);
        await using var provider = services.BuildServiceProvider();
        var token = TestContext.Current.CancellationToken;
        var memory = provider.GetRequiredService<IFusionCacheProvider>().GetMemoryCache();
        var hybrid = provider.GetRequiredService<IFusionCache>();
        await hybrid.SetAsync("mark", "kept", _duration, token: token);
        await memory.SetAsync("mark", "dropped", _duration, token: token);

        // Act
        await memory.ClearAndNotifyAsync(token);

        // Assert
        (await memory.TryGetAsync<string>("mark", token: token)).HasValue.Should().BeFalse();
        (await hybrid.TryGetAsync<string>("mark", token: token)).GetValueOrDefault().Should().Be("kept");
    }

    private static ServiceProvider CreateServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMemoryCache((IConnectionMultiplexer)null!);

        return services.BuildServiceProvider();
    }
}
