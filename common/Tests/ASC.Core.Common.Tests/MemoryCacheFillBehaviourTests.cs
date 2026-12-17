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
/// How a fill of the FusionCache instances behaves, on the instances <c>ServiceCollectionExtension.AddMemoryCache</c>
/// and <c>AddHybridCache</c> register. The services that kept their values in the process-local <c>ICache</c> rest on
/// it: <c>CacheExtention.GetOrSetNotNullAsync</c> keeps no entry for a null (an answer of the accounting, billing or
/// document service that did not come), an exception of the factory reaches the caller as it was thrown
/// (<c>AccountingClient.GetAllCurrenciesAsync</c>, <c>TariffService.GetAccountLinkAsync</c>,
/// <c>GeolocationHelper.GetIPGeolocationAsync</c>), and the synchronous calls read and fill the same entries as the
/// asynchronous ones (<c>FactoryIndexer.CheckState</c>, <c>UserManager</c>).
/// </summary>
[Trait("Category", "Caching")]
public class MemoryCacheFillBehaviourTests
{
    private static readonly TimeSpan _duration = TimeSpan.FromMinutes(1);

    public static TheoryData<bool> Instances => new() { true, false };

    private static ServiceProvider CreateServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHybridCache(null);
        services.AddMemoryCache((IConnectionMultiplexer)null!);

        return services.BuildServiceProvider();
    }

    private static IFusionCache GetCache(ServiceProvider provider, bool memory)
    {
        return memory
            ? provider.GetRequiredService<IFusionCacheProvider>().GetMemoryCache()
            : provider.GetRequiredService<IFusionCache>();
    }

    [Theory]
    [MemberData(nameof(Instances))]
    public async Task GetOrSetNotNullAsync_FactoryReturnsNull_KeepsNothingAndAsksAgain(bool memory)
    {
        // Arrange
        await using var provider = CreateServices();
        var cache = GetCache(provider, memory);
        var calls = 0;

        // Act
        var first = await cache.GetOrSetNotNullAsync<string>("key", _ => { calls++; return Task.FromResult<string>(null!); }, _duration, TestContext.Current.CancellationToken);
        var second = await cache.GetOrSetNotNullAsync("key", _ => { calls++; return Task.FromResult("value"); }, _duration, TestContext.Current.CancellationToken);

        // Assert
        first.Should().BeNull();
        second.Should().Be("value");
        calls.Should().Be(2);
    }

    [Theory]
    [MemberData(nameof(Instances))]
    public async Task GetOrSetNotNullAsync_FactoryReturnsAValue_KeepsItAndDoesNotAskAgain(bool memory)
    {
        // Arrange
        await using var provider = CreateServices();
        var cache = GetCache(provider, memory);
        var calls = 0;

        // Act
        var first = await cache.GetOrSetNotNullAsync("key", _ => { calls++; return Task.FromResult("value"); }, _duration, TestContext.Current.CancellationToken);
        var second = await cache.GetOrSetNotNullAsync("key", _ => { calls++; return Task.FromResult("another"); }, _duration, TestContext.Current.CancellationToken);

        // Assert
        first.Should().Be("value");
        second.Should().Be("value");
        calls.Should().Be(1);
    }

    [Fact]
    public async Task GetOrSetNotNullAsync_EmptyString_IsAValueThatIsKept()
    {
        // Arrange: TariffService keeps the empty address of a payment page the billing service did not give
        await using var provider = CreateServices();
        var cache = GetCache(provider, memory: true);
        var calls = 0;

        // Act
        await cache.GetOrSetNotNullAsync("key", _ => { calls++; return Task.FromResult(string.Empty); }, _duration, TestContext.Current.CancellationToken);
        var second = await cache.GetOrSetNotNullAsync("key", _ => { calls++; return Task.FromResult("value"); }, _duration, TestContext.Current.CancellationToken);

        // Assert
        second.Should().BeEmpty();
        calls.Should().Be(1);
    }

    [Theory]
    [MemberData(nameof(Instances))]
    public async Task GetOrSetAsync_FactoryThrows_TheExceptionReachesTheCallerAndNothingIsKept(bool memory)
    {
        // Arrange
        await using var provider = CreateServices();
        var cache = GetCache(provider, memory);
        var failure = new InvalidOperationException("the service did not answer");

        // Act
        var act = async () => await cache.GetOrSetNotNullAsync<string>("key", _ => throw failure, _duration, TestContext.Current.CancellationToken);
        var thrown = (await act.Should().ThrowExactlyAsync<InvalidOperationException>()).Which;
        var afterwards = await cache.GetOrSetNotNullAsync("key", _ => Task.FromResult("value"), _duration, TestContext.Current.CancellationToken);

        // Assert
        thrown.Should().BeSameAs(failure);
        afterwards.Should().Be("value");
    }

    [Fact]
    public async Task GetOrSet_SynchronousFill_IsReadByTheAsynchronousCallAndTheOtherWayRound()
    {
        // Arrange
        await using var provider = CreateServices();
        var cache = GetCache(provider, memory: true);
        var calls = 0;

        // Act
        var filledSync = cache.GetOrSet("sync", _ => { calls++; return true; }, _duration, TestContext.Current.CancellationToken);
        var readAsync = await cache.GetOrSetAsync("sync", _ => { calls++; return Task.FromResult(false); }, _duration, TestContext.Current.CancellationToken);
        await cache.SetAsync("async", "value", _duration, TestContext.Current.CancellationToken);
        var readSync = cache.GetOrDefault<string>("async", token: TestContext.Current.CancellationToken);

        // Assert
        filledSync.Should().BeTrue();
        readAsync.Should().BeTrue();
        calls.Should().Be(1);
        readSync.Should().Be("value");
    }

    [Fact]
    public async Task GetOrDefault_NoEntry_IsNull()
    {
        await using var provider = CreateServices();
        var cache = GetCache(provider, memory: true);

        cache.GetOrDefault<string>("missing", token: TestContext.Current.CancellationToken).Should().BeNull();
    }

    [Fact]
    public async Task RemoveAndNotifyAsync_KeptEntry_MakesTheNextReadAskAgain()
    {
        // Arrange: SmsProvider.GetBalanceAsync drops the kept balance when it is asked to
        await using var provider = CreateServices();
        var cache = GetCache(provider, memory: true);
        var calls = 0;
        await cache.GetOrSetNotNullAsync("key", _ => { calls++; return Task.FromResult("old"); }, _duration, TestContext.Current.CancellationToken);

        // Act
        await cache.RemoveAndNotifyAsync("key", TestContext.Current.CancellationToken);
        var value = await cache.GetOrSetNotNullAsync("key", _ => { calls++; return Task.FromResult("new"); }, _duration, TestContext.Current.CancellationToken);

        // Assert
        value.Should().Be("new");
        calls.Should().Be(2);
    }
}
