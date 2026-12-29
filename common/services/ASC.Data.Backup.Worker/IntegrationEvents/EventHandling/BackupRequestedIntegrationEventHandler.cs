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

using ASC.Data.Backup.EF.Model;

namespace ASC.Data.Backup.IntegrationEvents.EventHandling;

[Scope]
public class BackupRequestedIntegrationEventHandler(
        ILogger<BackupRequestedIntegrationEventHandler> logger,
        TenantManager tenantManager,
        SecurityContext securityContext,
        BackupWorker backupWorker,
        BackupService backupService)
    : IIntegrationEventHandler<BackupRequestIntegrationEvent>
{
    public async Task Handle(BackupRequestIntegrationEvent @event)
    {
        CustomSynchronizationContext.CreateContext();
        using (logger.BeginScope(new[] { new KeyValuePair<string, object>("integrationEventContext", $"{@event.Id}-{Program.AppName}") }))
        {
            logger.InformationHandlingIntegrationEvent(@event.Id, Program.AppName, @event);

            if (!@event.Redelivered && await backupWorker.IsBackupInstanceTooBusy())
            {
                throw new IntegrationEventRejectExeption(@event.Id);
            }

            await tenantManager.SetCurrentTenantAsync(@event.TenantId);
            await securityContext.AuthenticateMeWithoutCookieAsync(@event.TenantId, @event.CreateBy);

            if (@event.IsScheduled)
            {
                await backupWorker.StartScheduledBackupAsync(new BackupSchedule
                {
                    BackupsStored = @event.BackupsStored,
                    StorageBasePath = @event.StorageBasePath,
                    StorageParams = JsonSerializer.Serialize(@event.StorageParams),
                    StorageType = @event.StorageType,
                    TenantId = @event.TenantId,
                    Dump = @event.Dump
                }, @event.BillingSessionId, @event.BillingSessionExpire);
            }
            else
            {
                var activeTaskId = await backupService.StartBackupAsync(@event.StorageType, @event.StorageParams, @event.ServerBaseUri, @event.Dump, true, @event.TaskId, @event.BillingSessionId, @event.BillingSessionExpire, @event.Headers);

                // The backup of this request was cancelled and another one started before the worker took the request:
                // no task is made for it, so nothing else closes its payment session.
                var requestDropped = activeTaskId != @event.TaskId;

                if (requestDropped)
                {
                    await backupService.CloseCustomerSessionForBackupAsync(@event.TenantId, @event.BillingSessionId);
                }
            }
        }
    }
}