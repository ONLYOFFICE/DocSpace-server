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
/// A removal by tag in the "memory" cache of a host without Redis, where the mark of the removal is kept in the
/// memory of the process alone: entries of the tag written before it are read again, entries of other tags and
/// entries written after it are kept, and the removal holds past the duration of its mark while the fail-safe of
/// FusionCache's options for tags keeps the mark as a stale value (asserted for a mark of 200 ms, 0.6 s and 1.2 s
/// after the removal; without the fail-safe the entries are answered again, the control case).
/// </summary>
[Trait("Category", "Caching")]
public sealed class MemoryCacheTagRemovalBehaviourTests
{
    private static readonly TimeSpan _duration = TimeSpan.FromMinutes(5);

    [Fact]
    public async Task RemoveByTagAndNotifyAsync_WithoutRedis_TheEntriesOfTheTagAreReadAgain_TheOthersAreKept()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMemoryCache((IConnectionMultiplexer)null!);
        await using var provider = services.BuildServiceProvider();
        var cache = provider.GetRequiredService<IFusionCacheProvider>().GetMemoryCache();
        var token = TestContext.Current.CancellationToken;
        var tag = CacheExtention.GetTenantTag(1);
        await cache.SetAsync("tagged", "old", _duration, [tag], token);
        await cache.SetAsync("other", "kept", _duration, [CacheExtention.GetTenantTag(2)], token);
        await cache.SetAsync("plain", "kept", _duration, token: token);

        // Act
        await cache.RemoveByTagAndNotifyAsync(tag, token);

        // Assert
        (await cache.TryGetAsync<string>("tagged", token: token)).HasValue.Should().BeFalse();
        (await cache.TryGetAsync<string>("other", token: token)).GetValueOrDefault().Should().Be("kept");
        (await cache.TryGetAsync<string>("plain", token: token)).GetValueOrDefault().Should().Be("kept");

        await cache.SetAsync("tagged", "new", _duration, [tag], token);
        (await cache.TryGetAsync<string>("tagged", token: token)).GetValueOrDefault().Should().Be("new");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RemoveByTagAndNotifyAsync_WithoutRedis_HoldsAfterTheDurationOfItsMark(bool failSafe)
    {
        // Arrange: the options AddMemoryCache registers without Redis over the memory level alone, with the mark of a
        // removal by tag lasting 200 ms instead of a day. Past its duration the mark is answered as a stale value,
        // which the fail-safe of FusionCache's options for tags keeps; the case without the fail-safe is the control
        // that this test sees a mark end.
        var options = ServiceCollectionExtension.CreateMemoryCacheOptions(memoryLevelOnly: true);
        options.TagsDefaultEntryOptions.Duration = TimeSpan.FromMilliseconds(200);
        options.TagsDefaultEntryOptions.IsFailSafeEnabled.Should().BeTrue("the options of FusionCache for tags keep a stale mark");
        options.TagsDefaultEntryOptions.IsFailSafeEnabled = failSafe;
        using var cache = new FusionCache(options);
        var token = TestContext.Current.CancellationToken;
        var tag = CacheExtention.GetTenantTag(1);
        await cache.SetAsync("first", "old", _duration, [tag], token);
        await cache.SetAsync("second", "old", _duration, [tag], token);
        await cache.RemoveByTagAndNotifyAsync(tag, token);

        // Act: the mark is past its duration when the first entry is read, and past it once more, after that read
        // has renewed it, when the second one is
        await Task.Delay(TimeSpan.FromMilliseconds(600), token);
        var first = await cache.TryGetAsync<string>("first", token: token);
        await Task.Delay(TimeSpan.FromMilliseconds(600), token);
        var second = await cache.TryGetAsync<string>("second", token: token);

        // Assert
        first.HasValue.Should().Be(!failSafe);
        second.HasValue.Should().Be(!failSafe);
    }
}
