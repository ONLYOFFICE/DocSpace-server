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
/// The check for a top-up not finished yet (<c>GET payment/deposit/open</c>): billing is asked on every call, its status
/// comes back as the API names it, and what billing cannot answer is told apart from a portal it does not know.
/// </summary>
public class OpenDepositTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    private const string OpenDepositRoute = "/billing/GetOpenDeposit";

    [Theory]
    [InlineData("none", "None")]
    [InlineData("processing", "Processing")]
    [InlineData("action_required", "ActionRequired")]
    public async Task GetOpenDeposit_BillingAnswersAStatus_ReturnsItAndAsksForThePortal(string answered, string expected)
    {
        // Arrange
        Payments.Customer(Owner.Email);
        Payments.On(PaymentService.Billing, "POST", OpenDepositRoute, $$"""{"Status":"{{answered}}"}""");

        // Act
        var status = await GetOpenDepositStatusAsync(TestContext.Current.CancellationToken);

        // Assert
        status.Should().Be(expected);

        var call = PaymentCalls.Should().ContainSingle(c => c.Route == OpenDepositRoute).Subject;
        BillingValue(call, "PortalId").Should().Be(PaymentServiceStub.PortalIdOf(TenantId));
    }

    [Fact]
    public async Task GetOpenDeposit_BillingAnswersTopUps_ReturnsThemOldestFirstWithAnOffsetOnCreated()
    {
        // Arrange
        Payments.Customer(Owner.Email);
        Payments.On(PaymentService.Billing, "POST", OpenDepositRoute, """
            {
              "Status": "action_required",
              "Deposits": [
                {"Id": "in_1QAbc", "Status": "action_required", "Amount": 50.0, "Currency": "USD", "ChargedAmount": 55.0, "ChargedCurrency": "USD", "Created": "2026-12-14T08:13:20Z", "Url": "https://invoice.stripe.com/i/abc"},
                {"Id": "in_1QAbd", "Status": "processing", "Amount": 22.0, "Currency": "USD", "ChargedAmount": 20.0, "ChargedCurrency": "EUR", "Created": "2026-12-15T09:13:20Z", "Url": "https://invoice.stripe.com/i/abd"}
              ]
            }
            """);

        // Act
        var response = await GetOpenDepositAsync(TestContext.Current.CancellationToken);

        // Assert
        response.GetProperty("status").GetString().Should().Be("ActionRequired");

        var deposits = response.GetProperty("deposits").EnumerateArray().ToList();
        deposits.Select(d => d.GetProperty("id").GetString()).Should().Equal("in_1QAbc", "in_1QAbd");

        var first = deposits[0];
        first.GetProperty("status").GetString().Should().Be("ActionRequired");
        first.GetProperty("amount").GetDecimal().Should().Be(50.0m);
        first.GetProperty("currency").GetString().Should().Be("USD");
        first.GetProperty("chargedAmount").GetDecimal().Should().Be(55.0m);
        first.GetProperty("chargedCurrency").GetString().Should().Be("USD");
        first.GetProperty("url").GetString().Should().Be("https://invoice.stripe.com/i/abc");
        ShouldCarryAnOffset(first.GetProperty("created"), new DateTime(2026, 12, 14, 8, 13, 20, DateTimeKind.Utc));

        deposits[1].GetProperty("status").GetString().Should().Be("Processing");
        deposits[1].GetProperty("chargedCurrency").GetString().Should().Be("EUR");
    }

    [Fact]
    public async Task GetOpenDeposit_BillingOmitsTheList_ReturnsAnEmptyDepositsList()
    {
        // Arrange
        Payments.Customer(Owner.Email);
        Payments.On(PaymentService.Billing, "POST", OpenDepositRoute, """{"Status":"none"}""");

        // Act
        var response = await GetOpenDepositAsync(TestContext.Current.CancellationToken);

        // Assert
        response.GetProperty("status").GetString().Should().Be("None");
        response.GetProperty("deposits").EnumerateArray().Should().BeEmpty();
    }

    [Fact]
    public async Task GetOpenDeposit_CalledTwice_AsksBillingEachTime()
    {
        // Arrange
        Payments.Customer(Owner.Email);
        Payments.On(PaymentService.Billing, "POST", OpenDepositRoute, """{"Status":"processing"}""");
        await GetOpenDepositStatusAsync(TestContext.Current.CancellationToken);
        Payments.On(PaymentService.Billing, "POST", OpenDepositRoute, """{"Status":"none"}""");

        // Act
        var status = await GetOpenDepositStatusAsync(TestContext.Current.CancellationToken);

        // Assert
        status.Should().Be("None", "the answer of a moment ago is not kept");
        PaymentCalls.Count(c => c.Route == OpenDepositRoute).Should().Be(2);
    }

    [Fact]
    public async Task GetOpenDeposit_StripeUnavailable_Returns402()
    {
        // Arrange
        Payments.Customer(Owner.Email);
        Payments.On(PaymentService.Billing, "POST", OpenDepositRoute, """{"Message":"error: stripe unavailable"}""");

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(() => GetOpenDepositStatusAsync(TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(402);
        exception.ErrorContent!.ToString().Should().Contain("stripe unavailable");
    }

    [Fact]
    public async Task GetOpenDeposit_StatusThisVersionDoesNotKnow_Returns402()
    {
        // Arrange
        Payments.Customer(Owner.Email);
        Payments.On(PaymentService.Billing, "POST", OpenDepositRoute, """{"Status":"refunding"}""");

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(() => GetOpenDepositStatusAsync(TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(402);
        exception.ErrorContent!.ToString().Should().Contain("unknown top-up status");
    }

    [Fact]
    public async Task GetOpenDeposit_BillingCannotFindThePortalCustomer_Returns404()
    {
        // Arrange
        Payments.Customer(Owner.Email);
        Payments.On(PaymentService.Billing, "POST", OpenDepositRoute, """{"Message":"error: cannot find portal customer"}""");

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(() => GetOpenDepositStatusAsync(TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(404);
        exception.ErrorContent!.ToString().Should().Contain("Customer could not be found");
    }

    [Fact]
    public async Task GetOpenDeposit_PortalIsNoBillingCustomer_Returns404WithoutAskingForTheTopUps()
    {
        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(() => GetOpenDepositStatusAsync(TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(404);
        exception.ErrorContent!.ToString().Should().Contain("Customer could not be found");
        PaymentCalls.Should().NotContain(c => c.Route == OpenDepositRoute);
    }
}
