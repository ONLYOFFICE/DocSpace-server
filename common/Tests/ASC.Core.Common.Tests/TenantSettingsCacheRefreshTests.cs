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
    private static readonly TimeSpan _duration = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan _pastThreshold = TimeSpan.FromMilliseconds(3300);
    private static readonly TimeSpan _pastDuration = TimeSpan.FromMilliseconds(6400);

    // a reader that does not wait ends long before this; one that waits is held by the test until it is let go
    private static readonly TimeSpan _atOnce = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _stillWaiting = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _refreshed = TimeSpan.FromSeconds(10);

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
        using var cache = new FusionCache(ServiceCollectionExtension.CreateMemoryCacheOptions());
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

        var deadline = DateTime.UtcNow + _refreshed;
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
        using var cache = new FusionCache(ServiceCollectionExtension.CreateMemoryCacheOptions());
        using var factoryMayEnd = new ManualResetEventSlim(false);

        cache.GetOrSet<string>("setting", (_, _) => "known", Apply, token: TestContext.Current.CancellationToken);
        await Task.Delay(_pastDuration, TestContext.Current.CancellationToken);

        var read = Task.Run(() => cache.GetOrSet<string>("setting", (_, _) =>
        {
            factoryMayEnd.Wait(TestContext.Current.CancellationToken);

            return "new";
        }, Apply), TestContext.Current.CancellationToken);

        (await Task.WhenAny(read, Task.Delay(_stillWaiting, TestContext.Current.CancellationToken))).Should().NotBeSameAs(read);

        factoryMayEnd.Set();
        (await read).Should().Be("new");
    }

    /// <summary>
    /// The background read of an entry in use fails, as it does while the database does not answer. Its readers keep
    /// the known value while the entry lasts, and none of them gets the failure. Once the entry has run out, a reader
    /// reads by itself: it gets the failure while the read fails, and the value once it succeeds.
    /// </summary>
    [Fact]
    public async Task FusionCache_EagerRefreshThatFails_ReadersKeepTheKnownValueUntilTheEntryRunsOut()
    {
        using var cache = new FusionCache(ServiceCollectionExtension.CreateMemoryCacheOptions());
        var failures = 0;

        string Failing(FusionCacheFactoryExecutionContext<string> context, CancellationToken token)
        {
            Interlocked.Increment(ref failures);

            throw new InvalidOperationException("the database does not answer");
        }

        cache.GetOrSet<string>("setting", (_, _) => "known", Apply, token: TestContext.Current.CancellationToken);
        await Task.Delay(_pastThreshold, TestContext.Current.CancellationToken);

        cache.GetOrSet<string>("setting", Failing, Apply, token: TestContext.Current.CancellationToken).Should().Be("known");

        var deadline = DateTime.UtcNow + _atOnce;
        while (Volatile.Read(ref failures) == 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        failures.Should().BePositive("the reader past the threshold starts the background read");
        cache.GetOrSet<string>("setting", Failing, Apply, token: TestContext.Current.CancellationToken).Should().Be("known", "a failed background read leaves the entry as it was");

        await Task.Delay(_pastDuration - _pastThreshold, TestContext.Current.CancellationToken);

        var read = () => cache.GetOrSet<string>("setting", Failing, Apply, token: TestContext.Current.CancellationToken);
        read.Should().Throw<InvalidOperationException>("no copy is kept of an entry that ran out");
        cache.GetOrSet<string>("setting", (_, _) => "new", Apply, token: TestContext.Current.CancellationToken).Should().Be("new");
    }

    /// <summary>
    /// A setting saved while a read of it runs. The read took the row before the save; the save drops the entry by
    /// its tag (<c>CachedTenantService.SetTenantSettingsAsync</c>), and the read ends after that. A reader that comes
    /// after the save waits for the read that runs. When that read is the refresh of an entry in use, the cache
    /// keeps what it took: the reader gets the value from before the save, and the entry holds it until it is
    /// refreshed again or runs out. When it is the first read of a setting that has no entry, its value is not
    /// kept: the reader reads again and gets the saved value. The save of a setting answers the first case
    /// (<c>CachedTenantService.DropSavedSettingAsync</c>, the tests below).
    /// </summary>
    [Theory]
    [InlineData(true, "read before the save")]
    [InlineData(false, "read after the save")]
    public async Task FusionCache_ARemoveByTagWhileAFactoryRuns_OnlyTheRefreshOfAnEntryInUseKeepsWhatItRead(bool refreshOfAnEntryInUse, string kept)
    {
        const string tag = "settings-tag";
        using var cache = new FusionCache(ServiceCollectionExtension.CreateMemoryCacheOptions());
        using var factoryMayEnd = new ManualResetEventSlim(false);
        using var factoryStarted = new ManualResetEventSlim(false);

        string ReadBeforeTheSave()
        {
            return cache.GetOrSet<string>("setting", (_, _) =>
            {
                factoryStarted.Set();
                factoryMayEnd.Wait(TestContext.Current.CancellationToken);

                return "read before the save";
            }, Apply, [tag]);
        }

        if (refreshOfAnEntryInUse)
        {
            cache.GetOrSet<string>("setting", (_, _) => "known", Apply, [tag], TestContext.Current.CancellationToken);
            await Task.Delay(_pastThreshold, TestContext.Current.CancellationToken);

            ReadBeforeTheSave().Should().Be("known");
        }
        else
        {
            _ = Task.Run(ReadBeforeTheSave, TestContext.Current.CancellationToken);
        }

        factoryStarted.Wait(_atOnce, TestContext.Current.CancellationToken).Should().BeTrue("the read of the setting has begun");

        await cache.RemoveByTagAndNotifyAsync(tag, TestContext.Current.CancellationToken);

        var read = Task.Run(() => cache.GetOrSet<string>("setting", (_, _) => "read after the save", Apply, [tag]), TestContext.Current.CancellationToken);
        (await Task.WhenAny(read, Task.Delay(_stillWaiting, TestContext.Current.CancellationToken))).Should().NotBeSameAs(read, "the reader after the removal waits for the read that runs");
        factoryMayEnd.Set();

        (await read).Should().Be(kept);
        cache.GetOrDefault<string>("setting", token: TestContext.Current.CancellationToken).Should().Be(kept);
    }

    /// <summary>
    /// The same save seen from another process, whose cache gets the removal as a notification: a background read of
    /// that process that took the row before the save and ends after the notification leaves its value in the entry.
    /// <c>CachedTenantService.DropSavedSettingAsync</c> answers the case in the process that saved only, so another
    /// process can answer with the value from before the save until its entry is refreshed again or runs out.
    /// </summary>
    [Fact]
    public async Task FusionCache_ARemoveByTagOfAnotherProcessWhileABackgroundReadRuns_ThatReadLeavesWhatItTook()
    {
        const string tag = "settings-tag";
        var cluster = new ServiceCacheCluster(new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())));
        using var saving = cluster.CreateMemoryCache();
        using var other = cluster.CreateMemoryCache();
        using var factoryMayEnd = new ManualResetEventSlim(false);
        using var factoryStarted = new ManualResetEventSlim(false);

        other.GetOrSet<string>("setting", (_, _) => "known", Apply, [tag], TestContext.Current.CancellationToken);
        await Task.Delay(_pastThreshold, TestContext.Current.CancellationToken);

        other.GetOrSet<string>("setting", (_, _) =>
        {
            factoryStarted.Set();
            factoryMayEnd.Wait(TestContext.Current.CancellationToken);

            return "read before the save";
        }, Apply, [tag], TestContext.Current.CancellationToken).Should().Be("known");
        factoryStarted.Wait(_atOnce, TestContext.Current.CancellationToken).Should().BeTrue("the background read of the setting has begun");

        await saving.RemoveByTagAndNotifyAsync(tag, TestContext.Current.CancellationToken);
        other.GetOrDefault<string>("setting", token: TestContext.Current.CancellationToken).Should().BeNull("the notification of the removal has reached the other process");

        factoryMayEnd.Set();

        var deadline = DateTime.UtcNow + _refreshed;
        string? value;
        do
        {
            value = other.GetOrDefault<string>("setting", token: TestContext.Current.CancellationToken);
            if (value == null)
            {
                await Task.Delay(20, TestContext.Current.CancellationToken);
            }
        } while (value == null && DateTime.UtcNow < deadline);

        value.Should().Be("read before the save");
    }

    /// <summary>
    /// The save of a setting against the case above: a background read that took the row before the save and ends
    /// after the removal does not leave its value in the cache of the process that saved.
    /// </summary>
    [Fact]
    public async Task DropSavedSetting_ABackgroundReadFromBeforeTheSaveEndsAfterIt_TheNextReaderReadsTheSavedValue()
    {
        const string tag = "settings-tag";
        byte[] before = [1];
        byte[] saved = [2];
        using var cache = new FusionCache(ServiceCollectionExtension.CreateMemoryCacheOptions());
        using var factoryMayEnd = new ManualResetEventSlim(false);
        using var factoryStarted = new ManualResetEventSlim(false);

        cache.GetOrSet<byte[]>("setting", (_, _) => before, Apply, [tag], TestContext.Current.CancellationToken);
        await Task.Delay(_pastThreshold, TestContext.Current.CancellationToken);

        // the reader that starts the background read, which takes the row as it was before the save
        cache.GetOrSet<byte[]>("setting", (_, _) =>
        {
            factoryStarted.Set();
            factoryMayEnd.Wait(TestContext.Current.CancellationToken);

            return before;
        }, Apply, [tag], TestContext.Current.CancellationToken).Should().Equal(before);
        factoryStarted.Wait(_atOnce, TestContext.Current.CancellationToken).Should().BeTrue("the background read of the setting has begun");

        var readsAfterTheSave = 0;
        var drop = Task.Run(() => CachedTenantService.DropSavedSettingAsync(cache, "setting", tag, () =>
        {
            Interlocked.Increment(ref readsAfterTheSave);

            return Task.FromResult(saved);
        }), TestContext.Current.CancellationToken);
        (await Task.WhenAny(drop, Task.Delay(_stillWaiting, TestContext.Current.CancellationToken))).Should().NotBeSameAs(drop, "the save waits for the background read that runs");

        factoryMayEnd.Set();
        await drop;

        cache.GetOrSet<byte[]>("setting", (_, _) => saved, Apply, [tag], TestContext.Current.CancellationToken).Should().Equal(saved);
        readsAfterTheSave.Should().Be(0, "the save got the value of the background read and dropped it");
    }

    [Fact]
    public async Task DropSavedSetting_NoReadOfTheSettingRuns_TheEntryHoldsTheRowReadAfterTheSave()
    {
        const string tag = "settings-tag";
        byte[] before = [1];
        byte[] saved = [2];
        using var cache = new FusionCache(ServiceCollectionExtension.CreateMemoryCacheOptions());
        cache.GetOrSet<byte[]>("setting", (_, _) => before, Apply, [tag], TestContext.Current.CancellationToken);

        var readsAfterTheSave = 0;
        await CachedTenantService.DropSavedSettingAsync(cache, "setting", tag, () =>
        {
            Interlocked.Increment(ref readsAfterTheSave);

            return Task.FromResult(saved);
        });

        readsAfterTheSave.Should().Be(1);
        cache.GetOrSet<byte[]>("setting", (_, _) => before, Apply, [tag], TestContext.Current.CancellationToken).Should().Equal(saved, "the reader after the save takes the entry the save left");
    }

    [Fact]
    public async Task DropSavedSetting_TheReadAfterTheSaveFails_TheSaveGoesOnAndTheNextReaderReads()
    {
        const string tag = "settings-tag";
        byte[] before = [1];
        byte[] saved = [2];
        using var cache = new FusionCache(ServiceCollectionExtension.CreateMemoryCacheOptions());
        cache.GetOrSet<byte[]>("setting", (_, _) => before, Apply, [tag], TestContext.Current.CancellationToken);

        await CachedTenantService.DropSavedSettingAsync(cache, "setting", tag, () => throw new InvalidOperationException("the database does not answer"));

        cache.GetOrSet<byte[]>("setting", (_, _) => saved, Apply, [tag], TestContext.Current.CancellationToken).Should().Equal(saved);
    }

    private static void Apply(FusionCacheEntryOptions options)
    {
        CachedTenantService.ApplySettingsOptions(options);
        options.SetDuration(_duration);
    }
}
