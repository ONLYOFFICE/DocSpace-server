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

using ASC.AI.Integration.Messages;

namespace ASC.Core.Common.Tests;

/// <summary>
/// The queue of a running AI reply, over the cache <c>AddHybridCache</c> registers. Two instances of the AI service are
/// two such caches over one distributed level, with no backplane between them: what one of them keeps in memory the
/// other would never hear of.
/// </summary>
public sealed class QueuedMessagesStorageTests : IDisposable
{
    private const int Tenant = 1;
    private const string Queue = "q1";

    private static readonly Guid _user = Guid.NewGuid();

    private readonly SwitchableDistributedCache _distributed = new();
    private readonly List<ServiceProvider> _providers = [];
    private readonly QueuedMessagesStorage _first;
    private readonly QueuedMessagesStorage _second;

    public QueuedMessagesStorageTests()
    {
        _first = CreateInstance();
        _second = CreateInstance();
    }

    public void Dispose()
    {
        _providers.ForEach(provider => provider.Dispose());
    }

    [Fact]
    public async Task AppendAsync_ThroughAnotherInstance_IsReadByTheOneThatRunsTheReply()
    {
        await _first.OpenAsync(Tenant, _user, Queue);
        (await _first.ReadAsync(Tenant, _user, Queue)).Should().BeEmpty();

        var one = await _second.AppendAsync(Tenant, _user, Queue, [Message("a")]);
        var afterOne = await _first.ReadAsync(Tenant, _user, Queue);
        var two = await _second.AppendAsync(Tenant, _user, Queue, [Message("b")]);
        var afterTwo = await _first.ReadAsync(Tenant, _user, Queue);

        new[] { one, two }.Should().AllBeEquivalentTo(QueueAppendResult.Accepted);
        Ids(afterOne).Should().Equal("a");
        Ids(afterTwo).Should().Equal("a", "b");
        afterTwo[0].Contents.Should().Be(Message("a").Contents);
    }

    [Fact]
    public async Task CloseAsync_ThroughOneInstance_ClosesTheQueueForTheOther()
    {
        await _first.OpenAsync(Tenant, _user, Queue);
        await _second.AppendAsync(Tenant, _user, Queue, [Message("a")]);

        await _first.CloseAsync(Tenant, _user, Queue);

        (await _second.AppendAsync(Tenant, _user, Queue, [Message("b")])).Should().Be(QueueAppendResult.NotOpen);
        (await _second.ReadAsync(Tenant, _user, Queue)).Should().BeEmpty();
        (await _second.OpenAsync(Tenant, _user, Queue)).Should().BeTrue("the id is free again");
    }

    [Fact]
    public async Task OpenAsync_OfAnOpenQueue_IsRefusedAndKeepsItsMessages()
    {
        await _first.OpenAsync(Tenant, _user, Queue);
        await _first.AppendAsync(Tenant, _user, Queue, [Message("a")]);

        (await _second.OpenAsync(Tenant, _user, Queue)).Should().BeFalse();
        Ids(await _first.ReadAsync(Tenant, _user, Queue)).Should().Equal("a");
    }

    [Fact]
    public async Task AppendAsync_InParallelThroughBothInstances_LosesNothing()
    {
        await _first.OpenAsync(Tenant, _user, Queue);

        await Task.WhenAll(Enumerable.Range(0, QueuedMessagesStorage.MaxMessages)
            .Select(i => (i % 2 == 0 ? _first : _second).AppendAsync(Tenant, _user, Queue, [Message($"m{i}")])));

        (await _first.ReadAsync(Tenant, _user, Queue)).Should().HaveCount(QueuedMessagesStorage.MaxMessages);
    }

    [Fact]
    public async Task Queue_IsKeptPerTenantAndUser()
    {
        await _first.OpenAsync(Tenant, _user, Queue);

        (await _first.AppendAsync(Tenant, Guid.NewGuid(), Queue, [Message("a")])).Should().Be(QueueAppendResult.NotOpen);
        (await _first.AppendAsync(Tenant + 1, _user, Queue, [Message("a")])).Should().Be(QueueAppendResult.NotOpen);
        (await _first.ReadAsync(Tenant, _user, Queue)).Should().BeEmpty();
    }

    [Fact]
    public async Task AppendAsync_AnIdTheQueueHoldsOrTheCallRepeats_IsTakenOnce()
    {
        await _first.OpenAsync(Tenant, _user, Queue);
        await _first.AppendAsync(Tenant, _user, Queue, [Message("a")]);

        var result = await _first.AppendAsync(Tenant, _user, Queue, [Message("a"), Message("b"), Message("b")]);

        result.Should().Be(QueueAppendResult.Accepted);
        Ids(await _first.ReadAsync(Tenant, _user, Queue)).Should().Equal("a", "b");
    }

