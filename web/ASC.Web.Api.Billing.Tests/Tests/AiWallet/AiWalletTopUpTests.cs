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

namespace ASC.Web.Api.Billing.Tests.Tests.AiWallet;

/// <summary>
/// <c>POST payment/customer/aiBalance/topUp</c>: the portal's money moved from the wallet to the AI wallet.
/// </summary>
public class AiWalletTopUpTests(AspireAppFixture fixture) : AiWalletTestBase(fixture)
{
    [Fact]
    public async Task TopUpAiWallet_AiWalletOn_MovesTheMoney()
    {
        ArrangeAiWalletOn().On(PaymentService.Accounting, "POST", TopUpRoute, Transfer);

        var transfer = await SendAsync(HttpMethod.Post, $"{Path}/topUp", """{"amount":5.25}""");

        transfer.GetProperty("operationId").GetInt64().Should().Be(9);
        transfer.GetProperty("amount").GetDecimal().Should().Be(5.25m);
        transfer.GetProperty("currency").GetString().Should().Be("USD");
        SentSum(TopUpRoute).Should().Be(5.25m);
    }

    // The smallest amount, the largest, and one with every digit after the point the balances have.
    [Theory]
    [InlineData("0.0000000001")]
    [InlineData("999999")]
    [InlineData("1.1234567891")]
    public async Task TopUpAiWallet_AmountWithinTheBounds_IsSent(string amount)
    {
        ArrangeAiWalletOn().On(PaymentService.Accounting, "POST", TopUpRoute, Transfer);

        await SendAsync(HttpMethod.Post, $"{Path}/topUp", $$"""{"amount":{{amount}}}""");

        SentSum(TopUpRoute).Should().Be(decimal.Parse(amount, CultureInfo.InvariantCulture));
    }

    // Zero, a debt, one step over the largest amount, and one digit after the point more than the balances have.
    [Theory]
    [InlineData("0", "Amount")]
    [InlineData("-1", "Amount")]
    [InlineData("999999.0000000001", "Amount")]
    [InlineData("1.12345678901", "Invalid amount")]
    public async Task TopUpAiWallet_AmountOutOfTheBounds_ThrowsBadRequest(string amount, string reason)
    {
        ArrangeAiWalletOn().On(PaymentService.Accounting, "POST", TopUpRoute, Transfer);

        var exception = await FailureOfAsync(HttpMethod.Post, $"{Path}/topUp", $$"""{"amount":{{amount}}}""");

        exception.ErrorCode.Should().Be(400);
        exception.ErrorContent!.ToString().Should().Contain(reason);
        PaymentCalls.Should().NotContain(call => call.Route == TopUpRoute);
    }

    [Theory]
    [InlineData(HttpStatusCode.PaymentRequired, """{"title":"Payment required","status":402,"code":"insufficient_balance"}""", 402, "Payment required")]
    [InlineData(HttpStatusCode.InternalServerError, "{}", 502, "Accounting request failed")]
    [InlineData(HttpStatusCode.OK, Unreadable, 500, "could not be read")]
    [InlineData(HttpStatusCode.OK, Empty, 500, "could not be read")]
    [InlineData(HttpStatusCode.BadRequest, """{"title":"Bad request","status":400,"code":"customer_not_found"}""", 404, "AI wallet could not be found")]
    public async Task TopUpAiWallet_AccountingDoesNotConfirm_AnswersTheCause(HttpStatusCode status, string answer, int expected, string reason)
    {
        ArrangeAiWalletOn().On(PaymentService.Accounting, "POST", TopUpRoute, answer, status);

        var exception = await FailureOfAsync(HttpMethod.Post, $"{Path}/topUp", """{"amount":5}""");

        exception.ErrorCode.Should().Be(expected);
        exception.ErrorContent!.ToString().Should().Contain(reason);
    }

    [Fact]
    public async Task TopUpAiWallet_SwitchedOffBeforeTheTransfer_ThrowsNotFound()
    {
        var balance = On;
        Payments.Customer(Owner.Email)
            .On(PaymentService.Accounting, "GET", BalanceRoute, _ => PaymentServiceAnswer.Json(balance))
            .On(PaymentService.Accounting, "POST", TopUpRoute, _ =>
            {
                balance = Off;

                return PaymentServiceAnswer.Json(HttpStatusCode.BadRequest, Refusal);
            });

        var exception = await FailureOfAsync(HttpMethod.Post, $"{Path}/topUp", """{"amount":5}""");

        exception.ErrorCode.Should().Be(404);
        exception.ErrorContent!.ToString().Should().Contain("AI wallet could not be found");
    }

    // The balance read after the refusal fails: the refusal is the answer, not the failure of the read (a 502).
    [Fact]
    public async Task TopUpAiWallet_RefusedAndTheBalanceCannotBeRead_AnswersTheRefusal()
    {
        var reads = 0;
        Payments.Customer(Owner.Email)
            .On(PaymentService.Accounting, "GET", BalanceRoute, _ => ++reads == 1
                ? PaymentServiceAnswer.Json(On)
                : PaymentServiceAnswer.Json(HttpStatusCode.InternalServerError, "{}"))
            .On(PaymentService.Accounting, "POST", TopUpRoute, Refusal, HttpStatusCode.BadRequest);

        var exception = await FailureOfAsync(HttpMethod.Post, $"{Path}/topUp", """{"amount":5}""");

        reads.Should().BeGreaterThan(1, "the balance is read again after the refusal");
        exception.ErrorCode.Should().Be(500);
        exception.ErrorContent!.ToString().Should().Contain("No AI service group is chosen");
    }
}
