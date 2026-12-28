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
/// Whether a tariff restricts the portal, and which queue its background work takes. A grace period whose customer
/// pays by a delayed payment method (SEPA) works as a paid tariff; every other grace period and an unpaid tariff
/// restrict. The tariff is built in memory: the decision reads nothing else.
/// </summary>
public sealed class TariffRestrictionTests
{
    [Theory]
    [InlineData(TariffState.Trial, false, false, TariffState.Trial)]
    [InlineData(TariffState.Trial, true, false, TariffState.Trial)]
    [InlineData(TariffState.Paid, false, false, TariffState.Paid)]
    [InlineData(TariffState.Paid, true, false, TariffState.Paid)]
    [InlineData(TariffState.Delay, false, true, TariffState.Delay)]
    [InlineData(TariffState.Delay, true, false, TariffState.Paid)]
    [InlineData(TariffState.NotPaid, false, true, TariffState.NotPaid)]
    [InlineData(TariffState.NotPaid, true, true, TariffState.NotPaid)]
    public void IsRestricted_StateAndPaymentMethod_RestrictsUnlessPaidOrDelayedMethodInGrace(TariffState state, bool delayedPaymentMethod,
        bool restricted, TariffState laneState)
    {
        var tariff = new Tariff { State = state, DueDate = DateTime.UtcNow.Date, Quotas = [], DelayedPaymentMethod = delayedPaymentMethod };

        tariff.IsRestricted.Should().Be(restricted);
        tariff.LaneState.Should().Be(laneState);
    }
}

/// <summary>
/// The last answer of billing about a delayed payment method, which decides the grace period of a portal. A
/// <see cref="TariffService"/> over a billing service stubbed with <see cref="HttpStub"/>: every answer of billing to
/// the customer request is remembered, a failure leaves the last answer in place, and a change of the answer tells the
/// clients of the portal to read the tariff again.
/// </summary>
/// <remarks>
/// The change event is read from the channel the socket service reads, so no socket service runs. A tariff read that
/// misses the cache needs a database, so only the read of a cached tariff is run here; <see cref="TariffRestrictionTests"/>
/// covers the decision the tariff takes from this answer.
/// </remarks>
public sealed class TariffServiceDelayedPaymentMethodTests : IDisposable
{
    private const int TenantId = 1;
    private const string PaymentRegion = "portal-";
    private const int GraceDays = 7;
    private const string CustomerRoute = "/billing/GetCustomerInfo";

    private readonly System.Threading.Channels.Channel<SocketData> _socketChannel = System.Threading.Channels.Channel.CreateUnbounded<SocketData>();
    private readonly FusionCache _hybridCache = new(new FusionCacheOptions());
    private readonly HttpStub _billing;
    private readonly IConfiguration _configuration;
    private readonly IServiceProvider _serviceProvider;
    private readonly TariffService _tariffService;
    private Func<StubResponse> _billingAnswer = Failure;

