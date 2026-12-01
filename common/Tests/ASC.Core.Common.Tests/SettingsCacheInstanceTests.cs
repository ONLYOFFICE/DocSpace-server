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
/// What a caller of <c>SettingsManager.LoadAsync</c> gets from the settings cache: the instance the cache keeps, not a
/// copy. A change made to that instance is what every later load in the process reads, until the entry is removed,
/// so a change the store refuses must never be made to it (<c>FilesSettingsHelper.SetDeepLinkHandlingModeAsync</c>).
/// </summary>
/// <remarks>
/// A real FusionCache built as <c>AddHybridCache</c> builds the default cache (no <c>EnableAutoClone</c>), over a
/// distributed cache in memory with the System.Text.Json serializer, and the entry options of
/// <c>SettingsManager.LoadAsync</c>: a duration of 5 minutes and fail-safe on. A second FusionCache over the same
/// distributed cache plays another process. The factory reads a "stored" row and counts the reads.
/// </remarks>
public sealed class SettingsCacheInstanceTests : IDisposable
{
    private const string Key = "files-settings-of-a-user";

    private readonly MemoryDistributedCache _distributedCache = new(Options.Create(new MemoryDistributedCacheOptions()));
    private readonly List<FusionCache> _caches = [];
    private DeepLinkHandlingMode? _stored = DeepLinkHandlingMode.Web;
    private int _reads;

    public void Dispose()
    {
        foreach (var cache in _caches)
        {
            cache.Dispose();
        }
    }

    [Fact]
    public async Task Load_Twice_HandsOutTheSameInstance()
    {
        var cache = CreateProcessCache();

        var first = await LoadAsync(cache);
        var second = await LoadAsync(cache);

        second.Should().BeSameAs(first);
        _reads.Should().Be(1);
    }

    [Fact]
    public async Task Load_AfterTheInstanceWasChanged_ReadsTheChangeAlthoughNothingWasStored()
    {
        var cache = CreateProcessCache();

        (await LoadAsync(cache)).DeepLinkHandlingModeSetting = DeepLinkHandlingMode.App;

        (await LoadAsync(cache)).DeepLinkHandlingModeSetting.Should().Be(DeepLinkHandlingMode.App);
        _stored.Should().Be(DeepLinkHandlingMode.Web);
    }

    [Fact]
    public async Task Load_InAnotherProcess_DoesNotReadAChangeMadeToThisProcessInstance()
    {
        // The distributed level keeps the serialized row the first load wrote, not the instance
        var cache = CreateProcessCache();
        (await LoadAsync(cache)).DeepLinkHandlingModeSetting = DeepLinkHandlingMode.App;

        (await LoadAsync(CreateProcessCache())).DeepLinkHandlingModeSetting.Should().Be(DeepLinkHandlingMode.Web);
    }

    [Fact]
    public async Task Load_AfterRemove_ReadsTheStoreAgain()
    {
        // A successful save removes the key: the next load takes what was stored, not the instance held before
        var cache = CreateProcessCache();
        var before = await LoadAsync(cache);
        _stored = DeepLinkHandlingMode.App;

        await cache.RemoveAsync(Key, token: TestContext.Current.CancellationToken);
        var after = await LoadAsync(cache);

        after.Should().NotBeSameAs(before);
        after.DeepLinkHandlingModeSetting.Should().Be(DeepLinkHandlingMode.App);
        _reads.Should().Be(2);
    }

    private async Task<FilesSettings> LoadAsync(FusionCache cache)
    {
        return await cache.GetOrSetAsync<FilesSettings>(Key, (_, _) =>
        {
            _reads++;

            return Task.FromResult(new FilesSettings { DeepLinkHandlingModeSetting = _stored });
        },
        options => options.SetDuration(TimeSpan.FromMinutes(5)).SetFailSafe(true),
        TestContext.Current.CancellationToken);
    }

    private FusionCache CreateProcessCache()
    {
        var cache = new FusionCache(new FusionCacheOptions
        {
            DistributedCacheKeyModifierMode = CacheKeyModifierMode.None,
            DefaultEntryOptions = new FusionCacheEntryOptions
            {
                Duration = TimeSpan.MaxValue,
                LockTimeout = TimeSpan.FromSeconds(5),
                FactoryHardTimeout = TimeSpan.FromSeconds(5)
            }
        });
        cache.SetupDistributedCache(_distributedCache, new FusionCacheSystemTextJsonSerializer());
        _caches.Add(cache);

        return cache;
    }
}
