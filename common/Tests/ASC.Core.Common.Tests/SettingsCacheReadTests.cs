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
/// How FusionCache answers the two reads of SettingsManager.LoadAsync: a first look with
/// <see cref="SettingsManager.ReadMemoryLevelOnly"/> and then GetOrSet. The real library, a memory level per
/// process and one distributed level shared by both.
/// </summary>
public sealed class SettingsCacheReadTests : IDisposable
{
    private const string Key = "settings-key";

    private readonly CountingDistributedCache _distributedCache = new();
    private readonly FusionCache _reader;
    private readonly FusionCache _writer;

    public SettingsCacheReadTests()
    {
        _reader = CreateCache();
        _writer = CreateCache();
    }

    public void Dispose()
    {
        _reader.Dispose();
        _writer.Dispose();
    }

    [Fact]
    public async Task FirstLook_EntryOnlyAtTheDistributedLevel_DoesNotReadThatLevelAndFindsNothing()
    {
        await _writer.SetAsync(Key, "stored", TimeSpan.FromMinutes(5), token: TestContext.Current.CancellationToken);
        await WarmReaderAsync();

        var cached = await _reader.TryGetAsync<string>(Key, SettingsManager.ReadMemoryLevelOnly, TestContext.Current.CancellationToken);

        cached.HasValue.Should().BeFalse();
        _distributedCache.Reads.Should().Be(0);
    }

    [Fact]
    public async Task GetOrSetAfterTheFirstLook_EntryOnlyAtTheDistributedLevel_ReadsItOnceAndRunsNoFactory()
    {
        await _writer.SetAsync(Key, "stored", TimeSpan.FromMinutes(5), token: TestContext.Current.CancellationToken);
        await WarmReaderAsync();
        var factoryCalls = 0;

        await _reader.TryGetAsync<string>(Key, SettingsManager.ReadMemoryLevelOnly, TestContext.Current.CancellationToken);
        var value = await _reader.GetOrSetAsync<string>(Key, (_, _) =>
        {
            factoryCalls++;
            return Task.FromResult("from the factory");
        }, opt => opt.SetDuration(TimeSpan.FromMinutes(5)).SetFailSafe(true), TestContext.Current.CancellationToken);

        value.Should().Be("stored");
        factoryCalls.Should().Be(0);
        _distributedCache.Reads.Should().Be(1);
    }

    [Fact]
    public async Task FirstLook_EntryInTheMemoryOfTheProcess_IsFoundWithoutTheDistributedLevel()
    {
        await _reader.SetAsync(Key, "stored", TimeSpan.FromMinutes(5), token: TestContext.Current.CancellationToken);
        await WarmReaderAsync();

        var cached = await _reader.TryGetAsync<string>(Key, SettingsManager.ReadMemoryLevelOnly, TestContext.Current.CancellationToken);

        cached.HasValue.Should().BeTrue();
        cached.Value.Should().Be("stored");
        _distributedCache.Reads.Should().Be(0);
    }

    /// <summary>
    /// The time between a save in another process and the arrival of its removal in this one: the memory of this
    /// process still holds the entry. The look without options, which LoadAsync made before, and the first look answer
    /// the same held value; neither asks the distributed level, where the entry is already gone.
    /// </summary>
    [Fact]
    public async Task EntryHeldInMemory_RemovedByAnotherProcessThatHasNotToldThisOne_IsAnsweredAlikeWithAndWithoutTheDistributedRead()
    {
        await _reader.SetAsync(Key, "held", TimeSpan.FromMinutes(5), token: TestContext.Current.CancellationToken);
        await WarmReaderAsync();
        await _writer.RemoveAsync(Key, token: TestContext.Current.CancellationToken);

        var plain = await _reader.TryGetAsync<string>(Key, token: TestContext.Current.CancellationToken);
        var firstLook = await _reader.TryGetAsync<string>(Key, SettingsManager.ReadMemoryLevelOnly, TestContext.Current.CancellationToken);
        var readsOfTheTwoLooks = _distributedCache.Reads;
        var stored = await _writer.TryGetAsync<string>(Key, token: TestContext.Current.CancellationToken);

        plain.Value.Should().Be("held");
        firstLook.Value.Should().Be("held");
        readsOfTheTwoLooks.Should().Be(0);
        stored.HasValue.Should().BeFalse();
    }

