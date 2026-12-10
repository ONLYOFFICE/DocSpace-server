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

namespace ASC.Files.Core.KnowledgeBases;

/// <summary>
/// The record of an account's job and whether that job is still queued or running.
/// </summary>
public sealed record KnowledgeBaseJob(CreateKnowledgeBaseOperation Record, bool InProgress);

/// <summary>
/// What a job does when its turn in the queue comes.
/// </summary>
public enum KnowledgeBaseJobStart
{
    /// <summary>The record is the account's latest one: the job runs.</summary>
    Run,

    /// <summary>A later start of the account replaced the record: the job does nothing.</summary>
    Replaced,

    /// <summary>The queue dropped the record while the job waited, and nothing replaced it: the job ends with an error.</summary>
    Dropped
}

/// <summary>
/// The queue of the jobs that make a Knowledge room from a room. The API publishes the record, so that the status
/// can be read at once, and the worker service enqueues the job under the same id. The status shows one job per
/// account, the one of its latest start.
/// </summary>
[Singleton]
public class KnowledgeBaseWorker(
    IDistributedTaskQueueFactory queueFactory,
    IServiceProvider serviceProvider,
    IDistributedLockProvider distributedLockProvider)
{
    private const string LockKey = "lock_knowledge_base_from_room";

    /// <summary>
    /// How long a published record waits for a worker to accept its job. A record still not accepted after this time
    /// is taken as lost: it no longer holds the account, the status reports it as stopped, and a late event does not
    /// start its job.
    /// </summary>
    public static readonly TimeSpan AcceptWindow = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How long an accepted job may show no sign of life and still hold the account. A sign of life is a publish of
    /// its own record or of the record of another running job of the worker process that holds it, so a job that waits
    /// in the queue behind another one keeps the account while that job publishes. A record without a sign of life for longer is taken
    /// as left behind by a stopped worker: the status reports it as stopped, and the next start replaces it.
    /// </summary>
    public static readonly TimeSpan SilenceWindow = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How often a job that has no file to report yet (it reads the source room or takes its work back) publishes its
    /// record anyway. Shorter than <see cref="SilenceWindow"/>, so such a job keeps the account.
    /// </summary>
    public static readonly TimeSpan HeartbeatInterval = TimeSpan.FromMinutes(1);

    private readonly DistributedTaskQueue<CreateKnowledgeBaseOperation> _queue = queueFactory.CreateQueue<CreateKnowledgeBaseOperation>();

    /// <summary>
    /// Whether the record is of a job that is queued or running, given its last sign of life. A finished job is not;
    /// neither is a record no worker accepted within <see cref="AcceptWindow"/>, nor one of an accepted job without a
    /// sign of life for <see cref="SilenceWindow"/>.
    /// </summary>
    public static bool IsInProgress(bool isCompleted, DistributedTaskStatus status, DateTime lastSignOfLife, DateTime utcNow)
    {
        if (isCompleted)
        {
            return false;
        }

        return status switch
        {
            DistributedTaskStatus.Created => utcNow - lastSignOfLife <= AcceptWindow,
            DistributedTaskStatus.Running => utcNow - lastSignOfLife <= SilenceWindow,
            _ => false
        };
    }

    /// <summary>
    /// The job of the account among the records of the queue: one in progress first, then the one of the latest start.
    /// A record not yet accepted shows a sign of life only by its own publish; an accepted one also by the latest
    /// publish of another job of the same worker process that is accepted and not ended, so a job waiting in the queue
    /// is not taken for a stopped one. The worker process is known by its process id only: two hosts with the same id
    /// (a process 1 in each container) count as one, and a stopped one's job then keeps the account for as long as
    /// the other runs a job.
    /// </summary>
    public static KnowledgeBaseJob SelectAccountJob(IReadOnlyCollection<CreateKnowledgeBaseOperation> records, int tenantId, Guid userId, DateTime utcNow)
    {
        var lastPublishOfInstance = records
            .Where(r => r.Status == DistributedTaskStatus.Running && !r.IsCompleted)
            .GroupBy(r => r.InstanceId)
            .ToDictionary(g => g.Key, g => g.Max(r => r.LastModifiedOn));

        return records
            .Where(r => r.TenantId == tenantId && r.UserId == userId)
            .Select(r => new KnowledgeBaseJob(r, IsInProgress(r.IsCompleted, r.Status, LastSignOfLife(r, lastPublishOfInstance), utcNow)))
            .OrderByDescending(j => j.InProgress)
            .ThenByDescending(j => j.Record.RequestedOn)
            .ThenByDescending(j => j.Record.LastModifiedOn)
            .FirstOrDefault();
    }

    /// <summary>
    /// What the caller is shown for the job: its record, or, for a record that neither ended nor is in progress, a
    /// copy that says the job stopped, with the error of the record or <paramref name="stoppedError"/>. The record
    /// itself is not changed.
    /// </summary>
    public static CreateKnowledgeBaseOperation ToAnswer(KnowledgeBaseJob job, string stoppedError)
    {
        if (job == null)
        {
            return null;
        }

        return job.InProgress || job.Record.IsCompleted ? job.Record : job.Record.AsStopped(stoppedError);
    }

    /// <summary>
    /// Whether a job runs when its turn comes: only while its record is there and no later start of the account
    /// exists. A record that is gone with no later start was dropped by the queue while the job waited.
    /// </summary>
    public static KnowledgeBaseJobStart DecideStart(bool hasOwnRecord, DateTime requestedOn, IEnumerable<CreateKnowledgeBaseOperation> accountRecords)
    {
        if (accountRecords.Any(r => r.RequestedOn > requestedOn))
        {
            return KnowledgeBaseJobStart.Replaced;
        }

        return hasOwnRecord ? KnowledgeBaseJobStart.Run : KnowledgeBaseJobStart.Dropped;
    }

    /// <summary>
    /// Publishes the record of a new job and returns its id, or null when the account's job is still in progress:
    /// then nothing is published and that job stays the account's one. A record that is not in progress is replaced.
    /// </summary>
    public async Task<string> PublishAsync(int tenantId, Guid userId, int sourceRoomId, string title)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(LockKey))
        {
            var job = await GetAccountJobAsync(tenantId, userId);

            if (job is { InProgress: true })
            {
                return null;
            }

            if (job != null)
            {
                await _queue.DequeueTask(job.Record.Id);
            }

            var item = serviceProvider.GetService<CreateKnowledgeBaseOperation>();
            item.Init(tenantId, userId, sourceRoomId, title, null);
            item.RequestedOn = DateTime.UtcNow;

            await _queue.PublishTask(item);

            return item.Id;
        }
    }

    /// <summary>
    /// Starts the published job in this process. Nothing is started without its record, for a record another start
    /// replaced, for a job that is already started, or for a record that waited longer than <see cref="AcceptWindow"/>.
    /// </summary>
    public async Task EnqueueAsync(int tenantId, Guid userId, int sourceRoomId, string title, IDictionary<string, string> headers, string taskId)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(LockKey))
        {
            var job = await GetAccountJobAsync(tenantId, userId);

            if (job is not { InProgress: true } || job.Record.Id != taskId || job.Record.Status != DistributedTaskStatus.Created)
            {
                return;
            }

            var item = serviceProvider.GetService<CreateKnowledgeBaseOperation>();
            item.Init(tenantId, userId, sourceRoomId, title, headers);
            item.Id = taskId;
            item.RequestedOn = job.Record.RequestedOn;

            await _queue.EnqueueTask(item);
        }
    }

    /// <summary>
    /// Removes the record of a job that was published and never handed to a worker, so that the account can start
    /// again at once. A record a worker has accepted, and another job's record, is left alone.
    /// </summary>
    public async Task RemoveNotAcceptedAsync(int tenantId, Guid userId, string taskId)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(LockKey))
        {
            var job = await GetAccountJobAsync(tenantId, userId);

            if (job != null && job.Record.Id == taskId && job.Record.Status == DistributedTaskStatus.Created)
            {
                await _queue.DequeueTask(job.Record.Id);
            }
        }
    }

    /// <summary>Whether the queue still holds the record of this job.</summary>
    public async Task<bool> HasRecordAsync(string taskId)
    {
        return await _queue.PeekTask(taskId) != null;
    }

    /// <summary>What the job does when its turn in the queue comes, by <see cref="DecideStart"/>.</summary>
    public async Task<KnowledgeBaseJobStart> DecideStartAsync(CreateKnowledgeBaseOperation job)
    {
        var hasOwnRecord = await HasRecordAsync(job.Id);
        var accountRecords = (await _queue.GetAllTasks()).Where(r => r.TenantId == job.TenantId && r.UserId == job.UserId && r.Id != job.Id);

        return DecideStart(hasOwnRecord, job.RequestedOn, accountRecords);
    }

    /// <summary>
    /// The job of the account, by <see cref="SelectAccountJob"/>, or null when the account has no record. Scoped to
    /// the caller: a job of another account of the portal is none of their business.
    /// </summary>
    public async Task<KnowledgeBaseJob> GetAccountJobAsync(int tenantId, Guid userId)
    {
        return SelectAccountJob(await _queue.GetAllTasks(), tenantId, userId, DateTime.UtcNow);
    }

    private static DateTime LastSignOfLife(CreateKnowledgeBaseOperation record, Dictionary<int, DateTime> lastPublishOfInstance)
    {
        if (record.Status == DistributedTaskStatus.Running &&
            lastPublishOfInstance.TryGetValue(record.InstanceId, out var instancePublish) &&
            instancePublish > record.LastModifiedOn)
        {
            return instancePublish;
        }

        return record.LastModifiedOn;
    }
}
