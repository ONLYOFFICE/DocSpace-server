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
/// The balance top-ups of <see cref="TariffService"/> over a faked accounting service: the lookup of one top-up by
/// its ID, which walks the pages of a period, the single page of the list, which passes every failure on but an
/// unknown customer, and the top-up of the wallet, which must not deposit twice when it cannot tell whether a deposit was applied, and stops at
/// a caller's deadline.
/// </summary>
/// <remarks>
/// The portal key comes from a real <see cref="CoreSettings"/> over a tenant service that knows no tenants, and every
/// other dependency of <see cref="TariffService"/> is unused on these paths and passed as null. The pauses of the
/// retries and of the balance poll, and the poll's deadline, go by a <see cref="SkippingClock"/>: nothing waits them out.
/// </remarks>
public class TariffServiceDepositTests
{
    private const int TenantId = 1;
    private const string PaymentRegion = "portal-";
    private const string GoodwillPath = $"/api/customer/by-name/{PaymentRegion}1/goodwill";

    private static readonly DateTime _utcStartDate = new(2021, 3, 9, 17, 46, 59, DateTimeKind.Utc);
    private static readonly DateTime _utcEndDate = new(2026, 10, 26, 12, 0, 0, DateTimeKind.Utc);

    private readonly SkippingClock _clock = new();

    [Fact]
    public async Task FindCustomerDeposit_IdOnALaterPage_WalksThePeriodUntilItTurnsUp()
    {
        var requests = new List<Uri>();
        var (tariffService, _) = CreateService(request =>
        {
            requests.Add(request.Uri);
            var offset = int.Parse(ParseQuery(request.Uri)["offset"]);

            // Asked for 1000, the service returns at most 100 per page.
            return AccountingClientDepositTests.DepositsPage(Enumerable.Range(offset + 1, Math.Min(100, 250 - offset)), totalQuantity: 250);
        });

        var deposit = await tariffService.FindCustomerDepositAsync(TenantId, 150, _utcStartDate, _utcEndDate, TestContext.Current.CancellationToken);

        deposit.Should().NotBeNull();
        deposit!.Id.Should().Be(150);
        deposit.PaymentRef.Should().Be("pi_150");

        // The walk stops on the page that holds the ID and never reads the third one.
        requests.Select(uri => ParseQuery(uri)["offset"]).Should().Equal("0", "100");
        requests.Should().AllSatisfy(uri =>
        {
            uri.AbsolutePath.Should().Be($"/api/customer/by-name/{PaymentRegion}{TenantId}/deposits");

            var query = ParseQuery(uri);
            query["startDate"].Should().Be("2021-03-09T17:46:59.0000000Z");
            query["endDate"].Should().Be("2026-10-26T12:00:00.0000000Z");
            query["limit"].Should().Be("1000");
        });
    }

    [Fact]
    public async Task FindCustomerDeposit_UnknownId_ReturnsNullAfterTheLastPage()
    {
        var (tariffService, handler) = CreateService(request =>
        {
            var offset = int.Parse(ParseQuery(request.Uri)["offset"]);

            return AccountingClientDepositTests.DepositsPage(Enumerable.Range(offset + 1, Math.Min(100, 150 - offset)), totalQuantity: 150);
        });

        var deposit = await tariffService.FindCustomerDepositAsync(TenantId, 9999, _utcStartDate, _utcEndDate, TestContext.Current.CancellationToken);

        deposit.Should().BeNull();
        handler.CallCount.Should().Be(2);
    }

    // The invoice endpoint answers 404 for a portal the accounting service does not know, and must not take any other
    // failure for a missing top-up: both reach it as exceptions.
    [Fact]
    public async Task FindCustomerDeposit_NoAccountingCustomer_ThrowsCustomerNotFound()
    {
        var (tariffService, _) = CreateService(_ => CustomerNotFound($"{PaymentRegion}{TenantId}"));

        var act = async () => await tariffService.FindCustomerDepositAsync(TenantId, 150, _utcStartDate, _utcEndDate, TestContext.Current.CancellationToken);

        await act.Should().ThrowExactlyAsync<AccountingCustomerNotFoundException>();
    }

