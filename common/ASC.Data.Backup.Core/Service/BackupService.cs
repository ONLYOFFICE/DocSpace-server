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

using System.Security;
using System.Text.Json;

using ASC.Common.Web;
using ASC.Core.Common.Settings;
using ASC.Files.Core.Security;

namespace ASC.Data.Backup.Services;

[Scope]
public class BackupService(
        ILogger<BackupService> logger,
        BackupStorageFactory backupStorageFactory,
        BackupWorker backupWorker,
        BackupRepository backupRepository,
        TenantExtra tenantExtra,
        ITariffService tariffService,
        TenantManager tenantManager,
        SettingsManager settingsManager,
        CoreBaseSettings coreBaseSettings,
        AuthContext authContext,
        PermissionContext permissionContext,
        IDaoFactory daoFactory,
        FileSecurity fileSecurity,
        StorageFactory storageFactory,
        MessageService messageService,
        ConsumerFactory consumerFactory)
{
    private const string BackupTempModule = "backup_temp";
    private const string BackupFileName = "backup";
    private const int BackupCustomerSessionDuration = 86400; // 60 * 60 * 24;

    /// <summary>
    /// The refusal of a backup to the server's local disk on a portal that is not a standalone installation.
    /// </summary>
    public const string LocalStorageStandaloneOnly = "backup can not use local storage on a portal that is not a standalone installation";

    /// <summary>
    /// The refusal of a backup to the server's local disk without the path to write it to.
    /// </summary>
    public const string LocalStorageWithoutFilePath = "storageParams must contain filePath";

    public async Task<string> StartBackupAsync(BackupStorageType storageType, Dictionary<string, string> storageParams, string serverBaseUri, bool dump, bool enqueueTask = true, string taskId = null, long billingSessionId = 0, DateTime billingSessionExpire = default, IDictionary<string, string> headers = null)
    {
        await DemandPermissionsBackupAsync();

        if (!coreBaseSettings.Standalone && dump)
        {
            throw new ArgumentException("backup can not start as dump");
        }

        var backupRequest = new StartBackupRequest
        {
            TenantId = tenantManager.GetCurrentTenantId(),
            UserId = authContext.CurrentAccount.ID,
            StorageType = storageType,
            StorageParams = storageParams,
            Dump = dump,
            ServerBaseUri = serverBaseUri,
            Headers = headers
        };

        switch (storageType)
        {
            // A missing key was a KeyNotFoundException and local storage on a portal a plain exception, each a 500. Both
            // are the caller's request: 400, as for a dump on a portal and for the same keys of a schedule below.
            case BackupStorageType.ThridpartyDocuments:
            case BackupStorageType.Documents:
                backupRequest.StorageBasePath = storageParams.GetValueOrDefault("folderId") ?? throw new ArgumentException("storageParams must contain folderId");
                break;
            case BackupStorageType.Local:
                if (!coreBaseSettings.Standalone)
                {
                    throw new ArgumentException(LocalStorageStandaloneOnly);
                }

                backupRequest.StorageBasePath = storageParams.GetValueOrDefault("filePath") ?? throw new ArgumentException(LocalStorageWithoutFilePath);
                break;
        }

        var progress = await backupWorker.StartBackupAsync(backupRequest, enqueueTask, taskId, billingSessionId, billingSessionExpire);
        if (!string.IsNullOrEmpty(progress.Error))
        {
            throw new FaultException();
        }
        return progress.TaskId;
    }

    public async Task CheckAccessToFolderAsync<T>(T folderId)
    {
        var folderDao = daoFactory.GetFolderDao<T>();
        var folder = await folderDao.GetFolderAsync(folderId);

        if (folder == null)
        {
            throw new DirectoryNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (folder.FolderType == FolderType.VirtualRooms || folder.FolderType == FolderType.RoomTemplates || folder.FolderType == FolderType.Archive || !await fileSecurity.CanCreateAsync(folder))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }
    }

    public async Task DeleteBackupAsync(Guid backupId)
    {
        await DemandPermissionsBackupAsync();

        var backupRecord = await backupRepository.GetBackupRecordAsync(backupId) ?? throw new ItemNotFoundException("Backup not found");
        if (backupRecord.TenantId == -1)
        {
            await tenantExtra.DemandAccessSpacePermissionAsync();
        }
        else
        {
            if (backupRecord.TenantId != tenantManager.GetCurrentTenantId())
            {
                return;
            }
        }

        if (!await backupRepository.TryMarkBackupRecordRemovedAsync(backupRecord.Id))
        {
            // Already removed, by an earlier or a concurrent delete: that one deletes the archive.
            return;
        }

        var storage = await backupStorageFactory.GetBackupStorageAsync(backupRecord);
        if (storage == null)
        {
            return;
        }

        await storage.DeleteAsync(backupRecord.StoragePath);
    }

    public async Task DeleteAllBackupsAsync(bool dump)
    {
        await DemandPermissionsBackupAsync();

        var tenantId = dump ? -1 : tenantManager.GetCurrentTenantId();

        foreach (var backupRecord in await backupRepository.GetBackupRecordsByTenantIdAsync(tenantId))
        {
            try
            {
                await backupRepository.DeleteBackupRecordAsync(backupRecord.Id);
                var storage = await backupStorageFactory.GetBackupStorageAsync(backupRecord);
                if (storage == null)
                {
                    continue;
                }

                await storage.DeleteAsync(backupRecord.StoragePath);
            }
            catch (Exception error)
            {
                logger.WarningErrorWhileBackupRecord(error);
            }
        }
    }

    public async Task CheckAccessToFileAsync<T>(T fileId)
    {
        var fileDao = daoFactory.GetFileDao<T>();
        var file = await fileDao.GetFileAsync(fileId);

        if (file == null)
        {
            throw new FileNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        var folderDao = daoFactory.GetFolderDao<T>();
        var folder = await folderDao.GetFolderAsync(file.ParentId);

        if (folder == null)
        {
            throw new DirectoryNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (folder.FolderType == FolderType.VirtualRooms || folder.FolderType == FolderType.RoomTemplates || folder.FolderType == FolderType.Archive || !await fileSecurity.CanCreateAsync(folder))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }
    }

    public async Task<List<BackupRecord>> GetBackupHistoryAsync(bool dump)
    {
        await DemandPermissionsBackupAsync();

        var tenantId = dump ? -1 : tenantManager.GetCurrentTenantId();

        var backupHistory = new List<BackupRecord>();
        foreach (var record in await backupRepository.GetBackupRecordsByTenantIdAsync(tenantId))
        {
            var storage = await backupStorageFactory.GetBackupStorageAsync(record);
            if (storage == null)
            {
                continue;
            }

            if (await storage.IsExistsAsync(record.StoragePath))
            {
                backupHistory.Add(record);
            }
            else
            {
                await backupRepository.DeleteBackupRecordAsync(record.Id);
            }
        }
        return backupHistory;
    }

    public async Task StartTransferAsync(StartTransferRequest request)
    {
        var progress = await backupWorker.StartTransferAsync(request.TenantId, request.TargetRegion, request.NotifyUsers);
        if (!string.IsNullOrEmpty(progress.Error))
        {
            throw new FaultException();
        }
    }

    public async Task<string> StartRestoreAsync(string backupId,
        BackupStorageType storageType,
        Dictionary<string, string> storageParams,
        bool notify,
        string serverBaseUri,
        bool dump,
        bool enqueueTask = true,
        string taskId = null)
    {
        await DemandPermissionsRestoreAsync();
        var tenantId = tenantManager.GetCurrentTenantId();
        var request = new StartRestoreRequest
        {
            TenantId = tenantId,
            NotifyAfterCompletion = notify,
            StorageParams = storageParams,
            ServerBaseUri = serverBaseUri,
            Dump = dump
        };

        if (Guid.TryParse(backupId, out var guidBackupId))
        {
            request.BackupId = guidBackupId;
        }
        else
        {
            request.StorageType = storageType;
            request.FilePathOrId = storageParams.GetValueOrDefault("filePath")
                ?? throw new ArgumentException("backupId must be the ID of a backup, or storageParams must contain filePath");

            if (request.StorageType == BackupStorageType.Local && enqueueTask)
            {
                var path = await GetTmpFilePathAsync(tenantId);
                path = File.Exists(path + ".tar.gz") ? path + ".tar.gz" : path + ".tar";
                request.FilePathOrId = path;
            }
        }

        if (request.StorageType == BackupStorageType.Local && (string.IsNullOrEmpty(request.FilePathOrId) || !File.Exists(request.FilePathOrId)) && enqueueTask)
        {
            throw new FileNotFoundException();
        }

        if (!request.BackupId.Equals(Guid.Empty))
        {
            var backupRecord = await backupRepository.GetBackupRecordAsync(request.BackupId);
            if (backupRecord == null)
            {
                throw new FileNotFoundException();
            }

            request.FilePathOrId = backupRecord.StoragePath;
            request.StorageType = backupRecord.StorageType;
            request.StorageParams = JsonSerializer.Deserialize<Dictionary<string, string>>(backupRecord.StorageParams);
        }

        var progress = await backupWorker.StartRestoreAsync(request, enqueueTask, taskId);
        if (!string.IsNullOrEmpty(progress.Error))
        {
            throw new FaultException();
        }
        return progress.TaskId;
    }

    public async Task<BackupProgress> GetBackupProgressAsync(bool dump)
    {
        await DemandPermissionsBackupAsync();

        if (dump)
        {
            return await GetDumpBackupProgress();
        }

        return await GetBackupProgressAsync(tenantManager.GetCurrentTenantId());
    }

    public async Task<BackupProgress> GetBackupProgressAsync(int tenantId)
    {
        await DemandPermissionsBackupAsync();

        return await backupWorker.GetBackupProgressAsync(tenantId);
    }

    /// <inheritdoc cref="BackupWorker.GetRunningBackupAsync"/>
    public async Task<BackupProgress> GetRunningBackupAsync(int tenantId, bool dump)
    {
        return await backupWorker.GetRunningBackupAsync(tenantId, dump);
    }

    public async Task<bool> CancelBackupAsync(int tenantId)
    {
        await DemandPermissionsBackupAsync();

        return await backupWorker.CancelBackupAsync(tenantId);
    }

    public async Task<BackupProgress> GetDumpBackupProgress()
    {
        return await backupWorker.GetDumpBackupProgressAsync();
    }

    public async Task<BackupProgress> GetTransferProgress(int tenantId)
    {
        return await backupWorker.GetTransferProgressAsync(tenantId);
    }

    public async Task<BackupProgress> GetRestoreProgressAsync(bool? dump)
    {
        if (!coreBaseSettings.Standalone)
        {
            dump = false;
        }

        if (dump.HasValue)
        {
            if (dump.Value)
            {
                return await backupWorker.GetDumpRestoreProgressAsync();
            }

            return await backupWorker.GetRestoreProgressAsync(tenantManager.GetCurrentTenantId());
        }

        return await backupWorker.GetAnyRestoreProgressAsync(tenantManager.GetCurrentTenantId());
    }

    public string GetTmpFolder()
    {
        return backupWorker.TempFolder;
    }

    public async Task CreateScheduleAsync(BackupStorageType storageType, Dictionary<string, string> storageParams, int backupsStored, CronParams cronParams, bool dump)
    {
        await DemandPermissionsBackupAsync();
        await DemandPermissionsAutoBackupAsync();

        if (!coreBaseSettings.Standalone && dump)
        {
            throw new ArgumentException("backup can not start as dump");
        }

        ValidateCronSettings(cronParams);
        ValidateScheduleStorage(storageType, storageParams);

        var scheduleRequest = new CreateScheduleRequest
        {
            TenantId = dump ? -1 : tenantManager.GetCurrentTenantId(),
            Cron = cronParams.ToString(),
            NumberOfBackupsStored = backupsStored,
            StorageType = storageType,
            StorageParams = storageParams,
            Dump = dump
        };

        if (dump)
        {
            scheduleRequest.StorageParams.Add("tenantId", tenantManager.GetCurrentTenantId().ToString());
        }

        switch (storageType)
        {
            case BackupStorageType.ThridpartyDocuments:
            case BackupStorageType.Documents:
                scheduleRequest.StorageBasePath = storageParams.GetValueOrDefault("folderId") ?? throw new ArgumentException("storageParams must contain folderId");
                break;
            case BackupStorageType.Local:
                // A plain exception, a 500, before; refused as the caller's request (400), as a dump on a portal is.
                if (!coreBaseSettings.Standalone)
                {
                    throw new ArgumentException(LocalStorageStandaloneOnly);
                }

                scheduleRequest.StorageBasePath = storageParams.GetValueOrDefault("filePath") ?? throw new ArgumentException(LocalStorageWithoutFilePath);
                break;
        }

        await backupRepository.SaveBackupScheduleAsync(
            new BackupSchedule
            {
                TenantId = scheduleRequest.TenantId,
                Cron = scheduleRequest.Cron,
                BackupsStored = scheduleRequest.NumberOfBackupsStored,
                StorageType = scheduleRequest.StorageType,
                StorageBasePath = scheduleRequest.StorageBasePath,
                StorageParams = JsonSerializer.Serialize(scheduleRequest.StorageParams),
                Dump = scheduleRequest.Dump
            });
    }

    public async Task DeleteScheduleAsync(int tenantId, bool demandPermissions = true)
    {
        if (demandPermissions)
        {
            await DemandPermissionsBackupAsync();
        }

        await backupRepository.DeleteBackupScheduleAsync(tenantId);
    }

    public async Task<string> GetTmpFilePathAsync(int tenantId)
    {
        var discStore = await storageFactory.GetStorageAsync(tenantManager.GetCurrentTenantId(), BackupTempModule, (IQuotaController)null) as DiscDataStore;
        var folder = discStore.GetPhysicalPath("", "");

        if (!Directory.Exists(folder))
        {
            Directory.CreateDirectory(folder);
        }

        return Path.Combine(folder, $"{tenantId}-{BackupFileName}");
    }

    public async Task<ScheduleResponse> GetScheduleAsync(bool? dump)
    {
        await DemandPermissionsBackupAsync();

        return dump.HasValue && dump.Value
            ? await InnerGetScheduleAsync(-1, dump)
            : await InnerGetScheduleAsync(tenantManager.GetCurrentTenantId(), dump);
    }

    /// <summary>
    /// Opens the paid session of one backup. <paramref name="customerParticipantName"/> is the user the backup is
    /// charged to when the session completes, null for a scheduled backup. It is sent with the opening request, so
    /// that the accounting service can refuse the session by that user's spending limits.
    /// </summary>
    public async Task<Session> OpenCustomerSessionForBackupAsync(int tenantId, string customerParticipantName)
    {
        if (!tariffService.IsConfigured())
        {
            return null;
        }

        var customerInfo = await tariffService.GetCustomerInfoAsync(tenantId);
        if (customerInfo == null)
        {
            return null;
        }

        var serviceName = await GetBackupServiceName();
        var externalRef = Guid.NewGuid().ToString();

        var result = await tariffService.OpenCustomerSessionAsync(tenantId, serviceName, externalRef, 1, BackupCustomerSessionDuration, customerParticipantName);

        return result;
    }

    public async Task<bool> CloseCustomerSessionForBackupAsync(int tenantId, long sessionId)
    {
        if (sessionId <= 0 || !tariffService.IsConfigured())
        {
            return false;
        }

        var customerInfo = await tariffService.GetCustomerInfoAsync(tenantId);
        if (customerInfo == null)
        {
            return false;
        }

        var result = await tariffService.CloseCustomerSessionAsync(tenantId, sessionId);

        return result;
    }

    public async Task<Session> ExtendCustomerSessionForBackupAsync(int tenantId, long sessionId)
    {
        if (sessionId <= 0 || !tariffService.IsConfigured())
        {
            return null;
        }

        var customerInfo = await tariffService.GetCustomerInfoAsync(tenantId);
        if (customerInfo == null)
        {
            return null;
        }

        var result = await tariffService.ExtendCustomerSessionAsync(tenantId, sessionId, BackupCustomerSessionDuration);

        return result;
    }

    public async Task<bool> CompleteCustomerSessionForBackupAsync(int tenantId, long sessionId, string customerParticipantName, Dictionary<string, string> metadata = null)
    {
        if (sessionId <= 0 || !tariffService.IsConfigured())
        {
            return false;
        }

        var customerInfo = await tariffService.GetCustomerInfoAsync(tenantId);
        if (customerInfo == null)
        {
            return false;
        }

        var serviceName = await GetBackupServiceName();

        var result = await tariffService.CompleteCustomerSessionAsync(tenantId, serviceName, sessionId, 1, customerParticipantName, metadata);

        return result;
    }

    public async Task<int> GetBackupsCountAsync(int tenantId, bool paid, DateTime from, DateTime to)
    {
        await DemandPermissionsBackupAsync();

        return await backupRepository.GetBackupsCountAsync(tenantId, paid, from, to);
    }

    public async Task<(int Free, int Paid)> GetBackupsCountAsync(int tenantId, DateTime from, DateTime to)
    {
        await DemandPermissionsBackupAsync();

        return await backupRepository.GetBackupsCountAsync(tenantId, from, to);
    }

    public async Task<bool> IsBackupServiceEnabledAsync(int tenantId)
    {
        var settings = await settingsManager.LoadAsync<TenantWalletServiceSettings>(tenantId);
        return settings.EnabledServices != null && settings.EnabledServices.Contains(TenantWalletService.Backup);
    }

    public async Task EnsureBackupServiceEnabledAsync(int tenantId)
    {
        const TenantWalletService service = TenantWalletService.Backup;
        var settings = await settingsManager.LoadAsync<TenantWalletServiceSettings>(tenantId);
        var enabledServices = settings.EnabledServices ?? [];

        if (enabledServices.Contains(service))
        {
            return;
        }

        enabledServices.Add(service);
        settings.EnabledServices = enabledServices;
        await settingsManager.SaveAsync(settings);

        messageService.Send(MessageAction.CustomerWalletServicesSettingsUpdated, service.ToStringFast());
    }

    private async Task<ScheduleResponse> InnerGetScheduleAsync(int tenantId, bool? dump)
    {
        var schedule = await backupRepository.GetBackupScheduleAsync(tenantId, dump);
        if (schedule != null)
        {
            var tmp = new ScheduleResponse
            {
                StorageType = schedule.StorageType,
                StorageBasePath = schedule.StorageBasePath,
                NumberOfBackupsStored = schedule.BackupsStored,
                Cron = schedule.Cron,
                LastBackupTime = schedule.LastBackupTime,
                StorageParams = JsonSerializer.Deserialize<Dictionary<string, string>>(schedule.StorageParams),
                Dump = schedule.Dump
            };

            return tmp;
        }

        return null;
    }

    /// <summary>
    /// Refuses a storage no scheduled backup could ever be written to, so that a broken request cannot
    /// replace a working schedule: a storage type the backup storages do not handle, or a third-party
    /// consumer without a known <c>module</c>.
    /// </summary>
    private void ValidateScheduleStorage(BackupStorageType storageType, Dictionary<string, string> storageParams)
    {
        if (storageType is not (BackupStorageType.Documents or BackupStorageType.ThridpartyDocuments or BackupStorageType.DataStore
            or BackupStorageType.Local or BackupStorageType.ThirdPartyConsumer))
        {
            throw new ArgumentException("storageType must be Documents, ThridpartyDocuments, DataStore, Local or ThirdPartyConsumer");
        }

        if (storageType == BackupStorageType.ThirdPartyConsumer)
        {
            var module = storageParams.GetValueOrDefault("module");

            if (string.IsNullOrEmpty(module) || string.IsNullOrEmpty(consumerFactory.GetByKey<DataStoreConsumer>(module).Name))
            {
                throw new ArgumentException("storageParams must contain the module of a known storage");
            }
        }
    }

    private static void ValidateCronSettings(CronParams cronParams)
    {
        if (!Enum.IsDefined(cronParams.Period))
        {
            throw new ArgumentException("period must be EveryDay, EveryWeek or EveryMonth");
        }

        if (cronParams.Hour is < 0 or > 23)
        {
            throw new ArgumentException("hour must be 0 - 23");
        }

        switch (cronParams.Period)
        {
            case BackupPeriod.EveryWeek when cronParams.Day is < 1 or > 7:
                throw new ArgumentException("day must be 1 - 7 for a weekly schedule");
            case BackupPeriod.EveryMonth when cronParams.Day is < 1 or > 31:
                throw new ArgumentException("day must be 1 - 31 for a monthly schedule");
        }

        new CronExpression(cronParams.ToString());
    }

    public async Task DemandPermissionsBackupAsync()
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        if (!coreBaseSettings.Standalone && !SetupInfo.IsVisibleSettings(nameof(ManagementType.Backup)))
        {
            throw new SecurityException(Resource.ErrorAccessDenied);
        }
    }

    private async Task DemandPermissionsAutoBackupAsync()
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        if (!SetupInfo.IsVisibleSettings("AutoBackup"))
        {
            throw new SecurityException(Resource.ErrorAccessDenied);
        }

        if (coreBaseSettings.Standalone)
        {
            return;
        }

        var tenantId = tenantManager.GetCurrentTenantId();
        var quota = await tenantManager.GetTenantQuotaAsync(tenantId);

        if (quota.CountFreeBackup == 0 && !await IsBackupServiceEnabledAsync(tenantId))
        {
            throw new BillingException(Resource.ErrorNotAllowedOption);
        }
    }

    public async Task DemandPermissionsRestoreAsync()
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        if (!SetupInfo.IsVisibleSettings("Restore"))
        {
            throw new SecurityException(Resource.ErrorAccessDenied);
        }

        var quota = await tenantManager.GetTenantQuotaAsync(tenantManager.GetCurrentTenantId());
        if (!coreBaseSettings.Standalone && !quota.Restore)
        {
            throw new BillingException(Resource.ErrorNotAllowedOption);
        }
    }

    private async Task<string> GetBackupServiceName()
    {
        var quotaList = await tenantManager.GetTenantQuotasAsync(all: false, wallet: true);

        var backupQuota = quotaList.FirstOrDefault(x => x.TenantId == (int)TenantWalletService.Backup);

        return backupQuota == null ? throw new ItemNotFoundException("Backup quota not found") : backupQuota.GetPaymentId();
    }
}

