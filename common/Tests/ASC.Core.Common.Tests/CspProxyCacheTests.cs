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
/// What the proxy (<c>buildtools/config/nginx/onlyoffice.conf</c>, the CSP Lua block) reads of the entries
/// <c>CspSettingsHelper</c> writes with <c>InProxyLevel</c>: the cache is the one <c>AddHybridCache</c> registers
/// (its serializer, key mode and default entry options), over a distributed level the test controls.
/// </summary>
/// <remarks>
/// The Lua reads <c>HGET {key} data</c> and takes <c>Value</c> of the JSON in it, and trusts the Redis TTL: it does not
/// look at FusionCache's logical expiry. The Redis server itself is not run: <see cref="RedisCache"/> is driven over a
/// stub multiplexer that answers only the commands it is expected to send, so a change of those commands fails here.
/// </remarks>
public sealed class CspProxyCacheTests : IDisposable
{
    private const string Header = "default-src 'self'; script-src 'self' https://plugin.example.com; frame-src blob:";
    private const string GenerationKey = "csp:portal.example.com:personal";

    private static readonly string _sessionKey = CspSettingsHelper.GetSessionKey("csp:portal.example.com", null, "t1Hz/ab+c=");

    private readonly List<ServiceProvider> _providers = [];

    public void Dispose()
    {
        foreach (var provider in _providers)
        {
            provider.Dispose();
        }
    }

    [Fact]
    public async Task InProxyLevel_Write_KeepsNoCopyInMemory()
    {
        // Arrange
        var (cache, distributed) = CreateCache(new SwitchableDistributedCache());
        await cache.SetAsync(GenerationKey, "g1", ProxyLevel(CspSettingsHelper.PersonalGenerationDuration), TestContext.Current.CancellationToken);

        // Act
        await distributed.RemoveAsync(GenerationKey, TestContext.Current.CancellationToken);
        var read = await cache.TryGetAsync<string>(GenerationKey, ProxyLevel(), TestContext.Current.CancellationToken);

        // Assert
        read.HasValue.Should().BeFalse();
    }

    [Fact]
    public async Task InProxyLevel_Read_GetsWhatAnotherProcessWrote()
    {
        // Arrange
        var distributed = new SwitchableDistributedCache();
        var (cache, _) = CreateCache(distributed);
        var (other, _) = CreateCache(distributed);
        await cache.SetAsync(GenerationKey, "g1", ProxyLevel(CspSettingsHelper.PersonalGenerationDuration), TestContext.Current.CancellationToken);

        // Act
        await other.SetAsync(GenerationKey, "g2", ProxyLevel(CspSettingsHelper.PersonalGenerationDuration), TestContext.Current.CancellationToken);
        var read = await cache.TryGetAsync<string>(GenerationKey, ProxyLevel(), TestContext.Current.CancellationToken);

        // Assert
        read.Value.Should().Be("g2");
    }

    [Fact]
    public async Task InProxyLevel_RedisDown_ReadThrowsInsteadOfAnsweringNoGeneration()
    {
        // Arrange
        var distributed = new SwitchableDistributedCache();
        var (cache, _) = CreateCache(distributed);
        distributed.Down = true;

        // Act
        var read = async () => await cache.TryGetAsync<string>(GenerationKey, ProxyLevel(), TestContext.Current.CancellationToken);

        // Assert
        (await read.Should().ThrowAsync<FusionCacheDistributedCacheException>())
            .WithInnerException<InvalidOperationException>();
    }

    [Fact]
    public async Task InProxyLevel_RedisDown_WriteThrows()
    {
        // Arrange
        var distributed = new SwitchableDistributedCache();
        var (cache, _) = CreateCache(distributed);
        distributed.Down = true;

        // Act
        var write = async () => await cache.SetAsync(_sessionKey, Header, ProxyLevel(CspSettingsHelper.PersonalHeaderDuration), TestContext.Current.CancellationToken);

        // Assert
        await write.Should().ThrowAsync<FusionCacheDistributedCacheException>();
    }

    [Fact]
    public async Task InProxyLevel_SessionHeaderInRedis_IsAHashWhoseDataFieldHoldsTheHeaderAsValue()
    {
        // Arrange
        var redis = new RecordedRedis();
        var (cache, _) = CreateCache(redis.CreateCache());

        // Act
        await cache.SetAsync(_sessionKey, Header, ProxyLevel(CspSettingsHelper.PersonalHeaderDuration), TestContext.Current.CancellationToken);

        // Assert
        redis.HashKey.Should().Be(_sessionKey);
        using var data = JsonDocument.Parse(redis.Data!);
        data.RootElement.GetProperty("Value").GetString().Should().Be(Header);
    }

