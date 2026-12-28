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


namespace ASC.Web.Api.Billing.Tests.Tests.Customer;

/// <summary>
/// Bug 86428: a read of the billing customer that fails is kept as "no customer" for 10 minutes, so the top-ups of the wallet
/// (<c>GET payment/customer/deposits</c>) come back empty, as for a portal without a customer, while billing is down
/// and for up to 10 minutes after it is back. A failure of the top-ups themselves already answers 402 (bug 86086).
/// </summary>
public class CustomerReadFailureTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    private const string OneTopUp = """{"collection":[{"id":15342,"date":"2026-10-23T11:13:53Z","sum":40.0,"currency":"USD","status":"Completed","paymentRef":"pi_3QabcDEF"}],"offset":0,"limit":25,"totalQuantity":1,"totalPage":1,"currentPage":1}""";

    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "86428")]
    public async Task GetCustomerDeposits_BillingFailsTheCustomerRead_ThrowsPaymentRequired()
    {
        // Arrange
        Payments.CustomerUnavailable().Balance(10m)
            .On(PaymentService.Accounting, "GET", "/customer/by-name/{portalId}/deposits", OneTopUp);

        // Act
        var exception = await Record.ExceptionAsync(
            async () => await _paymentApi.GetCustomerDepositsAsync(cancellationToken: TestContext.Current.CancellationToken));

        // Assert
        PaymentCalls.Should().Contain(call => call.Route == "/billing/GetCustomerInfo", "the customer is read from billing");
        exception.Should().BeOfType<ApiException>("a failed read of the customer is not a portal without a customer")
            .Which.ErrorCode.Should().Be(402);
    }

    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "86428")]
    public async Task GetCustomerDeposits_BillingBackAfterAFailedCustomerRead_ListsTheTopUps()
    {
        // Arrange: a read while billing is down, then billing answers again
        Payments.CustomerUnavailable().Balance(10m)
            .On(PaymentService.Accounting, "GET", "/customer/by-name/{portalId}/deposits", OneTopUp);

        await Record.ExceptionAsync(
            async () => await _paymentApi.GetCustomerDepositsAsync(cancellationToken: TestContext.Current.CancellationToken));

        Payments.Customer(Owner.Email);

        // Act
        var deposits = (await _paymentApi.GetCustomerDepositsAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        deposits.Should().NotBeNull("billing answers again, so the portal is a customer with one top-up");
        deposits!.Collection.Should().ContainSingle().Which.Id.Should().Be(15342);
    }
}
