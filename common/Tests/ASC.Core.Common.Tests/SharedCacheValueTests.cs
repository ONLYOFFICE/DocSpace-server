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
/// The values <c>CacheExtention.TryGetSharedAsync</c>, <c>SetSharedAsync</c> and <c>RemoveSharedAsync</c> keep in the
/// default FusionCache, on the instance <c>ServiceCollectionExtension.AddHybridCache</c> registers: the attempt
/// counters of <c>TfaManager</c> and <c>SmsKeyStorage</c>, the SMS keys, the used keys of the site
/// (<c>ValidationKeyProvider</c>) and the mark of a file version being restored (<c>EntryManager</c>). They rest on a
/// value written by one process being read by another one as it is now, with no copy in memory in between, and on the
/// same calls working in memory when the cache has no distributed level.
/// </summary>
[Trait("Category", "Caching")]
public class SharedCacheValueTests
{
    private static readonly TimeSpan _duration = TimeSpan.FromMinutes(1);

    [Fact]
    public async Task SetSharedAsync_ValueWrittenByOneProcess_IsReadByAnother()
    {
        // Arrange
        var level = new SharedCacheLevel();
        await using var first = SharedCacheLevel.BuildCache(level);
        await using var second = SharedCacheLevel.BuildCache(level);
        var writer = first.GetRequiredService<IFusionCache>();
        var reader = second.GetRequiredService<IFusionCache>();

        // Act
        await writer.SetSharedAsync("counter", 3, _duration, TestContext.Current.CancellationToken);
        var read = await reader.TryGetSharedAsync<int>("counter", TestContext.Current.CancellationToken);

        // Assert
        writer.HasDistributedCache.Should().BeTrue();
        read.HasValue.Should().BeTrue();
        read.Value.Should().Be(3);
    }

    [Fact]
    public async Task SharedValue_WrittenReadAndRemoved_SendsNoBackplaneMessage()
    {
        // Arrange: two processes over one Redis with its backplane; the reader counts the messages it gets
        var cluster = new ServiceCacheCluster(new SharedCacheLevel());
        using var writer = cluster.CreateDefaultCache();
        using var reader = cluster.CreateDefaultCache();
        var token = TestContext.Current.CancellationToken;
        var received = 0;
        reader.Events.Backplane.MessageReceived += (_, _) => Interlocked.Increment(ref received);
        await writer.SetAsync("plain", 1, _duration, token: token);
        await WaitForAsync(() => Volatile.Read(ref received) == 1, token);
        Volatile.Read(ref received).Should().Be(1, "control: a plain write is told to the other process");

        // Act
        await writer.SetSharedAsync("counter", 3, _duration, token);
        (await writer.TryGetSharedAsync<int>("counter", token)).Value.Should().Be(3);
        await writer.RemoveSharedAsync("counter", token);

        // Assert: the next plain write is the second message, so the three calls in between sent none
        await writer.SetAsync("plain", 2, _duration, token: token);
        await WaitForAsync(() => Volatile.Read(ref received) >= 2, token);
        await Task.Delay(TimeSpan.FromMilliseconds(200), token);
        Volatile.Read(ref received).Should().Be(2);
    }

