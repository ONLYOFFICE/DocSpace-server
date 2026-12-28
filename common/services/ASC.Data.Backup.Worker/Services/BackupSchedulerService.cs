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

using System.Text.Json;

using ASC.Common.Threading.DistributedLock.Abstractions;
using ASC.Core.Common;
using ASC.Core.Configuration;
using ASC.Core.Tenants;
using ASC.Data.Backup.Core.Quota;
using ASC.Web.Core.PublicResources;

using Polly;
using Polly.Registry;

namespace ASC.Data.Backup.Services;

[Singleton]
public sealed class BackupSchedulerService(
    ILogger<BackupSchedulerService> logger,
    IServiceScopeFactory scopeFactory,
    BackupConfigurationService backupConfigurationService,
    IEventBus eventBus)
     : ActivePassiveBackgroundService<BackupSchedulerService>(logger, scopeFactory)
{
    private readonly IServiceScopeFactory _scopeFactory = scopeFactory;
    private readonly IEventBus _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));

    protected override TimeSpan ExecuteTaskPeriod { get; set; } = backupConfigurationService.Settings.Scheduler.Period;

    public static string ResiliencePipelineName => "BackupSchedulerServiceResiliencePipeline";

    protected override async Task ExecuteTaskAsync(CancellationToken stoppingToken)
    {
        using var serviceScope = _scopeFactory.CreateScope();

        var tariffService = serviceScope.ServiceProvider.GetRequiredService<ITariffService>();
        var backupRepository = serviceScope.ServiceProvider.GetRequiredService<BackupRepository>();
        var backupService = serviceScope.ServiceProvider.GetRequiredService<BackupService>();
        var backupSchedule = serviceScope.ServiceProvider.GetRequiredService<Schedule>();
        var tenantManager = serviceScope.ServiceProvider.GetRequiredService<TenantManager>();
        var notifyHelper = serviceScope.ServiceProvider.GetRequiredService<NotifyHelper>();
        var distributedLockProvider = serviceScope.ServiceProvider.GetRequiredService<IDistributedLockProvider>();
        var freeBackupsChecker = serviceScope.ServiceProvider.GetRequiredService<CountFreeBackupChecker>();
        var resiliencePipelineProvider = serviceScope.ServiceProvider.GetRequiredService<ResiliencePipelineProvider<string>>();

        logger.DebugStartedToSchedule();

        var backupsToSchedule = await (await backupRepository.GetBackupSchedulesAsync())
            .ToAsyncEnumerable()
            .Where(async (schedule, _) => await backupSchedule.IsToBeProcessedAsync(schedule))
            .ToListAsync(cancellationToken: stoppingToken);

        logger.DebugBackupsSchedule(backupsToSchedule.Count);

        IDistributedLockHandle lockHandle = null;

        foreach (var schedule in backupsToSchedule)
        {
            if (stoppingToken.IsCancellationRequested)
            {
                return;
            }

            // Records the run of the schedule, started or skipped: its next run is counted from this moment.
            async Task StampRunAsync()
            {
                schedule.LastBackupTime = DateTime.UtcNow;

                await backupRepository.SaveBackupScheduleAsync(schedule);
            }

            try
            {
                tenantManager.SetCurrentTenant(new Tenant(schedule.TenantId, string.Empty));

                var tariff = await tariffService.GetTariffAsync(schedule.TenantId);

                if (!tariff.IsRestricted)
                {
                    lockHandle = await distributedLockProvider.TryAcquireFairLockAsync(LockKeyHelper.GetFreeBackupsCountCheckKey(schedule.TenantId), cancellationToken: stoppingToken);

                    if (await backupService.GetRunningBackupAsync(schedule.TenantId, schedule.Dump) != null)
                    {
                        logger.DebugBackupIsRunning(schedule.TenantId);

                        await StampRunAsync();

                        continue;
                    }

                    var pipeline = resiliencePipelineProvider.GetPipeline<Session>(ResiliencePipelineName);

                    var billingSession = await pipeline.ExecuteAsync(async _ =>
                    {
                        try
                        {
                            await freeBackupsChecker.CheckAppend();
                            return new Session();
                        }
                        catch (TenantQuotaException)
                        {
                            var backupServiceEnabled = await backupService.IsBackupServiceEnabledAsync(schedule.TenantId);
                            if (!backupServiceEnabled)
                            {
                                throw;
                            }

                            var customerSession = await backupService.OpenCustomerSessionForBackupAsync(schedule.TenantId, null);
                            if (customerSession == null)
                            {
                                throw new BillingException(Resource.ErrorNotAllowedOption);
                            }

                            return customerSession;
                        }
                    }, stoppingToken);

                    await StampRunAsync();

                    logger.DebugStartScheduledBackup(schedule.TenantId, schedule.StorageType, schedule.StorageBasePath);
                    var param = JsonSerializer.Deserialize<Dictionary<string, string>>(schedule.StorageParams);
                    await _eventBus.PublishAsync(new BackupRequestIntegrationEvent(
                                                tenantId: schedule.Dump ? int.Parse(param["tenantId"]) : schedule.TenantId,
                                                storageBasePath: schedule.StorageBasePath,
                                                storageParams: param,
                                                storageType: schedule.StorageType,
                                                createBy: Constants.CoreSystem.ID,
                                                isScheduled: true,
                                                dump: schedule.Dump,
                                                backupsStored: schedule.BackupsStored,
                                                billingSessionId: billingSession?.SessionId ?? 0,
                                                billingSessionExpire: billingSession?.Expire ?? default
                                        ));
                }
                else
                {
                    logger.DebugNotPaid(schedule.TenantId);
                }
            }
            catch (Exception ex) when (BackupSchedulerRetry.OutcomeOf(ex) == ScheduledBackupFailure.Remove)
            {
                logger.DebugHaveNotAccess(schedule.TenantId, ex.Message);

                await backupRepository.DeleteBackupScheduleAsync(schedule.TenantId);

                await notifyHelper.SendAboutScheduledBackupFailedAsync(schedule.TenantId, ex.Message);
            }
            catch (Exception ex) when (BackupSchedulerRetry.OutcomeOf(ex) == ScheduledBackupFailure.Skip)
            {
                // The accounting service does not sell the backup service, or answered 400 to the request of a paid
                // session. The schedule is kept and this run is skipped: the next one is tried at its own time.
                logger.WarningBackupRunSkipped(schedule.TenantId, ex);

                try
                {
                    await StampRunAsync();
                }
                catch (Exception error)
                {
                    // A schedule that cannot be saved does not end the pass for the portals after it.
                    logger.ErrorBackups(error);
                }
            }
            catch (Exception error)
            {
                logger.ErrorBackups(error);
            }
            finally
            {
                if (lockHandle != null)
                {
                    await lockHandle.ReleaseAsync();
                    lockHandle = null;
                }
            }
        }
    }
}

public static class BackupSchedulerServiceExtension
{
    public static void AddBackupSchedulerServiceResiliencePipeline(this IServiceCollection services)
    {
        services.AddResiliencePipeline<string, Session>(BackupSchedulerService.ResiliencePipelineName, pipelineBuilder =>
        {
            pipelineBuilder.AddRetry(BackupSchedulerRetry.CreateOptions());
        });
    }
}
