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
/// <c>PUT payment/customer/aiBalance/fallback</c>: what pays for AI after the AI wallet is spent.
/// </summary>
public class AiWalletFallbackTests(AspireAppFixture fixture) : AiWalletTestBase(fixture)
{
    [Fact]
    public async Task UpdateAiFallback_SameSetting_IsNotSent()
    {
        ArrangeAiWalletOn();

        var balance = await SendAsync(HttpMethod.Put, $"{Path}/fallback", """{"fallback":"MainBalance"}""");

        balance.GetProperty("fallback").GetString().Should().Be("MainBalance");
        PaymentCalls.Should().NotContain(call => call.Route == FallbackRoute);
    }

    [Fact]
    public async Task UpdateAiFallback_OtherSetting_IsSentAndReturned()
    {
        ArrangeAiWalletOn().On(PaymentService.Accounting, "PUT", FallbackRoute, On.Replace("\"MainBalance\"", "\"Stop\""));

        var balance = await SendAsync(HttpMethod.Put, $"{Path}/fallback", """{"fallback":"Stop"}""");

        balance.GetProperty("fallback").GetString().Should().Be("Stop");
        var call = PaymentCalls.Should().ContainSingle(c => c.Route == FallbackRoute).Subject;
        using var body = JsonDocument.Parse(call.Body!);
        body.RootElement.GetProperty("fallback").GetString().Should().Be("Stop");
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "{}", 502, "Accounting request failed")]
    [InlineData(HttpStatusCode.OK, Unreadable, 500, "could not be read")]
    [InlineData(HttpStatusCode.OK, Empty, 500, "could not be read")]
    public async Task UpdateAiFallback_AccountingDoesNotConfirm_AnswersTheCause(HttpStatusCode status, string answer, int expected, string reason)
    {
        ArrangeAiWalletOn().On(PaymentService.Accounting, "PUT", FallbackRoute, answer, status);

        var exception = await FailureOfAsync(HttpMethod.Put, $"{Path}/fallback", """{"fallback":"Stop"}""");

        exception.ErrorCode.Should().Be(expected);
        exception.ErrorContent!.ToString().Should().Contain(reason);
    }
}