    // The cache hands a message to its event handlers on another thread: waits until the count is there, 5 seconds at most.
    private static async Task WaitForAsync(Func<bool> condition, CancellationToken token)
    {
        var until = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < until)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), token);
        }
    }

    [Fact]
    public async Task TryGetSharedAsync_AfterAnotherProcessWroteAgain_ReadsTheNewValueNotACopyInMemory()
    {
        // Arrange: no backplane joins the two caches, so a copy in memory would keep the first value
        var level = new SharedCacheLevel();
        await using var first = SharedCacheLevel.BuildCache(level);
        await using var second = SharedCacheLevel.BuildCache(level);
        var one = first.GetRequiredService<IFusionCache>();
        var other = second.GetRequiredService<IFusionCache>();
        await one.SetSharedAsync("counter", 1, _duration, TestContext.Current.CancellationToken);
        (await other.TryGetSharedAsync<int>("counter", TestContext.Current.CancellationToken)).Value.Should().Be(1);

        // Act
        await one.SetSharedAsync("counter", 2, _duration, TestContext.Current.CancellationToken);
        var read = await other.TryGetSharedAsync<int>("counter", TestContext.Current.CancellationToken);

        // Assert
        read.Value.Should().Be(2);
    }

    [Fact]
    public async Task RemoveSharedAsync_ValueRemovedByOneProcess_IsGoneForAnother()
    {
        // Arrange
        var level = new SharedCacheLevel();
        await using var first = SharedCacheLevel.BuildCache(level);
        await using var second = SharedCacheLevel.BuildCache(level);
        var one = first.GetRequiredService<IFusionCache>();
        var other = second.GetRequiredService<IFusionCache>();
        await one.SetSharedAsync("mark", true, _duration, TestContext.Current.CancellationToken);
        (await other.TryGetSharedAsync<bool>("mark", TestContext.Current.CancellationToken)).HasValue.Should().BeTrue();

        // Act
        await other.RemoveSharedAsync("mark", TestContext.Current.CancellationToken);

        // Assert
        (await one.TryGetSharedAsync<bool>("mark", TestContext.Current.CancellationToken)).HasValue.Should().BeFalse();
        (await other.TryGetSharedAsync<bool>("mark", TestContext.Current.CancellationToken)).HasValue.Should().BeFalse();
    }

    [Fact]
    public async Task SharedValue_CacheWithoutADistributedLevel_IsKeptInMemoryOfTheProcess()
    {
        // Arrange: Redis:Enabled=false
        await using var provider = SharedCacheLevel.BuildCache(null);
        var cache = provider.GetRequiredService<IFusionCache>();

        // Act
        var missing = await cache.TryGetSharedAsync<int>("counter", TestContext.Current.CancellationToken);
        await cache.SetSharedAsync("counter", 5, _duration, TestContext.Current.CancellationToken);
        var written = await cache.TryGetSharedAsync<int>("counter", TestContext.Current.CancellationToken);
        await cache.RemoveSharedAsync("counter", TestContext.Current.CancellationToken);
        var removed = await cache.TryGetSharedAsync<int>("counter", TestContext.Current.CancellationToken);

        // Assert
        cache.HasDistributedCache.Should().BeFalse();
        missing.HasValue.Should().BeFalse();
        written.Value.Should().Be(5);
        removed.HasValue.Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SetSharedAsync_ValueKeptForADuration_EndsWithItAndIsNotProlongedByReads(bool distributed)
    {
        // Arrange
        await using var provider = SharedCacheLevel.BuildCache(distributed ? new SharedCacheLevel() : null);
        var cache = provider.GetRequiredService<IFusionCache>();
        var token = TestContext.Current.CancellationToken;
        var written = Stopwatch.StartNew();

        // Act: read the value until it is gone; a duration that slid with each read would never end
        await cache.SetSharedAsync("mark", true, TimeSpan.FromSeconds(2), token);
        var atOnce = await cache.TryGetSharedAsync<bool>("mark", token);
        var deadline = DateTime.UtcNow.AddSeconds(20);
        var later = atOnce;
        while (later.HasValue && DateTime.UtcNow < deadline)
        {
            await Task.Delay(200, token);
            later = await cache.TryGetSharedAsync<bool>("mark", token);
        }

        // Assert
        atOnce.HasValue.Should().BeTrue();
        later.HasValue.Should().BeFalse();
        written.Elapsed.Should().BeGreaterThan(TimeSpan.FromSeconds(1.5), "the value is kept for its duration");
    }

    [Fact]
    public async Task SharedValue_WhileTheSharedLevelFails_IsKeptInMemoryOfTheProcessAndNotReadAsAbsent()
    {
        // Arrange: a Redis that stopped answering
        var level = new SharedCacheLevel();
        await using var provider = SharedCacheLevel.BuildCache(level);
        var cache = provider.GetRequiredService<IFusionCache>();
        var token = TestContext.Current.CancellationToken;
        level.Fails = true;

        // Act: an attempt counter counted three times, then removed
        var counts = new List<int>();
        for (var i = 0; i < 3; i++)
        {
            var counter = (await cache.TryGetSharedAsync<int>("counter", token)).GetValueOrDefault() + 1;
            await cache.SetSharedAsync("counter", counter, _duration, token);
            counts.Add(counter);
        }

        var kept = await cache.TryGetSharedAsync<int>("counter", token);
        await cache.RemoveSharedAsync("counter", token);
        var removed = await cache.TryGetSharedAsync<int>("counter", token);

        // Assert
        counts.Should().Equal(1, 2, 3);
        kept.Value.Should().Be(3);
        removed.HasValue.Should().BeFalse();
    }

    [Fact]
    public async Task SharedValue_WhenTheSharedLevelAnswersAgain_IsReadFromItNotFromTheCopyOfTheOutage()
    {
        // Arrange: the level holds 5, then fails while this process counts 1
        var level = new SharedCacheLevel();
        await using var first = SharedCacheLevel.BuildCache(level);
        await using var second = SharedCacheLevel.BuildCache(level);
        var one = first.GetRequiredService<IFusionCache>();
        var other = second.GetRequiredService<IFusionCache>();
        var token = TestContext.Current.CancellationToken;
        await other.SetSharedAsync("counter", 5, _duration, token);
        level.Fails = true;
        await one.SetSharedAsync("counter", 1, _duration, token);
        (await one.TryGetSharedAsync<int>("counter", token)).Value.Should().Be(1);

        // Act
        level.Fails = false;
        var read = await one.TryGetSharedAsync<int>("counter", token);

        // Assert
        read.Value.Should().Be(5);
    }
}

