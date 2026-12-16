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

/// <summary>
/// The consent state on the default cache as the host builds it (<c>AddHybridCache</c>: an L1 of its own per node over
/// one distributed cache) and the in-memory lock: what one node saves another takes, once.
/// </summary>
public class ConsentStateTests
{
    private static readonly IdentitySettings _settings = IdentitySettings.Read(new ConfigurationBuilder().Build(), NullLogger.Instance);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Request_SavedOnOneNode_IsTakenOnAnother_OnceOnly_AndNotFromTheFirstNodesMemory()
    {
        var shared = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        var (first, second) = (State(shared), State(shared));
        var request = Request(7);

        var value = await first.SaveAsync(request, Ct);

        value.Should().MatchRegex(@"^7\.[A-Za-z0-9_-]{43}$");
        (await second.TakeAsync(value, Ct)).Should().Be(request);
        (await second.TakeAsync(value, Ct)).Should().BeNull();
        (await first.TakeAsync(value, Ct)).Should().BeNull("the node that saved it keeps no copy of its own");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-state")]
    [InlineData("7.")]
    [InlineData(".AAAA")]
    [InlineData("x.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public async Task Value_ThatIsNotAState_IsNoRequest(string? value)
    {
        (await State(new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()))).TakeAsync(value!, Ct)).Should().BeNull();
    }

    [Fact]
    public async Task Value_WithAnotherPortal_IsNoRequest()
    {
        var state = State(new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())));
        var value = await state.SaveAsync(Request(7), Ct);

        (await state.TakeAsync("8" + value[1..], Ct)).Should().BeNull();
        (await state.TakeAsync(value, Ct)).Should().NotBeNull("a value of another portal takes nothing");
    }

    [Fact]
    public async Task Request_Peeked_IsLeftInPlace()
    {
        var state = State(new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())));
        var request = Request(7);
        var value = await state.SaveAsync(request, Ct);

        (await state.PeekAsync(value, Ct)).Should().Be(request);
        (await state.PeekAsync("8" + value[1..], Ct)).Should().BeNull();
        (await state.TakeAsync(value, Ct)).Should().Be(request);
        (await state.PeekAsync(value, Ct)).Should().BeNull();
    }

    /// <summary>A distributed cache that does not answer fails the read and the removal instead of answering "no state" or "removed".</summary>
    [Fact]
    public async Task DistributedCache_ThatFails_FailsThePeekAndTheTake_AndARemovalItFails()
    {
        var shared = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        var failing = new FailingCache(shared);
        var value = await State(shared).SaveAsync(Request(7), Ct);
        var state = State(failing);

        failing.FailReads = true;
        await FluentActions.Awaiting(() => state.PeekAsync(value, Ct)).Should().ThrowAsync<Exception>();
        await FluentActions.Awaiting(() => state.TakeAsync(value, Ct)).Should().ThrowAsync<Exception>();
        failing.FailReads = false;
        failing.FailRemovals = true;
        await FluentActions.Awaiting(() => state.TakeAsync(value, Ct)).Should().ThrowAsync<Exception>();
        failing.FailRemovals = false;

        (await state.TakeAsync(value, Ct)).Should().NotBeNull("a removal that failed did not spend the state");
    }

    /// <summary>
    /// The auto-recovery of FusionCache does not repeat a removal that threw to the caller: a state the cache failed to
    /// remove stays until it is taken, also once the cache answers again.
    /// </summary>
    [Fact]
    public async Task RemovalThatFailed_IsNotRepeatedByTheAutoRecovery()
    {
        var shared = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        var failing = new FailingCache(shared);
        var state = State(failing);
        var value = await state.SaveAsync(Request(7), Ct);

        failing.FailRemovals = true;
        await FluentActions.Awaiting(() => state.TakeAsync(value, Ct)).Should().ThrowAsync<Exception>();
        failing.FailRemovals = false;

        // Twice the auto-recovery delay, which the host leaves at its default, with the cache answering and in use.
        var deadline = DateTime.UtcNow + new FusionCacheOptions().AutoRecoveryDelay * 2;
        while (DateTime.UtcNow < deadline)
        {
            (await state.PeekAsync(value, Ct)).Should().NotBeNull();
            await Task.Delay(TimeSpan.FromMilliseconds(250), Ct);
        }

        (await state.TakeAsync(value, Ct)).Should().NotBeNull();
    }

    private static ConsentRequest Request(int tenantId)
    {
        return new ConsentRequest("?response_type=code&client_id=a&scope=files%3Aread", Guid.NewGuid(), tenantId, new DateTime(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc));
    }

    private static ConsentState State(IDistributedCache distributed)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(distributed);
        services.AddHybridCache(null);

        return new ConsentState(services.BuildServiceProvider().GetRequiredService<IFusionCache>(), new InMemoryLockProvider(), _settings);
    }

    private sealed class FailingCache(IDistributedCache inner) : IDistributedCache
    {
        public bool FailReads { get; set; }

        public bool FailRemovals { get; set; }

        public byte[]? Get(string key) => FailReads ? throw new IOException("down") : inner.Get(key);

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => FailReads ? throw new IOException("down") : inner.GetAsync(key, token);

        public void Refresh(string key) => inner.Refresh(key);

        public Task RefreshAsync(string key, CancellationToken token = default) => inner.RefreshAsync(key, token);

        public void Remove(string key)
        {
            if (FailRemovals)
            {
                throw new IOException("down");
            }

            inner.Remove(key);
        }

        public Task RemoveAsync(string key, CancellationToken token = default) => FailRemovals ? throw new IOException("down") : inner.RemoveAsync(key, token);

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => inner.Set(key, value, options);

        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default) => inner.SetAsync(key, value, options, token);
    }
}
