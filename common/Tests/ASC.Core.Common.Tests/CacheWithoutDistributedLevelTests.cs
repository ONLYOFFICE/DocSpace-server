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
/// The entries that live shorter in the memory of a process than in the distributed level, on the default cache of
/// a host without Redis (<c>AddHybridCache(null)</c>), which has the memory level alone: the prices of the payment
/// system (<c>PriceCacheOptions</c>) and the record of a file that is being edited (<c>FileTrackerHelper</c>).
/// The first test is the behaviour of FusionCache both rest on.
/// </summary>
public sealed class CacheWithoutDistributedLevelTests
{
    // The record of a file is kept for twice the memory duration: the read after _pastMemory has 1.4 s of that left.
    private static readonly TimeSpan _memory = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan _pastMemory = TimeSpan.FromMilliseconds(2600);

    [Fact]
    public async Task FusionCache_NoDistributedLevel_AnEntryIsGoneAfterItsMemoryDurationWhateverItsDuration()
    {
        await using var provider = BuildWithoutRedis();
        var cache = provider.GetRequiredService<IFusionCache>();

        await cache.SetAsync("price", "10", options => options.SetDuration(TimeSpan.FromHours(1)).SetMemoryCacheDuration(_memory), token: TestContext.Current.CancellationToken);
        await Task.Delay(_pastMemory, TestContext.Current.CancellationToken);

        (await cache.GetOrDefaultAsync<string>("price", token: TestContext.Current.CancellationToken)).Should().BeNull();
    }

    [Fact]
    public async Task PriceCacheOptions_NoDistributedLevel_ThePriceOutlivesTheMemoryDuration()
    {
        await using var provider = BuildWithoutRedis();
        var cache = provider.GetRequiredService<IFusionCache>();

        await cache.SetAsync("price", "10", options => PriceCacheOptions.Apply(options, cache.HasDistributedCache, TimeSpan.FromHours(1), _memory), token: TestContext.Current.CancellationToken);
        await Task.Delay(_pastMemory, TestContext.Current.CancellationToken);

        (await cache.GetOrDefaultAsync<string>("price", token: TestContext.Current.CancellationToken)).Should().Be("10");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PriceCacheOptions_SetsTheMemoryDurationOnlyWithADistributedLevel(bool hasDistributedLevel)
    {
        var options = new FusionCacheEntryOptions();

        PriceCacheOptions.Apply(options, hasDistributedLevel, TimeSpan.FromHours(1), TimeSpan.FromMinutes(5));

        options.Duration.Should().Be(TimeSpan.FromHours(1));
        options.MemoryCacheDuration.Should().Be(hasDistributedLevel ? TimeSpan.FromMinutes(5) : null);
    }

    [Fact]
    public async Task FileTracker_NoDistributedLevel_AFileStaysEditedAfterTheMemoryDurationOfItsRecord()
    {
        // The record leaves the memory after the timeout and is written again once the document server has answered
        // for it. Until that answer the readers found it on the distributed level; a host without one must not take
        // the file for a free one in between.
        await using var provider = BuildWithoutRedis();
        var tracker = CreateTracker(provider);
        var tab = Guid.NewGuid();
        await tracker.ProlongEditingAsync(7, tab, tab, new Tenant(1, "portal"), "http://localhost", "key");

        await Task.Delay(_pastMemory, TestContext.Current.CancellationToken);

        (await tracker.IsEditingAsync(7, setTracker: false)).Should().BeTrue();
    }

    [Fact]
    public async Task FileTracker_NoDistributedLevel_TheRecordEndsAfterTwiceTheTimeoutAsOnTheDistributedLevel()
    {
        await using var provider = BuildWithoutRedis();
        var tracker = CreateTracker(provider);
        var tab = Guid.NewGuid();
        await tracker.ProlongEditingAsync(7, tab, tab, new Tenant(1, "portal"), "http://localhost", "key");

        await Task.Delay(_memory * 2 + TimeSpan.FromMilliseconds(400), TestContext.Current.CancellationToken);

        (await tracker.IsEditingAsync(7, setTracker: false)).Should().BeFalse();
    }

    [Fact]
    public async Task FileTracker_NoDistributedLevel_ARemovedRecordIsGoneAtOnce()
    {
        await using var provider = BuildWithoutRedis();
        var tracker = CreateTracker(provider);
        var tab = Guid.NewGuid();
        await tracker.ProlongEditingAsync(7, tab, tab, new Tenant(1, "portal"), "http://localhost", "key");

        await tracker.RemoveAsync(7);

        (await tracker.IsEditingAsync(7, setTracker: false)).Should().BeFalse();
    }

    private static ASC.Web.Files.Utils.FileTrackerHelper CreateTracker(ServiceProvider provider)
    {
        // not subscribed to the evictions of the cache: the test is about what a reader finds before that handler has
        // its answer from the document server
        return new ASC.Web.Files.Utils.FileTrackerHelper(
            provider.GetRequiredService<IFusionCache>(),
            provider,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ASC.Web.Files.Utils.FileTrackerHelper>.Instance)
        {
            CacheTimeout = _memory
        };
    }

    private static ServiceProvider BuildWithoutRedis()
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddHybridCache(null);

        return services.BuildServiceProvider();
    }
}
