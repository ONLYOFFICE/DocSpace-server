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
/// The reads of <see cref="TariffService"/> that a payment is decided on: a failure of the accounting service is thrown,
/// not answered as a missing account, price or rate, and is not remembered.
/// </summary>
public class TariffServiceStrictReadTests
{
    private const int TenantId = 1;
    private const string BalanceJson = """{"accountNumber":5,"accountCurrency":"EUR","subAccounts":[{"currency":"EUR","amount":7}]}""";

    [Fact]
    public async Task ReadCustomerBalance_AccountingFails_ThrowsAndLeavesNothingInTheCache()
    {
        var failing = true;
        var (service, _) = CreateService(_ => failing ? ServerError() : Reply(HttpStatusCode.OK, BalanceJson));

        await Assert.ThrowsAnyAsync<AccountingException>(() => service.ReadCustomerBalanceAsync(TenantId, TestContext.Current.CancellationToken));

        failing = false;

        // the cached read keeps a failure for ten minutes, so it would answer null here if the strict one had written it
        (await service.GetCustomerBalanceAsync(TenantId))!.AccountCurrency.Should().Be("EUR");
        (await service.ReadCustomerBalanceAsync(TenantId, TestContext.Current.CancellationToken)).AccountCurrency.Should().Be("EUR");
    }

    [Fact]
    public async Task ReadCustomerBalance_PortalIsNotACustomer_IsNull()
    {
        var (service, stub) = CreateService(_ => CustomerNotFound());

        (await service.ReadCustomerBalanceAsync(TenantId, TestContext.Current.CancellationToken)).Should().BeNull();
        stub.CallCount.Should().BePositive();
    }

    [Fact]
    public async Task ReadWalletServicePrices_AccountingFails_ThrowsAndAsksAgain()
    {
        var failing = true;
        var (service, _) = CreateService(_ => failing
            ? ServerError()
            : Reply(HttpStatusCode.OK, """{"collection":[{"name":"backup","priceValue":10,"currency":{"code":"USD"},"prices":[{"currencyCode":"EUR","priceValue":9}]}],"totalQuantity":1}"""));

        await Assert.ThrowsAnyAsync<AccountingException>(() => service.ReadWalletServicePricesAsync("backup"));

        failing = false;

        (await service.ReadWalletServicePricesAsync("backup")).Should().Equal(new Dictionary<string, decimal> { ["USD"] = 10m, ["EUR"] = 9m });
    }

    [Theory]
    [InlineData("[]", false)]
    [InlineData("""[{"currencyId":1,"currencyCode":"USD","priceValue":0,"servicePeriod":"None"}]""", true)]
    [InlineData("""[{"currencyId":2,"currencyCode":"EUR","priceValue":9,"servicePeriod":"None"}]""", false)]
    // an older service keeps one price per service and sends no list: its 0 is that price
    [InlineData("null", true)]
    public async Task ReadWalletServicePrices_ServiceWithoutAPrice_IsNotAFreeOne(string prices, bool priced)
    {
        var (service, _) = CreateService(_ => Reply(HttpStatusCode.OK,
            $$"""{"collection":[{"name":"backup","priceValue":0,"currency":{"code":"USD"},"prices":{{prices}}}],"totalQuantity":1}"""));

        (await service.ReadWalletServicePricesAsync("backup")).ContainsKey("USD").Should().Be(priced);
    }

    // The list read keeps "no price" for its hour; a purchase must see the price as soon as it is set.
    [Fact]
    public async Task ReadWalletServicePrices_NoPriceYet_IsAskedAgain()
    {
        var priced = false;
        var (service, _) = CreateService(_ => Reply(HttpStatusCode.OK, priced
            ? """{"collection":[{"name":"backup","priceValue":10,"currency":{"code":"USD"}}],"totalQuantity":1}"""
            : """{"collection":[],"totalQuantity":0}"""));

        await service.GetProductPriceInfoAsync(true, ["backup"]);
        (await service.ReadWalletServicePricesAsync("backup")).Should().BeEmpty();

        priced = true;

        (await service.ReadWalletServicePricesAsync("backup")).Should().ContainKey("USD");
    }

    [Fact]
    public async Task ReadProductPriceInfo_AccountingIsSilent_KeepsThePricesItAlreadyHas()
    {
        var silent = false;
        var (service, _) = CreateService(_ => silent
            ? ServerError() with { Delay = TimeSpan.FromSeconds(10) }
            : Reply(HttpStatusCode.OK, """{"collection":[{"name":"backup","priceValue":10,"currency":{"code":"USD"}}],"totalQuantity":1}"""));
        await service.GetProductPriceInfoAsync(true, ["backup"]);
        silent = true;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(1));

