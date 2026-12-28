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
/// A deposit billing accepts whose money the balance of the accounting service does not show yet: the stub answers
/// <c>/billing/Deposit</c> with "ok" and keeps the wallet as it was, as a slow accounting service does.
/// </summary>
public class UnconfirmedDepositTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    /// <summary>The answer of billing with no top-up open.</summary>
    private const string NoOpenDeposit = """{"Status":"none","Deposits":[]}""";

    /// <summary>The answer of billing once the first deposit is accepted: that top-up, still processing.</summary>
    private const string OpenDepositProcessing = """
        {
          "Status": "processing",
          "Deposits": [
            {"Id": "in_autotest", "Status": "processing", "Amount": 45.0, "Currency": "USD", "ChargedAmount": 45.0, "ChargedCurrency": "USD", "Created": "2026-12-24T00:00:00Z", "Url": "https://invoice.stripe.com/i/autotest"}
          ]
        }
        """;

    private const string DepositRoute = "/billing/Deposit";
    private const string BalanceRoute = "/customer/by-name/{portalId}/balance";

    // TariffService._balancePollDeadline, the longest a deposit waits to show on the balance, and a second for the last read of that poll
    private static readonly TimeSpan _balancePollEnd = TimeSpan.FromSeconds(31);

    // the poller comes back every Constants.PaymentStubTopUpPeriod; the rest is for a busy machine
    private static readonly TimeSpan _furtherPassesTimeout = TimeSpan.FromMinutes(2);

    /// <summary>
    /// W18, bug 86410: the automatic top-up takes an accepted but unconfirmed deposit for done and stays on, so its next pass
    /// charges again while the balance still shows the old amount.
    /// </summary>
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "86410")]
    public async Task AutoTopUp_DepositNotYetOnTheBalance_IsNotChargedAgain()
    {
        // Arrange: a balance below the minimum, a billing that accepts every deposit and keeps it open, and an
        // accounting that lags
        var deposited = 0;

        Payments.Customer(Owner.Email).Balance(5m)
            .On(PaymentService.Billing, "POST", DepositRoute, _ =>
            {
                Interlocked.Exchange(ref deposited, 1);

                return PaymentServiceAnswer.Json("\"ok\"");
            })
            .On(PaymentService.Billing, "POST", "/billing/GetOpenDeposit", _ => PaymentServiceAnswer.Json(
                Volatile.Read(ref deposited) == 0 ? NoOpenDeposit : OpenDepositProcessing));

        await _webApiClient.Authenticate(Owner);
        await SetAutoTopUpAsync(enabled: true);

        try
        {
            // Act: the first deposit, then its balance poll and further passes of the poller over the portal
            var first = await WaitForDepositsAsync(1, TimeSpan.FromSeconds(60));
            first.Should().BeGreaterThanOrEqualTo(1, "the balance is below the minimum, so the poller tops it up");

            var (deposits, readsAfterPoll) = await WaitForSecondDepositOrFurtherPassesAsync();

            // Assert
            deposits.Should().Be(1, "the first deposit was accepted and may still reach the balance, so charging again risks a double charge");
            readsAfterPoll.Should().BeGreaterThanOrEqualTo(FurtherReads, "the poller has to come back to the portal before the absence of a second deposit says anything");
        }
        finally
        {
            // the poller skips this portal again, so the other tests of the run do not wait behind it
            await SetAutoTopUpAsync(enabled: false);
        }
    }

    private async Task SetAutoTopUpAsync(bool enabled)
    {
        await _paymentApi.SetTenantWalletSettingsAsync(
            new TenantWalletSettingsRequestDto(new SetWalletTopUpSettingsRequest(enabled: enabled, minBalance: 10, upToBalance: 50, currency: "USD")),
            TestContext.Current.CancellationToken);
    }

    private async Task<int> WaitForDepositsAsync(int atLeast, TimeSpan within)
    {
        var deadline = DateTime.UtcNow + within;

        while (true)
        {
            var count = PaymentCalls.Count(c => c.Route == DepositRoute);

            if (count >= atLeast || DateTime.UtcNow >= deadline)
            {
                return count;
            }

            await Task.Delay(1000, TestContext.Current.CancellationToken);
        }
    }

    // A pass reads the balance once, and a pass that charges reads it again before the deposit and then polls it, so the third read after the first deposit's poll comes after the deposit of the pass that made the first one, if it makes any.
    private const int FurtherReads = 3;

    /// <summary>
    /// Waits for a second deposit, or for <see cref="FurtherReads"/> balance reads after the poll of the first deposit is over; returns the deposits and those reads as of the last look at the calls.
    /// </summary>
    private async Task<(int Deposits, int ReadsAfterPoll)> WaitForSecondDepositOrFurtherPassesAsync()
    {
        var pollEnd = DateTime.UtcNow + _balancePollEnd;
        var deadline = pollEnd + _furtherPassesTimeout;
        int? readsAtPollEnd = null;

        while (true)
        {
            var now = DateTime.UtcNow;
            var calls = PaymentCalls;
            var deposits = calls.Count(c => c.Route == DepositRoute);
            var reads = calls.Count(c => c.Route == BalanceRoute);

            if (now >= pollEnd)
            {
                readsAtPollEnd ??= reads;
            }

            var readsAfterPoll = reads - (readsAtPollEnd ?? reads);

            if (deposits >= 2 || readsAfterPoll >= FurtherReads || now >= deadline)
            {
                return (deposits, readsAfterPoll);
            }

            await Task.Delay(1000, TestContext.Current.CancellationToken);
        }
    }
}
