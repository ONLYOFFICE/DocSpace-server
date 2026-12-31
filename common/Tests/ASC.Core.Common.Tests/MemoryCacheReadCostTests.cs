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
/// What a read of a kept entry costs in the "memory" cache of a host without Redis, as <c>AddMemoryCache(null)</c>
/// registers it: after the first read of the cache, which asks for the two marks of a clear once, the entry is looked
/// up, and each of its tags. With the distributed cache of the process taken for a level of this cache and no
/// backplane, every such read asked for the two marks as well (the control cases).
/// </summary>
[Trait("Category", "Caching")]
public sealed class MemoryCacheReadCostTests
{
    private static readonly TimeSpan _duration = TimeSpan.FromMinutes(5);

    [Fact]
    public async Task AddMemoryCache_WithoutRedis_TheCacheHasNoDistributedLevel()
    {
        await using var provider = BuildWithoutRedis();

        provider.GetRequiredService<IFusionCacheProvider>().GetMemoryCache().HasDistributedCache.Should().BeFalse();
    }

    [Fact]
    public async Task AddMemoryCache_WithoutRedis_AReadOfAKeptEntryWithoutTags_LooksUpTheEntryAlone()
    {
        // Arrange
        await using var provider = BuildWithoutRedis();
        var cache = provider.GetRequiredService<IFusionCacheProvider>().GetMemoryCache();
        var token = TestContext.Current.CancellationToken;
        await cache.SetAsync("plain", "kept", _duration, token: token);
        await ReadAsync(cache, "plain"); // the first read of a cache asks for the two marks of a clear, once
        var lookups = Lookups.Of(cache);

        // Act
        var value = await ReadAsync(cache, "plain");

        // Assert
        value.Should().Be("kept");
        (await lookups.KeysAsync(expected: 1)).Should().Equal("plain");
    }

    [Fact]
    public async Task AddMemoryCache_WithoutRedis_AReadOfAKeptEntryWithATag_LooksUpTheEntryAndTheTag()
    {
        // Arrange
        await using var provider = BuildWithoutRedis();
        var cache = provider.GetRequiredService<IFusionCacheProvider>().GetMemoryCache();
        var token = TestContext.Current.CancellationToken;
        await cache.SetAsync("tagged", "kept", _duration, [CacheExtention.GetTenantTag(1)], token);
        await ReadAsync(cache, "tagged"); // the first read of a cache asks for the two marks of a clear, once
        var lookups = Lookups.Of(cache);

        // Act
        var value = await ReadAsync(cache, "tagged");

        // Assert
        value.Should().Be("kept");
        var keys = await lookups.KeysAsync(expected: 2);
        keys.Should().HaveCount(2);
        keys.Should().Contain("tagged");
        keys.Should().ContainSingle(key => key.EndsWith(CacheExtention.GetTenantTag(1), StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, 3)]
    [InlineData(true, 4)]
    public async Task Control_WithTheDistributedCacheOfTheProcessForALevel_EveryReadAlsoAsksForTheTwoMarksOfAClear(bool tagged, int expected)
    {
        // Arrange: the cache as it was registered without Redis before, the same options over a MemoryDistributedCache
        using var cache = new FusionCache(ServiceCollectionExtension.CreateMemoryCacheOptions());
        cache.SetupDistributedCache(new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())), new FusionCacheSystemTextJsonSerializer());
        var token = TestContext.Current.CancellationToken;
        await cache.SetAsync("entry", "kept", _duration, tagged ? [CacheExtention.GetTenantTag(1)] : null, token);
        await ReadAsync(cache, "entry");
        var lookups = Lookups.Of(cache);

        // Act
        await ReadAsync(cache, "entry");

        // Assert
        var keys = await lookups.KeysAsync(expected);
        keys.Should().HaveCount(expected);
        keys.Should().Contain("entry");
        keys.Count(key => key != "entry" && !key.EndsWith(CacheExtention.GetTenantTag(1), StringComparison.Ordinal)).Should().Be(2);
    }

    [Fact]
    public async Task AddMemoryCache_WithRedis_TheCacheHasADistributedLevelAndABackplane()
    {
        // Arrange: a connection nothing is asked of here, and the distributed cache AddHybridCache registers before it
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDistributedMemoryCache();
        services.AddMemoryCache(StubProxy<IConnectionMultiplexer>.Create([]));
        await using var provider = services.BuildServiceProvider();

        // Act
        var cache = provider.GetRequiredService<IFusionCacheProvider>().GetMemoryCache();

        // Assert
        cache.HasDistributedCache.Should().BeTrue();
        cache.HasBackplane.Should().BeTrue();
    }

    [Fact]
    public void CreateMemoryCacheOptions_TheMarkOfATag_LastsADayAtTheMemoryLevelAlone_AndFusionCachesHourOtherwise()
    {
        ServiceCollectionExtension.CreateMemoryCacheOptions(memoryLevelOnly: true).TagsDefaultEntryOptions.Duration.Should().Be(TimeSpan.FromHours(24));
        ServiceCollectionExtension.CreateMemoryCacheOptions().TagsDefaultEntryOptions.Duration.Should().Be(TimeSpan.FromHours(1));
    }

    private static async Task<string> ReadAsync(IFusionCache cache, string key)
    {
        return await cache.GetOrSetAsync<string>(key, _ => throw new InvalidOperationException("the entry is kept"), _duration, token: TestContext.Current.CancellationToken);
    }

    private static ServiceProvider BuildWithoutRedis()
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddMemoryCache((IConnectionMultiplexer)null!);

        return services.BuildServiceProvider();
    }

    /// <summary>The keys the cache was asked for, hit or miss, since this was made. FusionCache raises its events on other threads.</summary>
    private sealed class Lookups
    {
        private readonly ConcurrentQueue<string> _keys = new();

        public static Lookups Of(IFusionCache cache)
        {
            var lookups = new Lookups();
            cache.Events.Hit += (_, e) => lookups._keys.Enqueue(e.Key);
            cache.Events.Miss += (_, e) => lookups._keys.Enqueue(e.Key);

            return lookups;
        }

        /// <summary>Waits for the expected number of keys, then a little longer for one more that should not come.</summary>
        public async Task<List<string>> KeysAsync(int expected)
        {
            var deadline = DateTime.UtcNow.AddSeconds(5);

            while (_keys.Count < expected && DateTime.UtcNow < deadline)
            {
                await Task.Delay(20, TestContext.Current.CancellationToken);
            }

            await Task.Delay(300, TestContext.Current.CancellationToken);

            return [.. _keys];
        }
    }
}