    [Fact]
    public async Task FirstEntryFound_ReadsTheDistributedLevelBeyondItsKey_TheNextOneDoesNot()
    {
        await _reader.SetAsync(Key, "stored", TimeSpan.FromMinutes(5), token: TestContext.Current.CancellationToken);
        await _reader.SetAsync("another-key", "value", TimeSpan.FromMinutes(5), token: TestContext.Current.CancellationToken);
        _distributedCache.Reads = 0;

        await _reader.TryGetAsync<string>(Key, SettingsManager.ReadMemoryLevelOnly, TestContext.Current.CancellationToken);
        var first = _distributedCache.Reads;
        await _reader.TryGetAsync<string>("another-key", SettingsManager.ReadMemoryLevelOnly, TestContext.Current.CancellationToken);

        first.Should().BeGreaterThan(0);
        _distributedCache.Reads.Should().Be(first);
    }

    [Fact]
    public async Task ColdKey_FirstLookAndGetOrSet_ReadTheDistributedLevelOnce()
    {
        await WarmReaderAsync();

        await _reader.TryGetAsync<string>(Key, SettingsManager.ReadMemoryLevelOnly, TestContext.Current.CancellationToken);
        var value = await _reader.GetOrSetAsync<string>(Key, (_, _) => Task.FromResult("from the factory"),
            opt => opt.SetDuration(TimeSpan.FromMinutes(5)).SetFailSafe(true), TestContext.Current.CancellationToken);

        value.Should().Be("from the factory");
        _distributedCache.Reads.Should().Be(1);
    }

    /// <summary>
    /// The first entry a cache finds costs reads of the distributed level that are not of that entry
    /// (<see cref="FirstEntryFound_ReadsTheDistributedLevelBeyondItsKey_TheNextOneDoesNot"/>). Another key takes
    /// them, so that the counts of the other tests are of the key under test alone.
    /// </summary>
    private async Task WarmReaderAsync()
    {
        await _reader.SetAsync("another-key", "value", TimeSpan.FromMinutes(5), token: TestContext.Current.CancellationToken);
        await _reader.TryGetAsync<string>("another-key", token: TestContext.Current.CancellationToken);
        _distributedCache.Reads = 0;
    }

    private FusionCache CreateCache()
    {
        var cache = new FusionCache(new FusionCacheOptions
        {
            DefaultEntryOptions = new FusionCacheEntryOptions
            {
                Duration = TimeSpan.FromMinutes(5),
                AllowBackgroundDistributedCacheOperations = false
            }
        });

        cache.SetupDistributedCache(_distributedCache, new FusionCacheSystemTextJsonSerializer());

        return cache;
    }

    private sealed class CountingDistributedCache : IDistributedCache
    {
        private readonly MemoryDistributedCache _inner = new(Options.Create(new MemoryDistributedCacheOptions()));

        public int Reads { get; set; }

        public byte[]? Get(string key)
        {
            Reads++;
            return _inner.Get(key);
        }

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default)
        {
            Reads++;
            return _inner.GetAsync(key, token);
        }

        public void Refresh(string key)
        {
            _inner.Refresh(key);
        }

        public Task RefreshAsync(string key, CancellationToken token = default)
        {
            return _inner.RefreshAsync(key, token);
        }

        public void Remove(string key)
        {
            _inner.Remove(key);
        }

        public Task RemoveAsync(string key, CancellationToken token = default)
        {
            return _inner.RemoveAsync(key, token);
        }

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
        {
            _inner.Set(key, value, options);
        }

        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
        {
            return _inner.SetAsync(key, value, options, token);
        }
    }
}
