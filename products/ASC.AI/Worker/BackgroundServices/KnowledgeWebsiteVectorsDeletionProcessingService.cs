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

namespace ASC.AI.Worker.BackgroundServices;

/// <summary>
/// Finishes the delete of the websites marked deleted, one event at a time: their chunks, then their rows. A marked row is
/// the only record that chunks may be left, so it stays for <see cref="OrphanVectorsCleanerService"/>, which sends the
/// event again, when the chunks could not be deleted and while a task that may still store chunks holds the heartbeat of
/// the website.
/// </summary>
[Singleton]
public class KnowledgeWebsiteVectorsDeletionProcessingService(
    ILogger<KnowledgeWebsiteVectorsDeletionProcessingService> logger,
    ChannelReader<KnowledgeWebsiteVectorsDeletionIntegrationEvent> channelReader,
    IDbContextFactory<FilesDbContext> dbContextFactory,
    IHeartBeatFactory heartBeatFactory,
    KnowledgeWebsiteVectors knowledgeWebsiteVectors)
    : BackgroundService
{
    private static readonly TimeSpan _heartBeatTimeout = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan _heartBeatPulse = _heartBeatTimeout / 3;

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
                    logger.WarningKnowledgeWebsiteVectorsNotDeleted(@event.WebsiteId, @event.TenantId, e);
                }
            }
        }
    }

    private async Task ProcessEventAsync(KnowledgeWebsiteVectorsDeletionIntegrationEvent @event, CancellationToken cancellationToken)
    {
        IHeartBeat heartBeat;
        try
        {
            heartBeat = await heartBeatFactory.CreateAsync(KnowledgeWebsiteVectors.GetHeartBeatKey(@event.WebsiteId), _heartBeatTimeout, _heartBeatPulse, cancellationToken);
        }
        catch (HeartBeatExistsException)
        {
            return;
        }

        try
        {
            await using var filesDbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

            if (!await filesDbContext.IsKnowledgeWebsiteDeletedAsync(@event.TenantId, @event.WebsiteId))
            {
                return;
            }

            await knowledgeWebsiteVectors.DeleteByWebsiteAsync(@event.TenantId, @event.WebsiteId, cancellationToken);
            await filesDbContext.RemoveDeletedKnowledgeWebsiteAsync(@event.TenantId, @event.WebsiteId);
        }
        finally
        {
            await ReleaseAsync(heartBeat, @event);
        }
    }

    private async Task ReleaseAsync(IHeartBeat heartBeat, KnowledgeWebsiteVectorsDeletionIntegrationEvent @event)
    {
        try
        {
            await heartBeat.StopAsync();
        }
        catch (Exception e)
        {
            logger.WarningKnowledgeWebsiteDeletionHeartBeatNotReleased(@event.WebsiteId, @event.TenantId, e);
        }
    }
}
