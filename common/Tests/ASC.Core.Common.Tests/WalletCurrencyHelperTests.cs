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
/// <see cref="WalletCurrencyHelper"/> over a stubbed tariff service: what decides about money fails with the accounting
/// service, what only shows a price falls back to the base price.
/// </summary>
public class WalletCurrencyHelperTests
{
    private const int TenantId = 1;

    [Theory]
    [InlineData("US")]
    [InlineData("DE")]
    public async Task GetWalletCurrency_PortalWithAnAccount_IsTheCurrencyOfTheAccount(string country)
    {
        var helper = CreateHelper(country, Balance("GBP"), OpenCurrencies("USD", "EUR"));

        (await helper.GetWalletCurrencyAsync(TenantId, TestContext.Current.CancellationToken)).Should().Be("GBP");
    }

    [Theory]
    [InlineData("DE", new[] { "USD", "EUR" }, "EUR")]
    [InlineData("US", new[] { "USD", "EUR" }, "USD")]
    [InlineData("JP", new[] { "USD", "EUR" }, "USD")]
    [InlineData("DE", new[] { "USD" }, "USD")]
    [InlineData("DE", null, "USD")]
    public async Task GetWalletCurrency_NoAccount_IsTheRegionsWhenOpenElseTheDefault(string country, string[]? open, string expected)
    {
        var helper = CreateHelper(country, Balance(null), OpenCurrencies(open));

        (await helper.GetWalletCurrencyAsync(TenantId, TestContext.Current.CancellationToken)).Should().Be(expected);
    }

