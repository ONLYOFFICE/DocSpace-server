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
/// The queue of the jobs that make a Knowledge room from a room. Each start has a record of its own, under a new id:
/// the API publishes it, so that the status can be read at once, and the worker service enqueues the job under the
/// same id. An account may have several jobs at once. While a job runs, it publishes its record.
/// </summary>
[Singleton]
public class KnowledgeBaseWorker(
    IDistributedTaskQueueFactory queueFactory,
    IServiceProvider serviceProvider,
    IDistributedLockProvider distributedLockProvider)
{
    private readonly DistributedTaskQueue<CreateKnowledgeBaseOperation> _queue = queueFactory.CreateQueue<CreateKnowledgeBaseOperation>();

    /// <summary>The lock under which a start and an enqueue of one job read and write its record.</summary>
    public static string GetLockKey(string taskId)
    {
        return string.Create(CultureInfo.InvariantCulture, $"lock_knowledge_base_{taskId}");
    }

    /// <summary>
    /// Whether a job is to be enqueued for this record: it is there, it has not ended and no worker has taken it yet.
    /// </summary>
    public static bool IsToEnqueue(CreateKnowledgeBaseOperation record)
    {
        return record is { IsCompleted: false, Status: DistributedTaskStatus.Created };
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

    /// <summary>Whether the record is a live record of a job the account started (<see cref="IsLive"/>).</summary>
    public static bool IsOwnLive(CreateKnowledgeBaseOperation record, int tenantId, Guid userId, DateTime utcNow)
    {
        return IsLive(record, utcNow) && record.TenantId == tenantId && record.UserId == userId;
    }

    /// <summary>
    /// The records of the jobs the account started, running or ended, oldest first; with <paramref name="taskId"/>,
    /// only that job's. A record of another account and one older than the queue keeps (<see cref="IsLive"/>) are
    /// left out.
    /// </summary>
    public async Task<List<CreateKnowledgeBaseOperation>> GetRecordsAsync(int tenantId, Guid userId, string taskId = null)
    {
        var utcNow = DateTime.UtcNow;

        if (!string.IsNullOrEmpty(taskId))
        {
            var record = await _queue.PeekTask(taskId);

            return IsOwnLive(record, tenantId, userId, utcNow) ? [record] : [];
        }

        return (await _queue.GetAllTasks())
            .Where(record => IsOwnLive(record, tenantId, userId, utcNow))
            .OrderBy(record => record.RequestedOn)
            .ToList();
    }

    /// <summary>Publishes the record of a new job under a new id and returns it.</summary>
    public async Task<CreateKnowledgeBaseOperation> PublishAsync(int tenantId, Guid userId, int sourceRoomId, string title)
    {
        var item = serviceProvider.GetService<CreateKnowledgeBaseOperation>();
        item.Init(tenantId, userId, sourceRoomId, title, null);
        item.Id = Guid.NewGuid().ToString("N");
        item.RequestedOn = DateTime.UtcNow;

        await _queue.PublishTask(item);

        return item;
    }

    /// <summary>
    /// Starts the published job in this process. Nothing is started when the record is gone, belongs to another account
    /// or was already taken by a worker (<see cref="IsToEnqueue"/>), so a repeated event starts nothing.
    /// </summary>
    public async Task EnqueueAsync(int tenantId, Guid userId, int sourceRoomId, string title, IDictionary<string, string> headers, string taskId)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(GetLockKey(taskId)))
        {
            var record = await _queue.PeekTask(taskId);

            if (!IsOwnLive(record, tenantId, userId, DateTime.UtcNow) || !IsToEnqueue(record))
            {
                return;
            }

            var item = serviceProvider.GetService<CreateKnowledgeBaseOperation>();
            item.Init(tenantId, userId, sourceRoomId, title, headers);
            item.Id = record.Id;
            item.RequestedOn = record.RequestedOn;

            await _queue.EnqueueTask(item);
        }
    }

    /// <summary>
    /// Removes the record of a start whose job was never handed to a worker. A record a worker has taken is left alone.
    /// </summary>
    public async Task RemoveNotAcceptedAsync(string taskId)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(GetLockKey(taskId)))
        {
            if (IsToEnqueue(await _queue.PeekTask(taskId)))
            {
                await _queue.DequeueTask(taskId);
            }
        }
    }
}