    [Fact]
    public async Task FindCustomerDeposit_AccountingFailure_IsNotSwallowed()
    {
        var (tariffService, _) = CreateService(_ => Reply(HttpStatusCode.BadRequest, "The limit is out of range"));

        var act = async () => await tariffService.FindCustomerDepositAsync(TenantId, 150, _utcStartDate, _utcEndDate, TestContext.Current.CancellationToken);

        await act.Should().ThrowExactlyAsync<AccountingException>();
    }

    [Fact]
    public async Task GetCustomerDeposits_ReadsThePageOfThePortal()
    {
        var (tariffService, handler) = CreateService(_ => AccountingClientDepositTests.DepositsPage([7, 8], totalQuantity: 2));

        var report = await tariffService.GetCustomerDepositsAsync(TenantId, new DepositFilter { Offset = 0, Limit = 25 });

        report.Collection.Select(d => d.Id).Should().Equal(7, 8);
        handler.LastUri!.AbsolutePath.Should().Be($"/api/customer/by-name/{PaymentRegion}{TenantId}/deposits");
    }

    // A portal the accounting service does not know has no wallet yet, so it has no top-ups to list.
    [Fact]
    public async Task GetCustomerDeposits_NoAccountingCustomer_ReturnsNull()
    {
        var (tariffService, handler) = CreateService(_ => CustomerNotFound($"{PaymentRegion}{TenantId}"));

        var report = await tariffService.GetCustomerDepositsAsync(TenantId, new DepositFilter { Offset = 0, Limit = 25 });

        report.Should().BeNull();
        handler.Requests.Should().NotBeEmpty().And.OnlyContain(request => request.Path == $"/api/customer/by-name/{PaymentRegion}{TenantId}/deposits");
    }

