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

namespace ASC.Web.Api.Billing.Tests.Tests.Backup;

/// <summary>
/// Not run in parallel: the tests take every thread of the backup queue and stop the backup worker.
/// </summary>
[CollectionDefinition(nameof(FullBackupQueueCollection), DisableParallelization = true)]
public class FullBackupQueueCollection;

/// <summary>
/// <c>POST /api/2.0/backup/cancelbackup</c> of a paid backup that has not started yet: it waits for a thread of the
/// backup worker, or the worker has not taken its request. Such a backup makes no copy, so the portal is not to be
/// charged for it, and what its payment session reserved is to be given back. Also a second start while a paid backup
/// waits for a thread: it returns that backup and opens no payment session.
/// </summary>
[Trait("Category", "Payments")]
[Collection(nameof(FullBackupQueueCollection))]
public class CancelWaitingPaidBackupTests(AspireAppFixture fixture) : IAsyncLifetime
{
    /// <summary>The threads of the backup queue: <c>RegisterQueue&lt;BackupProgressItem&gt;</c> of the backup worker.</summary>
    private const int BackupThreads = 5;

    private const string OpenRoute = "/session/open";
    private const string CompleteRoute = "/session/complete";

    private static readonly TimeSpan _backupTimeout = TimeSpan.FromSeconds(60);

    /// <summary>How long the outcome of the cancelled backup is watched for; an empty portal is backed up in seconds.</summary>
    private static readonly TimeSpan _outcomeTimeout = TimeSpan.FromSeconds(20);

    private static long _lastSessionId = 700_000;

    private readonly List<PortalClients> _portals = [];
    private readonly ConcurrentDictionary<int, long> _sessions = new();
    private readonly ManualResetEventSlim _threadsReleased = new();
    private readonly ManualResetEventSlim _probeReleased = new();
    private volatile bool _threadLostTooEarly;

