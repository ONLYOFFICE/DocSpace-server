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

namespace ASC.Core.Common.Tests;

/// <summary>
/// What <see cref="TariffService.HasPositiveBalanceAsync"/> takes for the customer's own money: the wallet and the AI
/// wallet. The answer decides how long an unused portal is kept, so a failed read is "unknown", never "no money".
/// </summary>
public class TariffServiceOwnMoneyTests
{
    private const string PaymentRegion = "portal-";
    private const string BalancePath = $"/api/customer/by-name/{PaymentRegion}1/balance";
    private const string AiBalancePath = $"/api/customer/by-name/{PaymentRegion}1/ai-balance";

    private const string AiOff = """{"accountCurrency":"USD","available":0,"fallback":"MainBalance","quota":null,"quotaLots":[],"bonus":{"balance":0,"available":0},"wallet":null,"main":{"balance":0,"available":0}}""";

    [Theory]
    [InlineData(20, true)]
    [InlineData(0, false)]
    [InlineData(-5, false)]
    public async Task HasPositiveBalance_EmptyWallet_TheAiWalletDecides(int aiWallet, bool expected)
    {
        var (hasMoney, _) = await AskAsync(0, Reply(HttpStatusCode.OK, AiOn(aiWallet, quota: 0)));

        hasMoney.Should().Be(expected);
    }

    [Fact]
    public async Task HasPositiveBalance_OnlyAnAiQuota_IsNotMoney()
    {
        var (hasMoney, _) = await AskAsync(0, Reply(HttpStatusCode.OK, AiOn(wallet: 0, quota: 30)));

        hasMoney.Should().BeFalse();
    }

    [Fact]
    public async Task HasPositiveBalance_MoneyOnTheWallet_DoesNotAskForTheAiWallet()
    {
        var (hasMoney, accounting) = await AskAsync(10, Reply(HttpStatusCode.OK, AiOn(wallet: 0, quota: 0)));

        hasMoney.Should().BeTrue();
        accounting.Requests.Should().NotContain(request => request.Path == AiBalancePath);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, AiOff)]
    [InlineData(HttpStatusCode.NotFound, "")]
    public async Task HasPositiveBalance_NoAiWallets_IsFalse(HttpStatusCode status, string answer)
    {
        var (hasMoney, _) = await AskAsync(0, Reply(status, answer));

        hasMoney.Should().BeFalse();
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "")]
    [InlineData(HttpStatusCode.OK, "<html>Bad Gateway</html>")]
    public async Task HasPositiveBalance_AiBalanceNotRead_IsUnknown(HttpStatusCode status, string answer)
    {
        var (hasMoney, _) = await AskAsync(0, Reply(status, answer));

        hasMoney.Should().BeNull();
    }

    // Each read is given the whole wait: an empty wallet that answers late leaves the AI wallet its own time.
    [Fact]
    public async Task HasPositiveBalance_BothReadsSlow_EachGetsTheWholeWait()
    {
        var late = TimeSpan.FromMilliseconds(700);

        var (hasMoney, _) = await AskAsync(0, Reply(HttpStatusCode.OK, AiOn(wallet: 20, quota: 0)) with { Delay = late },
            walletDelay: late, readTimeout: TimeSpan.FromSeconds(1));

        hasMoney.Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HasPositiveBalance_AReadPastTheWait_IsUnknown(bool walletLate)
    {
        var late = TimeSpan.FromSeconds(2);

        var (hasMoney, _) = await AskAsync(0, Reply(HttpStatusCode.OK, AiOn(wallet: 20, quota: 0)) with { Delay = walletLate ? default : late },
            walletDelay: walletLate ? late : default, readTimeout: TimeSpan.FromSeconds(1));

        hasMoney.Should().BeNull();
    }

    private static async Task<(bool? HasMoney, HttpStub Accounting)> AskAsync(decimal wallet, StubResponse aiBalance,
        TimeSpan walletDelay = default, TimeSpan? readTimeout = null)
    {
        var (billingClient, _) = CreateBillingClient(new HttpStub(_ => Reply(HttpStatusCode.OK, "\"ok\"")));
        var (accountingClient, accounting) = CreateAccountingClient(request => request.Path switch
        {
            BalancePath => Reply(HttpStatusCode.OK, $$"""{"accountNumber":42,"accountCurrency":"USD","subAccounts":[{"currency":"USD","amount":{{wallet.ToString(CultureInfo.InvariantCulture)}}}]}""") with { Delay = walletDelay },
            AiBalancePath => aiBalance,
            _ => Reply(HttpStatusCode.InternalServerError, "")
        });

        var tariffService = PaymentStubs.CreateTariffService(accountingClient, billingClient, coreSettings: CreateCoreSettings(PaymentRegion));

        return (await tariffService.HasPositiveBalanceAsync(1, readTimeout ?? TimeSpan.FromSeconds(5)), accounting);
    }

    private static string AiOn(int wallet, int quota)
    {
        return $$$"""
            {"accountCurrency":"USD","available":0,"fallback":"MainBalance","quota":{"balance":{{{quota}}},"available":{{{quota}}}},"quotaLots":[],
             "bonus":{"balance":0,"available":0},"wallet":{"balance":{{{wallet}}},"available":0},"main":{"balance":0,"available":0}}
            """;
    }
}
