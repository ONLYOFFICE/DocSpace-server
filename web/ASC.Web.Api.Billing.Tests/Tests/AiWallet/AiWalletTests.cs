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
/// The AI wallet (<c>payment/customer/aiBalance</c>): available only while the accounting service keeps AI money apart.
/// </summary>
public class AiWalletTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    private const string BalanceRoute = "/customer/by-name/{portalId}/ai-balance";
    private const string FallbackRoute = "/customer/by-name/{portalId}/ai-fallback";
    private const string TopUpRoute = "/operation/ai-credit";
    private const string Path = "api/2.0/portal/payment/customer/aiBalance";

    private const string Off =
        """{"accountCurrency":"USD","available":50,"fallback":"MainBalance","quota":null,"quotaLots":[],"bonus":{"balance":0,"available":0},"wallet":null,"main":{"balance":50,"available":50}}""";

    private const string On =
        """
        {"accountCurrency":"USD","available":87.5,"fallback":"MainBalance","quota":{"balance":18,"available":17.5},
         "quotaLots":[{"operationId":7,"amount":30,"remaining":18,"startsAt":"2026-12-01T09:00:00Z","expiresAt":"2027-01-01T09:00:00Z"}],
         "bonus":{"balance":0,"available":0},"wallet":{"balance":20,"available":20},"main":{"balance":50,"available":50}}
        """;

    [Fact]
    public async Task GetCustomerAiBalance_AiWalletOn_ReturnsEveryPart()
    {
        Payments.Customer(Owner.Email).On(PaymentService.Accounting, "GET", BalanceRoute, On);

        var balance = await RawResponseAsync(HttpMethod.Get, Path);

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
        using var topUp = await TopUpAsync();

        read.StatusCode.Should().Be(HttpStatusCode.OK);
        (await read.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().NotContain("fallback");
        topUp.StatusCode.Should().Be(HttpStatusCode.NotFound);
        PaymentCalls.Should().NotContain(call => call.Route == TopUpRoute);
    }

    [Fact]
    public async Task TopUpAiWallet_AiWalletOn_MovesTheMoney()
    {
        Payments.Customer(Owner.Email)
            .On(PaymentService.Accounting, "GET", BalanceRoute, On)
            .On(PaymentService.Accounting, "POST", TopUpRoute, """{"operationId":9,"amount":5.25,"currency":"USD","quantity":1}""");

        var transfer = await RawResponseAsync(HttpMethod.Post, $"{Path}/topUp", """{"amount":5.25}""");

        transfer.GetProperty("operationId").GetInt64().Should().Be(9);
        transfer.GetProperty("amount").GetDecimal().Should().Be(5.25m);
    }

    [Theory]
    [InlineData(HttpStatusCode.PaymentRequired, """{"title":"Payment required","status":402,"code":"insufficient_balance"}""", HttpStatusCode.PaymentRequired)]
    [InlineData(HttpStatusCode.InternalServerError, "{}", HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.OK, "<html>proxy</html>", HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.BadRequest, """{"title":"Bad request","status":400,"code":"customer_not_found"}""", HttpStatusCode.NotFound)]
    public async Task TopUpAiWallet_AccountingDoesNotConfirm_AnswersTheCause(HttpStatusCode status, string answer, HttpStatusCode expected)
    {
        Payments.Customer(Owner.Email)
            .On(PaymentService.Accounting, "GET", BalanceRoute, On)
            .On(PaymentService.Accounting, "POST", TopUpRoute, answer, status);

        using var response = await TopUpAsync();

        response.StatusCode.Should().Be(expected);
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

                return PaymentServiceAnswer.Json(HttpStatusCode.BadRequest, """{"title":"Bad request","status":400,"code":"bad_request","detail":"No AI service group is chosen"}""");
            });

        using var response = await TopUpAsync();

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task UpdateAiFallback_SameSetting_IsNotSent()
    {
        Payments.Customer(Owner.Email).On(PaymentService.Accounting, "GET", BalanceRoute, On);

        var balance = await RawResponseAsync(HttpMethod.Put, $"{Path}/fallback", """{"fallback":"MainBalance"}""");

        balance.GetProperty("fallback").GetString().Should().Be("MainBalance");
        PaymentCalls.Should().NotContain(call => call.Route == FallbackRoute);
    }

    private async Task<HttpResponseMessage> TopUpAsync()
    {
        using var content = new StringContent("""{"amount":5}""", Encoding.UTF8, "application/json");

        return await _webApiClient.PostAsync($"{Path}/topUp", content, TestContext.Current.CancellationToken);
    }
}
