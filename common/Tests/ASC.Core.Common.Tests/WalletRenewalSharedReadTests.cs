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
/// The read of what the wallet renewal shares between instances (<see cref="WalletRenewalRules.SharedReadOptions"/>)
/// against the real FusionCache as <c>AddHybridCache</c> registers it: with a distributed level two caches share, and
/// without one.
/// </summary>
public sealed class WalletRenewalSharedReadTests
{
    private const string Key = "renewal-window";

    [Fact]
    public async Task SharedRead_CacheWithoutADistributedLevel_ReturnsWhatTheProcessWrote()
    {
        await using var provider = Build();
        var cache = provider.GetRequiredService<IFusionCache>();
        await cache.SetAsync(Key, "moved", TimeSpan.FromMinutes(5), token: TestContext.Current.CancellationToken);

        var read = await cache.GetOrDefaultAsync<string>(Key, null, WalletRenewalRules.SharedReadOptions(cache.HasDistributedCache), TestContext.Current.CancellationToken);

        cache.HasDistributedCache.Should().BeFalse();
        read.Should().Be("moved");
    }

    [Fact]
    public async Task ReadPastTheMemory_CacheWithoutADistributedLevel_FindsNothing()
    {
        await using var provider = Build();
        var cache = provider.GetRequiredService<IFusionCache>();
        await cache.SetAsync(Key, "moved", TimeSpan.FromMinutes(5), token: TestContext.Current.CancellationToken);

        var read = await cache.GetOrDefaultAsync<string>(Key, null, WalletRenewalRules.SharedReadOptions(true), TestContext.Current.CancellationToken);

        read.Should().BeNull();
    }

    [Fact]
    public async Task SharedRead_CacheWithADistributedLevel_ReturnsWhatAnotherProcessWroteNotTheOlderMemoryCopy()
    {
        var level = new SharedLevel();
        await using var writerProvider = Build(level);
        await using var readerProvider = Build(level);
        var writer = writerProvider.GetRequiredService<IFusionCache>();
        var reader = readerProvider.GetRequiredService<IFusionCache>();
        await writer.SetAsync(Key, "first", TimeSpan.FromMinutes(5), token: TestContext.Current.CancellationToken);
        var memoryCopy = await reader.GetOrDefaultAsync<string>(Key, token: TestContext.Current.CancellationToken);
        await writer.SetAsync(Key, "second", TimeSpan.FromMinutes(5), token: TestContext.Current.CancellationToken);

        var plain = await reader.GetOrDefaultAsync<string>(Key, token: TestContext.Current.CancellationToken);
        var shared = await reader.GetOrDefaultAsync<string>(Key, null, WalletRenewalRules.SharedReadOptions(reader.HasDistributedCache), TestContext.Current.CancellationToken);

        reader.HasDistributedCache.Should().BeTrue();
        memoryCopy.Should().Be("first");
        plain.Should().Be("first");
        shared.Should().Be("second");
    }

    private static ServiceProvider Build(IDistributedCache? distributed = null)
    {
        var services = new ServiceCollection();

        services.AddLogging();

        if (distributed != null)
        {
            services.AddSingleton(distributed);
        }

        services.AddHybridCache(null);

        return services.BuildServiceProvider();
    }

    /// <summary>A distributed level two caches share, as a Redis is; no backplane tells one cache of the other's write.</summary>
    private sealed class SharedLevel : IDistributedCache
    {
        private readonly MemoryDistributedCache _inner = new(Options.Create(new MemoryDistributedCacheOptions()));

        public byte[]? Get(string key)
        {
            return _inner.Get(key);
        }

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default)
        {
            return _inner.GetAsync(key, token);
        }

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
        {
            _inner.Set(key, value, options);
        }

        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
        {
            return _inner.SetAsync(key, value, options, token);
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
    }
}
