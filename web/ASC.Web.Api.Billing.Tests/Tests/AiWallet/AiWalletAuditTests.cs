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
/// The audit trail of the AI wallet: one event per transfer with its amount and currency, one per changed setting that
/// names the setting in words, none for a transfer the accounting service refused.
/// </summary>
public class AiWalletAuditTests(AspireAppFixture fixture) : AiWalletTestBase(fixture)
{
    private const string TopUpAction = "CustomerAiWalletToppedUp";

    [Theory]
    [InlineData("topUp", TopUpRoute, TopUpAction, "AI wallet topped up: 5.25 USD")]
    [InlineData("return", ReturnRoute, "CustomerAiWalletReturned", "Money returned from the AI wallet: 5.25 USD")]
    public async Task Transfer_Confirmed_WritesOneEventWithTheAmount(string operation, string route, string action, string expected)
    {
        ArrangeAiWalletOn().On(PaymentService.Accounting, "POST", route, Transfer);

        await SendAsync(HttpMethod.Post, $"{Path}/{operation}", """{"amount":5.25}""");

        (await AuditAsync(action, events => events.Count > 0)).Should().Equal(expected);
    }

    // The setting is named by the action itself, so the reader sees it in the language of the portal, never as the
    // value the API takes.
    [Theory]
    [InlineData("MainBalance", "Stop", "CustomerAiFallbackSetToStop", "AI set to stop once the AI wallet is spent")]
    [InlineData("Stop", "MainBalance", "CustomerAiFallbackSetToWallet", "AI set to be paid from the wallet once the AI wallet is spent")]
    public async Task UpdateAiFallback_Changed_WritesTheSettingInWords(string current, string sent, string action, string expected)
    {
        var balance = On.Replace("\"MainBalance\"", $"\"{current}\"");
        Payments.Customer(Owner.Email)
            .On(PaymentService.Accounting, "GET", BalanceRoute, balance)
            .On(PaymentService.Accounting, "PUT", FallbackRoute, On.Replace("\"MainBalance\"", $"\"{sent}\""));

        await SendAsync(HttpMethod.Put, $"{Path}/fallback", $$"""{"fallback":"{{sent}}"}""");

        (await AuditAsync(action, events => events.Count > 0)).Should().Equal(expected);
    }

    [Fact]
    public async Task TopUpAiWallet_Refused_WritesNoEvent()
    {
        ArrangeAiWalletOn().On(PaymentService.Accounting, "POST", TopUpRoute, """{"title":"Payment required","status":402,"code":"insufficient_balance"}""", HttpStatusCode.PaymentRequired);
        var exception = await FailureOfAsync(HttpMethod.Post, $"{Path}/topUp", """{"amount":5.25}""");

        // A confirmed transfer after the refused one: once its event is there, an event of the refusal would be too.
        Payments.On(PaymentService.Accounting, "POST", TopUpRoute, Transfer.Replace("5.25", "7"));
        await SendAsync(HttpMethod.Post, $"{Path}/topUp", """{"amount":7}""");
        var events = await AuditAsync(TopUpAction, events => events.Contains("AI wallet topped up: 7 USD"));

        exception.ErrorCode.Should().Be(402);
        events.Should().Equal("AI wallet topped up: 7 USD");
    }

    // The trail is written after the request returns, so it is read until `until` holds or 30 s pass, and the last read is
    // returned. The SDK the suite pins knows no AI wallet action, so the trail is read as raw JSON.
    private async Task<List<string>> AuditAsync(string action, Func<List<string>, bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            var events = (await SendAsync(HttpMethod.Get, $"api/2.0/security/audit/events/filter?action={action}"))
                .EnumerateArray()
                .Select(e => e.GetProperty("action").GetString()!)
                .ToList();

            if (until(events) || DateTime.UtcNow >= deadline)
            {
                return events;
            }

            await Task.Delay(1000, TestContext.Current.CancellationToken);
        }
    }
}
