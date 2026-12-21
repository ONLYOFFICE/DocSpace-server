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
/// <c>POST payment/customer/aiBalance/return</c>: the portal's money moved from the AI wallet back to the wallet.
/// </summary>
public class AiWalletReturnTests(AspireAppFixture fixture) : AiWalletTestBase(fixture)
{
    [Fact]
    public async Task ReturnFromAiWallet_AiWalletOn_MovesTheMoneyBack()
    {
        ArrangeAiWalletOn().On(PaymentService.Accounting, "POST", ReturnRoute, Transfer);

        var transfer = await SendAsync(HttpMethod.Post, $"{Path}/return", """{"amount":5.25}""");

        transfer.GetProperty("operationId").GetInt64().Should().Be(9);
        transfer.GetProperty("amount").GetDecimal().Should().Be(5.25m);
        SentSum(ReturnRoute).Should().Be(5.25m);
        PaymentCalls.Should().NotContain(call => call.Route == TopUpRoute);
    }

    [Theory]
    [InlineData(HttpStatusCode.PaymentRequired, """{"title":"Payment required","status":402,"code":"insufficient_balance"}""", 402, "Payment required")]
    [InlineData(HttpStatusCode.InternalServerError, "{}", 502, "Accounting request failed")]
    [InlineData(HttpStatusCode.OK, Unreadable, 500, "could not be read")]
    [InlineData(HttpStatusCode.OK, Empty, 500, "could not be read")]
    public async Task ReturnFromAiWallet_AccountingDoesNotConfirm_AnswersTheCause(HttpStatusCode status, string answer, int expected, string reason)
    {
        ArrangeAiWalletOn().On(PaymentService.Accounting, "POST", ReturnRoute, answer, status);

        var exception = await FailureOfAsync(HttpMethod.Post, $"{Path}/return", """{"amount":5}""");

        exception.ErrorCode.Should().Be(expected);
        exception.ErrorContent!.ToString().Should().Contain(reason);
    }

    [Fact]
    public async Task ReturnFromAiWallet_AmountTooPrecise_ThrowsBadRequest()
    {
        ArrangeAiWalletOn().On(PaymentService.Accounting, "POST", ReturnRoute, Transfer);

        var exception = await FailureOfAsync(HttpMethod.Post, $"{Path}/return", """{"amount":1.12345678901}""");

        exception.ErrorCode.Should().Be(400);
        exception.ErrorContent!.ToString().Should().Contain("Invalid amount");
        PaymentCalls.Should().NotContain(call => call.Route == ReturnRoute);
    }
}