/// <summary>
/// The time a scheduled backup runs at.
/// </summary>
public class CronParams
{
    /// <summary>
    /// How often the backup runs: 0 for every day, 1 for every week and 2 for every month.
    /// </summary>
    /// <example>0</example>
    public BackupPeriod Period { get; init; }

    /// <summary>
    /// The hour of the day the backup starts at, from 0 to 23.
    /// </summary>
    /// <example>2</example>
    public int Hour { get; init; }

    /// <summary>
    /// The day the backup runs on: the day of the week from 1 to 7, Sunday being 1, for a weekly schedule,
    /// and the day of the month from 1 to 31 for a monthly one. It is 0 for a daily schedule.
    /// </summary>
    /// <example>1</example>
    public int Day { get; init; }

    public CronParams() { }

    public CronParams(string cronString)
    {
        var tokens = cronString.Split(' ');
        Hour = Convert.ToInt32(tokens[2]);
        if (tokens[3] != "?")
        {
            Period = BackupPeriod.EveryMonth;
            Day = Convert.ToInt32(tokens[3]);
        }
        else if (tokens[5] != "*")
        {
            Period = BackupPeriod.EveryWeek;
            Day = Convert.ToInt32(tokens[5]);
        }
        else
        {
            Period = BackupPeriod.EveryDay;
        }
    }

    public override string ToString()
    {
        return Period switch
        {
            BackupPeriod.EveryDay => string.Format("0 0 {0} ? * *", Hour),
            BackupPeriod.EveryMonth => string.Format("0 0 {0} {1} * ?", Hour, Day),
            BackupPeriod.EveryWeek => string.Format("0 0 {0} ? * {1}", Hour, Day),
            _ => base.ToString()
        };
    }
}

/// <summary>
/// How often a scheduled backup runs. `EveryWeek` and `EveryMonth` also need the day to be given, while
/// `EveryDay` does not.
/// </summary>
public enum BackupPeriod
{
    [Description("Every day")]
    EveryDay = 0,

    [Description("Every week")]
    EveryWeek = 1,

    [Description("Every month")]
    EveryMonth = 2
}
