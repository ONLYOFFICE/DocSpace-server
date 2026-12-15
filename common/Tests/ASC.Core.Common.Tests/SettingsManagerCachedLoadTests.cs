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
/// <c>SettingsManager.LoadAsync</c> reads the settings cache before it builds a default: what that read answers, on
/// the cache <c>AddHybridCache</c> registers without Redis, and what the load does on each answer.
/// </summary>
/// <remarks>
/// The read is a <c>TryGetAsync</c> with the options of the load (<c>SettingsManager.ReadMemoryLevelOnly</c>: the
/// memory of the process alone), next to entries the load writes with a duration and fail-safe on. The load is
/// right to return what the read finds only while the read finds nothing past the entry's duration: the entry is
/// then refreshed from the store by the <c>GetOrSetAsync</c> that follows. An entry another process wrote is not
/// found by that read; the <c>GetOrSetAsync</c> reads it from the distributed level two caches share. The
/// database is a factory that throws, so a load that reaches the store is seen by the factory being asked.
/// </remarks>
[Trait("Category", "Caching")]
public class SettingsManagerCachedLoadTests
{
    private const int TenantId = 1;

    private static readonly Guid _userId = Guid.Empty;
    private static readonly TimeSpan _shortDuration = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _pastShortDuration = TimeSpan.FromSeconds(3);

    private static string Key => ProbeSettings.ID.ToString() + TenantId + _userId;

    [Fact]
    public async Task TryGetAsync_KeyNeverLoaded_HasNoValue()
    {
        await using var provider = CreateServices();
        var cache = provider.GetRequiredService<IFusionCache>();

        (await cache.TryGetAsync<ProbeSettings>(Key, SettingsManager.ReadMemoryLevelOnly, TestContext.Current.CancellationToken)).HasValue.Should().BeFalse();
    }

    [Fact]
    public async Task TryGetAsync_WithinTheDuration_HasTheInstanceTheLoadKeeps()
    {
        await using var provider = CreateServices();
        var cache = provider.GetRequiredService<IFusionCache>();
        var kept = await FillAsync(cache, TimeSpan.FromMinutes(5));

        var read = await cache.TryGetAsync<ProbeSettings>(Key, SettingsManager.ReadMemoryLevelOnly, TestContext.Current.CancellationToken);

        read.HasValue.Should().BeTrue();
        read.Value.Should().BeSameAs(kept);
    }

    [Fact]
    public async Task TryGetAsync_PastTheDuration_HasNoValueAlthoughFailSafeKeepsTheEntry()
    {
        await using var provider = CreateServices();
        var cache = provider.GetRequiredService<IFusionCache>();
        var kept = await FillAsync(cache, _shortDuration);

        await Task.Delay(_pastShortDuration, TestContext.Current.CancellationToken);
        var read = await cache.TryGetAsync<ProbeSettings>(Key, SettingsManager.ReadMemoryLevelOnly, TestContext.Current.CancellationToken);

        read.HasValue.Should().BeFalse();

        // The entry is still there for fail-safe: a refresh that fails answers with it
        var failSafe = await cache.GetOrSetAsync<ProbeSettings>(Key, (_, _) => throw new InvalidOperationException("the store is down"),
            options => options.SetDuration(_shortDuration).SetFailSafe(true),
            TestContext.Current.CancellationToken);
        failSafe.Should().BeSameAs(kept);
    }

    [Fact]
    public async Task LoadAsync_ValueInTheCache_ReturnsItAndBuildsNoDefault()
    {
        await using var provider = CreateServices();
        var kept = await FillAsync(provider.GetRequiredService<IFusionCache>(), TimeSpan.FromMinutes(5));
        var store = provider.GetRequiredService<StoreThatIsDown>();

        var loaded = await CreateManager(provider).LoadAsync<ProbeSettings>(TenantId, _userId);

        loaded.Should().BeSameAs(kept);
        provider.GetRequiredService<DefaultBuilds>().Count.Should().Be(0);
        store.Asked.Should().Be(0);
    }