    public ValueTask InitializeAsync()
    {
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        _probeReleased.Set();
        _threadsReleased.Set();
        _portals.ForEach(portal => portal.Dispose());

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task StartBackup_WaitsForAThreadAndIsNotCancelled_IsChargedOnce()
    {
        var (portal, sessionId, _) = await StartBackupThatWaitsAsync();

        _probeReleased.Set();
        _threadsReleased.Set();

        await PollAsync(() => Requests(portal, CompleteRoute) > 0, _backupTimeout);
        Requests(portal, CompleteRoute).Should().Be(1);
        fixture.Payments.IsSessionClosed(sessionId).Should().BeFalse();
    }

    [Fact]
    public async Task CancelBackup_BackupWaitsForAThread_IsNotCharged()
    {
        var (portal, sessionId, probe) = await StartBackupThatWaitsAsync();

        await CancelWhileItWaitsAsync(portal, probe);

        await PollAsync(() => fixture.Payments.IsSessionClosed(sessionId), _outcomeTimeout);
        fixture.Payments.IsSessionClosed(sessionId).Should().BeTrue("premise: the cancelled backup has ended");
        Requests(portal, CompleteRoute).Should().Be(0, "the backup was cancelled before it started");
    }

    [Fact]
    public async Task CancelBackup_BackupWaitsForAThread_ReleasesTheReservedMoney()
    {
        var (portal, sessionId, probe) = await StartBackupThatWaitsAsync();

        await CancelWhileItWaitsAsync(portal, probe);

        await PollAsync(() => fixture.Payments.IsSessionClosed(sessionId), _outcomeTimeout);
        fixture.Payments.IsSessionClosed(sessionId).Should().BeTrue("the session holds the price of the backup until it is closed or expires");
    }

    [Fact]
    public async Task CancelBackup_BackupWaitsForAThread_TellsTheClientsThatItHasEnded()
    {
        await fixture.WaitForSocketHubAsync();
        var (portal, _, probe) = await StartBackupThatWaitsAsync();
        await using var socket = await portal.ConnectSocketAsync(portal.Owner, TestContext.Current.CancellationToken);
        await socket.SubscribeAsync(false, TestContext.Current.CancellationToken, "backup");

        await CancelWhileItWaitsAsync(portal, probe);

        var ended = async () => await socket.WaitForAsync(
            "s:backup-progress",
            payload => payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("isCompleted", out var completed) && completed.ValueKind == JsonValueKind.True,
            _outcomeTimeout,
            TestContext.Current.CancellationToken);
        await ended.Should().NotThrowAsync("the page keeps its backup buttons disabled until this event");
    }

    [Fact]
    public async Task CancelBackup_WorkerHasNotTakenTheRequestYet_IsNotCharged()
    {
        var portal = await CreatePayingPortalAsync(TimeSpan.FromDays(1));
        await fixture.StopResourceAsync(ResourceNames.BackupWorker, TestContext.Current.CancellationToken);

        try
        {
            var started = await StartAsync(portal);
            started.Status.Should().Be(DistributedTaskStatus.Created, "premise: no worker has queued the backup");

            await CancelAsync(portal);
        }
        finally
        {
            await fixture.StartResourceAsync(ResourceNames.BackupWorker, TestContext.Current.CancellationToken);
        }

        await PollAsync(() => fixture.Payments.IsSessionClosed(_sessions[portal.TenantId]), _backupTimeout);
        fixture.Payments.IsSessionClosed(_sessions[portal.TenantId]).Should().BeTrue("premise: the worker has taken the request and ended the backup");
        Requests(portal, CompleteRoute).Should().Be(0, "the backup was cancelled before the worker took it");
    }

    [Fact]
    public async Task CancelBackup_WorkerHasNotTakenTheRequestYet_ReleasesTheMoneyAndTellsTheClients()
    {
        await fixture.WaitForSocketHubAsync();
        var portal = await CreatePayingPortalAsync(TimeSpan.FromDays(1));
        await using var socket = await portal.ConnectSocketAsync(portal.Owner, TestContext.Current.CancellationToken);
        await socket.SubscribeAsync(false, TestContext.Current.CancellationToken, "backup");

        await WhileTheWorkerIsStoppedAsync(async () =>
        {
            await StartAsync(portal);
            await CancelAsync(portal);
        });

        var ended = async () => await WaitForTheEndEventAsync(socket, _backupTimeout);
        await ended.Should().NotThrowAsync("the page keeps its backup buttons disabled until this event");
        await PollAsync(() => fixture.Payments.IsSessionClosed(_sessions[portal.TenantId]), _outcomeTimeout);
        fixture.Payments.IsSessionClosed(_sessions[portal.TenantId]).Should().BeTrue();
        Requests(portal, CompleteRoute).Should().Be(0);
        (await HistoryIdsAsync(portal)).Should().BeEmpty();
    }

    [Fact]
    public async Task CancelBackup_WorkerTakesTheRequestWhileItsThreadsAreTaken_ReleasesTheMoneyBeforeAThreadIsFree()
    {
        var blocking = await Task.WhenAll(Enumerable.Range(0, BackupThreads)
            .Select(_ => CreatePayingPortalAsync(TimeSpan.FromDays(1), () => HoldThread(_threadsReleased))));
        var portal = await CreatePayingPortalAsync(TimeSpan.FromDays(1));

        await WhileTheWorkerIsStoppedAsync(async () =>
        {
            await Task.WhenAll(blocking.Select(StartAsync));
            await StartAsync(portal);
            await CancelAsync(portal);
        });

        await PollAsync(() => blocking.All(b => Requests(b, CompleteRoute) == 1), _backupTimeout);
        blocking.Should().OnlyContain(b => Requests(b, CompleteRoute) == 1, "premise: every thread is taken");
        await PollAsync(() => fixture.Payments.IsSessionClosed(_sessions[portal.TenantId]), _outcomeTimeout);
        var closed = fixture.Payments.IsSessionClosed(_sessions[portal.TenantId]);
        _threadLostTooEarly.Should().BeFalse("premise: the threads were taken all the time");

        closed.Should().BeTrue("a cancelled backup does not wait for a thread");
    }

    [Fact]
    public async Task StartBackup_PaidBackupIsRunning_ReturnsItAndOpensNoOtherSession()
    {
        var (portal, sessionId, _) = await StartBackupThatWaitsAsync();
        var running = (await portal.BackupApi.GetBackupProgressAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;
        OpenAnotherSessionNext(portal);

        var repeated = await StartAsync(portal);

        repeated.TaskId.Should().Be(running.TaskId);
        repeated.Status.Should().Be(DistributedTaskStatus.Running);
        Requests(portal, OpenRoute).Should().Be(1, "nothing would close a second session, and it holds the price of a backup until it expires");
        fixture.Payments.IsSessionClosed(sessionId).Should().BeFalse("the running backup is paid from it");
        await ExpectTheBackupIsChargedOnceAsync(portal, sessionId);
    }

    [Fact]
    public async Task StartBackup_PaidBackupIsRunningAndTheWalletIsEmpty_ReturnsItInsteadOfPaymentRequired()
    {
        var (portal, sessionId, _) = await StartBackupThatWaitsAsync();
        var running = (await portal.BackupApi.GetBackupProgressAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;
        fixture.Payments.For(portal.TenantId).On(PaymentService.Accounting, "POST", OpenRoute, "{}", HttpStatusCode.PaymentRequired);

        var repeated = await StartAsync(portal);

        repeated.TaskId.Should().Be(running.TaskId);
        Requests(portal, OpenRoute).Should().Be(1);
        await ExpectTheBackupIsChargedOnceAsync(portal, sessionId);
    }

    [Fact]
    public async Task StartBackup_RightAfterTheCancelOfAWaitingBackup_IsANewBackupAndTheOnlyOneMade()
    {
        var (portal, cancelledSessionId, _) = await StartBackupThatWaitsAsync();
        var cancelled = (await portal.BackupApi.GetBackupProgressAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;
        var nextSessionId = OpenAnotherSessionNext(portal);

        await CancelAsync(portal);
        var next = await StartAsync(portal);
        _probeReleased.Set();
        _threadsReleased.Set();

        next.TaskId.Should().NotBe(cancelled.TaskId);
        await ExpectOnlyTheNextBackupAsync(portal, next.TaskId, cancelledSessionId, nextSessionId);
    }

    [Fact]
    public async Task StartBackup_AfterTheCancelOfOneTheWorkerHasNotTaken_IsANewBackupAndTheOnlyOneMade()
    {
        var portal = await CreatePayingPortalAsync(TimeSpan.FromDays(1));
        var cancelledSessionId = _sessions[portal.TenantId];
        var nextSessionId = 0L;
        BackupProgressDto? cancelled = null;
        BackupProgressDto? next = null;

        await WhileTheWorkerIsStoppedAsync(async () =>
        {
            cancelled = await StartAsync(portal);
            nextSessionId = OpenAnotherSessionNext(portal);
            await CancelAsync(portal);
            next = await StartAsync(portal);
        });

        next!.TaskId.Should().NotBe(cancelled!.TaskId);
        await ExpectOnlyTheNextBackupAsync(portal, next.TaskId, cancelledSessionId, nextSessionId);
    }

    private async Task ExpectTheBackupIsChargedOnceAsync(PortalClients portal, long sessionId)
    {
        _threadLostTooEarly.Should().BeFalse("premise: the backup was waiting for a thread all the time");
        _probeReleased.Set();
        _threadsReleased.Set();

        await PollAsync(() => Requests(portal, CompleteRoute) > 0, _backupTimeout);
        fixture.Payments.CallsFor(portal.TenantId)
            .Where(call => call.Service == PaymentService.Accounting && call.Route == CompleteRoute)
            .Should().ContainSingle().Which.Body.Should().Contain(sessionId.ToString(CultureInfo.InvariantCulture));
        fixture.Payments.IsSessionClosed(sessionId).Should().BeFalse();
    }

    private async Task ExpectOnlyTheNextBackupAsync(PortalClients portal, string taskId, long cancelledSessionId, long nextSessionId)
    {
        await PollAsync(() => Requests(portal, CompleteRoute) > 0 && fixture.Payments.IsSessionClosed(cancelledSessionId), _backupTimeout);
        fixture.Payments.IsSessionClosed(cancelledSessionId).Should().BeTrue("the cancelled backup gives its money back");
        fixture.Payments.IsSessionClosed(nextSessionId).Should().BeFalse();
        fixture.Payments.CallsFor(portal.TenantId)
            .Where(call => call.Service == PaymentService.Accounting && call.Route == CompleteRoute)
            .Should().ContainSingle().Which.Body.Should().Contain(nextSessionId.ToString(CultureInfo.InvariantCulture));
        (await HistoryIdsAsync(portal)).Should().Equal(Guid.Parse(taskId));

        // The trail is written after the backup has gone on; its "completed" row stands for the end of the backup.
        await portal.WebApiHttpClient.Authenticate(portal.Owner);
        List<MessageAction?> actions = [];
        await PollAsync(async () =>
        {
            actions = ((await portal.AuditTrailDataApi.GetAuditEventsByFilterAsync(count: 100, cancellationToken: TestContext.Current.CancellationToken)).Response ?? [])
                .Select(e => e.ActionId)
                .ToList();

            return actions.Contains(MessageAction.BackupCompleted) && actions.Contains(MessageAction.BackupStarted);
        }, _outcomeTimeout);
        actions.Should().ContainSingle(action => action == MessageAction.BackupCompleted);
        actions.Should().ContainSingle(action => action == MessageAction.BackupStarted, "the cancelled backup did not start");
    }

    private async Task WhileTheWorkerIsStoppedAsync(Func<Task> action)
    {
        await fixture.StopResourceAsync(ResourceNames.BackupWorker, TestContext.Current.CancellationToken);

        try
        {
            await action();
        }
        finally
        {
            await fixture.StartResourceAsync(ResourceNames.BackupWorker, TestContext.Current.CancellationToken);
        }
    }

    private static Task WaitForTheEndEventAsync(PortalSocket socket, TimeSpan timeout)
    {
        return socket.WaitForAsync(
            "s:backup-progress",
            payload => payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("isCompleted", out var completed) && completed.ValueKind == JsonValueKind.True,
            timeout,
            TestContext.Current.CancellationToken);
    }

    /// <summary>Makes accounting answer the next backup of the portal with a payment session of its own.</summary>
    private long OpenAnotherSessionNext(PortalClients portal)
    {
        var sessionId = Interlocked.Increment(ref _lastSessionId);
        fixture.Payments.For(portal.TenantId).On(PaymentService.Accounting, "POST", OpenRoute, SessionJson(sessionId, TimeSpan.FromDays(1)));

        return sessionId;
    }

    private static async Task<List<Guid>> HistoryIdsAsync(PortalClients portal)
    {
        var history = await portal.BackupApi.GetBackupHistoryAsync(cancellationToken: TestContext.Current.CancellationToken);

        return (history.Response ?? []).Select(record => record.Id).ToList();
    }

    /// <summary>
    /// Takes every thread of the worker with the backups of other portals and starts a paid backup that has to wait for a
    /// thread. The stub holds the last request of those backups to accounting until <see cref="_threadsReleased"/> is set;
    /// the one of the <c>Probe</c> portal it holds earlier, at the request that prolongs its session, after which that
    /// backup still looks whether it was cancelled (<see cref="CancelWhileItWaitsAsync"/>).
    /// </summary>
    private async Task<(PortalClients Portal, long SessionId, PortalClients Probe)> StartBackupThatWaitsAsync()
    {
        var blocking = await Task.WhenAll(Enumerable.Range(0, BackupThreads - 1)
            .Select(_ => CreatePayingPortalAsync(TimeSpan.FromDays(1), () => HoldThread(_threadsReleased))));
        var portal = await CreatePayingPortalAsync(TimeSpan.FromDays(1));

        // A backup prolongs a session that ends in less than an hour with its first report of progress.
        var probe = await CreatePayingPortalAsync(TimeSpan.FromMinutes(30));
        var probeSessionId = _sessions[probe.TenantId];
        fixture.Payments.OnSessionExtension(probeSessionId, () =>
        {
            HoldThread(_probeReleased);

            return PaymentServiceAnswer.Json(SessionJson(probeSessionId, TimeSpan.FromDays(1)));
        });

        await Task.WhenAll(blocking.Append(probe).Select(StartAsync));
        await PollAsync(() => blocking.All(b => Requests(b, CompleteRoute) == 1) && fixture.Payments.IsSessionExtensionAsked(probeSessionId), _backupTimeout);
        blocking.Should().OnlyContain(b => Requests(b, CompleteRoute) == 1, "premise: every thread is taken");
        fixture.Payments.IsSessionExtensionAsked(probeSessionId).Should().BeTrue("premise: every thread is taken");

        await StartAsync(portal);

        BackupProgressDto? progress = null;
        await PollAsync(async () =>
        {
            progress = (await portal.BackupApi.GetBackupProgressAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;

            return progress?.Status == DistributedTaskStatus.Running;
        }, _outcomeTimeout);

        progress.Should().NotBeNull();
        progress!.Status.Should().Be(DistributedTaskStatus.Running, "premise: the worker has queued the backup");
        progress.IsCompleted.Should().BeFalse();
        progress.Progress.Should().Be(0);
        Requests(portal, OpenRoute).Should().Be(1, "premise: the backup is a paid one");
        Requests(portal, CompleteRoute).Should().Be(0);

        return (portal, _sessions[portal.TenantId], probe);
    }

    /// <summary>A portal without free backups, whose wallet pays for one.</summary>
    private async Task<PortalClients> CreatePayingPortalAsync(TimeSpan sessionLasts, Action? beforeCompleteIsAnswered = null)
    {
        var portal = await fixture.CreatePortalAsync(TestContext.Current.CancellationToken);
        lock (_portals)
        {
            _portals.Add(portal);
        }

        var sessionId = Interlocked.Increment(ref _lastSessionId);
        _sessions[portal.TenantId] = sessionId;

        fixture.Payments.For(portal.TenantId)
            .Customer(portal.Owner.Email)
            .Balance(100)
            .On(PaymentService.Accounting, "POST", OpenRoute, SessionJson(sessionId, sessionLasts))
            .On(PaymentService.Accounting, "POST", CompleteRoute, _ =>
            {
                beforeCompleteIsAnswered?.Invoke();

                return PaymentServiceAnswer.Json("{}");
            });

        await portal.BackupHttpClient.Authenticate(portal.Owner);

        return portal;
    }

    private static string SessionJson(long sessionId, TimeSpan lasts)
    {
        return new JsonObject
        {
            ["sessionId"] = sessionId,
            ["reservedAmount"] = 10,
            ["currency"] = "USD",
            ["expire"] = (DateTime.UtcNow + lasts).ToString("O", CultureInfo.InvariantCulture)
        }.ToJsonString();
    }

    /// <summary>
    /// Keeps the request of a backup, and the thread it runs on, until <paramref name="released"/> is set. The client gives
    /// a request up after 60 seconds, so the wait ends before that, and a test that needed longer is told so.
    /// </summary>
    private void HoldThread(ManualResetEventSlim released)
    {
        if (!released.Wait(TimeSpan.FromSeconds(50)))
        {
            _threadLostTooEarly = true;
        }
    }

    private static async Task<BackupProgressDto> StartAsync(PortalClients portal)
    {
        return (await portal.BackupApi.StartBackupAsync(
            new StartBackupRequestDto { StorageType = BackupStorageType.DataStore }, TestContext.Current.CancellationToken)).Response;
    }

    private static async Task CancelAsync(PortalClients portal)
    {
        (await portal.BackupApi.CancelBackupAsync(TestContext.Current.CancellationToken)).Response.Should().BeTrue("premise: the cancel was accepted");
    }

    /// <summary>
    /// Cancels the waiting backup and frees the threads only once the messages of a cancel are seen to reach the worker: a
    /// message that comes later cancels a backup that already runs, which is another case. Nothing tells when the
    /// waiting backup got its message, so <paramref name="probe"/>, a running one, is cancelled right after it and let go
    /// on: it closes its session when it was told and completes it when it was not.
    /// </summary>
    private async Task CancelWhileItWaitsAsync(PortalClients portal, PortalClients probe)
    {
        await CancelAsync(portal);
        await CancelAsync(probe);
        await Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);

        var probeSessionId = _sessions[probe.TenantId];
        _probeReleased.Set();
        await PollAsync(() => fixture.Payments.IsSessionClosed(probeSessionId) || Requests(probe, CompleteRoute) > 0, _outcomeTimeout);

        Requests(probe, CompleteRoute).Should().Be(0, "premise: the messages of a cancel reach the worker before the threads are freed");
        fixture.Payments.IsSessionClosed(probeSessionId).Should().BeTrue("premise: the messages of a cancel reach the worker before the threads are freed");
        _threadLostTooEarly.Should().BeFalse("premise: the threads were taken until the cancel had reached the worker");

        _threadsReleased.Set();
    }

    private int Requests(PortalClients portal, string route)
    {
        return fixture.Payments.CallsFor(portal.TenantId).Count(call => call.Service == PaymentService.Accounting && call.Route == route);
    }

    private static Task PollAsync(Func<bool> until, TimeSpan timeout)
    {
        return PollAsync(() => Task.FromResult(until()), timeout);
    }

    private static async Task PollAsync(Func<Task<bool>> until, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;

        while (!await until() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(200, TestContext.Current.CancellationToken);
        }
    }
}