    [Fact]
    public async Task AppendAsync_FiftyFirstMessage_IsRefusedWithItsWholeCall()
    {
        await _first.OpenAsync(Tenant, _user, Queue);
        var full = await _first.AppendAsync(Tenant, _user, Queue, Enumerable.Range(0, 49).Select(i => Message($"m{i}")));

        var over = await _first.AppendAsync(Tenant, _user, Queue, [Message("x"), Message("y")]);
        var countAfterOver = (await _first.ReadAsync(Tenant, _user, Queue)).Count;
        var fiftieth = await _first.AppendAsync(Tenant, _user, Queue, [Message("x")]);

        full.Should().Be(QueueAppendResult.Accepted);
        over.Should().Be(QueueAppendResult.TooManyMessages);
        countAfterOver.Should().Be(49);
        fiftieth.Should().Be(QueueAppendResult.Accepted);
    }

    [Fact]
    public async Task AppendAsync_OneByteOver512KiB_IsRefused()
    {
        await _first.OpenAsync(Tenant, _user, Queue);
        // Two bytes of UTF-8 each: the limit counts bytes, not characters.
        var half = new QueuedMessage { Id = "a", Contents = new string('\u044f', 128 * 1024) };

        var first = await _first.AppendAsync(Tenant, _user, Queue, [half]);
        var over = await _first.AppendAsync(Tenant, _user, Queue, [new QueuedMessage { Id = "b", Contents = new string('x', 256 * 1024 + 1) }]);
        var exact = await _first.AppendAsync(Tenant, _user, Queue, [new QueuedMessage { Id = "b", Contents = new string('x', 256 * 1024) }]);

        first.Should().Be(QueueAppendResult.Accepted);
        over.Should().Be(QueueAppendResult.TooLarge);
        exact.Should().Be(QueueAppendResult.Accepted);
    }

    [Fact]
    public async Task AppendAsync_KeepsTheQueueForAnHourMore()
    {
        await _first.OpenAsync(Tenant, _user, Queue);
        await _first.AppendAsync(Tenant, _user, Queue, [Message("a")]);

        _distributed.Lifetimes.Should().Equal(TimeSpan.FromHours(1), TimeSpan.FromHours(1));
    }

    [Fact]
    public async Task AppendAsync_WhileTheDistributedCacheIsDown_Throws()
    {
        await _first.OpenAsync(Tenant, _user, Queue);
        _distributed.Down = true;

        var append = () => _first.AppendAsync(Tenant, _user, Queue, [Message("a")]);

        await append.Should().ThrowAsync<Exception>("a message that was not kept must not be answered as taken");
    }

    private static QueuedMessage Message(string id) => new() { Id = id, Contents = $$"""{"id":"{{id}}","role":"user","content":"hi"}""" };

    private static IEnumerable<string> Ids(IEnumerable<QueuedMessage> messages) => messages.Select(m => m.Id);

    private QueuedMessagesStorage CreateInstance()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IDistributedCache>(_distributed);
        services.AddHybridCache((IConnectionMultiplexer?)null);
        var provider = services.BuildServiceProvider();
        _providers.Add(provider);

        // The in-memory locks are static, so both instances share them as they share the ones in Redis.
        return new QueuedMessagesStorage(provider.GetRequiredService<IFusionCache>(), new InMemoryLockProvider());
    }

    /// <summary>The distributed level both instances share; it can be made to fail as a Redis that is down.</summary>
    private sealed class SwitchableDistributedCache : IDistributedCache
    {
        private readonly MemoryDistributedCache _inner = new(Options.Create(new MemoryDistributedCacheOptions()));

        public bool Down { get; set; }

        /// <summary>How long each write asked to be kept, rounded to a minute.</summary>
        public List<TimeSpan> Lifetimes { get; } = [];

        public byte[]? Get(string key) => Up()._inner.Get(key);

        // Answers late, as Redis does: calls made together all read before the first of them writes.
        public async Task<byte[]?> GetAsync(string key, CancellationToken token = default)
        {
            var value = await Up()._inner.GetAsync(key, token);
            await Task.Delay(1, token);

            return value;
        }

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
        {
            Up()._inner.Set(key, value, options);
            Record(options);
        }

        public async Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
        {
            await Up()._inner.SetAsync(key, value, options, token);
            Record(options);
        }

        public void Refresh(string key) => Up()._inner.Refresh(key);

        public Task RefreshAsync(string key, CancellationToken token = default) => Up()._inner.RefreshAsync(key, token);

        public void Remove(string key) => Up()._inner.Remove(key);

        public Task RemoveAsync(string key, CancellationToken token = default) => Up()._inner.RemoveAsync(key, token);

        private void Record(DistributedCacheEntryOptions options)
        {
            var lifetime = options.AbsoluteExpirationRelativeToNow ?? options.AbsoluteExpiration!.Value - DateTimeOffset.UtcNow;

            lock (Lifetimes)
            {
                Lifetimes.Add(TimeSpan.FromMinutes(Math.Round(lifetime.TotalMinutes)));
            }
        }

        private SwitchableDistributedCache Up() => Down ? throw new InvalidOperationException("The distributed cache is down") : this;
    }
}