    [Fact]
    public async Task LoadAsync_NoValueInTheCache_BuildsTheDefaultAndAsksTheStore()
    {
        await using var provider = CreateServices();
        var store = provider.GetRequiredService<StoreThatIsDown>();

        var load = () => CreateManager(provider).LoadAsync<ProbeSettings>(TenantId, _userId);

        await load.Should().ThrowAsync<InvalidOperationException>();
        store.Asked.Should().Be(1);
        store.DefaultsBuiltWhenAsked.Should().Be(1);
    }

    [Fact]
    public async Task LoadAsync_EntryPastItsDuration_AsksTheStoreAgain()
    {
        await using var provider = CreateServices();
        var kept = await FillAsync(provider.GetRequiredService<IFusionCache>(), _shortDuration);
        var store = provider.GetRequiredService<StoreThatIsDown>();

        await Task.Delay(_pastShortDuration, TestContext.Current.CancellationToken);
        var loaded = await CreateManager(provider).LoadAsync<ProbeSettings>(TenantId, _userId);

        // The store was asked; it is down, so fail-safe answers with the entry kept
        store.Asked.Should().Be(1);
        loaded.Should().BeSameAs(kept);
    }

    [Fact]
    public async Task TryGetAsync_EntryAnotherProcessWrote_IsNotFoundInTheMemoryOfThisProcess()
    {
        var distributed = CreateDistributedLevel();
        await using var writer = CreateServices(distributed);
        await using var reader = CreateServices(distributed);
        var cache = reader.GetRequiredService<IFusionCache>();
        await FillAsync(writer.GetRequiredService<IFusionCache>(), _shortDuration);

        // The reader has no memory copy, and the read of the load does not ask the distributed level for one
        var first = await cache.TryGetAsync<ProbeSettings>(Key, SettingsManager.ReadMemoryLevelOnly, TestContext.Current.CancellationToken);
        var withTheDistributedLevel = await cache.TryGetAsync<ProbeSettings>(Key, token: TestContext.Current.CancellationToken);

        first.HasValue.Should().BeFalse();
        withTheDistributedLevel.HasValue.Should().BeTrue();
        withTheDistributedLevel.Value.Value.Should().Be("stored");
    }

    [Fact]
    public async Task LoadAsync_ValueAnotherProcessCached_ReturnsItWithoutTheStoreAndBuildsADefaultForTheFirstLoadOnly()
    {
        var distributed = CreateDistributedLevel();
        await using var writer = CreateServices(distributed);
        await using var reader = CreateServices(distributed);
        await FillAsync(writer.GetRequiredService<IFusionCache>(), TimeSpan.FromMinutes(5));
        var store = reader.GetRequiredService<StoreThatIsDown>();
        var manager = CreateManager(reader);

        // The first look of a load is at the memory of the process alone, and the reader has no copy there yet: the
        // load builds a default for the read that then finds the entry at the distributed level
        var first = await manager.LoadAsync<ProbeSettings>(TenantId, _userId);
        var buildsOfTheFirstLoad = reader.GetRequiredService<DefaultBuilds>().Count;
        var second = await manager.LoadAsync<ProbeSettings>(TenantId, _userId);

        first.Value.Should().Be("stored");
        second.Value.Should().Be("stored");
        buildsOfTheFirstLoad.Should().Be(1);
        reader.GetRequiredService<DefaultBuilds>().Count.Should().Be(1);
        store.Asked.Should().Be(0);
    }

    [Fact]
    public async Task LoadAsync_ValueAnotherProcessCached_PastItsDuration_AsksTheStoreAgain()
    {
        var distributed = CreateDistributedLevel();
        await using var writer = CreateServices(distributed);
        await using var reader = CreateServices(distributed);
        await FillAsync(writer.GetRequiredService<IFusionCache>(), _shortDuration);
        var store = reader.GetRequiredService<StoreThatIsDown>();
        var manager = CreateManager(reader);

        // The first load makes the reader's memory copy through its GetOrSetAsync, which reads the distributed level
        var within = await manager.LoadAsync<ProbeSettings>(TenantId, _userId);
        var askedWithin = store.Asked;
        await Task.Delay(_pastShortDuration, TestContext.Current.CancellationToken);
        var past = await manager.LoadAsync<ProbeSettings>(TenantId, _userId);

        within.Value.Should().Be("stored");
        askedWithin.Should().Be(0);

        // The copy did not outlive the duration the writer gave the entry: the store was asked; it is down, so
        // fail-safe answers with the entry kept
        store.Asked.Should().Be(1);
        past.Value.Should().Be("stored");
    }