/// <summary>A distributed level several caches share, as a Redis is; no backplane tells one cache of another's write.</summary>
internal sealed class SharedCacheLevel : IDistributedCache
{
    private readonly MemoryDistributedCache _inner = new(Options.Create(new MemoryDistributedCacheOptions()));
    private readonly ConcurrentQueue<string> _writtenValues = new();

    /// <summary>While true, every call fails, as with a Redis that does not answer.</summary>
    public bool Fails { get; set; }

    /// <summary>The values written so far, as text.</summary>
    public IReadOnlyCollection<string> WrittenValues => [.. _writtenValues];

    /// <summary>The default cache of one process, over <paramref name="level"/> or with no distributed level.</summary>
    public static ServiceProvider BuildCache(SharedCacheLevel? level)
    {
        var services = new ServiceCollection();
        services.AddLogging();

        if (level != null)
        {
            services.AddSingleton<IDistributedCache>(level);
        }

        services.AddHybridCache(null);

        return services.BuildServiceProvider();
    }

    public byte[]? Get(string key)
    {
        ThrowIfItFails();

        return _inner.Get(key);
    }

    public Task<byte[]?> GetAsync(string key, CancellationToken token = default)
    {
        ThrowIfItFails();

        return _inner.GetAsync(key, token);
    }

    public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
    {
        ThrowIfItFails();
        _writtenValues.Enqueue(Encoding.UTF8.GetString(value));
        _inner.Set(key, value, options);
    }

    public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
    {
        ThrowIfItFails();
        _writtenValues.Enqueue(Encoding.UTF8.GetString(value));

        return _inner.SetAsync(key, value, options, token);
    }

    public void Refresh(string key)
    {
        ThrowIfItFails();
        _inner.Refresh(key);
    }

    public Task RefreshAsync(string key, CancellationToken token = default)
    {
        ThrowIfItFails();

        return _inner.RefreshAsync(key, token);
    }

    public void Remove(string key)
    {
        ThrowIfItFails();
        _inner.Remove(key);
    }

    public Task RemoveAsync(string key, CancellationToken token = default)
    {
        ThrowIfItFails();

        return _inner.RemoveAsync(key, token);
    }

    private void ThrowIfItFails()
    {
        if (Fails)
        {
            throw new TimeoutException("The shared level does not answer.");
        }
    }
}
