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
/// The consent state when the distributed cache does not keep a request, and a request put back after a decision that
/// took it and failed. The cache is the one the host builds (<c>AddHybridCache</c>) over a distributed cache that fails
/// its writes on demand.
/// </summary>
public class ConsentStateFailureTests
{
    private static readonly IdentitySettings _settings = IdentitySettings.Read(new ConfigurationBuilder().Build(), NullLogger.Instance);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>FusionCache passes a failed write of the distributed level to the caller when the entry asks it to.</summary>
    [Fact]
    public async Task DistributedCache_ThatFailsTheWrite_FailsTheSave()
    {
        var state = State(new WriteFailingCache { FailWrites = true });

        var failure = await FluentActions.Awaiting(() => state.SaveAsync(Request(7, DateTime.UtcNow), Ct)).Should().ThrowAsync<Exception>();

        FailedWrite(failure.Which).Should().BeTrue();
    }

    [Fact]
    public async Task Request_TakenAndPutBack_IsTakenAgainUnderTheSameState_Once()
    {
        var state = State(new WriteFailingCache());
        var request = Request(7, DateTime.UtcNow);
        var value = await state.SaveAsync(request, Ct);
        (await state.TakeAsync(value, Ct)).Should().Be(request);

        (await state.RestoreAsync(value, request, Ct)).Should().BeTrue();

        (await state.TakeAsync(value, Ct)).Should().Be(request);
        (await state.TakeAsync(value, Ct)).Should().BeNull();
    }

    [Fact]
    public async Task Request_PastItsLifetime_OrUnderAStateOfAnotherPortal_IsNotPutBack()
    {
        var failing = new WriteFailingCache();
        var state = State(failing);
        var live = Request(7, DateTime.UtcNow);
        var value = await state.SaveAsync(live, Ct);
        var writes = failing.Writes;

        (await state.RestoreAsync(value, Request(7, DateTime.UtcNow - _settings.ConsentRequestLifetime - TimeSpan.FromSeconds(1)), Ct)).Should().BeFalse();
        (await state.RestoreAsync(value, Request(8, DateTime.UtcNow), Ct)).Should().BeFalse();
        (await state.RestoreAsync("not-a-state", live, Ct)).Should().BeFalse();

        failing.Writes.Should().Be(writes);
    }

    [Fact]
    public async Task DistributedCache_ThatFailsTheWrite_FailsTheRestore()
    {
        var failing = new WriteFailingCache();
        var state = State(failing);
        var request = Request(7, DateTime.UtcNow);
        var value = await state.SaveAsync(request, Ct);
        await state.TakeAsync(value, Ct);

        failing.FailWrites = true;

        var failure = await FluentActions.Awaiting(() => state.RestoreAsync(value, request, Ct)).Should().ThrowAsync<Exception>();

        FailedWrite(failure.Which).Should().BeTrue();
    }

    /// <summary>Whether the exception is the write of <see cref="WriteFailingCache"/>, as FusionCache passes it on.</summary>
    private static bool FailedWrite(Exception exception)
    {
        for (var e = exception; e is not null; e = e.InnerException)
        {
            if (e is IOException { Message: WriteFailingCache.Failure })
            {
                return true;
            }
        }

        return false;
    }

    internal static ConsentRequest Request(int tenantId, DateTime issuedOn)
    {
        return new ConsentRequest("?response_type=code&client_id=a&scope=files%3Aread", Guid.NewGuid(), tenantId, issuedOn);
    }

    internal static ConsentState State(IDistributedCache distributed)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(distributed);
        services.AddHybridCache(null);

        return new ConsentState(services.BuildServiceProvider().GetRequiredService<IFusionCache>(), new InMemoryLockProvider(), _settings);
    }

    internal sealed class WriteFailingCache : IDistributedCache
    {
        private readonly MemoryDistributedCache _inner = new(Options.Create(new MemoryDistributedCacheOptions()));

        public const string Failure = "the distributed cache is down";

        public bool FailWrites { get; set; }

        /// <summary>The writes the cache made.</summary>
        public int Writes { get; private set; }

        public byte[]? Get(string key) => _inner.Get(key);

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => _inner.GetAsync(key, token);

        public void Refresh(string key) => _inner.Refresh(key);

        public Task RefreshAsync(string key, CancellationToken token = default) => _inner.RefreshAsync(key, token);

        public void Remove(string key) => _inner.Remove(key);

        public Task RemoveAsync(string key, CancellationToken token = default) => _inner.RemoveAsync(key, token);

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
        {
            if (FailWrites)
            {
                throw new IOException(Failure);
            }

            Writes++;
            _inner.Set(key, value, options);
        }

        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
        {
            if (FailWrites)
            {
                throw new IOException(Failure);
            }

            Writes++;

            return _inner.SetAsync(key, value, options, token);
        }
    }
}
