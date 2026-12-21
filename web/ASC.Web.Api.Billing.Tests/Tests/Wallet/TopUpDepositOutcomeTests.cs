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
/// Topping up the wallet (<c>POST payment/deposit</c>) when the outcome of the charge is unknown. It used to be
/// answered 200 <c>false</c>, the answer of a decline, so a client was invited to charge the payer again. It is now
/// an error: 402 when the billing service fails, 500 when its answer
/// cannot be read.
/// </summary>
public class TopUpDepositOutcomeTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    [Fact]
    [Trait("Bug", "86085")]
    public async Task TopUpDeposit_BillingFailsTheCharge_IsAnErrorNotADecline()
    {
        // Arrange
        Payments.Customer(Owner.Email).Balance(10m)
            .On(PaymentService.Billing, "POST", "/billing/Deposit", """{"title":"Internal Server Error","status":500}""", HttpStatusCode.InternalServerError);

        // Act
        var exception = await Record.ExceptionAsync(
            async () => await _paymentApi.TopUpDepositAsync(new TopUpDepositRequestDto(100, "USD"), TestContext.Current.CancellationToken));

        // Assert
        PaymentCalls.Count(call => call.Route == "/billing/Deposit").Should().Be(1);
        var error = exception.Should().BeOfType<ApiException>("a charge whose outcome is unknown is not reported as declined").Subject;
        error.ErrorCode.Should().Be(402);
        error.ErrorContent!.ToString().Should().Contain("did not complete the top-up")
            .And.NotContain("Billing request failed", "the status and the body billing answered with are not passed on");
    }

    [Fact]
    [Trait("Bug", "86085")]
    public async Task TopUpDeposit_BillingAnswerUnreadable_IsAnErrorNotADecline()
    {
        // Arrange
        Payments.Customer(Owner.Email).Balance(10m)
            .On(PaymentService.Billing, "POST", "/billing/Deposit", "{not json");

        // Act
        var exception = await Record.ExceptionAsync(
            async () => await _paymentApi.TopUpDepositAsync(new TopUpDepositRequestDto(100, "USD"), TestContext.Current.CancellationToken));

        // Assert
        PaymentCalls.Count(call => call.Route == "/billing/Deposit").Should().Be(1);
        var error = exception.Should().BeOfType<ApiException>("a charge whose outcome is unknown is not reported as declined").Subject;
        error.ErrorCode.Should().Be(500);
        error.ErrorContent!.ToString().Should().Contain("could not be read");
    }
}
