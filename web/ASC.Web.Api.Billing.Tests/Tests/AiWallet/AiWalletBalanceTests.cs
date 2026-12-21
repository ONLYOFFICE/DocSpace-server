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
/// <c>GET payment/customer/aiBalance</c>: the money of the portal for AI, empty while the accounting service keeps no AI
/// money apart.
/// </summary>
public class AiWalletBalanceTests(AspireAppFixture fixture) : AiWalletTestBase(fixture)
{
    [Fact]
    public async Task GetCustomerAiBalance_AiWalletOn_ReturnsEveryPart()
    {
        ArrangeAiWalletOn();

        var balance = await SendAsync(HttpMethod.Get, Path);

        balance.GetProperty("currency").GetString().Should().Be("USD");
        balance.GetProperty("fallback").GetString().Should().Be("MainBalance");
        balance.GetProperty("quota").GetProperty("available").GetDecimal().Should().Be(17.5m);
        balance.GetProperty("wallet").GetProperty("balance").GetDecimal().Should().Be(20);
        balance.GetProperty("bonus").GetProperty("available").GetDecimal().Should().Be(0);
        ShouldCarryAnOffset(balance.GetProperty("quotaLots")[0].GetProperty("expiresAt"), new DateTime(2027, 1, 1, 9, 0, 0, DateTimeKind.Utc));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, Off)]
    [InlineData(HttpStatusCode.NotFound, "{}")]
    public async Task AiWallet_AccountingKeepsNoAiMoneyApart_IsEmptyAndRefusesATransfer(HttpStatusCode status, string answer)
    {
        Payments.Customer(Owner.Email).On(PaymentService.Accounting, "GET", BalanceRoute, answer, status);

        using var read = await _webApiClient.GetAsync(Path, TestContext.Current.CancellationToken);
        var topUp = await FailureOfAsync(HttpMethod.Post, $"{Path}/topUp", """{"amount":5}""");

        read.StatusCode.Should().Be(HttpStatusCode.OK);
        (await read.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().NotContain("fallback");
        topUp.ErrorCode.Should().Be(404);
        topUp.ErrorContent!.ToString().Should().Contain("AI wallet could not be found");
        PaymentCalls.Should().NotContain(call => call.Route == TopUpRoute);
    }

    [Fact]
    public async Task GetCustomerAiBalance_AccountingFails_ThrowsBadGateway()
    {
        Payments.Customer(Owner.Email).On(PaymentService.Accounting, "GET", BalanceRoute, "{}", HttpStatusCode.InternalServerError);

        var exception = await FailureOfAsync(HttpMethod.Get, Path);

        exception.ErrorCode.Should().Be(502);
        exception.ErrorContent!.ToString().Should().Contain("Accounting request failed");
    }

    [Theory]
    [InlineData(Unreadable)]
    [InlineData(Empty)]
    public async Task GetCustomerAiBalance_AnswerUnreadable_IsAServerError(string answer)
    {
        Payments.Customer(Owner.Email).On(PaymentService.Accounting, "GET", BalanceRoute, answer);

        var exception = await FailureOfAsync(HttpMethod.Get, Path);

        exception.ErrorCode.Should().Be(500);
        exception.ErrorContent!.ToString().Should().Contain("could not be read");
    }
}
