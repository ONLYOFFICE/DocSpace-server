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

namespace ASC.Data.Reassigns;

public class QueueWorker<T>(
    IHttpContextAccessor httpContextAccessor,
    IServiceProvider serviceProvider,
    IDistributedTaskQueueFactory queueFactory,
    IDistributedLockProvider distributedLockProvider)
    where T : DistributedTaskProgress
{
    protected readonly IServiceProvider _serviceProvider = serviceProvider;
    private readonly DistributedTaskQueue<T> _queue = queueFactory.CreateQueue<T>();
    protected readonly IDictionary<string, StringValues> _httpHeaders = MessagingSystem.MessageSettings.GetHttpHeaders(httpContextAccessor.HttpContext?.Request);

    public static string GetProgressItemId(int tenantId, Guid userId)
    {
        return $"{tenantId}_{userId}_{typeof(T).Name}";
    }

    /// <summary>
    /// The portal address of the request that starts the task. The task itself runs without an
    /// HTTP context, where <see cref="BaseCommonLinkUtility.ServerRootPath"/> falls back to the
    /// tenant domain — plain "localhost" on a standalone portal without a base domain, which is
    /// unreachable from a split-container deployment.
    /// </summary>
    protected string GetBaseUri(BaseCommonLinkUtility baseCommonLinkUtility)
    {
        return httpContextAccessor.HttpContext?.Request != null ? baseCommonLinkUtility.ServerRootPath : null;
    }

    public async Task<T> GetProgressItemStatus(int tenantId, Guid userId)
    {
        var id = GetProgressItemId(tenantId, userId);

        return await _queue.PeekTask(id);
    }

    public async Task Terminate(int tenantId, Guid userId)
    {
        var item = await GetProgressItemStatus(tenantId, userId);

        if (item != null)
        {
            await _queue.DequeueTask(item.Id);
        }
    }

    /// <summary>
    /// Cancels the task as <see cref="Terminate"/> does if <paramref name="mayCancel"/> allows it. It is asked about the
    /// record the processes share and under the lock of <see cref="StartAsync"/>, so nothing takes the task over in between.
    /// </summary>
    protected async Task TerminateAsync(int tenantId, Guid userId, Func<T, Task<bool>> mayCancel)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync($"lock_{_queue.Name}"))
        {
            var task = await _queue.PeekSharedTask(GetProgressItemId(tenantId, userId));

            if (task != null && await mayCancel(task))
            {
                await _queue.DequeueTask(task.Id);
            }
        }
    }

    /// <summary>Called under the lock when a start finds a task that has not ended and queues no other one.</summary>
    protected virtual Task OnTakenOverAsync(T task, T notQueued)
    {
        return Task.CompletedTask;
    }

    protected async Task<T> StartAsync(int tenantId, Guid userId, T newTask)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync($"lock_{_queue.Name}"))
        {
            // not the copy in the memory of this process: another one may have cancelled the task since
            var task = await _queue.PeekSharedTask(GetProgressItemId(tenantId, userId));

            if (task is { IsCompleted: true })
            {
                await _queue.DequeueTask(task.Id);
                task = null;
            }

            if (task == null)
            {
                task = newTask;
                await _queue.EnqueueTask(task);
            }
            else
            {
                await OnTakenOverAsync(task, newTask);
            }

            return task;
        }
    }
}

[Scope]
public class QueueWorkerReassign(IHttpContextAccessor httpContextAccessor,
        IServiceProvider serviceProvider,
        IDistributedTaskQueueFactory queueFactory,
        IDistributedLockProvider distributedLockProvider,
        BaseCommonLinkUtility baseCommonLinkUtility)
    : QueueWorker<ReassignProgressItem>(httpContextAccessor, serviceProvider, queueFactory, distributedLockProvider)
{
    public async Task<ReassignProgressItem> StartAsync(int tenantId, Guid fromUserId, Guid toUserId, Guid currentUserId, bool notify, bool deleteProfile)
    {
        var result = _serviceProvider.GetService<ReassignProgressItem>();

        result.Init(_httpHeaders, GetBaseUri(baseCommonLinkUtility), tenantId, fromUserId, toUserId, currentUserId, notify, deleteProfile);

        return await StartAsync(tenantId, fromUserId, result);
    }
}