    /// <summary>Writes the entry as the load writes it: under the load's key, with a duration and fail-safe on.</summary>
    private static async Task<ProbeSettings> FillAsync(IFusionCache cache, TimeSpan duration)
    {
        var settings = new ProbeSettings(new DefaultBuilds()) { Value = "stored" };

        await cache.SetAsync(Key, settings, options => options.SetDuration(duration).SetFailSafe(true), TestContext.Current.CancellationToken);

        return settings;
    }

    private static SettingsManager CreateManager(ServiceProvider provider)
    {
        return new SettingsManager(provider, NullLogger<SettingsManager>.Instance, null!, null!,
            provider.GetRequiredService<StoreThatIsDown>(), provider.GetRequiredService<IFusionCache>());
    }

    /// <summary>The default cache as <c>AddHybridCache</c> registers it without Redis.</summary>
    /// <param name="distributed">
    /// The distributed level two processes share; each call is then one process with a memory level of its own.
    /// Registered first, so that <c>AddHybridCache</c> keeps it instead of adding its own.
    /// </param>
    private static ServiceProvider CreateServices(IDistributedCache? distributed = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();

        if (distributed != null)
        {
            services.AddSingleton(distributed);
        }

        services.AddHybridCache((IConnectionMultiplexer)null!);
        services.AddSingleton<DefaultBuilds>();
        services.AddSingleton<StoreThatIsDown>();

        return services.BuildServiceProvider();
    }

    private static SharedDistributedLevel CreateDistributedLevel()
    {
        return new SharedDistributedLevel();
    }

    /// <summary>
    /// A distributed level two caches share, as a Redis is. A type of its own: <c>AddHybridCache</c> gives the cache no
    /// level for a plain <see cref="MemoryDistributedCache"/>, which only the process that holds it can read.
    /// </summary>
    private sealed class SharedDistributedLevel : IDistributedCache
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

    /// <summary>Counts the defaults <c>SettingsManager.GetDefault</c> builds.</summary>
    private sealed class DefaultBuilds
    {
        public int Count { get; set; }
    }

    /// <summary>
    /// A settings type with a dependency, as <c>SettingsManager.GetDefault</c> resolves it. The distributed level of
    /// the cache keeps a serialized copy of an entry, which is what another process reads (the tests with two caches
    /// over one distributed level), so the type has the constructor without parameters the serializer needs.
    /// </summary>
    private sealed class ProbeSettings : ASC.Core.Common.Settings.ISettings<ProbeSettings>
    {
        private readonly DefaultBuilds? _builds;

        public ProbeSettings()
        {
        }

        [ActivatorUtilitiesConstructor]
        public ProbeSettings(DefaultBuilds builds)
        {
            _builds = builds;
        }

        public static Guid ID => new("{5F3B7C0E-2A64-4D1B-9C8E-7A1D0B6E4F21}");

        public string? Value { get; set; }
        public DateTime LastModified { get; set; }

        public ProbeSettings GetDefault()
        {
            _builds!.Count++;

            return new ProbeSettings(_builds);
        }
    }

    /// <summary>A database that cannot be reached, which remembers how many defaults were built when it was asked.</summary>
    private sealed class StoreThatIsDown(DefaultBuilds builds) : IDbContextFactory<WebstudioDbContext>
    {
        public int Asked { get; private set; }
        public int DefaultsBuiltWhenAsked { get; private set; }

        public WebstudioDbContext CreateDbContext()
        {
            Asked++;
            DefaultsBuiltWhenAsked = builds.Count;

            throw new InvalidOperationException("the store is down");
        }
    }
}
