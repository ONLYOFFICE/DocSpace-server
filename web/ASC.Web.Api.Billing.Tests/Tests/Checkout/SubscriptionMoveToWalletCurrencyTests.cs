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

namespace ASC.Web.Api.Billing.Tests.Tests.Checkout;

/// <summary>
/// <c>POST payment/subscription/movetowallet</c> of a portal whose wallet account is not in the base currency of the
/// catalogue: the price, the top-up and the purchase are in the currency of the account.
/// </summary>
public class SubscriptionMoveToWalletCurrencyTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    private const string MoveRoute = "/billing/SubscriptionBalanceToWallet";
    private const string DepositRoute = "/billing/Deposit";
    private const string ChangeRoute = "/billing/ChangeSubscription";
    private const int Admins = 2;

    [Fact]
    public async Task MoveSubscriptionToWallet_AccountInEuro_PaysTheEuroPriceFromTheEuroAccount()
    {
        await ArrangeSubscriptionAsync(Plans.AdminProductId);

        await MoveAsync(Plans.AdminWalletPlanName);

        AssertPaidInEuro(PaymentServiceStub.AdminWalletEuroPrice * Admins);
    }

    // The yearly plan has no price in EUR, so the base price is converted.
    [Fact]
    public async Task MoveSubscriptionToWallet_PlanWithoutAEuroPrice_PaysTheConvertedBasePrice()
    {
        await ArrangeSubscriptionAsync(Plans.AdminYearProductId);

        await MoveAsync(Plans.AdminWalletYearPlanName);

        AssertPaidInEuro(Plans.AdminWalletYearPrice * Admins * PaymentServiceStub.EuroRate);
    }

    // The rate has risen by the time the first deposit is in the wallet, so the difference is topped up before the purchase.
    [Fact]
    public async Task MoveSubscriptionToWallet_RateRisesDuringTheTopUp_TopsUpTheDifference()
    {
        await ArrangeSubscriptionAsync(Plans.AdminYearProductId);
        Payments.Balance(0m, PaymentServiceStub.CurrencyWithARisingRate);

        await MoveAsync(Plans.AdminWalletYearPlanName);

        PaymentCalls.Where(c => c.Route is DepositRoute or ChangeRoute).Select(c => c.Route).Should().Equal(DepositRoute, DepositRoute, ChangeRoute);
    }

    // After the move the wallet holds what the plan cost before it, and the rate has risen meanwhile.
    [Fact]
    public async Task MoveSubscriptionToWallet_RateRisesDuringTheMove_TopsUpTheDifference()
    {
        await ArrangeSubscriptionAsync(Plans.AdminYearProductId);
        Payments.Balance(0m, PaymentServiceStub.CurrencyWithARisingRate)
            .On(PaymentService.Billing, "POST", MoveRoute, _ =>
            {
                Payments.Balance(Plans.AdminWalletYearPrice * Admins * PaymentServiceStub.LastRisingRate, PaymentServiceStub.CurrencyWithARisingRate);

                return MovedNothing();
            });

        await MoveAsync(Plans.AdminWalletYearPlanName);

        var paid = PaymentCalls.Where(c => c.Route is MoveRoute or DepositRoute or ChangeRoute).Select(c => c.Route).ToList();
        paid.First().Should().Be(MoveRoute);
        paid.Last().Should().Be(ChangeRoute);
        paid.Should().Contain(DepositRoute, "the wallet is short of the amount to pay now");
    }

    // The subscription has ended by then, so the plan is bought at the amount known before the move.
    [Fact]
    public async Task MoveSubscriptionToWallet_RateCannotBeReadAfterTheMove_BuysAtTheKnownAmount()
    {
        await ArrangeSubscriptionAsync(Plans.AdminYearProductId);
        Payments.Balance(0m, PaymentServiceStub.CurrencyWithOneRateAnswer);

        await MoveAsync(Plans.AdminWalletYearPlanName);

        PaymentCalls.Where(c => c.Route is DepositRoute or ChangeRoute).Select(c => c.Route).Should().Equal(DepositRoute, ChangeRoute);
    }

    [Fact]
    public async Task MoveSubscriptionToWallet_AccountCannotBeRead_ThrowsAndMovesNothing()
    {
        // Arrange
        await ArrangeSubscriptionAsync(Plans.AdminProductId);
        Payments.BalanceUnavailable();

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(async () => await MoveAsync(Plans.AdminWalletPlanName));

        // Assert
        exception.ErrorCode.Should().Be(502);
        PaymentCalls.Should().NotContain(c => c.Route == MoveRoute || c.Route == DepositRoute || c.Route == ChangeRoute);
    }

    // A rate the service cannot give now, or a service without the route, is a failure to repeat; a currency it does not
    // know is a refusal. The body of the accounting service stays out of the answer.
    [Theory]
    [InlineData(PaymentServiceStub.CurrencyWithoutARateNow, 502, "has no exchange rate now")]
    [InlineData(PaymentServiceStub.CurrencyWithoutTheRoute, 502, "does not give exchange rates")]
    [InlineData(PaymentServiceStub.UnknownCurrency, 402, "does not know")]
    [InlineData(PaymentServiceStub.CurrencyForbidden, 500, "exchange rate request failed")]
    public async Task MoveSubscriptionToWallet_NoRate_ThrowsAndMovesNothing(string accountCurrency, int expected, string reason)
    {
        // Arrange: the yearly plan has no price in EUR, so a rate is needed
        await ArrangeSubscriptionAsync(Plans.AdminYearProductId);
        Payments.Balance(0m, accountCurrency);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(async () => await MoveAsync(Plans.AdminWalletYearPlanName));

        // Assert
        exception.ErrorCode.Should().Be(expected);
        exception.ErrorContent!.ToString().Should().Contain(reason).And.NotContain(PaymentServiceStub.RateRefusalDetail);
        PaymentCalls.Should().NotContain(c => c.Route == MoveRoute || c.Route == DepositRoute || c.Route == ChangeRoute);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadGateway, 402)]
    [InlineData(HttpStatusCode.OK, 500)]
    public async Task MoveSubscriptionToWallet_BillingAnswerIsNotTheMove_ThrowsAndBuysNothing(HttpStatusCode status, int expected)
    {
        // Arrange
        await ArrangeSubscriptionAsync(Plans.AdminProductId);
        Payments.On(PaymentService.Billing, "POST", MoveRoute, "<html><body>Bad gateway</body></html>", status);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(async () => await MoveAsync(Plans.AdminWalletPlanName));

        // Assert
        exception.ErrorCode.Should().Be(expected);
        PaymentCalls.Should().NotContain(c => c.Route == DepositRoute || c.Route == ChangeRoute);
    }

    // The amount is first worked out in USD: the portal has no account, or an empty one in USD. The move brings the first
    // money, and the account is in EUR after it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MoveSubscriptionToWallet_MoveOpensAEuroAccount_PaysInEuro(bool hadAnAccount)
    {
        // Arrange
        await ArrangeSubscriptionAsync(Plans.AdminProductId);
        ArrangeAccountBeforeTheMove(hadAnAccount);
        Payments.On(PaymentService.Billing, "POST", MoveRoute, _ =>
        {
            Payments.Balance(0m, "EUR");

            return MovedNothing();
        });

        // Act
        await MoveAsync(Plans.AdminWalletPlanName);

        // Assert
        AssertPaidInEuro(PaymentServiceStub.AdminWalletEuroPrice * Admins);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MoveSubscriptionToWallet_OpenedAccountCannotBeRead_ThrowsAndChargesNothing(bool hadAnAccount)
    {
        // Arrange
        await ArrangeSubscriptionAsync(Plans.AdminProductId);
        ArrangeAccountBeforeTheMove(hadAnAccount);
        Payments.On(PaymentService.Billing, "POST", MoveRoute, _ =>
        {
            Payments.BalanceUnavailable();

            return MovedNothing();
        });

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(async () => await MoveAsync(Plans.AdminWalletPlanName));

        // Assert
        exception.ErrorCode.Should().Be(502);
        PaymentCalls.Should().ContainSingle(c => c.Route == MoveRoute);
        PaymentCalls.Should().NotContain(c => c.Route == DepositRoute || c.Route == ChangeRoute);
    }

    private void ArrangeAccountBeforeTheMove(bool hadAnAccount)
    {
        if (hadAnAccount)
        {
            Payments.Balance(0m, "USD");

            return;
        }

        Payments.On(PaymentService.Accounting, "GET", PortalPayments.BalanceRoute,
            $$"""{"title":"Resource not found","status":404,"detail":"Customer '{{Payments.PortalId}}' not found","code":"not_found"}""", HttpStatusCode.NotFound);
    }

    private static PaymentServiceAnswer MovedNothing()
    {
        return PaymentServiceAnswer.Json("""{"amount":0,"currency":"eur"}""");
    }

    private async Task ArrangeSubscriptionAsync(int productId)
    {
        Payments.Paid(productId, quantity: 5, DateTime.UtcNow.Date.AddMonths(1), Owner.Email)
            .Customer(Owner.Email)
            .Balance(0m, "EUR")
            .On(PaymentService.Billing, "POST", MoveRoute, """{"amount":0,"currency":"eur"}""")
            .On(PaymentService.Billing, "POST", ChangeRoute, "true");

        // the plan is read anew, so the move sees the paid subscription instead of the cached free plan
        await _portalQuotaApi.GetPortalTariffAsync(true, TestContext.Current.CancellationToken);
    }

    private async Task MoveAsync(string plan)
    {
        await _paymentApi.MoveSubscriptionToWalletAsync(
            new QuantityRequestDto(new Dictionary<string, int> { [plan] = Admins }), TestContext.Current.CancellationToken);
    }

    private void AssertPaidInEuro(decimal amount)
    {
        var deposit = PaymentCalls.Should().ContainSingle(c => c.Route == DepositRoute).Subject;
        decimal.Parse(BillingValue(deposit, "Amount")!, CultureInfo.InvariantCulture).Should().Be(amount);
        BillingValue(deposit, "Currency").Should().Be("EUR");

        var purchase = PaymentCalls.Should().ContainSingle(c => c.Route == ChangeRoute).Subject;
        BillingValue(purchase, "Currency").Should().Be("EUR");
    }
}
