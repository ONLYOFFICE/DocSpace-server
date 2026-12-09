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

    private readonly DistributedTaskQueue<CreateKnowledgeBaseOperation> _queue = queueFactory.CreateQueue<CreateKnowledgeBaseOperation>();

    /// <summary>
    /// Publishes the record of a new job and returns its id, or null when the account's job is still running: then
    /// nothing is published and that job stays the account's one. The record of a finished job is replaced.
    /// </summary>
    public async Task<string> PublishAsync(int tenantId, Guid userId, int sourceRoomId, string title)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(LockKey))
        {
            var item = await GetStatusAsync(tenantId, userId);

            if (item is { IsCompleted: false })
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

    /// <summary>Starts the published job in this process. A job that is already started is left alone.</summary>
    public async Task EnqueueAsync(int tenantId, Guid userId, int sourceRoomId, string title, IDictionary<string, string> headers, string taskId)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(LockKey))
        {
            var item = await GetStatusAsync(tenantId, userId);

            if (item != null && (item.Id != taskId || item.Status != DistributedTaskStatus.Created))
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
    /// The job started by <paramref name="userId"/>, running or finished. Scoped to the caller: a job of another
    /// account of the portal is none of their business.
    /// </summary>
    public async Task<CreateKnowledgeBaseOperation> GetStatusAsync(int tenantId, Guid userId)
    {
        return (await _queue.GetAllTasks()).FirstOrDefault(t => t.TenantId == tenantId && t.UserId == userId);
    }
}
