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
/// The cached settings of a portal (<c>CachedTenantService.ApplySettingsOptions</c>) are read again in the background
/// while they are in use. The first two tests are the behaviour of FusionCache that rests on: a synchronous reader of
/// an entry past its eager refresh threshold gets the known value at once while the factory runs elsewhere, and a
/// reader of an entry that ran out waits for the factory.
/// </summary>
public sealed class TenantSettingsCacheRefreshTests
{
    private static readonly TimeSpan _duration = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan _pastThreshold = TimeSpan.FromMilliseconds(2400);
    private static readonly TimeSpan _pastDuration = TimeSpan.FromMilliseconds(4400);
    private static readonly TimeSpan _atOnce = TimeSpan.FromSeconds(1);

    [Fact]
    public void ApplySettingsOptions_KeepsASettingTwoMinutesAndRefreshesItFromTheMiddleOfThat()
    {
        var options = new FusionCacheEntryOptions();

        CachedTenantService.ApplySettingsOptions(options);

        options.Duration.Should().Be(TimeSpan.FromMinutes(2));
        options.EagerRefreshThreshold.Should().Be(0.5f);
    }

    [Fact]
    public async Task FusionCache_EagerRefresh_SynchronousReadersGetTheKnownValueWhileTheFactoryRuns()
    {
        using var cache = new FusionCache(new FusionCacheOptions());
        using var factoryMayEnd = new ManualResetEventSlim(false);
        using var factoryStarted = new ManualResetEventSlim(false);

        cache.GetOrSet<string>("setting", (_, _) => "known", Apply, token: TestContext.Current.CancellationToken);
        await Task.Delay(_pastThreshold, TestContext.Current.CancellationToken);

        // two readers, as two requests would be: neither waits for the read that has begun
        for (var reader = 0; reader < 2; reader++)
        {
            var read = Task.Run(() => cache.GetOrSet<string>("setting", (_, _) =>
            {
                factoryStarted.Set();
                factoryMayEnd.Wait(TestContext.Current.CancellationToken);

                return "new";
            }, Apply), TestContext.Current.CancellationToken);

            (await Task.WhenAny(read, Task.Delay(_atOnce, TestContext.Current.CancellationToken))).Should().BeSameAs(read, "a reader of an entry in use does not wait for its refresh");
            (await read).Should().Be("known");
        }

        factoryStarted.Wait(_atOnce, TestContext.Current.CancellationToken).Should().BeTrue("the first reader past the threshold starts the refresh");
        factoryMayEnd.Set();

        var deadline = DateTime.UtcNow + _atOnce;
        string? value;
        do
        {
            value = cache.GetOrDefault<string>("setting", token: TestContext.Current.CancellationToken);
            if (value != "new")
            {
                await Task.Delay(20, TestContext.Current.CancellationToken);
            }
        } while (value != "new" && DateTime.UtcNow < deadline);

        value.Should().Be("new");
    }

    [Fact]
    public async Task FusionCache_AnEntryThatRanOut_ASynchronousReaderWaitsForTheFactory()
    {
        // what the refresh above keeps the readers of a setting from: without it every reader waits here
        using var cache = new FusionCache(new FusionCacheOptions());
        using var factoryMayEnd = new ManualResetEventSlim(false);

        cache.GetOrSet<string>("setting", (_, _) => "known", Apply, token: TestContext.Current.CancellationToken);
        await Task.Delay(_pastDuration, TestContext.Current.CancellationToken);

        var read = Task.Run(() => cache.GetOrSet<string>("setting", (_, _) =>
        {
            factoryMayEnd.Wait(TestContext.Current.CancellationToken);

            return "new";
        }, Apply), TestContext.Current.CancellationToken);

        (await Task.WhenAny(read, Task.Delay(_atOnce, TestContext.Current.CancellationToken))).Should().NotBeSameAs(read);

        factoryMayEnd.Set();
        (await read).Should().Be("new");
    }

    private static void Apply(FusionCacheEntryOptions options)
    {
        CachedTenantService.ApplySettingsOptions(options);
        options.SetDuration(_duration);
    }
}
