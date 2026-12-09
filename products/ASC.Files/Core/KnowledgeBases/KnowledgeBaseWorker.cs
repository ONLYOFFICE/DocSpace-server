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
/// The queue of the jobs that make a Knowledge room from a room, one record per account. The API publishes the
/// record, so that the status can be read at once, and the worker service enqueues the job under the same id.
/// </summary>
[Singleton]
public class KnowledgeBaseWorker(
    IDistributedTaskQueueFactory queueFactory,
    IServiceProvider serviceProvider,
    IDistributedLockProvider distributedLockProvider)
{
    private const string LockKey = "lock_knowledge_base_from_room";

    /// <summary>
    /// How long a published record waits for a worker to accept its job. The worker accepts it when the event of the
    /// start arrives, and a record still not accepted after this time has lost its event.
    /// </summary>
    public static readonly TimeSpan AcceptWindow = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How long an accepted job may publish nothing and still hold the account. A job publishes its record after
    /// each file, and the worker that runs it can stop without a last publish, so a record silent for longer is
    /// taken as left behind: the next start replaces it and cancels its job if that one still runs.
    /// </summary>
    public static readonly TimeSpan SilenceWindow = TimeSpan.FromMinutes(10);

    private readonly DistributedTaskQueue<CreateKnowledgeBaseOperation> _queue = queueFactory.CreateQueue<CreateKnowledgeBaseOperation>();

    /// <summary>
    /// Whether the record is of a job that is queued or running. A finished job is not; neither is a record no
    /// worker accepted within <see cref="AcceptWindow"/>, nor one of an accepted job that published nothing for
    /// <see cref="SilenceWindow"/>. The next start replaces such a record: <see cref="EnqueueAsync"/> drops the
    /// event of a replaced record, and a job starts only while its record is there.
    /// </summary>
    public static bool IsInProgress(bool isCompleted, DistributedTaskStatus status, DateTime lastModifiedOn, DateTime utcNow)
    {
        if (isCompleted)
        {
            return false;
        }

        return status switch
        {
            DistributedTaskStatus.Created => utcNow - lastModifiedOn <= AcceptWindow,
            DistributedTaskStatus.Running => utcNow - lastModifiedOn <= SilenceWindow,
            _ => false
        };
    }

    /// <summary>
    /// Publishes the record of a new job and returns its id, or null when the account's job is still in progress:
    /// then nothing is published and that job stays the account's one. The record of a finished job, and one no
    /// worker accepted in time, is replaced.
    /// </summary>
    public async Task<string> PublishAsync(int tenantId, Guid userId, int sourceRoomId, string title)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(LockKey))
        {
            var item = await GetStatusAsync(tenantId, userId);

            if (item != null && IsInProgress(item.IsCompleted, item.Status, item.LastModifiedOn, DateTime.UtcNow))
            {
                return null;
            }

            if (item != null)
            {
                await _queue.DequeueTask(item.Id);
            }

            item = serviceProvider.GetService<CreateKnowledgeBaseOperation>();
            item.Init(tenantId, userId, sourceRoomId, title, null);

            await _queue.PublishTask(item);

            return item.Id;
        }
    }

    /// <summary>
    /// Starts the published job in this process. Nothing is started without its record, for a record another start
    /// replaced, or for a job that is already started.
    /// </summary>
    public async Task EnqueueAsync(int tenantId, Guid userId, int sourceRoomId, string title, IDictionary<string, string> headers, string taskId)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(LockKey))
        {
            var item = await GetStatusAsync(tenantId, userId);

            if (item == null || item.Id != taskId || item.Status != DistributedTaskStatus.Created)
            {
                return;
            }

            item = serviceProvider.GetService<CreateKnowledgeBaseOperation>();
            item.Init(tenantId, userId, sourceRoomId, title, headers);
            item.Id = taskId;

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
            var item = await GetStatusAsync(tenantId, userId);

            if (item != null && item.Id == taskId && item.Status == DistributedTaskStatus.Created)
            {
                await _queue.DequeueTask(item.Id);
            }
        }
    }

    /// <summary>Whether the queue still holds the record of this job.</summary>
    public async Task<bool> HasRecordAsync(string taskId)
    {
        return await _queue.PeekTask(taskId) != null;
    }

    /// <summary>
    /// The job started by <paramref name="userId"/>, running or finished. Scoped to the caller: a job of another
    /// account of the portal is none of their business. A replaced job that was cancelled writes its last state back,
    /// so the account can have two records for a while: the one in progress is the account's job, otherwise the one
    /// published last.
    /// </summary>
    public async Task<CreateKnowledgeBaseOperation> GetStatusAsync(int tenantId, Guid userId)
    {
        var now = DateTime.UtcNow;

        return (await _queue.GetAllTasks())
            .Where(t => t.TenantId == tenantId && t.UserId == userId)
            .OrderByDescending(t => IsInProgress(t.IsCompleted, t.Status, t.LastModifiedOn, now))
            .ThenByDescending(t => t.LastModifiedOn)
            .FirstOrDefault();
    }
}
