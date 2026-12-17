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
/// <c>ServiceCollectionExtension.AddMemoryCache</c> registers: <c>RestoreProgressItem</c> calls it after a dump
/// replaced the database, and rests on every kept entry being read again afterwards, tagged or not, and on the cache
/// keeping what is written after the clear.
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
    public async Task ClearAndNotifyAsync_OfTheMemoryCache_LeavesTheDefaultCacheAlone()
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
