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

using Chunk = ASC.Files.Core.Vectorization.Data.Chunk;

namespace ASC.AI.Worker.BackgroundServices;

[Singleton]
public class VectorsDeletionProcessingService(
    IServiceScopeFactory serviceScopeFactory,
    ILogger<VectorsDeletionProcessingService> logger,
    ChannelReader<VectorsDeletionIntegrationEvent> channelReader)
    : BackgroundService
{
    private static TimeSpan Timeout => TimeSpan.FromMinutes(1);
    private static TimeSpan PulseInterval => Timeout / 3;

    private readonly WarningThrottle _notDeletedThrottle = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var @event in channelReader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await ProcessEventAsync(@event, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                if (_notDeletedThrottle.ShouldLog())
                {
                    logger.ErrorVectorsNotDeleted(@event.FileId, @event.TenantId, e);
                }
            }
        }
    }

    private async Task ProcessEventAsync(VectorsDeletionIntegrationEvent @event, CancellationToken cancellationToken)
    {
        await using var scope = serviceScopeFactory.CreateAsyncScope();

        var tenantManager = scope.ServiceProvider.GetRequiredService<TenantManager>();

        var tenant = await tenantManager.GetTenantAsync(@event.TenantId);
        if (tenant == null)
        {
            return;
        }

        tenantManager.SetCurrentTenant(tenant);

        var heartBeatFactory = scope.ServiceProvider.GetRequiredService<IHeartBeatFactory>();

        IHeartBeat heartBeat;
        try
        {
            var key = VectorizationHelper.GetVectorizationKey(@event.FileId);
            heartBeat = await heartBeatFactory.CreateAsync(key, Timeout, PulseInterval, cancellationToken);
        }
        catch (HeartBeatExistsException)
        {
            return;
        }

        try
        {
            var daoFactory = scope.ServiceProvider.GetRequiredService<IDaoFactory>();
            var fileDao = daoFactory.GetFileDao<int>();

            if (!await fileDao.IsVectorizationDeletedAsync(@event.FileId))
            {
                return;
            }

            var vectorStore = scope.ServiceProvider.GetRequiredService<VectorStore>();
            var collection = vectorStore.GetCollection<Chunk>(Chunk.IndexName, null);

            await collection.DeleteAsync(
                new VectorSearchOptions<Chunk>
                {
                    Filter = x => x.TenantId == @event.TenantId && x.FileId == @event.FileId
                },
                cancellationToken);

            await fileDao.DeleteVectorizationIfDeletedAsync(@event.FileId);
        }
        finally
        {
            await ReleaseAsync(heartBeat, @event);
        }
    }

    private async Task ReleaseAsync(IHeartBeat heartBeat, VectorsDeletionIntegrationEvent @event)
    {
        try
        {
            await heartBeat.StopAsync();
        }
        catch (Exception e)
        {
            logger.WarningVectorsDeletionHeartBeatNotReleased(@event.FileId, @event.TenantId, e);
        }
    }
}
