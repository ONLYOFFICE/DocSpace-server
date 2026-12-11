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
/// The queue of the jobs that make a Knowledge room from a room. Each account has one record, under the id
/// <see cref="GetTaskId"/>: the API publishes it, so that the status can be read at once, and the worker service
/// enqueues the job under the same id. A record is replaced only when its job has ended. While a job waits in the
/// queue, the queue keeps its record; while it runs, the job holds the heartbeat key of the account
/// (<see cref="GetHeartbeatKey"/>).
/// </summary>
[Singleton]
public class KnowledgeBaseWorker(
    IDistributedTaskQueueFactory queueFactory,
    IServiceProvider serviceProvider,
    IDistributedLockProvider distributedLockProvider,
    IHeartBeatMonitor heartBeatMonitor)
{
    /// <summary>How long the heartbeat key of a running job lives without a pulse, as the vectorization of a file.</summary>
    public static readonly TimeSpan HeartbeatTimeout = TimeSpan.FromMinutes(3);

    /// <summary>How often a running job extends its heartbeat key; shorter than <see cref="HeartbeatTimeout"/>.</summary>
    public static readonly TimeSpan HeartbeatPulse = TimeSpan.FromMinutes(1);

    private readonly DistributedTaskQueue<CreateKnowledgeBaseOperation> _queue = queueFactory.CreateQueue<CreateKnowledgeBaseOperation>();

    /// <summary>The id of the record of the account's job: one per account.</summary>
    public static string GetTaskId(int tenantId, Guid userId)
    {
        return string.Create(CultureInfo.InvariantCulture, $"knowledge_base_{tenantId}_{userId:N}");
    }

    /// <summary>The key a running job of the account holds while it runs.</summary>
    public static string GetHeartbeatKey(int tenantId, Guid userId)
    {
        return string.Create(CultureInfo.InvariantCulture, $"knowledge_base_job_{tenantId}_{userId:N}");
    }

    /// <summary>The lock under which a start and an enqueue of the account read and write its record.</summary>
    public static string GetLockKey(int tenantId, Guid userId)
    {
        return string.Create(CultureInfo.InvariantCulture, $"lock_knowledge_base_{tenantId}_{userId:N}");
    }

    /// <summary>
    /// Whether the account's job is queued or running: its record is there and not ended, or a job of the account
    /// holds the heartbeat key. A record that is gone or ended with the key free leaves the account free to start.
    /// </summary>
    public static bool IsInProgress(CreateKnowledgeBaseOperation record, bool heartbeatAlive)
    {
        return heartbeatAlive || record is { IsCompleted: false };
    }

    /// <summary>
    /// Whether a job is to be enqueued for this record: it is the record of the start that sent the event
    /// (<paramref name="startId"/>) and no worker has taken it yet.
    /// </summary>
    public static bool IsToEnqueue(CreateKnowledgeBaseOperation record, string startId)
    {
        return record is { IsCompleted: false, Status: DistributedTaskStatus.Created } && record.StartId == startId;
    }

    /// <summary>
    /// Whether a record is still kept by the rule of its queue: published within
    /// <see cref="CreateKnowledgeBaseOperation.TimeUntilUnregisterInSeconds"/>. The queue's cleaner removes an older
    /// one, but only in a process that runs the queue, and only once its key is listed; this rule holds without them.
    /// </summary>
    public static bool IsLive(DistributedTask record, DateTime utcNow)
    {
        return record != null && utcNow - record.LastModifiedOn <= TimeSpan.FromSeconds(CreateKnowledgeBaseOperation.TimeUntilUnregisterInSeconds);
    }

    /// <summary>
    /// The record of the account's job, running or ended, or null when the account has none or its record is older than
    /// the queue keeps one (<see cref="IsLive"/>).
    /// </summary>
    public async Task<CreateKnowledgeBaseOperation> GetRecordAsync(int tenantId, Guid userId)
    {
        var record = await _queue.PeekTask(GetTaskId(tenantId, userId));

        return IsLive(record, DateTime.UtcNow) ? record : null;
    }

    /// <summary>Whether the account's job is queued or running, by <see cref="IsInProgress"/>.</summary>
    public async Task<bool> IsInProgressAsync(int tenantId, Guid userId, CreateKnowledgeBaseOperation record)
    {
        return IsInProgress(record, await heartBeatMonitor.IsAliveAsync(GetHeartbeatKey(tenantId, userId)));
    }

    /// <summary>
    /// Publishes the record of a new job, replacing the account's ended one, and returns it with true. While the
    /// account's job is in progress nothing is published, and that job's record is returned with false.
    /// </summary>
    public async Task<(CreateKnowledgeBaseOperation Record, bool Published)> PublishAsync(int tenantId, Guid userId, int sourceRoomId, string title)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(GetLockKey(tenantId, userId)))
        {
            var record = await GetRecordAsync(tenantId, userId);

            if (await IsInProgressAsync(tenantId, userId, record))
            {
                return (record, false);
            }

            var item = serviceProvider.GetService<CreateKnowledgeBaseOperation>();
            item.Init(tenantId, userId, sourceRoomId, title, null);
            item.Id = GetTaskId(tenantId, userId);
            item.StartId = Guid.NewGuid().ToString("N");
            item.RequestedOn = DateTime.UtcNow;

            await _queue.PublishTask(item);

            return (item, true);
        }
    }

    /// <summary>
    /// Starts the published job in this process. Nothing is started when the record is gone, belongs to another
    /// start or was already taken by a worker (<see cref="IsToEnqueue"/>), so a repeated event starts nothing.
    /// </summary>
    public async Task EnqueueAsync(int tenantId, Guid userId, int sourceRoomId, string title, IDictionary<string, string> headers, string startId)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(GetLockKey(tenantId, userId)))
        {
            var record = await GetRecordAsync(tenantId, userId);

            if (!IsToEnqueue(record, startId))
            {
                return;
            }

            var item = serviceProvider.GetService<CreateKnowledgeBaseOperation>();
            item.Init(tenantId, userId, sourceRoomId, title, headers);
            item.Id = record.Id;
            item.StartId = record.StartId;
            item.RequestedOn = record.RequestedOn;

            await _queue.EnqueueTask(item);
        }
    }

    /// <summary>
    /// Removes the record of a start whose job was never handed to a worker, so that the account can start again at
    /// once. A record a worker has taken, and the record of another start, is left alone.
    /// </summary>
    public async Task RemoveNotAcceptedAsync(int tenantId, Guid userId, string startId)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(GetLockKey(tenantId, userId)))
        {
            var record = await GetRecordAsync(tenantId, userId);

            if (IsToEnqueue(record, startId))
            {
                await _queue.DequeueTask(record.Id);
            }
        }
    }
}
