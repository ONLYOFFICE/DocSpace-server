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

public class OrphanVectorsCleanerService(
    ILogger<OrphanVectorsCleanerService> logger,
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    IDbContextFactory<FilesDbContext> dbContextFactory,
    IEventBus eventBus)
    : ActivePassiveBackgroundService<OrphanVectorsCleanerService>(logger, scopeFactory)
{
    private const int BatchSize = 100;

    private static readonly TimeSpan _defaultPeriod = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan _minPeriod = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _maxPeriod = TimeSpan.FromDays(1);

    // d.hh:mm:ss, from 5 seconds to 1 day; ten minutes is "0.00:10:00"
    protected override TimeSpan ExecuteTaskPeriod { get; set; } =
        configuration.ReadInterval("ai:orphanVectorsCleaner:period", _defaultPeriod, _minPeriod, _maxPeriod, logger);

    protected override async Task ExecuteTaskAsync(CancellationToken stoppingToken)
    {
        var cutoffDate = DateTime.UtcNow - ExecuteTaskPeriod;

        await RequeueFileVectorsAsync(cutoffDate, stoppingToken);
        await RequeueKnowledgeWebsiteVectorsAsync(cutoffDate, stoppingToken);
    }

    private async Task RequeueFileVectorsAsync(DateTime cutoffDate, CancellationToken stoppingToken)
    {
        var totalCount = 0;

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await using var filesDbContext = await dbContextFactory.CreateDbContextAsync(stoppingToken);

                var rows = await filesDbContext.GetDeletedVectorizationsAsync(cutoffDate, BatchSize)
                    .ToListAsync(stoppingToken);

                if (rows.Count == 0)
                {
                    break;
                }

                foreach (var group in rows.GroupBy(x => x.TenantId))
                {
                    await filesDbContext.UpdateVectorizationsDeletedOnAsync(group.Key, group.Select(x => x.FileId), DateTime.UtcNow);
                }

                foreach (var row in rows)
                {
                    try
                    {
                        await eventBus.PublishAsync(new VectorsDeletionIntegrationEvent(Guid.Empty, row.TenantId)
                        {
                            FileId = row.FileId
                        });

                        totalCount++;
                    }
                    catch (Exception ex)
                    {
                        logger.ErrorRequeuingOrphanVectors(row.FileId, ex);
                    }
                }

                if (rows.Count < BatchSize)
                {
                    break;
                }
            }
        }
        catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            logger.ErrorCleanUpOrphanVectors(e);
        }
        finally
        {
            if (totalCount > 0)
            {
                logger.InformationRequeuedOrphanVectors(totalCount);
            }
        }
    }

    private async Task RequeueKnowledgeWebsiteVectorsAsync(DateTime cutoffDate, CancellationToken stoppingToken)
    {
        var totalCount = 0;

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await using var filesDbContext = await dbContextFactory.CreateDbContextAsync(stoppingToken);

                var websites = await filesDbContext.DeletedKnowledgeWebsitesAsync(cutoffDate, BatchSize)
                    .ToListAsync(stoppingToken);

                if (websites.Count == 0)
                {
                    break;
                }

                foreach (var group in websites.GroupBy(x => x.TenantId))
                {
                    await filesDbContext.UpdateKnowledgeWebsitesDeletedOnAsync(group.Key, group.Select(x => x.Id), DateTime.UtcNow);
                }

                foreach (var website in websites)
                {
                    try
                    {
                        await eventBus.PublishAsync(new KnowledgeWebsiteVectorsDeletionIntegrationEvent(Guid.Empty, website.TenantId)
                        {
                            WebsiteId = website.Id
                        });

                        totalCount++;
                    }
                    catch (Exception ex)
                    {
                        logger.ErrorRequeuingKnowledgeWebsiteVectors(website.Id, ex);
                    }
                }

                if (websites.Count < BatchSize)
                {
                    break;
                }
            }
        }
        catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            logger.ErrorRequeueKnowledgeWebsiteVectors(e);
        }
        finally
        {
            if (totalCount > 0)
            {
                logger.InformationRequeuedKnowledgeWebsiteVectors(totalCount);
            }
        }
    }
}