    [Fact]
    public async Task GetWalletCurrency_BalanceOrCurrenciesCannotBeRead_Throws()
    {
        var withoutBalance = CreateHelper("DE", BalanceFails(), OpenCurrencies("USD", "EUR"));
        var withoutCurrencies = CreateHelper("DE", Balance(null), Answer("GetAccountingAccountCurrenciesAsync", _ => Task.FromException<List<string>>(Failure())));

        await Assert.ThrowsAsync<AccountingException>(() => withoutBalance.GetWalletCurrencyAsync(TenantId, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<AccountingException>(() => withoutCurrencies.GetWalletCurrencyAsync(TenantId, TestContext.Current.CancellationToken));
    }

    // The quota was priced at 10 USD an hour ago; the service charges 12 USD now.
    [Theory]
    [InlineData("USD", 36)]
    [InlineData("EUR", 18)]
    public async Task GetWalletAmount_BasePriceHasChanged_CountsTheOneReadNow(string currency, decimal expected)
    {
        var helper = CreateHelper(Prices(("USD", 12m)), Rate(0.5m));

        (await helper.GetWalletAmountAsync(Backup(), 3, currency, TestContext.Current.CancellationToken)).Should().Be(expected);
    }

    // The quota still holds its stored price of 10 USD: the wallet must not be topped up by it.
    [Theory]
    [InlineData("USD", null)]
    [InlineData("EUR", null)]
    [InlineData("USD", "EUR")]
    public async Task GetWalletAmount_ServiceNotPriced_ThrowsInsteadOfTheStoredPrice(string walletCurrency, string? pricedIn)
    {
        var helper = CreateHelper(pricedIn == null ? Prices() : Prices((pricedIn, 9m)), Rate(0.5m));

        var exception = await Assert.ThrowsAsync<WalletServiceNotPricedException>(() => helper.GetWalletAmountAsync(Backup(), 3, walletCurrency, TestContext.Current.CancellationToken));

        exception.ServiceFailed.Should().BeTrue("the API answers 502");
    }

    [Fact]
    public async Task GetWalletAmount_FreeService_IsZero()
    {
        (await CreateHelper(Prices(("USD", 0m))).GetWalletAmountAsync(Backup(), 3, "USD", TestContext.Current.CancellationToken)).Should().Be(0m);
    }

    // The stubs never answer, so without the token on the read this test would end with a timeout.
    [Theory]
    [InlineData("ReadWalletServicePricesAsync")]
    [InlineData("GetAccountingExchangeRateAsync")]
    public async Task GetWalletAmount_Cancelled_StopsWaitingForTheRead(string silent)
    {
        var helper = CreateHelper(
            silent == "ReadWalletServicePricesAsync"
                ? Answer(silent, _ => new TaskCompletionSource<Dictionary<string, decimal>>().Task)
                : Prices(("USD", 10m)),
            Answer("GetAccountingExchangeRateAsync", _ => new TaskCompletionSource<AccountingExchangeRate>().Task));
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => helper.GetWalletAmountAsync(Backup(), 3, "EUR", stop.Token)
            .WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task GetWalletAmount_PriceInTheCurrency_AsksByTheServiceNameAndTakesIt()
    {
        string? asked = null;
        var helper = CreateHelper(Answer("ReadWalletServicePricesAsync", args =>
        {
            asked = (string)args![0]!;

            return Task.FromResult(new Dictionary<string, decimal> { ["USD"] = 10m, ["EUR"] = 9m });
        }));

        (await helper.GetWalletAmountAsync(Backup(), 3, "EUR", TestContext.Current.CancellationToken)).Should().Be(27m);
        asked.Should().Be("backup", "the accounting service knows the service by its name, not by the product of the billing service");
    }

    [Fact]
    public async Task GetWalletAmount_NoPriceInTheCurrency_ConvertsTheBasePriceRoundedUp()
    {
        var helper = CreateHelper(Prices(("USD", 10m)), Rate(0.90001m));

        (await helper.GetWalletAmountAsync(Backup(), 3, "EUR", TestContext.Current.CancellationToken)).Should().Be(27.01m);
    }

    [Fact]
    public async Task GetWalletAmount_CurrencyUnknownToTheService_IsABillingRefusal()
    {
        var helper = CreateHelper(Prices(("USD", 10m)), Rate(null));

        await Assert.ThrowsAsync<WalletCurrencyNotConvertedException>(() => helper.GetWalletAmountAsync(Backup(), 3, "EUR", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task GetWalletAmount_PriceCannotBeRead_ThrowsInsteadOfConverting()
    {
        var helper = CreateHelper(Answer("ReadWalletServicePricesAsync", _ => Task.FromException<Dictionary<string, decimal>>(Failure())), Rate(0.9m));

        await Assert.ThrowsAsync<AccountingException>(() => helper.GetWalletAmountAsync(Backup(), 3, "EUR", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task GetShownPrices_BalanceCannotBeRead_ShowsTheBasePrices()
    {
        var prices = await CreateHelper(BalanceFails(), Answer("ReadProductPriceInfoAsync", _ => Task.FromResult(BackupPrices()))).GetShownPricesAsync(TenantId, [Backup()]);

        prices.Should().ContainSingle().Which.Value.Should().Be(new WalletPrice(10m, "USD", "$"));
    }

    // The account is not cached, so a page asks for it only when it can change a price.
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task GetShownPrices_AccountIsReadOnlyForAPriceInAnotherCurrency(bool pricedInEuro, int expected)
    {
        var reads = 0;
        var prices = BackupPrices();

        if (!pricedInEuro)
        {
            prices.Item1["backup"].Remove("EUR");
        }

        var helper = CreateHelper(Answer("ReadProductPriceInfoAsync", _ => Task.FromResult(prices)), Answer("ReadCustomerBalanceAsync", _ =>
        {
            reads++;

            return Task.FromResult(new Balance { AccountCurrency = "USD" });
        }));

        var shown = await helper.GetShownPricesAsync(TenantId, [Backup()]);

        shown.Should().ContainSingle().Which.Value.Should().Be(new WalletPrice(10m, "USD", "$"));
        reads.Should().Be(expected);
    }

    // The stub never answers the named read, so without the limit on it this test would end with a timeout.
    [Theory]
    [InlineData("ReadCustomerBalanceAsync", "USD", "$")]
    [InlineData("ReadProductPriceInfoAsync", "USD", "$")]
    [InlineData("GetAllAccountingCurrenciesAsync", "EUR", "EUR")]
    public async Task GetShownPrices_OneReadIsNeverAnswered_ShowsWhatIsKnownAfterTheLimit(string silent, string currency, string symbol)
    {
        var answers = new Dictionary<string, Func<object?[]?, object?>>
        {
            ["ReadCustomerBalanceAsync"] = _ => Task.FromResult(new Balance { AccountCurrency = "EUR" }),
            ["ReadProductPriceInfoAsync"] = _ => Task.FromResult(BackupPrices()),
            ["GetAllAccountingCurrenciesAsync"] = _ => Task.FromResult(new List<Currency> { new() { Id = 2, Code = "EUR", Symbol = "€" } })
        };

        answers[silent] = args => silent switch
        {
            "ReadCustomerBalanceAsync" => NeverAnswersAsync((CancellationToken)args![1]!),
            "ReadProductPriceInfoAsync" => PricesNeverAnsweredAsync((CancellationToken)args![2]!),
            _ => new TaskCompletionSource<List<Currency>>().Task
        };

        var helper = CreateHelper([.. answers.Select(a => (a.Key, a.Value))]);

        var prices = await helper.GetShownPricesAsync(TenantId, [Backup()]).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        var price = prices.Should().ContainSingle().Which.Value;
        price.Currency.Should().Be(currency);
        price.CurrencySymbol.Should().Be(symbol);
    }

    // Together the two reads take longer than the limit of 5 s, each of them less: a slow account costs the prices nothing.
    [Fact]
    public async Task GetShownPrices_SlowAccount_LeavesThePricesTheirOwnLimit()
    {
        var helper = CreateHelper(
            Answer("ReadCustomerBalanceAsync", args => EuroAccountAfterAsync(TimeSpan.FromSeconds(3), (CancellationToken)args![1]!)),
            Answer("ReadProductPriceInfoAsync", args => BackupPricesAfterAsync(TimeSpan.FromSeconds(3), (CancellationToken)args![2]!)),
            Answer("GetAllAccountingCurrenciesAsync", _ => Task.FromResult(new List<Currency>())));

        var prices = await helper.GetShownPricesAsync(TenantId, [Backup()]);

        prices.Should().ContainSingle().Which.Value.Currency.Should().Be("EUR");
    }

    // The prices are the same for every portal, so the page of another one does not wait for the silent service again.
    [Fact]
    public async Task GetShownPrices_PricesNeverAnswered_AreAskedAndLoggedOnce()
    {
        var reads = 0;
        var logger = new CountingLogger();
        var helper = CreateHelper("US", logger, Balance("EUR"), Answer("ReadProductPriceInfoAsync", args =>
        {
            reads++;

            return PricesNeverAnsweredAsync((CancellationToken)args![2]!);
        }));

        await helper.GetShownPricesAsync(TenantId, [Backup()]);
        await helper.GetShownPricesAsync(TenantId + 1, [Backup()]);

        reads.Should().Be(1);
        logger.Warnings.Should().Be(1);
    }

    // A service that is down fails every portal that opens a page: one line a minute, not one per portal.
    [Fact]
    public async Task GetShownPrices_ServiceIsDown_LogsOnceForAllPortals()
    {
        var logger = new CountingLogger();
        var helper = CreateHelper("US", logger,
            Answer("ReadCustomerBalanceAsync", _ => Task.FromException<Balance>(new AccountingTransportException("no answer", null))),
            Answer("ReadProductPriceInfoAsync", _ => Task.FromResult(BackupPrices())));

        await helper.GetShownPricesAsync(TenantId, [Backup()]);
        await helper.GetShownPricesAsync(TenantId + 1, [Backup()]);
        await helper.FindShownAccountCurrencyAsync(TenantId + 2);

        logger.Warnings.Should().Be(1);
    }

    // A failure about one portal is not the service's: each is logged.
    [Fact]
    public async Task FindShownAccountCurrency_PortalsRefused_LogsEach()
    {
        var logger = new CountingLogger();
        var helper = CreateHelper("US", logger, BalanceFails());

        await helper.FindShownAccountCurrencyAsync(TenantId);
        await helper.FindShownAccountCurrencyAsync(TenantId + 1);

        logger.Warnings.Should().Be(2);
    }

    // The rate rises from 0.5 to 0.6 while the wallet is topped up: 10 USD cost 5 EUR before it and 6 EUR after.
    [Theory]
    [InlineData(0.5, new[] { 5.0 })]
    [InlineData(0.4, new[] { 5.0 })]
    [InlineData(0.6, new[] { 5.0, 6.0 })]
    public async Task EnsureWalletAmount_RateMovedDuringTheTopUp_CoversWhatIsChargedNow(double rateAfter, double[] expected)
    {
        var ensured = new List<decimal>();
        var helper = CreateHelper(Prices(("USD", 10m)), Rate((decimal)rateAfter));

        var covered = await helper.EnsureWalletAmountAsync(Backup(), 1, "EUR", 5m, amount =>
        {
            ensured.Add(amount);

            return Task.FromResult(true);
        }, TestContext.Current.CancellationToken);

        covered.Should().BeTrue();
        ensured.Should().Equal(expected.Select(amount => (decimal)amount));
    }

    [Fact]
    public async Task EnsureWalletAmount_WalletStaysShort_IsNotCovered()
    {
        var helper = CreateHelper(Prices(("USD", 10m)), Rate(0.6m));

        (await helper.EnsureWalletAmountAsync(Backup(), 1, "EUR", 5m, _ => Task.FromResult(false), TestContext.Current.CancellationToken)).Should().BeFalse();
        (await helper.EnsureWalletAmountAsync(Backup(), 1, "EUR", 5m, amount => Task.FromResult(amount < 6m), TestContext.Current.CancellationToken)).Should().BeFalse();
    }

    // The money is in the wallet by then, and most likely enough: the payment decides, not the second read.
    [Fact]
    public async Task EnsureWalletAmount_AmountCannotBeReadAgain_KeepsTheKnownOne()
    {
        var logger = new CountingLogger();
        var helper = CreateHelper("US", logger, Answer("ReadWalletServicePricesAsync", _ => Task.FromException<Dictionary<string, decimal>>(Failure())));

        (await helper.EnsureWalletAmountAsync(Backup(), 1, "EUR", 5m, _ => Task.FromResult(true), TestContext.Current.CancellationToken)).Should().BeTrue();

        logger.Warnings.Should().Be(1);
    }

    // Two pages opened during a failure: the service is asked and the failure is logged once for both.
    [Fact]
    public async Task GetShownPrices_RepeatedDuringAFailure_AsksAndLogsOnce()
    {
        var reads = 0;
        var logger = new CountingLogger();
        var helper = CreateHelper("US", logger, Answer("ReadCustomerBalanceAsync", _ =>
        {
            reads++;

            return Task.FromException<Balance>(Failure());
        }), Answer("ReadProductPriceInfoAsync", _ => Task.FromResult(BackupPrices())));

        await helper.GetShownPricesAsync(TenantId, [Backup()]);
        await helper.GetShownPricesAsync(TenantId, [Backup()]);
        await helper.FindShownAccountCurrencyAsync(TenantId);

        reads.Should().Be(1);
        logger.Warnings.Should().Be(1);

        await helper.GetShownPricesAsync(TenantId + 1, [Backup()]);

        reads.Should().Be(2, "the failure of one portal is not the failure of another");
    }

    [Fact]
    public async Task GetShownCurrencyCodes_AreByTheIdOfTheCurrency()
    {
        var helper = CreateHelper(Answer("GetAllAccountingCurrenciesAsync", _ => Task.FromResult(new List<Currency> { new() { Id = 2, Code = "EUR" } })));

        (await helper.GetShownCurrencyCodesAsync()).Should().Equal(new Dictionary<int, string> { [2] = "EUR" });
    }

    [Fact]
    public async Task GetShownCurrencyCodes_RepeatedDuringAFailure_AsksOnce()
    {
        var reads = 0;
        var helper = CreateHelper(Answer("GetAllAccountingCurrenciesAsync", _ =>
        {
            reads++;

            return Task.FromException<List<Currency>>(Failure());
        }));

        (await helper.GetShownCurrencyCodesAsync()).Should().BeEmpty();
        (await helper.GetShownCurrencyCodesAsync()).Should().BeEmpty();

        reads.Should().Be(1);
    }

    [Fact]
    public async Task GetWalletCurrency_AfterAFailedShownRead_AsksTheServiceAgain()
    {
        var fails = true;
        var helper = CreateHelper(Answer("ReadCustomerBalanceAsync", _ => fails
            ? Task.FromException<Balance>(Failure())
            : Task.FromResult(new Balance { AccountCurrency = "EUR" })));

        await helper.GetShownPricesAsync(TenantId, [Backup()]);
        fails = false;

        (await helper.GetWalletCurrencyAsync(TenantId, TestContext.Current.CancellationToken)).Should().Be("EUR");
    }

    [Fact]
    public async Task GetShownPrices_NoWalletServices_AsksForNothing()
    {
        (await CreateHelper().GetShownPricesAsync(TenantId, [new TenantQuota(-1)])).Should().BeEmpty();
    }

    [Fact]
    public async Task FindShownAccountCurrency_NoAccountOrAFailure_IsUnknown()
    {
        (await CreateHelper(Balance("EUR")).FindShownAccountCurrencyAsync(TenantId)).Should().Be("EUR");
        (await CreateHelper(Balance(null)).FindShownAccountCurrencyAsync(TenantId)).Should().BeNull();
        (await CreateHelper(BalanceFails()).FindShownAccountCurrencyAsync(TenantId)).Should().BeNull();
    }

    // DocsCloud passes the product to the subscription calls of the billing service, so the two IDs stay apart.
    [Fact]
    public void GetPriceId_ServiceWithAProduct_IsTheServiceName()
    {
        Backup().GetPriceId().Should().Be("backup");
        Backup().GetPaymentId().Should().Be("1011");
        new TenantQuota(-3) { Wallet = true, ProductId = "1013" }.GetPriceId().Should().Be("1013");
        new TenantQuota(-4) { ProductId = "1001", ServiceName = "plan" }.GetPriceId().Should().Be("1001");
    }

    internal static TenantQuota Backup()
    {
        return new TenantQuota(-2)
        {
            Wallet = true, ProductId = "1011", ServiceName = "backup", Price = 10m, PriceISOCurrencySymbol = "USD", PriceCurrencySymbol = "$"
        };
    }

    private static (Dictionary<string, Dictionary<string, decimal>>, IReadOnlyList<Exception>) BackupPrices()
    {
        return (new Dictionary<string, Dictionary<string, decimal>> { ["backup"] = new() { ["USD"] = 10m, ["EUR"] = 9m } }, []);
    }

    private static async Task<Balance> NeverAnswersAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);

        return new Balance();
    }

    // As the real read: the end of the wait is the failure of the service that has not answered.
    private static async Task<(Dictionary<string, Dictionary<string, decimal>>, IReadOnlyList<Exception>)> PricesNeverAnsweredAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }
        catch (OperationCanceledException e)
        {
            return ([], [e]);
        }

        return ([], []);
    }

    private static async Task<(Dictionary<string, Dictionary<string, decimal>>, IReadOnlyList<Exception>)> BackupPricesAfterAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        await Task.Delay(delay, cancellationToken);

        return BackupPrices();
    }

    private static async Task<Balance> EuroAccountAfterAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        await Task.Delay(delay, cancellationToken);

        return new Balance { AccountCurrency = "EUR" };
    }

    private static AccountingException Failure()
    {
        return new AccountingException("the accounting service failed");
    }

    private static (string, Func<object?[]?, object?>) Answer(string member, Func<object?[]?, object?> answer)
    {
        return (member, answer);
    }

    private static (string, Func<object?[]?, object?>) Balance(string? currency)
    {
        return Answer("ReadCustomerBalanceAsync", _ => Task.FromResult(currency == null ? null! : new Balance { AccountCurrency = currency }));
    }

    private static (string, Func<object?[]?, object?>) BalanceFails()
    {
        return Answer("ReadCustomerBalanceAsync", _ => Task.FromException<Balance>(Failure()));
    }

    private static (string, Func<object?[]?, object?>) OpenCurrencies(params string[]? currencies)
    {
        return Answer("GetAccountingAccountCurrenciesAsync", _ => Task.FromResult(currencies?.ToList()!));
    }

    private static (string, Func<object?[]?, object?>) Prices(params (string Currency, decimal Price)[] prices)
    {
        return Answer("ReadWalletServicePricesAsync", _ => Task.FromResult(prices.ToDictionary(p => p.Currency, p => p.Price)));
    }

    // The rate from USD to EUR; the opposite rate is another one, so the order of the two is checked.
    private static (string, Func<object?[]?, object?>) Rate(decimal? rate)
    {
        return Answer("GetAccountingExchangeRateAsync", args =>
        {
            args![0].Should().Be("USD");
            args[1].Should().Be("EUR");

            return Task.FromResult(rate == null ? null! : new AccountingExchangeRate { Rate = rate.Value });
        });
    }

    private static WalletCurrencyHelper CreateHelper(params (string Member, Func<object?[]?, object?> Answer)[] answers)
    {
        return CreateHelper("US", answers);
    }

    private static WalletCurrencyHelper CreateHelper(string country, params (string Member, Func<object?[]?, object?> Answer)[] answers)
    {
        return CreateHelper(country, NullLogger<WalletCurrencyHelper>.Instance, answers);
    }

    // The country of the request decides the region, so neither the portal nor its owner is read.
    private static WalletCurrencyHelper CreateHelper(string country, ILogger<WalletCurrencyHelper> logger, params (string Member, Func<object?[]?, object?> Answer)[] answers)
    {
        var members = answers.ToDictionary(a => a.Member, a => a.Answer);
        members["GetSupportedAccountingCurrencies"] = _ => new List<string> { "USD" };

        return CreateHelper(StubProxy<ITariffService>.Create(members), country, logger);
    }

    internal static WalletCurrencyHelper CreateHelper(ITariffService tariffService, string country = "US", ILogger<WalletCurrencyHelper>? logger = null)
    {
        var context = new DefaultHttpContext();
        context.Request.QueryString = new QueryString("?country=" + country);
        var accessor = new HttpContextAccessor { HttpContext = context };
        var region = new RegionHelper(null!, accessor, new GeolocationHelper(null, NullLogger<GeolocationHelper>.Instance, accessor, null), null!);

        return new WalletCurrencyHelper(tariffService, null!, region, MemoryCacheProvider(), new WalletReadWarnings(), logger ?? NullLogger<WalletCurrencyHelper>.Instance);
    }

    // The memory cache as AddMemoryCache registers it without Redis; one per helper, so no test reads another's entry.
    private static IFusionCacheProvider MemoryCacheProvider()
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddMemoryCache((IConnectionMultiplexer)null!);

        return services.BuildServiceProvider().GetRequiredService<IFusionCacheProvider>();
    }

    private sealed class CountingLogger : ILogger<WalletCurrencyHelper>
    {
        public int Warnings { get; private set; }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                Warnings++;
            }
        }
    }
}
