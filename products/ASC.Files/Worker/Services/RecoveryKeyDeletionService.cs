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

namespace ASC.Files.Worker.Services;

/// <summary>
/// Deletes the disabled recovery keys whose date has come and tells the portal owner a day before
/// (<see cref="RecoveryKeyManager.RunDeletionPassAsync"/>). Takes the users who are no recovery administrators now out of
/// the stored lists (<see cref="RecoveryKeyManager.RunAdminsPassAsync"/>). An error of one portal, a record that
/// cannot be read included, does not stop the others and is logged once an hour for the portal; the next pass tries again. Does nothing on an
/// installation that is not self-hosted, and leaves a portal that is not active until it is.
/// </summary>
[Singleton]
public class RecoveryKeyDeletionService(IServiceScopeFactory scopeFactory, ILogger<RecoveryKeyDeletionService> logger, IConfiguration configuration, IFusionCacheProvider cacheProvider)
    : ActivePassiveBackgroundService<RecoveryKeyDeletionService>(logger, scopeFactory)
{
    private readonly IServiceScopeFactory _scopeFactory = scopeFactory;
    private readonly IFusionCache _cache = cacheProvider.GetMemoryCache();

    // d.hh:mm:ss, from 5 seconds to 1 hour; one minute is "0.00:01:00"
    protected override TimeSpan ExecuteTaskPeriod { get; set; } =
        configuration.ReadInterval("files:recoveryKey:deletionPeriod", TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(5), TimeSpan.FromHours(1), logger);

    protected override async Task ExecuteTaskAsync(CancellationToken stoppingToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        if (!scope.ServiceProvider.GetRequiredService<CoreBaseSettings>().Standalone)
        {
            return;
        }

        var now = DateTime.UtcNow;
        var settingsManager = scope.ServiceProvider.GetRequiredService<SettingsManager>();

        var keys = await settingsManager.LoadOfAllTenantsAsync<RecoveryKeySettings>(LogFailure);
        await RunForEachAsync(keys.Where(k => k.Value.IsDeletionDue(now) || k.Value.IsDeletionNoticeDue(now)).Select(k => k.Key),
            manager => manager.RunDeletionPassAsync(), stoppingToken);

        var admins = await settingsManager.LoadOfAllTenantsAsync<RecoveryKeyAdminsSettings>(LogFailure);
        await RunForEachAsync(admins.Where(a => a.Value.UserIds is { Count: > 0 }).Select(a => a.Key),
            manager => manager.RunAdminsPassAsync(), stoppingToken);
    }

    private async Task RunForEachAsync(IEnumerable<int> tenantIds, Func<RecoveryKeyManager, Task> pass, CancellationToken stoppingToken)
    {
        foreach (var tenantId in tenantIds)
        {
            stoppingToken.ThrowIfCancellationRequested();

            try
            {
                await RunAsync(tenantId, pass);
            }
            catch (Exception exception)
            {
                LogFailure(tenantId, exception);
            }
        }
    }

    private void LogFailure(int tenantId, Exception exception)
    {
        // The mark lives in this process: each process logs the failure once an hour.
        var markKey = GetFailureCacheKey(tenantId);
        if (!_cache.TryGet<bool>(markKey).HasValue)
        {
            logger.ErrorRecoveryKeyDeletion(tenantId, exception);
            _cache.Set(markKey, true, TimeSpan.FromHours(1));
        }
    }

    private static string GetFailureCacheKey(int tenantId) => $"recovery_key_deletion_failure_{tenantId}";

    private async Task RunAsync(int tenantId, Func<RecoveryKeyManager, Task> pass)
    {
        CustomSynchronizationContext.CreateContext();
        await using var scope = _scopeFactory.CreateAsyncScope();

        var tenant = await scope.ServiceProvider.GetRequiredService<TenantManager>().SetCurrentTenantAsync(tenantId);
        if (tenant is not { Status: TenantStatus.Active })
        {
            return;
        }

        await scope.ServiceProvider.GetRequiredService<SecurityContext>().AuthenticateMeWithoutCookieAsync(ASC.Core.Configuration.Constants.CoreSystem);
        await pass(scope.ServiceProvider.GetRequiredService<RecoveryKeyManager>());
    }
}
