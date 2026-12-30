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
    private HashSet<int> _reported = [];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        notifyConfiguration.Configure();

        while (!stoppingToken.IsCancellationRequested)
        {
            await ReconcileAsync(stoppingToken);

            await Task.Delay(ReconcilePeriod, stoppingToken);
        }
    }

    /// <summary>One pass. A failure to read the schedules keeps the known ones until the next pass.</summary>
    internal async Task ReconcileAsync(CancellationToken cancellationToken)
    {
        try
        {
            var stored = await LoadSchedulesAsync(cancellationToken);

            ReportUnreadable(stored.Unreadable);
            ApplySchedules(stored.Schedules, stored.Unreadable.Keys);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            logger.ErrorLoadSchedules(e);
        }
    }

    private async Task<StoredSchedules> LoadSchedulesAsync(CancellationToken cancellationToken)
    {
        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var tenantManager = scope.ServiceProvider.GetRequiredService<TenantManager>();
        var settingsManager = scope.ServiceProvider.GetRequiredService<SettingsManager>();

        var unreadable = new Dictionary<int, Exception>();

        var crons = (await settingsManager.LoadOfAllTenantsAsync<LdapCronSettings>((tenantId, e) => unreadable[tenantId] = e))
            .Where(s => !string.IsNullOrEmpty(s.Value.Cron))
            .ToDictionary(s => s.Key, s => s.Value.Cron);

        if (crons.Count == 0 && unreadable.Count == 0)
        {
            return new StoredSchedules([], []);
        }

        cancellationToken.ThrowIfCancellationRequested();

        var settings = await settingsManager.LoadOfAllTenantsAsync<LdapSettings>((tenantId, e) =>
        {
            if (crons.ContainsKey(tenantId))
            {
                unreadable[tenantId] = e;
            }
        });

        // Only the active portals are found by their ids
        var tenants = (await tenantManager.GetTenantsAsync([.. crons.Keys.Union(unreadable.Keys)])).ToList();

        return new StoredSchedules(
            [.. tenants.Where(t => crons.ContainsKey(t.Id) && settings.TryGetValue(t.Id, out var ldap) && ldap.EnableLdapAuthentication).Select(t => new LdapSyncSchedule(t, crons[t.Id]))],
            tenants.Where(t => unreadable.ContainsKey(t.Id)).ToDictionary(t => t.Id, t => unreadable[t.Id]));
    }

    // Each portal is reported once, until its settings can be read again.
    private void ReportUnreadable(Dictionary<int, Exception> unreadable)
    {
        foreach (var (tenantId, exception) in unreadable.Where(u => !_reported.Contains(u.Key)))
        {
            logger.ErrorReadSchedule(tenantId, exception);
        }

        _reported = [.. unreadable.Keys];
    }

    /// <summary>
    /// Registers the new schedules, replaces the changed ones and drops those that are not in <paramref name="schedules"/>.
    /// An unchanged one is left alone: registering it again would move its next run. So is the known one of a portal in
    /// <paramref name="unreadable"/>.
    /// </summary>
    internal void ApplySchedules(IReadOnlyCollection<LdapSyncSchedule> schedules, IEnumerable<int> unreadable = null)
    {
        var kept = schedules.Select(s => s.Tenant.Id).Concat(unreadable ?? []).ToHashSet();

        foreach (var tenantId in _registered.Keys.Where(id => !kept.Contains(id)))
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

    private sealed record StoredSchedules(List<LdapSyncSchedule> Schedules, Dictionary<int, Exception> Unreadable);
}

internal sealed record LdapSyncSchedule(Tenant Tenant, string Cron);
