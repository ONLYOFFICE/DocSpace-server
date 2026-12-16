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
/// The default cache of a host without Redis, as <c>AddHybridCache(null)</c> registers it: the memory level alone.
/// </summary>
public sealed class HybridCacheRegistrationTests
{
    [Fact]
    public async Task AddHybridCache_WithoutRedis_TheCacheHasNoDistributedLevel()
    {
        await using var provider = BuildWithoutRedis();

        provider.GetRequiredService<IFusionCache>().HasDistributedCache.Should().BeFalse();
    }

    [Fact]
    public async Task AddHybridCache_WithoutRedis_AValueIsKeptAsItIsAndNothingIsWrittenToTheDistributedCache()
    {
        await using var provider = BuildWithoutRedis();
        var cache = provider.GetRequiredService<IFusionCache>();
        var value = new List<string> { "a", "b" };

        await cache.SetAsync("keys", value, TimeSpan.FromMinutes(5), token: TestContext.Current.CancellationToken);

        (await cache.GetOrDefaultAsync<List<string>>("keys", token: TestContext.Current.CancellationToken)).Should().BeSameAs(value);
        (await provider.GetRequiredService<IDistributedCache>().GetAsync("keys", TestContext.Current.CancellationToken)).Should().BeNull();
    }

    [Fact]
    public async Task AddHybridCache_WithoutRedis_TheDistributedCacheOfTheHostIsStillRegistered()
    {
        await using var provider = BuildWithoutRedis();
        var distributedCache = provider.GetRequiredService<IDistributedCache>();

        await distributedCache.SetStringAsync("token", "value", TestContext.Current.CancellationToken);

        (await distributedCache.GetStringAsync("token", TestContext.Current.CancellationToken)).Should().Be("value");
    }

    private static ServiceProvider BuildWithoutRedis()
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddHybridCache(null);

        return services.BuildServiceProvider();
    }
}
