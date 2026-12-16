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


namespace ASC.Identity.Tests.Security;

public class WarningMarksTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The caches of the host, without Redis.</summary>
    internal static IFusionCacheProvider Caches()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDistributedMemoryCache();
        services.AddHybridCache(null);
        services.AddMemoryCache(default(StackExchange.Redis.IConnectionMultiplexer)!);

        return services.BuildServiceProvider().GetRequiredService<IFusionCacheProvider>();
    }

    /// <summary>Of concurrent first calls for one key, one writes the warning: the cache runs one factory per key at a time.</summary>
    [Fact]
    public async Task Warning_TakenAtTheSameMoment_IsTakenOnce_AndAnotherKeyHasItsOwn()
    {
        var caches = Caches();
        var key = WarningMarks.GetWarningCacheKey(7, "test", Guid.NewGuid().ToString());
        using var start = new ManualResetEventSlim();

        var calls = Enumerable.Range(0, 32).Select(_ => Task.Run(() =>
        {
            start.Wait(Ct);

            return caches.TakeWarning(key, WarningMarks.DependencyDown);
        }, Ct)).ToList();
        start.Set();
        var taken = await Task.WhenAll(calls);

        taken.Count(t => t).Should().Be(1);
        caches.TakeWarning(WarningMarks.GetWarningCacheKey(8, "test", key), WarningMarks.DependencyDown).Should().BeTrue();
    }
}