    [Fact]
    public async Task InProxyLevel_SessionHeaderInRedis_ExpiresAfterItsDurationWithNoFailSafeCopy()
    {
        // Arrange
        var redis = new RecordedRedis();
        var (cache, _) = CreateCache(redis.CreateCache());

        // Act
        await cache.SetAsync(_sessionKey, Header, ProxyLevel(CspSettingsHelper.PersonalHeaderDuration), TestContext.Current.CancellationToken);

        // Assert
        redis.Expiry.Should().BeCloseTo(CspSettingsHelper.PersonalHeaderDuration, TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task InProxyLevel_GenerationInRedis_ExpiresAfterItsDurationWithNoFailSafeCopy()
    {
        // Arrange
        var redis = new RecordedRedis();
        var (cache, _) = CreateCache(redis.CreateCache());

        // Act
        await cache.SetAsync(GenerationKey, Guid.NewGuid().ToString("N"), ProxyLevel(CspSettingsHelper.PersonalGenerationDuration), TestContext.Current.CancellationToken);

        // Assert
        redis.Expiry.Should().BeCloseTo(CspSettingsHelper.PersonalGenerationDuration, TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task RemoveByTag_OnTheMemoryCache_ExpiresTheTaggedWorkspaceListButNotAnUntaggedPersonalList()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMemoryCache((IConnectionMultiplexer?)null);
        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        var cache = provider.GetRequiredService<IFusionCacheProvider>().GetMemoryCache();
        var fills = 0;

        async Task<int> ReadAsync(string key, bool workspace) => await cache.GetOrSetAsync<int>(key, (ctx, _) =>
        {
            if (workspace)
            {
                ctx.Tags = [CacheExtention.GetWebPluginsTag(1)];
            }

            return Task.FromResult(ctx.Modified(++fills));
        }, opt => opt.Duration = TimeSpan.FromHours(1), TestContext.Current.CancellationToken);

        var personalKey = "webplugins1" + Guid.NewGuid();
        var workspaceBefore = await ReadAsync("webplugins1", true);
        var personalBefore = await ReadAsync(personalKey, false);

        // Act
        await cache.RemoveByTagAndNotifyAsync(CacheExtention.GetWebPluginsTag(1), TestContext.Current.CancellationToken);

        // Assert
        (await ReadAsync("webplugins1", true)).Should().NotBe(workspaceBefore);
        (await ReadAsync(personalKey, false)).Should().Be(personalBefore);
    }

    private static Action<FusionCacheEntryOptions> ProxyLevel(TimeSpan? duration = null)
    {
        return options =>
        {
            if (duration.HasValue)
            {
                options.SetDuration(duration.Value);
            }

            CspSettingsHelper.InProxyLevel(options, true);
        };
    }

    /// <summary>The default cache as <c>AddHybridCache</c> registers it without Redis, over the given level.</summary>
    private (IFusionCache Cache, IDistributedCache Distributed) CreateCache(IDistributedCache distributed)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(distributed);
        services.AddHybridCache((IConnectionMultiplexer?)null);
        var provider = services.BuildServiceProvider();
        _providers.Add(provider);

        return (provider.GetRequiredService<IFusionCache>(), provider.GetRequiredService<IDistributedCache>());
    }

    /// <summary>A distributed level in memory that can be made to fail as a Redis that is down.</summary>
    private sealed class SwitchableDistributedCache : IDistributedCache
    {
        private readonly MemoryDistributedCache _inner = new(Options.Create(new MemoryDistributedCacheOptions()));

        public bool Down { get; set; }

        public byte[]? Get(string key) => Up()._inner.Get(key);

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => Up()._inner.GetAsync(key, token);

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => Up()._inner.Set(key, value, options);

        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default) => Up()._inner.SetAsync(key, value, options, token);

        public void Refresh(string key) => Up()._inner.Refresh(key);

        public Task RefreshAsync(string key, CancellationToken token = default) => Up()._inner.RefreshAsync(key, token);

        public void Remove(string key) => Up()._inner.Remove(key);

        public Task RemoveAsync(string key, CancellationToken token = default) => Up()._inner.RemoveAsync(key, token);

        private SwitchableDistributedCache Up() => Down ? throw new InvalidOperationException("The distributed cache is down") : this;
    }

    /// <summary>
    /// <see cref="RedisCache"/> over a multiplexer that answers only the commands a write is expected to send
    /// (HSET of the fields, then EXPIRE) and records them; any other command fails the test.
    /// </summary>
    private sealed class RecordedRedis
    {
        public string? HashKey { get; private set; }

        public byte[]? Data { get; private set; }

        public TimeSpan? Expiry { get; private set; }

        public IDistributedCache CreateCache()
        {
            var database = StubProxy<IDatabase>.Create(new()
            {
                [nameof(IDatabase.HashSetAsync)] = args =>
                {
                    HashKey = ((RedisKey)args![0]!).ToString();
                    Data = ((HashEntry[])args[1]!).Single(entry => entry.Name == "data").Value;

                    return Task.CompletedTask;
                },
                [nameof(IDatabase.KeyExpireAsync)] = args =>
                {
                    Expiry = (TimeSpan?)args![1];

                    return Task.FromResult(true);
                },
                ["get_" + nameof(IDatabase.Multiplexer)] = _ => null
            });

            var connection = StubProxy<IConnectionMultiplexer>.Create(new()
            {
                [nameof(IConnectionMultiplexer.AddLibraryNameSuffix)] = _ => null,
                [nameof(IConnectionMultiplexer.GetDatabase)] = _ => database
            });

            return new RedisCache(Options.Create(new RedisCacheOptions { ConnectionMultiplexerFactory = () => Task.FromResult(connection) }));
        }
    }
}