    public TariffServiceDelayedPaymentMethodTests()
    {
        _billing = new HttpStub(request => request.Path == CustomerRoute
            ? _billingAnswer()
            : Reply(HttpStatusCode.NotFound, """{"Message":"error: unexpected request"}"""));

        _configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["core:payment:delay"] = GraceDays.ToString(CultureInfo.InvariantCulture),
                ["core:machinekey"] = "test-machine-key"
            })
            .Build();

        var quotaSocketManager = new QuotaSocketManager(null!, _socketChannel.Writer);

        _serviceProvider = new ServiceCollection()
            .AddSingleton(quotaSocketManager)
            .BuildServiceProvider();

        _tariffService = CreateService(_hybridCache, CreateBillingClient(_billing).client, new InMemoryLockProvider());
    }

    public void Dispose()
    {
        _billing.Dispose();
        _hybridCache.Dispose();
    }

    [Fact]
    public async Task IsDelayedPaymentMethodAsync_ReadThatAsksBillingGetsDelayed_IsTrueAndTellsTheClients()
    {
        _billingAnswer = () => Customer(delayed: true);

        (await _tariffService.IsDelayedPaymentMethodAsync(TenantId, askBilling: true)).Should().BeTrue();

        (await RememberedAsync()).Should().BeTrue();
        await ShouldHaveSentChangeTariffAsync();
        _billing.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task IsDelayedPaymentMethodAsync_ReadThatAsksBillingGetsCard_IsFalseAndRemembersIt()
    {
        _billingAnswer = () => Customer(delayed: false);

        (await _tariffService.IsDelayedPaymentMethodAsync(TenantId, askBilling: true)).Should().BeFalse();

        // No earlier answer counts as a card, so this answer changes nothing the clients show
        (await RememberedAsync()).Should().BeFalse();
        _socketChannel.Reader.TryRead(out _).Should().BeFalse();
        _billing.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task IsDelayedPaymentMethodAsync_PortalIsNoLongerACustomer_IsFalseAndTellsTheClients()
    {
        _billingAnswer = () => Customer(delayed: true);
        await _tariffService.GetCustomerInfoAsync(TenantId, refresh: true);
        await ShouldHaveSentChangeTariffAsync();

        // "cannot find" is an answer of billing: the portal is not its customer, so it pays by nothing delayed
        _billingAnswer = () => Reply(HttpStatusCode.OK, """{"Message":"error: cannot find portal"}""");
        await _tariffService.GetCustomerInfoAsync(TenantId, refresh: true);

        (await _tariffService.IsDelayedPaymentMethodAsync(TenantId)).Should().BeFalse();
        (await RememberedAsync()).Should().BeFalse();
        await ShouldHaveSentChangeTariffAsync();
    }

    [Fact]
    public async Task IsDelayedPaymentMethodAsync_BillingFailsAfterADelayedAnswer_KeepsTheDelayedAnswer()
    {
        _billingAnswer = () => Customer(delayed: true);
        await _tariffService.GetCustomerInfoAsync(TenantId, refresh: true);
        await ShouldHaveSentChangeTariffAsync();

        _billingAnswer = Failure;
        var callsBefore = _billing.CallCount;
        (await _tariffService.GetCustomerInfoAsync(TenantId, refresh: true)).Should().BeNull();

        // The failed request reached billing, and its failure did not overwrite the earlier answer
        _billing.CallCount.Should().BeGreaterThan(callsBefore);
        (await _tariffService.IsDelayedPaymentMethodAsync(TenantId)).Should().BeTrue();
        (await RememberedAsync()).Should().BeTrue();
        _socketChannel.Reader.TryRead(out _).Should().BeFalse();
    }

    [Fact]
    public async Task IsDelayedPaymentMethodAsync_ReadThatAsksBillingFailsWithNoEarlierAnswer_IsFalseAndRemembersNothing()
    {
        _billingAnswer = Failure;

        (await _tariffService.IsDelayedPaymentMethodAsync(TenantId, askBilling: true)).Should().BeFalse();

        _billing.CallCount.Should().BeGreaterThan(0);
        (await RememberedAsync()).Should().BeNull();
        _socketChannel.Reader.TryRead(out _).Should().BeFalse();
    }

    [Fact]
    public async Task IsDelayedPaymentMethodAsync_CustomerMovesFromDelayedToCard_IsFalseAndTellsTheClients()
    {
        _billingAnswer = () => Customer(delayed: true);
        await _tariffService.GetCustomerInfoAsync(TenantId, refresh: true);
        await ShouldHaveSentChangeTariffAsync();

        _billingAnswer = () => Customer(delayed: false);
        await _tariffService.GetCustomerInfoAsync(TenantId, refresh: true);

        (await _tariffService.IsDelayedPaymentMethodAsync(TenantId)).Should().BeFalse();
        await ShouldHaveSentChangeTariffAsync();
    }

    [Fact]
    public async Task GetCustomerInfoAsync_SameDelayedAnswerTwice_TellsTheClientsOnce()
    {
        _billingAnswer = () => Customer(delayed: true);
        await _tariffService.GetCustomerInfoAsync(TenantId, refresh: true);
        await _tariffService.GetCustomerInfoAsync(TenantId, refresh: true);

        _billing.CallCount.Should().Be(2);
        await ShouldHaveSentChangeTariffAsync();
        _socketChannel.Reader.TryRead(out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("unreadable")]
    [InlineData("dropped")]
    [InlineData("cannot find under 500")]
    public async Task GetCustomerInfoAsync_UnknownOutcomeAfterADelayedAnswer_KeepsTheDelayedAnswer(string outcome)
    {
        _billingAnswer = () => Customer(delayed: true);
        await _tariffService.GetCustomerInfoAsync(TenantId, refresh: true);
        await ShouldHaveSentChangeTariffAsync();

        // A body that is not the customer, a dropped connection, or "cannot find" under a 5xx (billing answers it with
        // 200 OK) says nothing about the payment method
        _billingAnswer = outcome switch
        {
            "unreadable" => () => Reply(HttpStatusCode.OK, "<html><body>Bad gateway</body></html>"),
            "dropped" => TransportFault,
            _ => () => Reply(HttpStatusCode.InternalServerError, """{"Message":"error: cannot find portal"}""")
        };
        var callsBefore = _billing.CallCount;
        (await _tariffService.GetCustomerInfoAsync(TenantId, refresh: true)).Should().BeNull();

        _billing.CallCount.Should().BeGreaterThan(callsBefore);
        (await RememberedAsync()).Should().BeTrue();
        (await _tariffService.IsDelayedPaymentMethodAsync(TenantId)).Should().BeTrue();
        _socketChannel.Reader.TryRead(out _).Should().BeFalse();
    }

    [Fact]
    public async Task GetCustomerInfoAsync_RefreshFails_KeepsTheCachedCustomer()
    {
        _billingAnswer = () => Customer(delayed: false);
        await _tariffService.GetCustomerInfoAsync(TenantId, refresh: true);

        _billingAnswer = Failure;
        (await _tariffService.GetCustomerInfoAsync(TenantId, refresh: true)).Should().BeNull("billing did not give the customer");
        var callsBefore = _billing.CallCount;

        var customer = await _tariffService.GetCustomerInfoAsync(TenantId);

        customer.Should().NotBeNull("a failure is no answer, so the customer known before it stays");
        customer.Email.Should().Be("owner@example.com");
        _billing.CallCount.Should().Be(callsBefore, "the customer comes from the cache");
    }

    [Fact]
    public async Task GetCustomerInfoAsync_RefreshFindsNoCustomer_ForgetsTheCachedOne()
    {
        _billingAnswer = () => Customer(delayed: false);
        await _tariffService.GetCustomerInfoAsync(TenantId, refresh: true);

        _billingAnswer = () => Reply(HttpStatusCode.OK, """{"Message":"error: cannot find portal"}""");
        await _tariffService.GetCustomerInfoAsync(TenantId, refresh: true);
        var callsBefore = _billing.CallCount;

        (await _tariffService.GetCustomerInfoAsync(TenantId)).Should().BeNull("billing answered that the portal is not its customer");
        _billing.CallCount.Should().Be(callsBefore, "the answer comes from the cache");
    }

    [Fact]
    public async Task RefreshCustomerInfoAsync_TellsAFailureFromAnAnswerThatThereIsNoCustomer()
    {
        // nothing is cached, as when the entry has expired, so the cache cannot tell the two apart
        _billingAnswer = Failure;
        (await _tariffService.RefreshCustomerInfoAsync(TenantId)).Should().Be(((CustomerInfo?)null, false));

        _billingAnswer = () => Reply(HttpStatusCode.OK, """{"Message":"error: cannot find portal"}""");
        (await _tariffService.RefreshCustomerInfoAsync(TenantId)).Should().Be(((CustomerInfo?)null, true));

        _billingAnswer = () => Customer(delayed: false);
        var (customer, answered) = await _tariffService.RefreshCustomerInfoAsync(TenantId);

        answered.Should().BeTrue();
        customer.Should().NotBeNull("the cached answer that there is no customer is passed by");
        customer.Email.Should().Be("owner@example.com");
    }

    [Fact]
    public async Task RefreshCustomerInfoAsync_LockNotGiven_IsNoAnswerAndKeepsTheCachedCustomer()
    {
        // Another read of the customer holds the lock while billing hangs, so this one never gets to ask
        _billingAnswer = () => Customer(delayed: false);
        await _tariffService.GetCustomerInfoAsync(TenantId, refresh: true);
        var callsBefore = _billing.CallCount;
        var (locks, lockCalls) = RecordingProxy<IDistributedLockProvider>.Create(new InMemoryLockProvider(),
            (_, args) => throw new DistributedLockException(LockStatus.NotAcquired, (string)args[0]!, 30_000));
        var service = CreateService(_hybridCache, CreateBillingClient(_billing).client, locks);

        var refreshed = await service.RefreshCustomerInfoAsync(TenantId);

        refreshed.Should().Be(((CustomerInfo?)null, false), "billing was not asked, so it did not answer");
        lockCalls.Calls.Should().ContainSingle();
        _billing.CallCount.Should().Be(callsBefore);
        (await service.GetCustomerInfoAsync(TenantId)).Should().NotBeNull("the customer known before stays").And
            .Match<CustomerInfo>(customer => customer.Email == "owner@example.com");
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("""{"Message":"maintenance"}""")]
    [InlineData("""{ "Message": "error: something went wrong" }""")]
    public async Task RefreshCustomerInfoAsync_AnswerWithoutACustomer_IsNoAnswerAndKeepsTheCachedCustomer(string body)
    {
        _billingAnswer = () => Customer(delayed: true);
        await _tariffService.GetCustomerInfoAsync(TenantId, refresh: true);
        await ShouldHaveSentChangeTariffAsync();

        _billingAnswer = () => Reply(HttpStatusCode.OK, body);
        var callsBefore = _billing.CallCount;
        (await _tariffService.RefreshCustomerInfoAsync(TenantId)).Should().Be(((CustomerInfo?)null, false));

        _billing.CallCount.Should().BeGreaterThan(callsBefore);
        (await _tariffService.GetCustomerInfoAsync(TenantId)).Should().NotBeNull("the body names no customer and does not say there is none").And
            .Match<CustomerInfo>(customer => customer.Email == "owner@example.com");
        (await RememberedAsync()).Should().BeTrue("the last answer about the payment method stays");
    }

    [Theory]
    [InlineData("no customer")]
    [InlineData("no payment method")]
    [InlineData("delayed")]
    [InlineData("card")]
    public async Task RefreshCustomerInfoAsync_LockCannotBeReleased_KeepsTheAnswerOfBilling(string answer)
    {
        // The card known before must not decide once billing has answered, whatever becomes of the lock after that
        await _hybridCache.SetAsync(TariffService.GetBillingCustomerCacheKey(TenantId), CachedCustomer(delayed: false), TimeSpan.FromMinutes(10),
            token: TestContext.Current.CancellationToken);
        _billingAnswer = AnswerOf(answer);
        var service = CreateService(_hybridCache, CreateBillingClient(_billing).client, new UnreleasableLockProvider());

        var (customer, answered) = await service.RefreshCustomerInfoAsync(TenantId);

        ShouldBeTheAnswer(customer, answered, answer);
    }

    [Theory]
    [InlineData("no customer")]
    [InlineData("no payment method")]
    [InlineData("delayed")]
    [InlineData("card")]
    public async Task RefreshCustomerInfoAsync_AnswerCannotBeCached_KeepsTheAnswerOfBilling(string answer)
    {
        var key = TariffService.GetBillingCustomerCacheKey(TenantId);
        await _hybridCache.SetAsync(key, CachedCustomer(delayed: false), TimeSpan.FromMinutes(10), token: TestContext.Current.CancellationToken);
        var (cache, _) = RecordingProxy<IFusionCache>.Create(_hybridCache, (method, args) =>
        {
            if (method.Name == nameof(IFusionCache.SetAsync) && Equals(args[0], key))
            {
                throw new InvalidOperationException("The cache does not take the customer");
            }
        });
        _billingAnswer = AnswerOf(answer);
        var service = CreateService(cache, CreateBillingClient(_billing).client, new InMemoryLockProvider());

        var (customer, answered) = await service.RefreshCustomerInfoAsync(TenantId);

        ShouldBeTheAnswer(customer, answered, answer);
        (await RememberedAsync()).Should().Be(answer == "delayed", "the answer about the payment method is remembered all the same");
    }

    [Fact]
    public async Task GetCustomerInfoAsync_EarlierAnswerCannotBeRead_KeepsTheNewAnswerAndTellsTheClients()
    {
        // A card is remembered and billing answers card again, so only a failed read of the earlier answer can tell the
        // clients: whether the answer changed is unknown, and they read the tariff again rather than keep a stale one
        var key = TariffService.GetDelayedPaymentMethodCacheKey(TenantId);
        await _hybridCache.SetAsync(key, false, TimeSpan.FromDays(GraceDays + 1), token: TestContext.Current.CancellationToken);
        var (cache, _) = RecordingProxy<IFusionCache>.Create(_hybridCache, (method, args) =>
        {
            if (method.Name == nameof(IFusionCache.GetOrDefaultAsync) && Equals(args[0], key))
            {
                throw new InvalidOperationException("The distributed cache does not answer");
            }
        });
        var service = CreateService(cache, CreateBillingClient(_billing).client, new InMemoryLockProvider());
        _billingAnswer = () => Customer(delayed: false);

        await service.GetCustomerInfoAsync(TenantId, refresh: true);

        (await RememberedAsync()).Should().BeFalse("the new answer is still kept");
        await ShouldHaveSentChangeTariffAsync();
    }

    [Fact]
    public async Task GetCustomerInfoAsync_DistributedCacheFailsOnTheRead_TellsTheClients()
    {
        // FusionCache takes a failing distributed level for a missing value unless asked to report it: a missing value
        // would read as a card, and a portal whose card answer is repeated would not tell its clients
        using var cache = new FusionCache(new FusionCacheOptions());
        cache.SetupDistributedCache(new FailingDistributedCache(), new FusionCacheSystemTextJsonSerializer());
        var service = CreateService(cache, CreateBillingClient(_billing).client, new InMemoryLockProvider());
        _billingAnswer = () => Customer(delayed: false);

        await service.GetCustomerInfoAsync(TenantId, refresh: true);

        await ShouldHaveSentChangeTariffAsync();
    }

    [Fact]
    public async Task IsDelayedPaymentMethodAsync_ReadOfACachedTariff_UsesTheCachedCustomerWithoutAskingBilling()
    {
        // A customer cached with no answer remembered: the previous version cached it, or the answer has expired
        await _hybridCache.SetAsync(TariffService.GetBillingCustomerCacheKey(TenantId), CachedCustomer(delayed: true), TimeSpan.FromMinutes(10),
            token: TestContext.Current.CancellationToken);
        _billingAnswer = () => Customer(delayed: false);

        (await _tariffService.IsDelayedPaymentMethodAsync(TenantId)).Should().BeTrue("the customer known now decides");

        _billing.CallCount.Should().Be(0, "a read of a cached tariff never waits for billing");
        (await RememberedAsync()).Should().BeNull();
    }

    [Fact]
    public async Task IsDelayedPaymentMethodAsync_ReadOfACachedTariffWithNothingKnown_IsFalseWithoutAskingBilling()
    {
        _billingAnswer = () => Customer(delayed: true);

        (await _tariffService.IsDelayedPaymentMethodAsync(TenantId)).Should().BeFalse();

        _billing.CallCount.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetTariffAsync_CachedTariffInTheGracePeriod_DecidesByTheLastAnswerWithoutAskingBilling(bool cachedWhileWaitingForTheLock)
    {
        // The payment gate reads the tariff on every request: a cached one, found before the tariff lock or by a reader
        // that waited for another to fill it, never asks billing for the customer nor takes the customer lock
        await _hybridCache.SetAsync(TariffService.GetDelayedPaymentMethodCacheKey(TenantId), true, TimeSpan.FromDays(GraceDays + 1),
            token: TestContext.Current.CancellationToken);
        _billingAnswer = () => Customer(delayed: false);
        var tariffKey = TariffService.GetTariffCacheKey(TenantId);

        if (!cachedWhileWaitingForTheLock)
        {
            await _hybridCache.SetAsync(tariffKey, LapsedTariff(), TimeSpan.FromMinutes(5), token: TestContext.Current.CancellationToken);
        }

        var (locks, lockCalls) = RecordingProxy<IDistributedLockProvider>.Create(new InMemoryLockProvider(),
            (_, _) => _hybridCache.Set(tariffKey, LapsedTariff(), TimeSpan.FromMinutes(5)));
        var service = CreateService(_hybridCache, CreateBillingClient(_billing).client, locks);

        var tariff = await service.GetTariffAsync(TenantId);

        tariff.State.Should().Be(TariffState.Delay);
        tariff.DelayedPaymentMethod.Should().BeTrue("the last answer of billing decides");
        tariff.IsRestricted.Should().BeFalse();
        _billing.CallCount.Should().Be(0, "a read of a cached tariff never waits for billing");
        lockCalls.Calls.Select(call => (string)call.Args[0]!).Should().Equal(cachedWhileWaitingForTheLock ? new[] { tariffKey + "_lock" } : []);
    }

    [Fact]
    public async Task IsDelayedPaymentMethodAsync_BillingNotConfigured_IsFalseWithoutTakingTheLock()
    {
        var (locks, lockCalls) = RecordingProxy<IDistributedLockProvider>.Create(null);
        var service = CreateService(_hybridCache, BuildProvider().GetRequiredService<BillingClient>(), locks);

        (await service.IsDelayedPaymentMethodAsync(TenantId, askBilling: true)).Should().BeFalse();

        lockCalls.Calls.Should().BeEmpty("a portal on an installation without billing takes no lock on a tariff read");
    }

    [Fact]
    public async Task GetCustomerInfoAsync_DelayedAnswer_IsKeptForTheGraceDaysPlusOne()
    {
        var (cache, cacheCalls) = RecordingProxy<IFusionCache>.Create(_hybridCache);
        var service = CreateService(cache, CreateBillingClient(_billing).client, new InMemoryLockProvider());
        _billingAnswer = () => Customer(delayed: true);

        await service.GetCustomerInfoAsync(TenantId, refresh: true);

        var write = cacheCalls.Calls.Single(call => call.Method.Name == nameof(IFusionCache.SetAsync)
                                                    && Equals(call.Args[0], TariffService.GetDelayedPaymentMethodCacheKey(TenantId)));
        write.Args.OfType<FusionCacheEntryOptions>().Single().Duration.Should().Be(TimeSpan.FromDays(GraceDays + 1));
    }

    [Theory]
    [InlineData(GraceDays, GraceDays + 1)]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(int.MaxValue, TariffService.MaxDelayedPaymentMethodGraceDays + 1)]
    public void GetDelayedPaymentMethodCacheDuration_GraceDays_KeepsTheAnswerOneDayLongerWithinBounds(int paymentDelay, int days)
    {
        TariffService.GetDelayedPaymentMethodCacheDuration(paymentDelay).Should().Be(TimeSpan.FromDays(days));
    }

    [Theory]
    [InlineData(null, false, false)]
    [InlineData(null, true, true)]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    public void DelayedPaymentMethodChanged_KnownAndNewAnswer_NoEarlierAnswerCountsAsCard(bool? known, bool delayed, bool changed)
    {
        TariffService.DelayedPaymentMethodChanged(known, delayed).Should().Be(changed);
    }

    // How billing answers the customer request; IsDelayedPaymentMethod is true for SEPA and false for a card.
    private static StubResponse Customer(bool delayed)
    {
        return Reply(HttpStatusCode.OK,
            $$"""{"PortalId":"{{PaymentRegion}}{{TenantId}}","PaymentMethodStatus":1,"PaymentMethodType":"{{(delayed ? "sepa_debit" : "card")}}","IsDelayedPaymentMethod":{{(delayed ? "true" : "false")}},"Email":"owner@example.com"}""");
    }

    private static Func<StubResponse> AnswerOf(string answer)
    {
        return answer switch
        {
            "no customer" => () => Reply(HttpStatusCode.OK, """{"Message":"error: cannot find portal"}"""),
            "no payment method" => () => Reply(HttpStatusCode.OK, $$"""{"PortalId":"{{PaymentRegion}}{{TenantId}}","PaymentMethodStatus":0,"Email":"owner@example.com"}"""),
            _ => () => Customer(delayed: answer == "delayed")
        };
    }

    // The customer billing answered with decides on the top-up of a renewal, not the card known before
    private static void ShouldBeTheAnswer(CustomerInfo? customer, bool answered, string answer)
    {
        answered.Should().BeTrue("billing answered before the failure");
        (customer == null).Should().Be(answer == "no customer");
        WalletRenewalRules.AllowsTopUp(WalletRenewalRules.CustomerAfterRefresh(CachedCustomer(delayed: false), customer, answered)).Should().Be(answer == "card");
    }

    private static CustomerInfo CachedCustomer(bool delayed)
    {
        return new CustomerInfo
        {
            PortalId = $"{PaymentRegion}{TenantId}",
            PaymentMethodStatus = PaymentMethodStatus.Set,
            PaymentMethodType = delayed ? "sepa_debit" : "card",
            IsDelayedPaymentMethod = delayed,
            Email = "owner@example.com"
        };
    }

    // A distributed level that is out of reach: every call fails at once, as with a refused connection.
    private sealed class FailingDistributedCache : IDistributedCache
    {
        public byte[]? Get(string key) => throw new InvalidOperationException("The distributed cache does not answer");
        public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => throw new InvalidOperationException("The distributed cache does not answer");
        public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => throw new InvalidOperationException("The distributed cache does not answer");
        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default) => throw new InvalidOperationException("The distributed cache does not answer");
        public void Refresh(string key) => throw new InvalidOperationException("The distributed cache does not answer");
        public Task RefreshAsync(string key, CancellationToken token = default) => throw new InvalidOperationException("The distributed cache does not answer");
        public void Remove(string key) => throw new InvalidOperationException("The distributed cache does not answer");
        public Task RemoveAsync(string key, CancellationToken token = default) => throw new InvalidOperationException("The distributed cache does not answer");
    }

    // A lock store that goes out of reach while the lock is held: the lock is given, and its release fails.
    private sealed class UnreleasableLockProvider : IDistributedLockProvider
    {
        public Task<IDistributedLockHandle> TryAcquireFairLockAsync(string resource, TimeSpan timeout = default, bool throwIfNotAcquired = true, CancellationToken cancellationToken = default) => Task.FromResult<IDistributedLockHandle>(new Handle());
        public Task<IDistributedLockHandle> TryAcquireLockAsync(string resource, TimeSpan timeout = default, bool throwIfNotAcquired = true, CancellationToken cancellationToken = default) => Task.FromResult<IDistributedLockHandle>(new Handle());

        private sealed class Handle : IDistributedLockHandle
        {
            public void Dispose() => throw new InvalidOperationException("The lock store does not answer");
            public ValueTask DisposeAsync() => throw new InvalidOperationException("The lock store does not answer");
            public ValueTask ReleaseAsync() => throw new InvalidOperationException("The lock store does not answer");
        }
    }

    // A plan with a quota of its own that lapsed two days ago: inside the grace days, and computed without a database.
    private static Tariff LapsedTariff()
    {
        return new Tariff { Id = 1, DueDate = DateTime.UtcNow.Date.AddDays(-2), Quotas = [new ASC.Core.Billing.Quota(-3, 10)] };
    }

    private TariffService CreateService(IFusionCache cache, BillingClient billingClient, IDistributedLockProvider lockProvider)
    {
        return CreateTariffService(
            billingClient: billingClient,
            hybridCache: cache,
            coreSettings: CreateCoreSettings(PaymentRegion),
            configuration: _configuration,
            serviceProvider: _serviceProvider,
            distributedLockProvider: lockProvider,
            coreBaseSettings: new CoreBaseSettings(_configuration));
    }

    private static StubResponse Failure()
    {
        return Reply(HttpStatusCode.InternalServerError, "{}");
    }

    private async Task<bool?> RememberedAsync()
    {
        return await _hybridCache.GetOrDefaultAsync<bool?>(TariffService.GetDelayedPaymentMethodCacheKey(TenantId),
            token: TestContext.Current.CancellationToken);
    }

    private Task ShouldHaveSentChangeTariffAsync()
    {
        _socketChannel.Reader.TryRead(out var queued).Should().BeTrue("a change of the answer tells the clients to read the tariff again");
        $"{queued!.Hub}/{queued.Method}".Should().Be("files/change-tariff");
        Encoding.UTF8.GetString(queued.Body).Should().Be($$"""{"room":"{{TenantId}}-quota"}""");

        return Task.CompletedTask;
    }
}
