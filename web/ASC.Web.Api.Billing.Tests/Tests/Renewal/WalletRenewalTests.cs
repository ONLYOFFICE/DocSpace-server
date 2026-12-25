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

namespace ASC.Web.Api.Billing.Tests.Tests.Renewal;

/// <summary>
/// The renewal of a subscription paid from the wallet, which Web.Studio (<c>RenewSubscriptionService</c>) makes by itself
/// shortly before the due date: the wallet is topped up for what it and the bonus lack, then billing is asked for the
/// next period. These portals have no bonus: the goodwill read is not scripted, and the stub's refusal of it counts
/// as none.
/// </summary>
public class WalletRenewalTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    // the subscription ends a few renewal periods from now, and is renewed one period before it ends
    private static readonly TimeSpan _dueIn = Constants.PaymentStubRenewPeriod * 4;

    // the due date, the run that picks it up, the renewal itself, and room for a busy machine
    private static readonly TimeSpan _renewalDeadline = _dueIn + Constants.PaymentStubRenewPeriod * 8;

    private readonly AspireAppFixture _fixture = fixture;

    [Fact]
    public async Task Renewal_WalletCoversTheCost_PaysTheNextPeriod()
    {
        // Arrange
        Payments.Customer(Owner.Email)
            .Balance(100m)
            .Paid(Plans.AdminWalletProductId, quantity: 1, DateTime.UtcNow + _dueIn, Owner.Email)
            .On(PaymentService.Billing, "POST", "/billing/ChangeSubscription", "true");

        // the stack learns the due date from billing and stores it, which is what the renewal service looks for
        await _portalQuotaApi.GetPortalTariffAsync(true, TestContext.Current.CancellationToken);

        // Act
        var calls = await WaitForRenewalAsync();

        // Assert
        var change = calls.Find(call => call.Route == "/billing/ChangeSubscription");
        change.Should().NotBeNull("the subscription is renewed before its due date");
        BillingValue(change!, "ProductId").Should().Be(Plans.AdminWalletProductId.ToString(CultureInfo.InvariantCulture));
        BillingValue(change!, "ProductQty").Should().Be("1");
        BillingValue(change!, "ProductQuantityType").Should().Be("3", "an unchanged subscription is renewed, not set anew");

        calls.Should().NotContain(call => call.Route == "/billing/Deposit", "the wallet already holds the price");
    }

    [Fact]
    public async Task Renewal_WalletShortOfTheCost_TopsUpTheShortfallThenPays()
    {
        // Arrange
        Payments.Customer(Owner.Email)
            .Balance(5m)
            .Paid(Plans.AdminWalletProductId, quantity: 1, DateTime.UtcNow + _dueIn, Owner.Email)
            .On(PaymentService.Billing, "POST", "/billing/ChangeSubscription", "true");

        await _portalQuotaApi.GetPortalTariffAsync(true, TestContext.Current.CancellationToken);

        // Act
        var calls = await WaitForRenewalAsync();

        // Assert
        var changeAt = calls.FindIndex(call => call.Route == "/billing/ChangeSubscription");
        changeAt.Should().BeGreaterThanOrEqualTo(0, "the subscription is renewed before its due date");

        var deposits = calls.Where(call => call.Route == "/billing/Deposit").ToList();
        deposits.Should().ContainSingle("the shortfall is topped up once");
        decimal.Parse(BillingValue(deposits[0], "Amount")!, CultureInfo.InvariantCulture).Should().Be(Plans.AdminWalletPrice - 5m);
        calls.IndexOf(deposits[0]).Should().BeLessThan(changeAt, "the wallet is topped up before the period is paid from it");
    }

    [Fact]
    public async Task Renewal_YearlyPlanWithAWalletShortOfTheCost_TopsUpToTheYearlyPriceThenPays()
    {
        // Arrange
        Payments.Customer(Owner.Email)
            .Balance(5m)
            .Paid(Plans.AdminWalletYearProductId, quantity: 2, DateTime.UtcNow + _dueIn, Owner.Email)
            .On(PaymentService.Billing, "POST", "/billing/ChangeSubscription", "true");

        await _portalQuotaApi.GetPortalTariffAsync(true, TestContext.Current.CancellationToken);

        // Act
        var calls = await WaitForRenewalAsync();

        // Assert
        var change = calls.Find(call => call.Route == "/billing/ChangeSubscription");
        change.Should().NotBeNull("the subscription is renewed before its due date");
        BillingValue(change!, "ProductId").Should().Be(Plans.AdminWalletYearProductId.ToString(CultureInfo.InvariantCulture));
        BillingValue(change!, "ProductQty").Should().Be("2");
        BillingValue(change!, "ProductQuantityType").Should().Be("3", "an unchanged subscription is renewed, not set anew");

        var deposit = calls.Should().ContainSingle(call => call.Route == "/billing/Deposit", "the shortfall is topped up once").Subject;
        decimal.Parse(BillingValue(deposit, "Amount")!, CultureInfo.InvariantCulture).Should().Be(Plans.AdminWalletYearPrice * 2 - 5m);
        calls.IndexOf(deposit).Should().BeLessThan(calls.IndexOf(change!), "the wallet is topped up before the period is paid from it");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task Renewal_WalletShortWithoutAPaymentMethod_ChargesNothing(int paymentMethodStatus)
    {
        // Arrange: no payment method (0), or an expired one (2)
        Payments.Customer(Owner.Email, paymentMethodStatus)
            .Balance(5m)
            .Paid(Plans.AdminWalletProductId, quantity: 1, DateTime.UtcNow + _dueIn, Owner.Email)
            .On(PaymentService.Billing, "POST", "/billing/ChangeSubscription", "true");

        await _portalQuotaApi.GetPortalTariffAsync(true, TestContext.Current.CancellationToken);

        // the customer is in the cache from here on, so the next request for it is the one the renewal makes
        await _paymentApi.GetCustomerInfoAsync(true, TestContext.Current.CancellationToken);

        // Act and assert
        await ShouldRenewWithoutAChargeAsync(AskedAboutCustomer());
    }

    [Fact]
    public async Task Renewal_PaymentMethodRemovedSinceTheCustomerWasCached_ChargesNothing()
    {
        // Arrange
        Payments.Customer(Owner.Email)
            .Balance(5m)
            .Paid(Plans.AdminWalletProductId, quantity: 1, DateTime.UtcNow + _dueIn, Owner.Email)
            .On(PaymentService.Billing, "POST", "/billing/ChangeSubscription", "true");

        await _portalQuotaApi.GetPortalTariffAsync(true, TestContext.Current.CancellationToken);

        // the stack keeps the customer with the payment method, and the payer removes it meanwhile
        await _paymentApi.GetCustomerInfoAsync(true, TestContext.Current.CancellationToken);
        var askedBefore = AskedAboutCustomer();
        Payments.Customer(Owner.Email, paymentMethodStatus: 0);

        // Act and assert
        await ShouldRenewWithoutAChargeAsync(askedBefore);
    }

    [Fact]
    public async Task Renewal_PortalIsNoLongerACustomerSinceItWasCached_ChargesNothing()
    {
        // Arrange
        Payments.Customer(Owner.Email)
            .Balance(5m)
            .Paid(Plans.AdminWalletProductId, quantity: 1, DateTime.UtcNow + _dueIn, Owner.Email)
            .On(PaymentService.Billing, "POST", "/billing/ChangeSubscription", "true");

        await _portalQuotaApi.GetPortalTariffAsync(true, TestContext.Current.CancellationToken);

        // the stack keeps the customer with its card, and billing answers from now on that it has no such customer
        await _paymentApi.GetCustomerInfoAsync(true, TestContext.Current.CancellationToken);
        var askedBefore = AskedAboutCustomer();
        Payments.On(PaymentService.Billing, "POST", "/billing/GetCustomerInfo", """{"Message":"error: cannot find portal"}""");

        // Act and assert
        await ShouldRenewWithoutAChargeAsync(askedBefore);
    }

    [Fact]
    public async Task Renewal_BillingDoesNotGiveTheCustomerAgain_TopsUpFromTheCachedCard()
    {
        // Arrange
        Payments.Customer(Owner.Email)
            .Balance(5m)
            .Paid(Plans.AdminWalletProductId, quantity: 1, DateTime.UtcNow + _dueIn, Owner.Email)
            .On(PaymentService.Billing, "POST", "/billing/ChangeSubscription", "true");

        await _portalQuotaApi.GetPortalTariffAsync(true, TestContext.Current.CancellationToken);

        await _paymentApi.GetCustomerInfoAsync(true, TestContext.Current.CancellationToken);
        var askedBefore = AskedAboutCustomer();
        Payments.CustomerUnavailable();

        // Act
        var calls = await WaitForRenewalAsync();

        // Assert
        calls.TakeWhile(call => call.Route != "/billing/Deposit").Count(call => call.Route == "/billing/GetCustomerInfo")
            .Should().BeGreaterThan(askedBefore, "the renewal asked for the customer again before the top-up, and got no answer");
        calls.Should().ContainSingle(call => call.Route == "/billing/Deposit", "a failed request says nothing about the card known before it");
        calls.Should().Contain(call => call.Route == "/billing/ChangeSubscription", "the subscription is renewed before its due date");
    }

    [Fact]
    public async Task Renewal_BillingDoesNotGiveTheCustomerAgain_DecidesByTheCachedOneAndKeepsIt()
    {
        // Arrange
        Payments.Customer(Owner.Email, paymentMethodStatus: 0)
            .Balance(5m)
            .Paid(Plans.AdminWalletProductId, quantity: 1, DateTime.UtcNow + _dueIn, Owner.Email)
            .On(PaymentService.Billing, "POST", "/billing/ChangeSubscription", "true");

        await _portalQuotaApi.GetPortalTariffAsync(true, TestContext.Current.CancellationToken);

        await _paymentApi.GetCustomerInfoAsync(true, TestContext.Current.CancellationToken);
        var askedBefore = AskedAboutCustomer();
        Payments.CustomerUnavailable();

        // Act and assert
        await ShouldRenewWithoutAChargeAsync(askedBefore);

        var customer = (await _paymentApi.GetCustomerInfoAsync(false, TestContext.Current.CancellationToken)).Response;
        customer.Should().NotBeNull("the failed request leaves the customer known before it to the next renewal");
        customer.Email.Should().Be(Owner.Email);
    }

    [Fact]
    public async Task Renewal_PaymentMethodSetSinceTheCustomerWasCached_TopsUpAndPays()
    {
        // Arrange
        Payments.Customer(Owner.Email, paymentMethodStatus: 0)
            .Balance(5m)
            .Paid(Plans.AdminWalletProductId, quantity: 1, DateTime.UtcNow + _dueIn, Owner.Email)
            .On(PaymentService.Billing, "POST", "/billing/ChangeSubscription", "true");

        await _portalQuotaApi.GetPortalTariffAsync(true, TestContext.Current.CancellationToken);

        // the stack keeps the customer without a payment method for ten minutes, and the payer sets one meanwhile
        await _paymentApi.GetCustomerInfoAsync(true, TestContext.Current.CancellationToken);
        Payments.Customer(Owner.Email);

        // Act
        var calls = await WaitForRenewalAsync();

        // Assert
        calls.Should().ContainSingle(call => call.Route == "/billing/Deposit", "the method set since is charged for the shortfall");
        calls.Should().Contain(call => call.Route == "/billing/ChangeSubscription", "the subscription is renewed before its due date");
    }

    [Fact]
    public async Task Renewal_PayerChangedSinceTheCustomerWasCached_IsMadeInTheNameOfTheNewPayer()
    {
        // Arrange
        var newPayer = await InviteMember(EmployeeType.User);
        await _webApiClient.Authenticate(Owner);

        Payments.Customer(Owner.Email)
            .Balance(5m)
            .Paid(Plans.AdminWalletProductId, quantity: 1, DateTime.UtcNow + _dueIn, Owner.Email)
            .On(PaymentService.Billing, "POST", "/billing/ChangeSubscription", "true");

        await _portalQuotaApi.GetPortalTariffAsync(true, TestContext.Current.CancellationToken);

        // the stack keeps the owner as the customer, and billing gets another payer meanwhile
        await _paymentApi.GetCustomerInfoAsync(true, TestContext.Current.CancellationToken);
        Payments.Customer(newPayer.Email);

        // Act
        var calls = await WaitForRenewalAsync();

        // Assert
        calls.Should().Contain(call => call.Route == "/billing/ChangeSubscription", "the subscription is renewed before its due date");

        // the subscription is extended, so the audit trail can still be read
        Payments.Paid(Plans.AdminWalletProductId, quantity: 1, DateTime.UtcNow.Date.AddMonths(1), newPayer.Email);
        await _portalQuotaApi.GetPortalTariffAsync(true, TestContext.Current.CancellationToken);

        var renewed = (await PollAuditAsync(MessageAction.CustomerSubscriptionUpdated)).Should().ContainSingle().Subject;
        renewed.UserId.Should().Be(newPayer.Id, "the payer billing named before the top-up pays");
    }

    [Fact]
    public async Task Renewal_WalletCoversTheCostWithoutAPaymentMethod_PaysTheNextPeriod()
    {
        // Arrange
        Payments.Customer(Owner.Email, paymentMethodStatus: 0)
            .Balance(100m)
            .Paid(Plans.AdminWalletProductId, quantity: 1, DateTime.UtcNow + _dueIn, Owner.Email)
            .On(PaymentService.Billing, "POST", "/billing/ChangeSubscription", "true");

        await _portalQuotaApi.GetPortalTariffAsync(true, TestContext.Current.CancellationToken);

        await _paymentApi.GetCustomerInfoAsync(true, TestContext.Current.CancellationToken);
        var askedBefore = AskedAboutCustomer();

        // Act
        var calls = await WaitForRenewalAsync();

        // Assert
        calls.Should().Contain(call => call.Route == "/billing/ChangeSubscription", "the wallet holds the price, so no payment method is needed");
        calls.Should().NotContain(call => call.Route == "/billing/Deposit", "the wallet already holds the price");
        calls.TakeWhile(call => call.Route != "/billing/ChangeSubscription").Count(call => call.Route == "/billing/GetCustomerInfo")
            .Should().Be(askedBefore, "nothing is to be charged, so the payment method is not asked about");
    }

    /// <summary>
    /// Waits until the renewal has asked billing about the customer, past the <paramref name="askedBefore"/> requests
    /// made so far, and has left the journal, or has charged something, and asserts that it charged nothing.
    /// </summary>
    private async Task ShouldRenewWithoutAChargeAsync(int askedBefore)
    {
        await using var journal = await _fixture.OpenRenewalJournalAsync(TestContext.Current.CancellationToken);

        var deadline = DateTime.UtcNow + _renewalDeadline;

        while (DateTime.UtcNow < deadline &&
               !PaymentCalls.Any(call => call.Route is "/billing/Deposit" or "/billing/ChangeSubscription") &&
               (AskedAboutCustomer() == askedBefore || await journal.FindEntryAsync(TenantId, TestContext.Current.CancellationToken) != null))
        {
            await Task.Delay(1000, TestContext.Current.CancellationToken);
        }

        PaymentCalls.Should().NotContain(call => call.Route == "/billing/Deposit", "there is no payment method to charge");
        PaymentCalls.Should().NotContain(call => call.Route == "/billing/ChangeSubscription", "the wallet does not hold the price");
        AskedAboutCustomer().Should().BeGreaterThan(askedBefore, "the renewal was made, and asked billing before it gave the top-up up");
        (await journal.FindEntryAsync(TenantId, TestContext.Current.CancellationToken)).Should().BeNull("the renewal is over");
    }

    private int AskedAboutCustomer()
    {
        return PaymentCalls.Count(call => call.Route == "/billing/GetCustomerInfo");
    }

    private async Task<List<PaymentServiceCall>> WaitForRenewalAsync()
    {
        var deadline = DateTime.UtcNow + _renewalDeadline;

        while (true)
        {
            var calls = PaymentCalls.ToList();

            if (calls.Exists(call => call.Route == "/billing/ChangeSubscription") || DateTime.UtcNow >= deadline)
            {
                return calls;
            }

            await Task.Delay(1000, TestContext.Current.CancellationToken);
        }
    }
}
