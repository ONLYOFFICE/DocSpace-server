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

namespace ASC.ActiveDirectory.Base;

/// <summary>
/// Keeps the scheduled LDAP synchronizations of this process equal to the stored ones.
/// </summary>
/// <remarks>
/// Every replica reads the stored schedules when it starts and then once per <see cref="ReconcilePeriod"/>, because the
/// request that changes a schedule and the scheduler that runs it (<c>NotifySchedulerService</c>, active in one replica)
/// can be in different processes. Until its next pass a replica keeps the schedule it knew before.
/// </remarks>
[Singleton]
public class LdapNotifyService(IServiceScopeFactory serviceScopeFactory,
        WorkContext workContext,
        NotifyConfiguration notifyConfiguration,
        LdapSaveSyncOperation ldapSaveSyncOperation,
        ILogger<LdapNotifyService> logger)
    : BackgroundService
{
    internal static readonly TimeSpan ReconcilePeriod = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<int, RegisteredSync> _registered = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        notifyConfiguration.Configure();

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                ApplySchedules(await LoadSchedulesAsync(stoppingToken));
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                logger.ErrorLoadSchedules(e);
            }

            await Task.Delay(ReconcilePeriod, stoppingToken);
        }
    }

    private async Task<List<LdapSyncSchedule>> LoadSchedulesAsync(CancellationToken cancellationToken)
    {
        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var tenantManager = scope.ServiceProvider.GetRequiredService<TenantManager>();
        var settingsManager = scope.ServiceProvider.GetRequiredService<SettingsManager>();

        List<int> tenantIds;
        await using (var dbContext = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<WebstudioDbContext>>().CreateDbContextAsync(cancellationToken))
        {
            tenantIds = await dbContext.ActiveTenantsWithSettingsAsync(LdapCronSettings.ID).ToListAsync(cancellationToken);
        }

        var schedules = new List<LdapSyncSchedule>();

        if (tenantIds.Count == 0)
        {
            return schedules;
        }

        foreach (var tenant in await tenantManager.GetTenantsAsync(tenantIds))
        {
            var cron = (await settingsManager.LoadAsync<LdapCronSettings>(tenant.Id)).Cron;
            if (string.IsNullOrEmpty(cron) || !(await settingsManager.LoadAsync<LdapSettings>(tenant.Id)).EnableLdapAuthentication)
            {
                continue;
            }

            schedules.Add(new LdapSyncSchedule(tenant, cron));
        }

        return schedules;
    }

    /// <summary>
    /// Registers the new schedules, replaces the changed ones and drops those that are not in <paramref name="schedules"/>.
    /// An unchanged one is left alone: registering it again would move its next run.
    /// </summary>
    internal void ApplySchedules(IReadOnlyCollection<LdapSyncSchedule> schedules)
    {
        var stored = schedules.Select(s => s.Tenant.Id).ToHashSet();

        foreach (var tenantId in _registered.Keys.Where(id => !stored.Contains(id)))
        {
            UnregisterAutoSync(tenantId);
        }

        foreach (var (tenant, cron) in schedules)
        {
            if (_registered.TryGetValue(tenant.Id, out var current) && current.Cron == cron)
            {
                continue;
            }

            UnregisterAutoSync(tenant.Id);
            RegisterAutoSync(tenant, cron);
        }
    }

    private void RegisterAutoSync(Tenant tenant, string cron)
    {
        Func<DateTime, Task> method = _ => AutoSyncAsync(tenant);

        try
        {
            workContext.RegisterSendMethod(method, cron);
        }
        catch (Exception e)
        {
            // The expression is kept as known, so that it is reported once and not on every pass.
            logger.ErrorRegisterSchedule(tenant.Id, cron, e);
        }

        _registered[tenant.Id] = new RegisteredSync(cron, method);
    }

    private void UnregisterAutoSync(int tenantId)
    {
        if (_registered.TryRemove(tenantId, out var sync))
        {
            workContext.UnregisterSendMethod(sync.Method);
        }
    }

    private async Task AutoSyncAsync(Tenant tenant)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var settingsManager = scope.ServiceProvider.GetRequiredService<SettingsManager>();
        var ldapSettings = await settingsManager.LoadAsync<LdapSettings>(tenant.Id);

        if (!ldapSettings.EnableLdapAuthentication)
        {
            var cronSettings = await settingsManager.LoadAsync<LdapCronSettings>(tenant.Id);
            cronSettings.Cron = "";
            await settingsManager.SaveAsync(cronSettings, tenant.Id);
            UnregisterAutoSync(tenant.Id);
            return;
        }

        await ldapSaveSyncOperation.RunJobAsync(ldapSettings, tenant, LdapOperationType.Sync);
    }

    private sealed record RegisteredSync(string Cron, Func<DateTime, Task> Method);
}

internal sealed record LdapSyncSchedule(Tenant Tenant, string Cron);
