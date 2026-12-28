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


namespace ASC.Data.Backup.Tests.Tests.Cancel;

[CollectionDefinition(nameof(BackupQueueCollection), DisableParallelization = true)]
public class BackupQueueCollection;

/// <summary>
/// POST /api/2.0/backup/cancelbackup on a backup that waits for a free thread of the backup worker. The cancel used
/// to remove the job from the queue record and answer true, but the job stayed in the worker's channel, and
/// <c>DistributedTaskQueueService</c> cancelled only a job one of its threads had taken, so the backup ran to its end
/// once a thread freed up (the same queue defect as F16 of file-operations, bug 86174). The queue now ends a waiting
/// job itself, with a cancelled token. The test makes the wait
/// certain: every thread of the backup queue is first taken by a backup of another portal into an S3 storage whose
/// address is a socket of this test that accepts and never answers. The class runs alone, because it holds the whole
/// backup queue for its duration.
/// </summary>
[Collection(nameof(BackupQueueCollection))]
public class CancelBackupWaitingJobTests(
    AspireAppFixture fixture)
    : BackupLifecycleTestBase(fixture)
{
    /// <summary>The threads of the backup queue: <c>RegisterQueue&lt;BackupProgressItem&gt;(5, ...)</c> in <c>BackupWorkerServiceExtensions</c>; the test stack sets no override.</summary>
    private const int BackupQueueThreads = 5;

    private static readonly TimeSpan _queueTimeout = TimeSpan.FromSeconds(60);

    /// <summary>How long a marker may take: a released thread first ends the blocker it held, then takes the marker.</summary>
    private static readonly TimeSpan _markerTimeout = TimeSpan.FromMinutes(3);

    [Fact]
    [Trait("Bug", "86333")]
    public async Task CancelBackup_JobWaitingForAFreeThread_DoesNotRunAfterTheCancel()
    {
        Assert.SkipWhen(
            AspireAppFixture.IsDocker("integration-test"),
            "The blockers write to a socket of the test process on 127.0.0.1, which the services in containers do not reach.");

        var ct = TestContext.Current.CancellationToken;

        using var sink = new SilentS3Sink();
        var blockers = new List<PortalClients>();

        try
        {
            // Arrange: every thread of the backup queue taken by a backup that hangs on its storage
            for (var i = 0; i < BackupQueueThreads; i++)
            {
                blockers.Add(await StartBlockerAsync(sink, $"blocker{i}"));
            }

            (await sink.WaitForBucketsAsync(BackupQueueThreads, TimeSpan.FromSeconds(60))).Should().Be(
                BackupQueueThreads, "each blocker has to hold a thread of the backup queue before the backup under test is started");

            var taskId = await StartDataStoreBackupAsync();

            // the job is in the queue (Running is set when it is enqueued), not only published, so the cancel meets a waiting job
            (await WaitForJobAsync(_backupApi, job => job?.TaskId == taskId && job.Status == DistributedTaskStatus.Running && !job.IsCompleted)).Should().BeTrue(
                "the backup under test has to wait in the queue before the cancel");

            // Act
            var canceled = await _backupApi.CancelBackupAsync(ct);

            // premise: the cancel found the job, and every thread was still taken when it arrived
            canceled.Response.Should().BeTrue("the job was in the queue when the cancel arrived");

            foreach (var blocker in blockers)
            {
                var job = (await blocker.BackupApi.GetBackupProgressAsync(cancellationToken: ct)).Response;
                job.Should().NotBeNull();
                job!.IsCompleted.Should().BeFalse("the cancel has to reach a backup that no thread has taken yet");
            }

            await ReleaseAsync(blockers, sink);

            // a portal whose blocker is still on record as running would be answered with that job, and no marker queued
            foreach (var blocker in blockers)
            {
                (await WaitForJobAsync(blocker.BackupApi, job => job is null || job.IsCompleted)).Should().BeTrue("a released blocker ends");
            }

            // markers: one backup per thread, started in a row, so each thread gets one behind its share of the queue
            // (the queue hands jobs to its threads in turn, and the class runs alone); once all are archived, a cancelled
            // job still in the queue has run before them
            foreach (var blocker in blockers)
            {
                await blocker.BackupApi.StartBackupAsync(new StartBackupRequestDto { StorageType = BackupStorageType.DataStore }, ct);
            }

            foreach (var blocker in blockers)
            {
                (await WaitForArchiveAsync(blocker.BackupApi)).Should().BeTrue(
                    "every marker has to be archived before the history is read");
            }

            // Assert
            (await ListHistoryIdsAsync()).Should().NotContain(
                Canonical(taskId), "cancelbackup answered true for this backup before any thread took it");
        }
        finally
        {
            await ReleaseAsync(blockers, sink);

            foreach (var blocker in blockers)
            {
                blocker.Dispose();
            }
        }
    }

    /// <summary>A backup of a new portal into an S3 bucket served by <paramref name="sink"/>; the keys are never checked, the sink never answers.</summary>
    private async Task<PortalClients> StartBlockerAsync(SilentS3Sink sink, string bucket)
    {
        var ct = TestContext.Current.CancellationToken;
        var portal = await Fixture.CreatePortalAsync(ct);

        await portal.WebApiHttpClient.Authenticate(portal.Owner);
        await portal.SettingsAuthorizationApi.SaveAuthKeysAsync(
            new SaveAuthKeysRequestDto
            {
                Name = "s3",
                Props = [new AuthKeyRequest("acesskey", "blocker"), new AuthKeyRequest("secretaccesskey", "blocker")]
            },
            ct);

        await portal.BackupHttpClient.Authenticate(portal.Owner);
        BackupProgressWrapper started;

        try
        {
            started = await portal.BackupApi.StartBackupAsync(
                new StartBackupRequestDto
                {
                    StorageType = BackupStorageType.ThirdPartyConsumer,
                    StorageParams =
                    [
                        new ItemKeyValuePairObjectObject("module", "s3"),
                        new ItemKeyValuePairObjectObject("bucket", bucket),
                        new ItemKeyValuePairObjectObject("region", "us-east-1"),
                        new ItemKeyValuePairObjectObject("serviceurl", sink.Url),
                        new ItemKeyValuePairObjectObject("forcepathstyle", "true"),
                        new ItemKeyValuePairObjectObject("usehttp", "true")
                    ]
                },
                ct);
        }
        catch (ApiException exception) when (exception.ErrorCode == 400)
        {
            throw new InvalidOperationException(
                $"The service refused the blocker's S3 address {sink.Url}; the blockers need another way to hold the queue.", exception);
        }

        started.StatusCode.Should().Be(200);

        return portal;
    }

    /// <summary>Polls the backup progress of a portal until <paramref name="until"/> holds or the deadline passes; returns whether it held.</summary>
    private static async Task<bool> WaitForJobAsync(BackupApi api, Func<BackupProgressDto?, bool> until)
    {
        var deadline = DateTime.UtcNow + _queueTimeout;

        while (true)
        {
            var job = (await api.GetBackupProgressAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;

            if (until(job))
            {
                return true;
            }

            if (DateTime.UtcNow >= deadline)
            {
                return false;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>
    /// Polls the backup history of a blocker portal until it holds an archive. That archive is the marker's: the blocker was cancelled before it stored anything. The marker is not looked for by its id, since both startbackup and the progress answer with the first job of the portal, and the ended blocker may be that one.
    /// </summary>
    private static async Task<bool> WaitForArchiveAsync(BackupApi api)
    {
        var deadline = DateTime.UtcNow + _markerTimeout;

        while (true)
        {
            var history = (await api.GetBackupHistoryAsync(cancellationToken: TestContext.Current.CancellationToken)).Response ?? [];

            if (history.Count > 0)
            {
                return true;
            }

            if (DateTime.UtcNow >= deadline)
            {
                return false;
            }

            await Task.Delay(1000, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Cancels the blockers and closes the sink, so the queue is free for the next class; safe to call twice.</summary>
    private static async Task ReleaseAsync(List<PortalClients> blockers, SilentS3Sink sink)
    {
        foreach (var blocker in blockers)
        {
            try
            {
                await blocker.BackupApi.CancelBackupAsync(TestContext.Current.CancellationToken);
            }
            catch (ApiException)
            {
                // a blocker whose job already ended has nothing to cancel; the sink below frees its thread anyway
            }
        }

        sink.Dispose();
    }

    /// <summary>
    /// An HTTP endpoint on 127.0.0.1 that reads each request's head, notes the bucket of its path (path style) and never
    /// answers, so an S3 client waits on it until its own timeout. Closing it resets every open connection.
    /// </summary>
    private sealed class SilentS3Sink : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly ConcurrentBag<TcpClient> _connections = [];
        private readonly ConcurrentDictionary<string, bool> _buckets = new();
        private readonly CancellationTokenSource _stop = new();
        private int _disposed;

        public SilentS3Sink()
        {
            _listener.Start();
            _ = AcceptAsync();
        }

        public string Url => $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";

        /// <summary>Polls until <paramref name="count"/> distinct buckets were asked for or the deadline passes; returns how many were.</summary>
        public async Task<int> WaitForBucketsAsync(int count, TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;

            while (_buckets.Count < count && DateTime.UtcNow < deadline)
            {
                await Task.Delay(250, TestContext.Current.CancellationToken);
            }

            return _buckets.Count;
        }

        private async Task AcceptAsync()
        {
            try
            {
                while (!_stop.IsCancellationRequested)
                {
                    var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                    _connections.Add(client);
                    _ = ReadHeadAsync(client);
                }
            }
            catch (Exception) when (_stop.IsCancellationRequested)
            {
                // the sink was closed
            }
        }

        private async Task ReadHeadAsync(TcpClient client)
        {
            try
            {
                var buffer = new byte[4096];
                var read = await client.GetStream().ReadAsync(buffer, _stop.Token);
                var requestLine = Encoding.ASCII.GetString(buffer, 0, read).Split("\r\n")[0];
                var path = requestLine.Split(' ').ElementAtOrDefault(1) ?? "";
                var bucket = path.TrimStart('/').Split('/', '?')[0];

                if (bucket.Length > 0)
                {
                    _buckets.TryAdd(bucket, true);
                }
            }
            catch (Exception) when (_stop.IsCancellationRequested)
            {
                // the sink was closed while the request was read
            }
            catch (IOException)
            {
                // the client gave up on its own
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
            {
                return;
            }

            _stop.Cancel();
            _listener.Stop();

            foreach (var connection in _connections)
            {
                connection.Dispose();
            }

            _stop.Dispose();
        }
    }
}
