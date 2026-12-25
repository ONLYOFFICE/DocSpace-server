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

namespace ASC.Web.Api.Billing.Tests.Tests.Wallet;

/// <summary>
/// The currency of the wallet account over the payment endpoints: top-ups and wallet settings accept only it, the prices
/// are shown in it, billing is told it, and an accounting service that fails is not taken for a portal without an
/// account.
/// </summary>
public class WalletAccountCurrencyTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    private const string DepositRoute = "/billing/Deposit";
    private const string ChangeRoute = "/billing/ChangeSubscription";
    private const string CalculateRoute = "/billing/CalculateSubscription";
    private const string PromoCodeRoute = "/billing/applypromocode";

    // the stub profile runs the poller every Constants.PaymentStubTopUpPeriod; a few runs fit, for a busy machine
    private static readonly TimeSpan _pollerDeadline = Constants.PaymentStubTopUpPeriod * 8;

    // EUR is open for no new account on this stack, and the account is in it all the same.
    [Fact]
    public async Task TopUpDeposit_AccountInEuro_AcceptsEuroOnly()
    {
        // Arrange
        Payments.Customer(Owner.Email).Balance(0m, "EUR");

        // Act
        var refused = await Assert.ThrowsAsync<ApiException>(async () => await TopUpAsync("USD"));
        var accepted = await TopUpAsync("EUR");

        // Assert
        refused.ErrorCode.Should().Be(400);
        refused.ErrorContent!.ToString().Should().Contain("Unsupported currency. Use EUR", "the payer need not be able to read the balance");
        accepted.Should().BeTrue();
        BillingValue(PaymentCalls.Should().ContainSingle(c => c.Route == DepositRoute).Subject, "Currency").Should().Be("EUR");
    }

    [Fact]
    public async Task UpdateWalletPayment_AccountInEuro_BuysInEuro()
    {
        // Arrange
        Payments.Customer(Owner.Email).Balance(1000m, "EUR").On(PaymentService.Billing, "POST", ChangeRoute, "true");

        // Act
        var bought = (await _paymentApi.UpdateWalletPaymentAsync(StorageRequest(), TestContext.Current.CancellationToken)).Response;

        // Assert
        bought.Should().BeTrue();
        BillingValue(PaymentCalls.Should().ContainSingle(c => c.Route == ChangeRoute).Subject, "Currency").Should().Be("EUR");
    }

    [Fact]
    public async Task CalculateWalletPayment_AccountInEuro_CalculatesInEuro()
    {
        // Arrange
        Payments.Customer(Owner.Email).Balance(1000m, "EUR");

        // Act
        await _paymentApi.CalculateWalletPaymentAsync(StorageRequest(), TestContext.Current.CancellationToken);

        // Assert
        BillingValue(PaymentCalls.Should().ContainSingle(c => c.Route == CalculateRoute).Subject, "Currency").Should().Be("EUR");
    }

    [Fact]
    public async Task ApplyPromoCode_AccountInEuro_TellsBillingTheCurrency()
    {
        // Arrange
        Payments.Customer(Owner.Email).Balance(0m, "EUR").On(PaymentService.Billing, "POST", PromoCodeRoute,
            """{"Status":"completed","Amount":10,"Currency":"EUR","ExpiresAt":null}""");

        // Act
        await _paymentApi.ApplyPromoCodeAsync(new ApplyPromoCodeRequestDto(PromoCode), TestContext.Current.CancellationToken);

        // Assert
        BillingValue(PaymentCalls.Should().ContainSingle(c => c.Route == PromoCodeRoute).Subject, "AccountCurrency").Should().Be("EUR");
    }

    // The current plan is looked at for being a non-profit one only, so it is not priced for that.
    [Fact]
    public async Task GetPaymentQuotas_PlanPaidFromTheWallet_ReadsTheBalanceOnce()
    {
        // Arrange
        Payments.Paid(Plans.AdminWalletProductId, quantity: 3, DateTime.UtcNow.Date.AddMonths(1), Owner.Email)
            .Customer(Owner.Email)
            .Balance(100m, "EUR");
        await _portalQuotaApi.GetPortalTariffAsync(true, TestContext.Current.CancellationToken);
        var before = PaymentCalls.Count(c => c.Route == PortalPayments.BalanceRoute);

        // Act
        var quotas = (await _paymentApi.GetPaymentQuotasAsync(additional: false, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        quotas.Should().ContainSingle(q => q.Id == Plans.AdminWalletQuotaId).Which.Price.IsoCurrencySymbol.Should().Be("EUR");
        PaymentCalls.Count(c => c.Route == PortalPayments.BalanceRoute).Should().Be(before + 1);
    }

    [Fact]
    public async Task TopUpDeposit_AccountCannotBeRead_ThrowsAndChargesNothing()
    {
        // Arrange
        Payments.Customer(Owner.Email).Balance(0m, "EUR").BalanceUnavailable();

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(async () => await TopUpAsync("USD"));

        // Assert
        exception.ErrorCode.Should().Be(502);
        PaymentCalls.Should().NotContain(c => c.Route == DepositRoute);
    }

    [Fact]
    public async Task GetWalletServices_AccountInEuro_ShowsTheEuroPrice()
    {
        // Arrange
        Payments.Customer(Owner.Email).Balance(0m, "EUR");

        // Act
        var services = (await _paymentApi.GetWalletServicesAsync(TestContext.Current.CancellationToken)).Response;

        // Assert
        var backup = services.Should().ContainSingle(s => s.ServiceName == "backup").Subject;
        backup.Price.Value.Should().Be(9);
        backup.Price.IsoCurrencySymbol.Should().Be("EUR");

        // a service without a price in EUR keeps its base price
        services.Should().ContainSingle(s => s.ServiceName == "docscloud").Which.Price.IsoCurrencySymbol.Should().Be("USD");
    }

    [Fact]
    public async Task GetWalletService_AccountInEuro_ShowsTheEuroPrice()
    {
        // Arrange
        Payments.Customer(Owner.Email).Balance(0m, "EUR");

        // Act
        var backup = (await _paymentApi.GetWalletServiceAsync(TenantWalletService.Backup, TestContext.Current.CancellationToken)).Response;

        // Assert
        backup.Price.Value.Should().Be(9);
        backup.Price.IsoCurrencySymbol.Should().Be("EUR");
    }

    [Fact]
    public async Task GetPaymentQuotas_AccountInEuro_ShowsTheEuroPrice()
    {
        // Arrange
        Payments.Customer(Owner.Email).Balance(0m, "EUR");

        // Act
        var quotas = (await _paymentApi.GetPaymentQuotasAsync(wallet: true, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        var monthly = quotas.Should().ContainSingle(q => q.Id == Plans.AdminWalletQuotaId).Subject;
        monthly.Price.Value.Should().Be(PaymentServiceStub.AdminWalletEuroPrice);
        monthly.Price.IsoCurrencySymbol.Should().Be("EUR");
        quotas.Should().ContainSingle(q => q.Id == Plans.AdminWalletYearQuotaId).Which.Price.IsoCurrencySymbol
            .Should().Be("USD", "the yearly plan has no price in EUR");
    }

    [Fact]
    public async Task GetUpcomingPayments_AccountInEuro_ChargesTheEuroPrice()
    {
        // Arrange
        Payments.Paid(Plans.AdminWalletProductId, quantity: 3, DateTime.UtcNow.Date.AddMonths(1), Owner.Email)
            .Customer(Owner.Email)
            .Balance(100m, "EUR");

        // Act
        var upcoming = (await _portalQuotaApi.GetUpcomingPaymentsAsync(true, TestContext.Current.CancellationToken)).Response;

        // Assert
        var payment = upcoming.Should().ContainSingle(p => p.Wallet).Subject;
        payment.Amount.Should().Be(PaymentServiceStub.AdminWalletEuroPrice * 3);
        payment.Currency.Should().Be("EUR");
    }

    // A failed read for a price list must not be remembered as a missing balance.
    [Fact]
    public async Task GetWalletServices_BalanceCannotBeRead_ShowsBasePricesAndLeavesTheBalanceReadAlone()
    {
        // Arrange
        Payments.Customer(Owner.Email).Balance(5m, "EUR").BalanceUnavailable();

        // Act
        var services = (await _paymentApi.GetWalletServicesAsync(TestContext.Current.CancellationToken)).Response;
        Payments.Balance(5m, "EUR");
        var balance = (await _paymentApi.GetCustomerBalanceAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        services.Should().OnlyContain(s => s.Price.IsoCurrencySymbol == "USD");
        balance.AccountCurrency.Should().Be("EUR");
    }

    [Fact]
    public async Task GetQuotaPaymentInformation_PlanPaidFromAEuroWallet_ShowsTheTotalInEuro()
    {
        // Arrange
        Payments.Paid(Plans.AdminWalletProductId, quantity: 3, DateTime.UtcNow.Date.AddMonths(1), Owner.Email)
            .Customer(Owner.Email)
            .Balance(100m, "EUR");

        // Act
        var quota = (await _paymentApi.GetQuotaPaymentInformationAsync(true, TestContext.Current.CancellationToken)).Response;

        // Assert
        quota.Price.Value.Should().Be(PaymentServiceStub.AdminWalletEuroPrice * 3);
        quota.Price.IsoCurrencySymbol.Should().Be("EUR");
    }

    [Fact]
    public async Task GetCheckoutSetupUrl_AccountInEuro_TellsBillingTheCurrency()
    {
        // Arrange
        Payments.Balance(0m, "EUR");

        // Act
        var url = (await GetCheckoutSetupUrlAsync()).Response;

        // Assert
        HttpUtility.ParseQueryString(new Uri(url).Query)["accountCurrency"].Should().Be("EUR");
    }

    [Fact]
    public async Task GetCheckoutSetupUrl_AccountCannotBeRead_Throws()
    {
        // Arrange
        Payments.BalanceUnavailable();

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(GetCheckoutSetupUrlAsync);

        // Assert
        exception.ErrorCode.Should().Be(502);
    }

    [Fact]
    public async Task ApplyPromoCode_AccountCannotBeRead_ThrowsAndRedeemsNothing()
    {
        // Arrange
        Payments.Customer(Owner.Email).BalanceUnavailable();

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(async () => await _paymentApi.ApplyPromoCodeAsync(
            new ApplyPromoCodeRequestDto(PromoCode), TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(502);
        PaymentCalls.Should().NotContain(c => c.Route.Contains("PromoCode", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task TenantWalletSettings_StoredInAnotherCurrencyThanTheAccount_AreShownInTheAccountCurrency()
    {
        // Arrange: stored while the account was in USD
        Payments.Customer(Owner.Email).Balance(10m);
        await StoreSettingsAsync("USD");

        // the account is in EUR now and still has a USD sub-account
        Payments.On(PaymentService.Accounting, "GET", "/customer/by-name/{portalId}/balance",
            $$"""{"accountNumber":{{Payments.AccountNumber}},"accountCurrency":"EUR","subAccounts":[{"currency":"EUR","amount":10},{"currency":"USD","amount":1}]}""");

        // Act
        var shown = (await _paymentApi.GetTenantWalletSettingsAsync(TestContext.Current.CancellationToken)).Response;
        var refused = await Assert.ThrowsAsync<ApiException>(async () => await StoreSettingsAsync("USD"));

        // Assert
        shown.Currency.Should().Be("EUR");
        refused.ErrorCode.Should().Be(400);
        refused.ErrorContent!.ToString().Should().Contain("Unsupported currency. Use EUR");
    }

    [Fact]
    public async Task TenantWalletSettings_SavedWithoutACurrency_KeepNoCurrency()
    {
        // Arrange
        Payments.Customer(Owner.Email).Balance(10m, "EUR");

        // Act
        await StoreSettingsAsync(null);
        var shown = (await _paymentApi.GetTenantWalletSettingsAsync(TestContext.Current.CancellationToken)).Response;

        // Assert
        shown.Enabled.Should().BeTrue();
        shown.Currency.Should().BeNullOrEmpty();
    }

    // The automatic top-up of Web.Studio: a stored currency gives way to the one of the account.
    [Fact]
    public async Task AutomaticTopUp_StoredInAnotherCurrencyThanTheAccount_ChargesTheAccountCurrency()
    {
        // Arrange: stored while the account was in USD and above the trigger of 10
        Payments.Customer(Owner.Email).Balance(20m);
        await StoreSettingsAsync("USD");

        // Act
        Payments.Balance(5m, "EUR");
        await WaitForAsync(() => PaymentCalls.Any(c => c.Route == DepositRoute));

        // Assert
        var deposit = PaymentCalls.Should().ContainSingle(c => c.Route == DepositRoute).Subject;
        BillingValue(deposit, "Currency").Should().Be("EUR");
        decimal.Parse(BillingValue(deposit, "Amount")!, CultureInfo.InvariantCulture).Should().Be(45);
    }

    [Fact]
    public async Task AutomaticTopUp_StoredWithoutACurrency_ChargesNothing()
    {
        // Arrange
        Payments.Customer(Owner.Email).Balance(20m, "EUR");
        await StoreSettingsAsync(null);

        // Act: the job reads the low balance once per run, so a third read means that two runs are over
        Payments.Balance(5m, "EUR");
        var before = PaymentCalls.Count(c => c.Route == PortalPayments.BalanceRoute);
        await WaitForAsync(() => PaymentCalls.Count(c => c.Route == PortalPayments.BalanceRoute) >= before + 3);

        // Assert
        PaymentCalls.Count(c => c.Route == PortalPayments.BalanceRoute).Should().BeGreaterThanOrEqualTo(before + 3);
        PaymentCalls.Should().NotContain(c => c.Route == DepositRoute);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + _pollerDeadline;

        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }

    private static WalletQuantityRequestDto StorageRequest()
    {
        return new WalletQuantityRequestDto(new Dictionary<string, int?> { ["storage"] = 100 }, ProductQuantityType.Add);
    }

    private async Task<bool> TopUpAsync(string currency)
    {
        return (await _paymentApi.TopUpDepositAsync(new TopUpDepositRequestDto(10, currency), TestContext.Current.CancellationToken)).Response;
    }

    private Task<StringWrapper> GetCheckoutSetupUrlAsync()
    {
        return _paymentApi.GetCheckoutSetupUrlAsync("https://portal.example.com/back", "https://portal.example.com/success", TestContext.Current.CancellationToken);
    }

    private async Task StoreSettingsAsync(string? currency)
    {
        await _paymentApi.SetTenantWalletSettingsAsync(
            new TenantWalletSettingsRequestDto(new SetWalletTopUpSettingsRequest(enabled: true, minBalance: 10, upToBalance: 50, currency: currency!)),
            TestContext.Current.CancellationToken);
    }
}
