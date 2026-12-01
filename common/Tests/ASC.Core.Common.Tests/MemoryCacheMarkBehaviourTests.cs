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
/// How a mark in the <c>"memory"</c> FusionCache behaves with that cache's entry options
/// (<c>ServiceCollectionExtension.AddMemoryCache</c>): the throttled log of a web plugin whose settings cannot be
/// decrypted (<c>WebPluginManager.GetWebPluginsAsync</c>) logs while <c>TryGetAsync</c> finds no mark and then sets
/// one for an hour. It rests on a missing mark having no value, a set mark having one, and the mark ending with its
/// duration.
/// </summary>
[Trait("Category", "Caching")]
public class MemoryCacheMarkBehaviourTests
{
    private static FusionCache CreateMemoryCache()
    {
        return new FusionCache(new FusionCacheOptions
        {
            CacheName = "memory",
            DefaultEntryOptions = new FusionCacheEntryOptions
            {
                Duration = TimeSpan.MaxValue,
                SkipDistributedCacheRead = true,
                SkipDistributedCacheWrite = true,
                SkipBackplaneNotifications = true
            }
        });
    }

    [Fact]
    public async Task TryGetAsync_NoMark_HasNoValue()
    {
        using var cache = CreateMemoryCache();

        (await cache.TryGetAsync<bool>("mark", token: TestContext.Current.CancellationToken)).HasValue.Should().BeFalse();
    }

    [Fact]
    public async Task TryGetAsync_MarkSetWithADuration_HasAValueUntilTheDurationEnds()
    {
        using var cache = CreateMemoryCache();

        await cache.SetAsync("mark", true, TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken);
        (await cache.TryGetAsync<bool>("mark", token: TestContext.Current.CancellationToken)).HasValue.Should().BeTrue();

        await Task.Delay(TimeSpan.FromMilliseconds(600), TestContext.Current.CancellationToken);
        (await cache.TryGetAsync<bool>("mark", token: TestContext.Current.CancellationToken)).HasValue.Should().BeFalse();
    }
}
