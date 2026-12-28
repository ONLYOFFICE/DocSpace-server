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

namespace ASC.Data.Backup.Services;

[Singleton]
public class BackupWorker(
    IDistributedTaskQueueFactory queueFactory,
    IServiceProvider serviceProvider,
    TempPath tempPath,
    IDistributedLockProvider distributedLockProvider,
    ILogger<BackupWorker> logger)
{
    public const string LockKey = "lock_backup";

    public string TempFolder { get; } = Path.Combine(tempPath.GetTempPath(), "backup");

    private DistributedTaskQueue<BackupProgressItem> _backupProgressQueue = queueFactory.CreateQueue<BackupProgressItem>();
    private DistributedTaskQueue<RestoreProgressItem> _restoreProgressQueue = queueFactory.CreateQueue<RestoreProgressItem>();
    private DistributedTaskQueue<TransferProgressItem> _transferProgressQueue = queueFactory.CreateQueue<TransferProgressItem>();
    private int _limit;
    private string _upgradesPath;

    public void Start(BackupSettings settings)
    {
        if (!Directory.Exists(TempFolder))
        {
            Directory.CreateDirectory(TempFolder);
        }

        _limit = settings.Limit;
        _upgradesPath = settings.UpgradesPath;
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await StopQueuesAsync(cancellationToken);
        }
        catch (Exception e)
        {
            // Cleanup on stop is best effort: Redis may already be gone or the lock held elsewhere,
            // and a failure here must not turn a normal shutdown into a crash of the host.
            logger.WarningStopQueues(e);
        }
    }

    private async Task StopQueuesAsync(CancellationToken cancellationToken)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(LockKey, cancellationToken: cancellationToken))
        {
            if (_backupProgressQueue != null)
            {
                var tasks = await _backupProgressQueue.GetAllTasks(DistributedTaskQueue<BackupProgressItem>.INSTANCE_ID);

                foreach (var t in tasks)
                {
                    await CancelBackupTaskAsync(t);
                }

                _backupProgressQueue = null;
            }

            if (_restoreProgressQueue != null)
            {
                var tasks = await _restoreProgressQueue.GetAllTasks(DistributedTaskQueue<BackupProgressItem>.INSTANCE_ID);

                foreach (var t in tasks)
                {
                    await _restoreProgressQueue.DequeueTask(t.Id);
                }

                _restoreProgressQueue = null;
            }

            if (_transferProgressQueue != null)
            {
                var tasks = await _transferProgressQueue.GetAllTasks(DistributedTaskQueue<BackupProgressItem>.INSTANCE_ID);

                foreach (var t in tasks)
                {
                    await _transferProgressQueue.DequeueTask(t.Id);
                }

                _transferProgressQueue = null;
            }
        }
    }

    public async Task<BackupProgress> StartBackupAsync(StartBackupRequest request, bool enqueueTask = true, string taskId = null, long billingSessionId = 0, DateTime billingSessionExpire = default)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(LockKey))
        {
            var item = await FindBackupToStartAsync(request.TenantId, request.Dump);

            if (item is { IsCompleted: true })
            {
                await _backupProgressQueue.DequeueTask(item.Id);
                item = null;
            }
            if (item == null || (enqueueTask && item.Id == taskId && item.Status == DistributedTaskStatus.Created))
            {

                item = serviceProvider.GetService<BackupProgressItem>();

                item.Init(request, false, TempFolder, _limit, billingSessionId, billingSessionExpire);

                if (!string.IsNullOrEmpty(taskId))
                {
                    item.Id = taskId;
                }

                if (enqueueTask)
                {
                    await _backupProgressQueue.EnqueueTask(item);

                    if (await _backupProgressQueue.IsCancelRequested(item.Id))
                    {
                        await _backupProgressQueue.DequeueTask(item.Id, cancelRequested: true);
                    }
                }
                else
                {
                    await _backupProgressQueue.PublishTask(item);
                }
            }

            return ToBackupProgress(item);
        }
    }

    public async Task StartScheduledBackupAsync(BackupSchedule schedule, long billingSessionId, DateTime billingSessionExpire)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(LockKey))
        {
            var item = await FindBackupToStartAsync(schedule.TenantId, schedule.Dump);

            if (item is { IsCompleted: true })
            {
                await _backupProgressQueue.DequeueTask(item.Id);
                item = null;
            }
            if (item == null)
            {
                item = serviceProvider.GetService<BackupProgressItem>();

                item.Init(schedule, true, TempFolder, _limit, billingSessionId, billingSessionExpire);

                await _backupProgressQueue.EnqueueTask(item);
            }
        }
    }

    public async Task<bool> CancelBackupAsync(int tenantId)
    {
        var tasks = (await _backupProgressQueue.GetAllTasks()).Where(t => t.TenantId == tenantId && t.BackupProgressItemType == BackupProgressItemType.Backup);
        var dequeued = false;

        foreach (var t in tasks)
        {
            await CancelBackupTaskAsync(t);
            dequeued = true;
        }

        return dequeued;
    }

    /// <summary>
    /// Ends a backup and removes its record. A backup that has not ended is cancelled first, so that its job closes the
    /// payment session and tells the clients even when it has not started. The record goes, because a start that finds
    /// one of a job that has not ended returns that job instead of making a new backup.
    /// </summary>
    private async Task CancelBackupTaskAsync(BackupProgressItem item)
    {
        if (!item.IsCompleted)
        {
            await _backupProgressQueue.CancelTask(item.Id);
        }

        await _backupProgressQueue.DequeueTask(item.Id, cancelRequested: !item.IsCompleted);
    }

    /// <summary>
    /// The backup a start would return instead of making another one, once a worker has queued it, or null. A backup still
    /// in the <see cref="DistributedTaskStatus.Created"/> status is left out: a repeated start publishes its request again,
    /// which is what brings back a backup whose request was lost. The answer rests on the record the processes share: a
    /// copy that missed the end of the backup would keep every start from reaching the worker while the copy lives.
    /// </summary>
    public async Task<BackupProgress> GetRunningBackupAsync(int tenantId, bool dump)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(LockKey))
        {
            var item = await FindBackupToStartAsync(tenantId, dump);

            return item is { IsCompleted: false, Status: DistributedTaskStatus.Running } ? ToBackupProgress(item) : null;
        }
    }

    /// <summary>
    /// The backup a start decides on. A dump of the server and the backup of a portal do not block each other. It is read
    /// from what the processes share: a copy that missed the end or the cancel of the backup would give its id to the next
    /// one, which the kept mark of the cancel then ends, or drop a scheduled run whose payment session is open already.
    /// </summary>
    private async Task<BackupProgressItem> FindBackupToStartAsync(int tenantId, bool dump)
    {
        return ChooseBackup(await _backupProgressQueue.GetSharedTasks(t => dump ? t.Dump : t.TenantId == tenantId && !t.Dump));
    }

    /// <summary>The backup whose progress is shown, from the copies in the memory of this process.</summary>
    private async Task<BackupProgressItem> FindBackupAsync(Func<BackupProgressItem, bool> predicate)
    {
        return ChooseBackup((await _backupProgressQueue.GetAllTasks()).Where(predicate));
    }

    /// <summary>
    /// The backup that has not ended or, without one, the one started last. A cancelled job writes its outcome after
    /// <see cref="CancelBackupAsync"/> has removed its record, so that record can stand next to the one of a newer backup.
    /// </summary>
    private static BackupProgressItem ChooseBackup(IEnumerable<BackupProgressItem> backups)
    {
        return backups
            .OrderBy(t => t.IsCompleted)
            .ThenByDescending(t => t.CreatedOn)
            .FirstOrDefault();
    }

    public async Task<BackupProgress> GetBackupProgressAsync(int tenantId)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(LockKey))
        {
            return ToBackupProgress(await FindBackupAsync(t => !t.Dump && t.TenantId == tenantId && t.BackupProgressItemType == BackupProgressItemType.Backup));
        }
    }

    public async Task<BackupProgress> GetDumpBackupProgressAsync()
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(LockKey))
        {
            return ToBackupProgress(await FindBackupAsync(t => t.Dump && t.BackupProgressItemType == BackupProgressItemType.Backup));
        }
    }

    public async Task<BackupProgress> GetTransferProgressAsync(int tenantId)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(LockKey))
        {
            return ToBackupProgress((await _transferProgressQueue.GetAllTasks()).FirstOrDefault(t => t.TenantId == tenantId));
        }
    }

    public async Task<BackupProgress> GetRestoreProgressAsync(int tenantId)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(LockKey))
        {
            return ToBackupProgress((await _restoreProgressQueue.GetAllTasks()).FirstOrDefault(t => !t.Dump && (t.TenantId == tenantId || t.NewTenantId == tenantId) && t.BackupProgressItemType == BackupProgressItemType.Restore));
        }
    }

    public async Task<BackupProgress> GetAnyRestoreProgressAsync(int tenantId)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(LockKey))
        {
            return ToBackupProgress((await _restoreProgressQueue.GetAllTasks()).FirstOrDefault(t => (t.Dump || t.TenantId == tenantId || t.NewTenantId == tenantId) && t.BackupProgressItemType == BackupProgressItemType.Restore));
        }
    }

    public async Task<BackupProgress> GetDumpRestoreProgressAsync()
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(LockKey))
        {
            return ToBackupProgress((await _restoreProgressQueue.GetAllTasks()).FirstOrDefault(t => t.Dump && t.BackupProgressItemType == BackupProgressItemType.Restore));
        }
    }

    public async Task<BackupProgress> StartRestoreAsync(StartRestoreRequest request, bool enqueueTask = true, string taskId = null)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(LockKey))
        {
            var item = (await _restoreProgressQueue.GetAllTasks()).FirstOrDefault(t => t.TenantId == request.TenantId);
            if (item is { IsCompleted: true })
            {
                await _restoreProgressQueue.DequeueTask(item.Id);
                item = null;
            }

            if (item == null || (enqueueTask && item.Id == taskId && item.Status == DistributedTaskStatus.Created))
            {

                item = serviceProvider.GetService<RestoreProgressItem>();

                item.Init(request, TempFolder, _upgradesPath);

                if (!string.IsNullOrEmpty(taskId))
                {
                    item.Id = taskId;
                }

                if (enqueueTask)
                {
                    await _restoreProgressQueue.EnqueueTask(item);
                }
                else
                {
                    await _restoreProgressQueue.PublishTask(item);
                }
            }
            return ToBackupProgress(item);
        }
    }

    public async Task<BackupProgress> StartTransferAsync(int tenantId, string targetRegion, bool notify)
    {
        await using (await distributedLockProvider.TryAcquireLockAsync(LockKey))
        {
            var item = (await _transferProgressQueue.GetAllTasks()).FirstOrDefault(t => t.TenantId == tenantId);
            if (item is { IsCompleted: true })
            {
                await _transferProgressQueue.DequeueTask(item.Id);
                item = null;
            }

            if (item == null)
            {
                item = serviceProvider.GetService<TransferProgressItem>();
                item.Init(targetRegion, tenantId, TempFolder, _limit, notify);

                await _transferProgressQueue.EnqueueTask(item);
            }

            return ToBackupProgress(item);
        }
    }

    internal static string GetBackupHashSHA(string path)
    {
        using var sha256 = SHA256.Create();
        using var fileStream = File.OpenRead(path);
        fileStream.Position = 0;
        var hash = sha256.ComputeHash(fileStream);
        return BitConverter.ToString(hash).Replace("-", string.Empty);
    }

    internal static async Task<string> GetBackupHashMD5Async(string path, long chunkSize)
    {
        await using var fileStream = File.OpenRead(path);
        var multipartSplitCount = 0;
        var splitCount = fileStream.Length / chunkSize;
        var mod = (int)(fileStream.Length - chunkSize * splitCount);
        IEnumerable<byte> concatHash = [];

        for (var i = 0; i < splitCount; i++)
        {
            var offset = i == 0 ? 0 : chunkSize * i;
            var chunk = await GetChunkAsync(fileStream, offset, (int)chunkSize);
            var hash = MD5.HashData(chunk);
            concatHash = concatHash.Concat(hash);
            multipartSplitCount++;
        }
        if (mod != 0)
        {
            var chunk = await GetChunkAsync(fileStream, chunkSize * splitCount, mod);
            var hash = MD5.HashData(chunk);
            concatHash = concatHash.Concat(hash);
            multipartSplitCount++;
        }
        var multipartHash = BitConverter.ToString(MD5.HashData(concatHash.ToArray())).Replace("-", string.Empty);
        return multipartHash + "-" + multipartSplitCount;
    }

    private static async Task<byte[]> GetChunkAsync(FileStream sourceStream, long offset, int count)
    {
        var buffer = new byte[count];
        sourceStream.Position = offset;
        _ = await sourceStream.ReadAsync(buffer.AsMemory(0, count));
        return buffer;
    }

    private BackupProgress ToBackupProgress(BaseBackupProgressItem progressItem)
    {
        return progressItem?.ToBackupProgress();
    }

    public async Task<bool> IsBackupInstanceTooBusy()
    {
        var instanceTasks = await _backupProgressQueue.GetAllTasks(DistributedTaskQueue<BackupProgressItem>.INSTANCE_ID);

        // finished tasks stay in the queue until their client reads the result or the cleaner
        // drops them, so counting them would report a busy instance while nothing is running
        return _backupProgressQueue.MaxThreadsCount < instanceTasks.Count(t => t.Status <= DistributedTaskStatus.Running);
    }

    public async Task<bool> IsRestoreInstanceTooBusy()
    {
        var instanceTasks = await _restoreProgressQueue.GetAllTasks(DistributedTaskQueue<BackupProgressItem>.INSTANCE_ID);

        return _restoreProgressQueue.MaxThreadsCount < instanceTasks.Count(t => t.Status <= DistributedTaskStatus.Running);
    }
}