    // The list used to answer null for a failed read too, which the API showed as a portal without top-ups.
    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "The limit is out of range")]
    [InlineData(HttpStatusCode.InternalServerError, """{"title":"Internal Server Error","status":500}""")]
    [Trait("Bug", "86086")]
    public async Task GetCustomerDeposits_AccountingFailure_IsNotSwallowed(HttpStatusCode status, string body)
    {
        var (tariffService, _) = CreateService(_ => Reply(status, body));

        var act = async () => await tariffService.GetCustomerDepositsAsync(TenantId, new DepositFilter { Offset = 0, Limit = 25 });

        await act.Should().ThrowExactlyAsync<AccountingException>();
    }

    [Fact]
    [Trait("Bug", "86086")]
    public async Task GetCustomerDeposits_AnswerUnreadable_IsNotSwallowed()
    {
        var (tariffService, _) = CreateService(_ => Reply(HttpStatusCode.OK, "<html>Bad Gateway</html>"));

        var act = async () => await tariffService.GetCustomerDepositsAsync(TenantId, new DepositFilter { Offset = 0, Limit = 25 });

        await act.Should().ThrowExactlyAsync<PaymentServiceContractException>();
    }

    // A failed, lost or unreadable answer does not say whether the customer was charged. It used to come back as false, the
    // answer of a decline, so a caller was invited to charge again.
    [Theory]
    [InlineData("failed", typeof(BillingException))]
    [InlineData("refused", typeof(BillingException))]
    [InlineData("no answer", typeof(BillingTransportException))]
    [InlineData("unreadable", typeof(PaymentServiceContractException))]
    [Trait("Bug", "86085")]
    public async Task TopUpDeposit_OutcomeUnknown_ThrowsAfterTheOneDeposit(string answer, Type expected)
    {
        var depositAnswer = answer switch
        {
            "failed" => Reply(HttpStatusCode.InternalServerError, """{"title":"Internal Server Error","status":500}"""),
            "refused" => Reply(HttpStatusCode.OK, """{"Message":"error: something went wrong"}"""),
            "no answer" => TransportFault(),
            _ => Reply(HttpStatusCode.OK, "<html>Bad Gateway</html>")
        };

        var logger = new RecordingLogger<TariffService>();
        var (tariffService, billing, _) = CreateWalletService(balance: 10, depositAnswer: depositAnswer, logger: logger);

        var exception = await Record.ExceptionAsync(() => tariffService.TopUpDepositAsync(TenantId, 50, "USD", null, "portal.example.com", waitForChanges: true));

        exception.Should().BeOfType(expected);
        billing.Requests.Where(request => request.Path == "/billing/Deposit").Should().ContainSingle("a deposit of unknown outcome is not sent again");
        logger.ErrorExceptions.Should().BeEmpty("the caller that gets the exception logs it");
    }

    [Fact]
    public async Task TopUpDeposit_BillingDeclines_ReturnsFalse()
    {
        var (tariffService, _, _) = CreateWalletService(balance: 10, depositAnswer: Reply(HttpStatusCode.OK, "\"declined\""));

        var result = await tariffService.TopUpDepositAsync(TenantId, 50, "USD", null, "portal.example.com", waitForChanges: true);

        result.Should().BeFalse();
    }

    // Billing accepted the deposit and the balance does not show it within the poll, 16 reads a second apart: the customer
    // is charged, so this is not an error and not a decline.
    [Fact]
    public async Task TopUpDeposit_BalanceNotUpdatedInTime_ReturnsTrue()
    {
        var readsAfterDeposit = 0;
        var (tariffService, billing, _) = CreateWalletService(balance: 10, onReadAfterDeposit: () => readsAfterDeposit++);

        var result = await tariffService.TopUpDepositAsync(TenantId, 50, "USD", null, "portal.example.com", waitForChanges: true);

        result.Should().BeTrue();
        billing.Requests.Where(request => request.Path == "/billing/Deposit").Should().ContainSingle();
        readsAfterDeposit.Should().Be(16, "the poll runs out all its reads");
        _clock.Elapsed.Should().Be(TimeSpan.FromSeconds(15), "the reads are a second apart");
    }

    // Billing accepted the deposit and the accounting service fails every read of the balance after it: the customer is
    // charged, so the failed reads are not reported as a failed deposit. Each read is asked three times, a second and
    // then two apart, so 16 of them would hold the request for a minute and more; the poll's own deadline ends them
    // sooner, and the failure is logged once.
    [Fact]
    [Trait("Bug", "86085")]
    public async Task TopUpDeposit_BalanceReadKeepsFailingAfterTheDeposit_ReturnsTrueAtThePollDeadline()
    {
        var logger = new RecordingLogger<TariffService>();
        var (tariffService, billing, _) = CreateWalletService(balance: 10, balanceRequestFails: request => request >= 1, logger: logger);

        var result = await tariffService.TopUpDepositAsync(TenantId, 50, "USD", null, "portal.example.com", waitForChanges: true);

        result.Should().BeTrue();
        billing.Requests.Where(request => request.Path == "/billing/Deposit").Should().ContainSingle();
        _clock.Elapsed.Should().Be(TimeSpan.FromSeconds(30), "the poll of failing reads ends at its deadline");
        logger.ErrorExceptions.OfType<AccountingException>().Should().ContainSingle("the failure of the poll is logged once");
    }

    // Billing accepted the deposit and every read of the balance after it hangs past the accounting client's timeout of
    // a minute. The poll's deadline also cancels the read in progress, so the request answers at that deadline, not
    // when the client gives up on the read.
    [Fact]
    [Trait("Bug", "86085")]
    public async Task TopUpDeposit_BalanceReadHangsAfterTheDeposit_ReturnsTrueAtThePollDeadline()
    {
        var hungReadAnswered = false;
        var (tariffService, billing, _) = CreateWalletService(balance: 10, readAfterDepositHangs: TimeSpan.FromSeconds(90),
            onHungReadAnswered: () => hungReadAnswered = true);

        var result = await tariffService.TopUpDepositAsync(TenantId, 50, "USD", null, "portal.example.com", waitForChanges: true);

        result.Should().BeTrue();
        billing.Requests.Where(request => request.Path == "/billing/Deposit").Should().ContainSingle();
        _clock.Elapsed.Should().Be(TimeSpan.FromSeconds(30), "the poll ends at its deadline");
        hungReadAnswered.Should().BeFalse("the read that hangs is cancelled at the deadline, not waited for");
    }

    // The accounting service does not know the customer before its first deposit, and shows the money at the first read
    // after it. A customer it does not know has an empty wallet, so that read confirms the deposit; it used to count as
    // a balance not read, and the poll ran out all 16 reads.
    [Fact]
    [Trait("Bug", "86085")]
    public async Task TopUpDeposit_FirstDepositOfACustomerTheAccountingServiceDoesNotKnow_IsConfirmedByTheFirstRead()
    {
        var logger = new RecordingLogger<TariffService>();
        var readsAfterDeposit = 0;
        var (tariffService, billing, _) = CreateWalletService(balance: 10, balanceAfterDeposit: 50, unknownBeforeDeposit: true,
            onReadAfterDeposit: () => readsAfterDeposit++, logger: logger);

        var result = await tariffService.TopUpDepositAsync(TenantId, 50, "USD", null, "portal.example.com", waitForChanges: true);

        result.Should().BeTrue();
        billing.Requests.Where(request => request.Path == "/billing/Deposit").Should().ContainSingle();
        readsAfterDeposit.Should().Be(1, "the first read shows the money");
        logger.Errors.Should().BeEmpty("the deposit is confirmed");
    }

    // The balance cannot be read before the deposit (requests 0 to 2: a read is asked three times), so no read after it
    // can show the money arrive: the poll is skipped and the accepted deposit answered at once.
    [Fact]
    [Trait("Bug", "86085")]
    public async Task TopUpDeposit_BalanceNotReadBeforeTheDeposit_AnswersWithoutThePoll()
    {
        var readsAfterDeposit = 0;
        var (tariffService, billing, _) = CreateWalletService(balance: 10, balanceRequestFails: request => request <= 2,
            onReadAfterDeposit: () => readsAfterDeposit++);

        var result = await tariffService.TopUpDepositAsync(TenantId, 50, "USD", null, "portal.example.com", waitForChanges: true);

        result.Should().BeTrue();
        billing.Requests.Where(request => request.Path == "/billing/Deposit").Should().ContainSingle();
        readsAfterDeposit.Should().Be(0, "the balance is not polled");
    }

    [Fact]
    public async Task EnsureWalletBalance_DepositAnswerUnreadable_StopsAfterThatDeposit()
    {
        // A proxy's page in place of billing's "ok" says nothing about the deposit: it may have been applied. Another
        // deposit for the same shortfall would then charge the customer twice, so the top-up stops instead.
        var logger = new RecordingLogger<TariffService>();
        var (tariffService, billing, _) = CreateWalletService(balance: 10, depositAnswer: Reply(HttpStatusCode.OK, "<html>Bad Gateway</html>"), logger: logger);

        var covered = await tariffService.EnsureWalletBalanceAsync(TenantId, requiredAmount: 50, "USD", null, "portal.example.com", auto: true, cancellationToken: TestContext.Current.CancellationToken);

        covered.Should().BeFalse("the balance never reached the required amount");
        billing.Requests.Where(request => request.Path == "/billing/Deposit").Should().ContainSingle("one deposit of unknown outcome is the last");
        logger.ErrorExceptions.OfType<PaymentServiceContractException>().Should().ContainSingle("the failure does not reach the caller, so it is logged here");
    }

    // The accounting service fails the first read of the poll after an accepted deposit, then shows the old amount: the
    // failed read is no change of the balance, so the deposit stays unconfirmed and no second one is sent. A read is
    // asked three times (the accounting client retries a failed GET twice), so requests 2 to 4 are the poll's first read,
    // after the read of the shortfall (0) and the read before the deposit (1).
    [Fact]
    [Trait("Bug", "86085")]
    public async Task EnsureWalletBalance_BalanceReadFailsInThePoll_StopsAfterTheOneDeposit()
    {
        var (tariffService, billing, _) = CreateWalletService(balance: 10, balanceRequestFails: request => request is >= 2 and <= 4);

        var covered = await tariffService.EnsureWalletBalanceAsync(TenantId, requiredAmount: 50, "USD", null, "portal.example.com", auto: true, cancellationToken: TestContext.Current.CancellationToken);

        covered.Should().BeFalse("the balance never reached the required amount");
        billing.Requests.Where(request => request.Path == "/billing/Deposit").Should().ContainSingle("a failed read does not confirm the deposit");
    }

    // Every read of the balance after the one the shortfall is worked out from fails until the deposit, and the money
    // shows from the second read after it. The poll compares with the shortfall read, so it waits for the money and the
    // purchase is covered by the one deposit. A read of its own just before the charge used to fail here, the poll was
    // skipped, and the purchase ended uncovered at once although the customer was charged.
    [Fact]
    [Trait("Bug", "86085")]
    public async Task EnsureWalletBalance_ReadBeforeTheDepositFails_WaitsForTheMoneyAgainstTheShortfallRead()
    {
        var (tariffService, billing, _) = CreateWalletService(balance: 10, balanceAfterDeposit: 60, moneyShowsFromRead: 2, readsBeforeDepositFail: true);

        var covered = await tariffService.EnsureWalletBalanceAsync(TenantId, requiredAmount: 50, "USD", null, "portal.example.com", auto: true, cancellationToken: TestContext.Current.CancellationToken);

        covered.Should().BeTrue("the poll waits until the money shows");
        billing.Requests.Where(request => request.Path == "/billing/Deposit").Should().ContainSingle();
    }

    // Billing accepts the deposit, and another payment takes 1 from the wallet before the money shows: a balance that
    // fell is no sign of the deposit, so it stays unconfirmed and no second one is sent for the same shortfall. Any
    // change of the balance used to confirm it.
    [Fact]
    [Trait("Bug", "86085")]
    public async Task EnsureWalletBalance_BalanceFallsAfterTheDeposit_StopsAfterTheOneDeposit()
    {
        var (tariffService, billing, _) = CreateWalletService(balance: 10, balanceAfterDeposit: 9);

        var covered = await tariffService.EnsureWalletBalanceAsync(TenantId, requiredAmount: 50, "USD", null, "portal.example.com", auto: true, cancellationToken: TestContext.Current.CancellationToken);

        covered.Should().BeFalse("the balance never reached the required amount");
        billing.Requests.Where(request => request.Path == "/billing/Deposit").Should().ContainSingle("a balance that fell does not confirm the deposit");
    }

    // The deadline of a renewal's claim has passed before the top-up begins: no deposit is sent.
    [Fact]
    public async Task EnsureWalletBalance_TokenCancelledBeforeTheTopUp_SendsNoDeposit()
    {
        var (tariffService, billing, socket) = CreateWalletService(balance: 10);

        using var deadline = new CancellationTokenSource();
        await deadline.CancelAsync();

        var act = async () => await tariffService.EnsureWalletBalanceAsync(TenantId, requiredAmount: 50, "USD", null, "portal.example.com", auto: true, cancellationToken: deadline.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        billing.Requests.Should().NotContain(request => request.Path == "/billing/Deposit", "no deposit is begun after the deadline");
        socket.TopUps.Should().BeEmpty("there is no deposit to announce");
    }

    // The deposit is accepted and the balance does not move, so the top-up polls it - 16 reads a second apart. The deadline falls on the poll's first read: the top-up stops there, after the one deposit, without
    // waiting the poll out - and the clients are still told of the deposit the customer was charged for.
    [Fact]
    public async Task EnsureWalletBalance_TokenCancelledDuringThePoll_StopsAfterTheOneDeposit()
    {
        using var deadline = new CancellationTokenSource();
        var readsAfterDeposit = 0;
        var (tariffService, billing, socket) = CreateWalletService(balance: 10, onReadAfterDeposit: () =>
        {
            readsAfterDeposit++;
            deadline.Cancel();
        });

        var act = async () => await tariffService.EnsureWalletBalanceAsync(TenantId, requiredAmount: 50, "USD", null, "portal.example.com", auto: true, cancellationToken: deadline.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        billing.Requests.Where(request => request.Path == "/billing/Deposit").Should().ContainSingle("the deposit sent before the deadline is the only one");
        readsAfterDeposit.Should().Be(1, "the poll of 16 reads is cut short at its first one");
        socket.TopUps.Should().Equal([true], "the automatic deposit is announced to the clients before the top-up stops");
    }

    // The deadline falls as billing accepts the deposit, so the balance is not polled at all; the deposit is still
    // announced and no second one is sent.
    [Fact]
    public async Task EnsureWalletBalance_TokenCancelledAtTheDeposit_SkipsThePoll()
    {
        using var deadline = new CancellationTokenSource();
        var readsAfterDeposit = 0;
        var (tariffService, billing, socket) = CreateWalletService(balance: 10, onDeposit: deadline.Cancel, onReadAfterDeposit: () => readsAfterDeposit++);

        var act = async () => await tariffService.EnsureWalletBalanceAsync(TenantId, requiredAmount: 50, "USD", null, "portal.example.com", auto: true, cancellationToken: deadline.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        billing.Requests.Where(request => request.Path == "/billing/Deposit").Should().ContainSingle("the deposit sent before the deadline is the only one");
        readsAfterDeposit.Should().Be(0, "a cancelled top-up reads the balance no more");
        socket.TopUps.Should().Equal([true], "the automatic deposit is announced to the clients before the top-up stops");
    }

    // A deposit that covers the amount does not turn a cancelled top-up into a covered one: the balance is not read
    // again, so the method cannot know it, and the caller that set the deadline learns of the cancellation. The caller
    // then has to ask billing and the balance itself, as a resumed wallet renewal does.
    [Fact]
    public async Task EnsureWalletBalance_TokenCancelledAtADepositThatCovers_StillThrows()
    {
        using var deadline = new CancellationTokenSource();
        var readsAfterDeposit = 0;
        var (tariffService, billing, socket) = CreateWalletService(balance: 10, onDeposit: deadline.Cancel, balanceAfterDeposit: 60,
            onReadAfterDeposit: () => readsAfterDeposit++);

        var act = async () => await tariffService.EnsureWalletBalanceAsync(TenantId, requiredAmount: 50, "USD", null, "portal.example.com", auto: true, cancellationToken: deadline.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        billing.Requests.Where(request => request.Path == "/billing/Deposit").Should().ContainSingle("the one deposit covers the amount");
        readsAfterDeposit.Should().Be(0, "a cancelled top-up reads the balance no more, also after a deposit that covers it");
        socket.TopUps.Should().Equal([true], "the deposit is announced to the clients before the top-up stops");
    }

    // The socket event after a deposit is best effort: a socket client that throws does not fail the top-up, whose
    // deposit is made and whose balance now covers the cost.
    [Fact]
    public async Task EnsureWalletBalance_TopUpEventFails_StillReportsTheBalanceCovered()
    {
        var (tariffService, billing, socket) = CreateWalletService(balance: 10, balanceAfterDeposit: 60, socketFails: true);

        var covered = await tariffService.EnsureWalletBalanceAsync(TenantId, requiredAmount: 50, "USD", null, "portal.example.com", auto: true, cancellationToken: TestContext.Current.CancellationToken);

        covered.Should().BeTrue("the deposit reached the wallet");
        billing.Requests.Where(request => request.Path == "/billing/Deposit").Should().ContainSingle();
        socket.TopUps.Should().Equal([true], "the event was attempted");
    }

    // A wallet that holds the given amount - and once a deposit is accepted, balanceAfterDeposit if given - with billing
    // accepting every deposit, or answering it with depositAnswer (onDeposit runs as it does), the real balance poll of
    // the accounting client (onReadAfterDeposit runs on each read after a deposit), and the top-up events the clients
    // would receive, or a socket client that throws on them. balanceRequestFails picks, by their order from 0, the requests
    // of the wallet balance the accounting service fails with a 500; with unknownBeforeDeposit the service does not know
    // the customer until a deposit is accepted. balanceAfterDeposit shows from the moneyShowsFromRead-th read of the
    // balance after the deposit; readsBeforeDepositFail fails every read of the balance after the first until the
    // deposit; readAfterDepositHangs holds every answer after the deposit that long by the clock. A read a deadline cancels
    // meanwhile is answered 20 real seconds later, when onHungReadAnswered runs: only code that ignores the deadline
    // is still there.
    private (TariffService tariffService, HttpStub billing, RecordingQuotaSocketManager socket) CreateWalletService(decimal balance,
        Action? onDeposit = null, decimal? balanceAfterDeposit = null, bool socketFails = false, Action? onReadAfterDeposit = null,
        StubResponse? depositAnswer = null, ILogger<TariffService>? logger = null, Func<int, bool>? balanceRequestFails = null,
        bool unknownBeforeDeposit = false, int moneyShowsFromRead = 1, bool readsBeforeDepositFail = false, TimeSpan? readAfterDepositHangs = null,
        Action? onHungReadAnswered = null)
    {
        var deposited = false;
        var balanceRequests = 0;
        var readsAfterDeposit = 0;

        var billing = new HttpStub(request =>
        {
            if (request.Path == "/billing/Deposit")
            {
                deposited = true;
                onDeposit?.Invoke();

                if (depositAnswer is { } answer)
                {
                    return answer;
                }
            }

            return Reply(HttpStatusCode.OK, "\"ok\"");
        });

        var accounting = new HttpStub(async request =>
        {
            if (deposited)
            {
                onReadAfterDeposit?.Invoke();

                if (readAfterDepositHangs is { } hang && _clock.Advance(hang))
                {
                    await Task.Delay(TimeSpan.FromSeconds(20));
                    onHungReadAnswered?.Invoke();
                }
            }

            // the portal has no bonus, so the wallet alone decides
            if (request.Path == GoodwillPath)
            {
                return Reply(HttpStatusCode.NotFound, """{"title":"Not found","status":404}""");
            }

            var index = balanceRequests++;

            if (balanceRequestFails?.Invoke(index) == true || (readsBeforeDepositFail && !deposited && index >= 1))
            {
                return Reply(HttpStatusCode.InternalServerError, """{"title":"Internal Server Error","status":500}""");
            }

            if (unknownBeforeDeposit && !deposited)
            {
                return CustomerNotFound($"{PaymentRegion}{TenantId}");
            }

            var amount = deposited && ++readsAfterDeposit >= moneyShowsFromRead && balanceAfterDeposit is { } after ? after : balance;

            return Reply(HttpStatusCode.OK,
                $$"""{"accountNumber":42,"accountCurrency":"USD","subAccounts":[{"currency":"USD","amount":{{amount.ToString(CultureInfo.InvariantCulture)}}}]}""");
        });

        var provider = BuildProvider(billing: billing, accounting: accounting, timeProvider: _clock);

        var socket = new RecordingQuotaSocketManager(socketFails);
        var services = new ServiceCollection().AddSingleton<QuotaSocketManager>(socket).BuildServiceProvider();

        var tariffService = PaymentStubs.CreateTariffService(provider.GetRequiredService<AccountingClient>(), provider.GetRequiredService<BillingClient>(),
            hybridCache: new FusionCache(new FusionCacheOptions()),
            coreSettings: CreateCoreSettings(PaymentRegion),
            distributedLockProvider: new InMemoryLockProvider(),
            serviceProvider: services,
            resiliencePipelineProvider: provider.GetRequiredService<ResiliencePipelineProvider<string>>(),
            logger: logger,
            timeProvider: _clock);

        return (tariffService, billing, socket);
    }

    // The top-up events of a portal, recorded instead of sent, then failed when asked to; nothing else of the socket
    // client is used.
    private sealed class RecordingQuotaSocketManager(bool fails) : QuotaSocketManager(null!, null!)
    {
        public List<bool> TopUps { get; } = [];

        public override Task TopUpWallet(bool auto)
        {
            TopUps.Add(auto);

            return fails ? Task.FromException(new HttpRequestException("socket service unreachable")) : Task.CompletedTask;
        }
    }

    private (TariffService tariffService, HttpStub handler) CreateService(
        Func<StubRequest, StubResponse> responder)
    {
        var handler = new HttpStub(responder);
        var accountingClient = BuildProvider(accounting: handler, timeProvider: _clock).GetRequiredService<AccountingClient>();

        var tariffService = PaymentStubs.CreateTariffService(accountingClient, coreSettings: CreateCoreSettings(PaymentRegion));

        return (tariffService, handler);
    }
}