[Scope]
public class QueueWorkerUpdateUserType(IHttpContextAccessor httpContextAccessor,
        IServiceProvider serviceProvider,
        IDistributedTaskQueueFactory queueFactory,
        IDistributedLockProvider distributedLockProvider,
        BaseCommonLinkUtility baseCommonLinkUtility)
    : QueueWorker<UpdateUserTypeProgressItem>(httpContextAccessor, serviceProvider, queueFactory, distributedLockProvider)
{
    public async Task<UpdateUserTypeProgressItem> StartAsync(int tenantId, Guid userId, Guid toUserId, Guid currentUserId, EmployeeType employeeType)
    {
        var result = _serviceProvider.GetService<UpdateUserTypeProgressItem>();

        result.Init(tenantId, userId, toUserId, currentUserId, employeeType, _httpHeaders, GetBaseUri(baseCommonLinkUtility));

        return await StartAsync(tenantId, userId, result);
    }
}

[Scope]
public class QueueDeletePersonalFolder(IHttpContextAccessor httpContextAccessor,
        IServiceProvider serviceProvider,
        IDistributedTaskQueueFactory queueFactory,
        IDistributedLockProvider distributedLockProvider,
        IDaoFactory daoFactory)
    : QueueWorker<DeletePersonalFolderProgressItem>(httpContextAccessor, serviceProvider, queueFactory, distributedLockProvider)
{
    public async Task<DeletePersonalFolderProgressItem> StartAsync(int tenantId, Guid userId)
    {
        var folderDao = daoFactory.GetFolderDao<int>();
        var myId = await folderDao.GetFolderIDUserAsync(false, userId);
        if (myId == 0)
        {
            throw new SecurityException(Resource.ErrorAccessDenied);
        }

        var result = _serviceProvider.GetService<DeletePersonalFolderProgressItem>();

        result.Init(userId, tenantId);

        return await StartAsync(tenantId, userId, result);
    }
}

[Scope]
public class QueueWorkerRemove(IHttpContextAccessor httpContextAccessor,
        IServiceProvider serviceProvider,
        IDistributedTaskQueueFactory queueFactory,
        IDistributedLockProvider distributedLockProvider,
        BaseCommonLinkUtility baseCommonLinkUtility,
        IFusionCache hybridCache)
    : QueueWorker<RemoveProgressItem>(httpContextAccessor, serviceProvider, queueFactory, distributedLockProvider)
{
    // Matters until the account is gone, which takes the deletion seconds; after a failed one, until the removal ends.
    private static readonly TimeSpan _requiredMarkDuration = TimeSpan.FromDays(1);

    public async Task<RemoveProgressItem> StartAsync(int tenantId, UserInfo user, Guid currentUserId, bool notify, bool deleteProfile, bool isGuest)
    {
        var result = _serviceProvider.GetService<RemoveProgressItem>();

        result.Init(_httpHeaders, GetBaseUri(baseCommonLinkUtility), tenantId, user, currentUserId, notify, deleteProfile, isGuest);

        return await StartAsync(tenantId, user.Id, result);
    }

    /// <summary>
    /// Cancels the waiting removal of the data of an account that is to stay; the record of a running one is removed, and
    /// the job goes on. A removal the deletion of the account queued or took over is left alone: once the account is gone,
    /// no other call can queue one.
    /// </summary>
    public async Task CancelAsync(int tenantId, Guid userId)
    {
        await TerminateAsync(tenantId, userId, async removal =>
            removal.DeleteProfile && !(await hybridCache.TryGetSharedAsync<bool>(GetRequiredCacheKey(removal))).HasValue);
    }

    /// <summary>
    /// Marks a removal the deletion of the account relies on. A mark of its own and not a property of the record: the
    /// process that holds the task writes the record from its own copy. It goes by the run, so the next removal of the
    /// account can be cancelled.
    /// </summary>
    protected override async Task OnTakenOverAsync(RemoveProgressItem task, RemoveProgressItem notQueued)
    {
        if (task.DeleteProfile && !notQueued.DeleteProfile)
        {
            await hybridCache.SetSharedAsync(GetRequiredCacheKey(task), true, _requiredMarkDuration);
        }
    }

    private static string GetRequiredCacheKey(RemoveProgressItem removal)
    {
        return $"{removal.Id}_required_{removal.Generation}";
    }
}