        var (prices, failures) = await service.ReadProductPriceInfoAsync(true, ["backup", "admin"], limit.Token);

        prices.Should().ContainSingle().Which.Key.Should().Be("backup");
        failures.Should().ContainSingle().Which.Should().BeAssignableTo<OperationCanceledException>();
    }

    // Which service is silent is read from the failure: numeric ids are products of billing.
    [Fact]
    public async Task ReadProductPriceInfo_BillingIsSilent_IsAFailureOfBilling()
    {
        var silent = ServerError() with { Delay = TimeSpan.FromSeconds(10) };
        var (service, _) = CreateService(_ => silent, billing: _ => silent);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(1));

        var (_, failures) = await service.ReadProductPriceInfoAsync(true, ["backup", "1013"], limit.Token);

        failures.Should().HaveCount(2);
        failures.Should().ContainSingle(failure => failure is BillingTransportException);
        failures.Should().ContainSingle(failure => failure is OperationCanceledException);
    }

    // Only the first request is answered, so a price seen later can come from nothing but that late answer.
    [Fact]
    public async Task ReadProductPriceInfo_AnswerAfterTheLimit_IsKeptForTheNextRead()
    {
        var requests = 0;
        var (service, _) = CreateService(_ => Interlocked.Increment(ref requests) == 1
            ? Reply(HttpStatusCode.OK, """{"collection":[{"name":"backup","priceValue":10,"currency":{"code":"USD"}}],"totalQuantity":1}""") with { Delay = TimeSpan.FromSeconds(1) }
            : ServerError());

        (await ReadAsync()).Should().BeEmpty("control: the answer is later than the limit");

        var deadline = DateTime.UtcNow.AddSeconds(15);
        Dictionary<string, Dictionary<string, decimal>> prices;

        do
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
            prices = await ReadAsync();
        } while (prices.Count == 0 && DateTime.UtcNow < deadline);

        prices.Should().ContainKey("backup").WhoseValue.Should().ContainKey("USD");

        async Task<Dictionary<string, Dictionary<string, decimal>>> ReadAsync()
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

            return (await service.ReadProductPriceInfoAsync(true, ["backup"], limit.Token)).Prices;
        }
    }

    [Fact]
    public async Task ReadWalletServicePrices_PricesReadForAList_AreTakenFromTheCache()
    {
        var (service, stub) = CreateService(_ => Reply(HttpStatusCode.OK, """{"collection":[{"name":"backup","priceValue":10,"currency":{"code":"USD"}}],"totalQuantity":1}"""));

        await service.GetProductPriceInfoAsync(true, ["backup"]);
        var calls = stub.CallCount;

        (await service.ReadWalletServicePricesAsync("backup")).Should().ContainKey("USD");
        stub.CallCount.Should().Be(calls);
    }

    [Fact]
    public async Task GetAccountingExchangeRate_Answered_IsTheRate()
    {
        var (service, _) = CreateService(_ => Reply(HttpStatusCode.OK, """{"fromCurrency":"USD","toCurrency":"EUR","rate":0.9}"""));

        (await service.GetAccountingExchangeRateAsync("USD", "EUR")).Rate.Should().Be(0.9m);
    }

    [Fact]
    public async Task GetAccountingExchangeRate_AsksFromTheFirstCurrencyToTheSecond()
    {
        StubRequest? asked = null;
        var (service, _) = CreateService(request =>
        {
            asked = request;

            return Reply(HttpStatusCode.OK, """{"fromCurrency":"USD","toCurrency":"EUR","rate":0.9}""");
        });

        await service.GetAccountingExchangeRateAsync("USD", "EUR");

        asked!.Uri.Query.Should().Contain("fromCurrency=USD").And.Contain("toCurrency=EUR");
    }

    [Fact]
    public async Task GetAccountingExchangeRate_CurrencyUnknown_IsNoRate()
    {
        var (service, stub) = CreateService(_ => Reply(HttpStatusCode.BadRequest,
            """{"title":"Bad request","status":400,"detail":"secret detail","code":"bad_request"}"""));

        (await service.GetAccountingExchangeRateAsync("USD", "XXX")).Should().BeNull();
        stub.CallCount.Should().BePositive();
    }

    // No rate now, a service older than the route, and a failed service: each is a failure to wait out, not an answer.
    // The body of the answer does not get into the text, which reaches the client of the API.
    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "exchange_rate_unavailable", true)]
    [InlineData(HttpStatusCode.NotFound, "not_found", true)]
    [InlineData(HttpStatusCode.InternalServerError, "error", true)]
    [InlineData(HttpStatusCode.BadRequest, "validation_error", true)]
    [InlineData(HttpStatusCode.Unauthorized, "unauthorized", false)]
    [InlineData(HttpStatusCode.Forbidden, "forbidden", false)]
    public async Task GetAccountingExchangeRate_RateNotGiven_ThrowsWithoutTheBody(HttpStatusCode status, string code, bool serviceFailed)
    {
        var (service, _) = CreateService(_ => Reply(status, $$"""{"title":"Failed","status":{{(int)status}},"detail":"secret detail","code":"{{code}}"}"""));

        var exception = await Assert.ThrowsAnyAsync<AccountingException>(() => service.GetAccountingExchangeRateAsync("USD", "EUR"));

        exception.ServiceFailed.Should().Be(serviceFailed);
        exception.Message.Should().NotContain("secret detail");
    }

    // The real price read, whose list form hides its failures: the wallet pages must still see and remember one.
    [Fact]
    public async Task ShownPrices_PriceReadFails_AsksOnceForTwoPages()
    {
        var (service, stub) = CreateService(request => request.Path.Contains("/balance") ? Reply(HttpStatusCode.OK, BalanceJson) : ServerError());
        var helper = WalletCurrencyHelperTests.CreateHelper(service);

        var first = await helper.GetShownPricesAsync(TenantId, [WalletCurrencyHelperTests.Backup()]);
        var asked = PriceReads();
        var second = await helper.GetShownPricesAsync(TenantId, [WalletCurrencyHelperTests.Backup()]);

        asked.Should().BePositive();
        PriceReads().Should().Be(asked, "the failure is remembered");
        first.Should().ContainSingle().Which.Value.Currency.Should().Be("USD");
        second.Should().Equal(first);

        int PriceReads()
        {
            return stub.Requests.Count(request => !request.Path.Contains("/balance"));
        }
    }

    [Theory]
    [InlineData("""{"fromCurrency":"USD","toCurrency":"EUR","rate":0}""")]
    [InlineData("""{"fromCurrency":"USD","toCurrency":"EUR"}""")]
    [InlineData("null")]
    public async Task GetAccountingExchangeRate_AnswerWithoutAUsableRate_IsAContractFailure(string json)
    {
        var (service, _) = CreateService(_ => Reply(HttpStatusCode.OK, json));

        await Assert.ThrowsAsync<PaymentServiceContractException>(() => service.GetAccountingExchangeRateAsync("USD", "EUR"));
    }

    [Fact]
    public async Task ExchangeRateAndCurrencies_AccountingFails_Throw()
    {
        var (service, _) = CreateService(_ => ServerError());

        await Assert.ThrowsAnyAsync<AccountingException>(() => service.GetAccountingExchangeRateAsync("USD", "EUR"));
        await Assert.ThrowsAnyAsync<AccountingException>(() => service.GetAccountingAccountCurrenciesAsync());
    }

    [Fact]
    public async Task GetAccountingAccountCurrencies_MarkedCurrencies_AreThoseOpenForAccounts()
    {
        var (service, _) = CreateService(_ => Reply(HttpStatusCode.OK,
            """[{"id":1,"code":"USD","usage":"Accounts"},{"id":2,"code":"EUR","usage":"Prices"},{"id":3,"code":"GBP","usage":"None"},{"id":4,"code":"CNY","usage":"Accounts"}]"""));

        (await service.GetAccountingAccountCurrenciesAsync()).Should().BeEquivalentTo("USD", "CNY");
    }

    private static StubResponse ServerError()
    {
        return Reply(HttpStatusCode.InternalServerError, """{"title":"Internal error","status":500}""");
    }

    private static (TariffService service, HttpStub stub) CreateService(Func<StubRequest, StubResponse> respond, Func<StubRequest, StubResponse>? billing = null)
    {
        var stub = new HttpStub(respond);
        // the price lists are read only on an installation with a billing service; it fails unless the test scripts it
        var provider = BuildProvider(billing: new HttpStub(billing ?? (_ => ServerError())), accounting: stub);

        var service = CreateTariffService(
            provider.GetRequiredService<AccountingClient>(),
            provider.GetRequiredService<BillingClient>(),
            provider.GetRequiredService<IFusionCache>(),
            CreateCoreSettings("portal-"),
            provider.GetRequiredService<IConfiguration>(),
            provider.GetRequiredService<IFusionCacheProvider>(),
            provider,
            new InMemoryLockProvider());

        return (service, stub);
    }
}
