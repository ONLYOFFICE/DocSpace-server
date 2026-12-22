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

[Singleton]
public class IndexEventProcessingService(
    IServiceScopeFactory serviceScopeFactory,
    ILogger<IndexEventProcessingService> logger,
    ChannelReader<IntegrationEvent> channelReader,
    TooManyRequestsRetry tooManyRequestsRetry)
    : BackgroundService
{
    // The events are applied in Lanes lanes, one at a time in each, long after the request that raised them has
    // answered, so nobody waits for a write here to become searchable. A forced refresh per write took about half
    // of the time of an event and let the channel fill up under load - a new entry then waited ~25 s for the ones
    // ahead of it. Without it the index shows the write at its next periodic refresh (index.refresh_interval, 1 s).
    private const bool RefreshImmediately = false;

    // One reader applied about 80 events a second, and a server that raised more let the channel fill up: an entry
    // then became searchable some 15 s after it was written (measured 2026-12-19). The events of one file or folder
    // stay in one lane, so they are applied in the order they were raised; the others do not wait for them. An event
    // of another entry needs no order: apart from a deletion, an event writes what the database holds when it is
    // applied, and a deletion is raised after the row is gone.
    internal const int Lanes = 4;

    // The lanes together hold what the channel holds, so a full lane stops the reading of the channel as a full
    // channel stops the event handlers. The events are in memory only: a stop of the host loses what the channel
    // holds and what the lanes have not applied when the host stops waiting for them, up to twice the capacity of the
    // channel and one more event in work in each lane and in the reading of the channel. The periodic pass
    // (ElasticSearchIndexService) does not make up for all of it: it misses deletions and later versions of a file.
    private const int LaneCapacity = 250;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var lanes = Enumerable.Range(0, Lanes)
            .Select(_ => Channel.CreateBounded<IntegrationEvent>(new BoundedChannelOptions(LaneCapacity)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = true,
                SingleWriter = true
            }))
            .ToArray();

        var readers = lanes.Select(lane => ProcessLaneAsync(lane.Reader, stoppingToken)).ToArray();

        try
        {
            await foreach (var @event in channelReader.ReadAllAsync(stoppingToken))
            {
                foreach (var (lane, laneEvent) in Route(@event, Lanes))
                {
                    await lanes[lane].Writer.WriteAsync(laneEvent, stoppingToken);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // the host stops: what the channel still holds is dropped, the lanes go on with what they hold
        }
        finally
        {
            foreach (var lane in lanes)
            {
                lane.Writer.TryComplete();
            }

            await Task.WhenAll(readers);
        }
    }

    private async Task ProcessLaneAsync(ChannelReader<IntegrationEvent> lane, CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var @event in lane.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await ProcessEventAsync(@event);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception e)
                {
                    logger.ErrorWithException(e);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // the host stops
        }
    }

    /// <summary>
    /// The lane of each entry an event is about. A deletion of several folders is split by lane, one event per lane with
    /// the folders of that lane: each folder is deleted after the events raised for it before, and a deletion of a large
    /// tree stays one event per lane at most, not one per folder.
    /// </summary>
    internal static IEnumerable<(int Lane, IntegrationEvent Event)> Route(IntegrationEvent @event, int lanes)
    {
        switch (@event)
        {
            case FileIndexIntegrationEvent fileEvent:
                yield return (LaneOf(fileEvent.TenantId, FileEntryType.File, fileEvent.FileId, lanes), fileEvent);
                break;
            case FolderIndexIntegrationEvent { Action: FolderIndexAction.Delete, FolderIds.Count: > 1 } folderEvent:
                foreach (var lane in folderEvent.FolderIds.GroupBy(folderId => LaneOf(folderEvent.TenantId, FileEntryType.Folder, folderId, lanes)))
                {
                    yield return (lane.Key, folderEvent with { FolderIds = [.. lane] });
                }

                break;
            case FolderIndexIntegrationEvent { Action: FolderIndexAction.Delete, FolderIds.Count: 1 } folderEvent:
                yield return (LaneOf(folderEvent.TenantId, FileEntryType.Folder, folderEvent.FolderIds[0], lanes), folderEvent);
                break;
            case FolderIndexIntegrationEvent folderEvent:
                yield return (LaneOf(folderEvent.TenantId, FileEntryType.Folder, folderEvent.FolderId, lanes), folderEvent);
                break;
            default:
                yield return (0, @event);
                break;
        }
    }

    private static int LaneOf(int tenantId, FileEntryType entryType, int entryId, int lanes)
    {
        // a plain sum: the ids of a portal's new files follow each other, so they spread over the lanes evenly
        return (int)((uint)(tenantId * 31 + entryId + (int)entryType) % (uint)lanes);
    }

    private async Task ProcessEventAsync(IntegrationEvent @event)
    {
        await using var scope = serviceScopeFactory.CreateAsyncScope();

        var tenantManager = scope.ServiceProvider.GetRequiredService<TenantManager>();

        var tenant = await tenantManager.GetTenantAsync(@event.TenantId);
        if (tenant == null || tenant.Status != TenantStatus.Active)
        {
            return;
        }

        tenantManager.SetCurrentTenant(tenant);

        var factoryIndexer = scope.ServiceProvider.GetRequiredService<FactoryIndexer>();
        if (!await factoryIndexer.CheckStateAsync())
        {
            return;
        }

        switch (@event)
        {
            case FileIndexIntegrationEvent fileEvent:
                await ProcessAsync(scope.ServiceProvider, fileEvent);
                break;
            case FolderIndexIntegrationEvent folderEvent:
                await ProcessAsync(scope.ServiceProvider, folderEvent);
                break;
        }
    }

    private async Task ProcessAsync(IServiceProvider serviceProvider, FileIndexIntegrationEvent @event)
    {
        var factoryIndexer = serviceProvider.GetRequiredService<FactoryIndexerFile>();

        if (@event.Action == FileIndexAction.Delete)
        {
            var factoryIndexerFormData = serviceProvider.GetRequiredService<FactoryIndexerForm>();
            var factoryIndexerFileMetadata = serviceProvider.GetRequiredService<FactoryIndexerFileMetadata>();

            await factoryIndexer.DeleteAsync(r => r.Where(a => a.Id, @event.FileId), RefreshImmediately);
            await factoryIndexerFormData.DeleteAsync(r => r.Where(a => a.Id, @event.FileId), RefreshImmediately);
            await factoryIndexerFileMetadata.DeleteAsync(r => r.Where(a => a.Id, @event.FileId), RefreshImmediately);

            return;
        }

        var dbContextFactory = serviceProvider.GetRequiredService<IDbContextFactory<FilesDbContext>>();

        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        var dbFile = @event.Version > 0
            ? await filesDbContext.DbFileByVersionAsync(@event.TenantId, @event.FileId, @event.Version)
            : await filesDbContext.DbFileAsync(@event.TenantId, @event.FileId);

        if (dbFile == null)
        {
            return;
        }

        switch (@event.Action)
        {
            case FileIndexAction.Index:
                dbFile.Folders = await filesDbContext.DbFolderTreesAsync(dbFile.ParentId).ToListAsync();
                await factoryIndexer.IndexAsync(dbFile, RefreshImmediately, tooManyRequestsRetry);
                break;
            case FileIndexAction.UpdateInfo:
                await factoryIndexer.UpdateAsync(dbFile, RefreshImmediately, tooManyRequestsRetry, r => r.Title, r => r.ModifiedBy, r => r.ModifiedOn);
                break;
            case FileIndexAction.UpdateFolders:
                dbFile.Folders = await filesDbContext.DbFolderTreesAsync(dbFile.ParentId).ToListAsync();
                await factoryIndexer.UpdateAsync(dbFile, UpdateAction.Replace, w => w.Folders, RefreshImmediately, tooManyRequestsRetry);
                break;
        }
    }

    private async Task ProcessAsync(IServiceProvider serviceProvider, FolderIndexIntegrationEvent @event)
    {
        var factoryIndexer = serviceProvider.GetRequiredService<FactoryIndexerFolder>();

        if (@event.Action == FolderIndexAction.Delete)
        {
            if (@event.FolderIds is { Count: > 0 })
            {
                var factoryIndexerFolderMetadata = serviceProvider.GetRequiredService<FactoryIndexerFolderMetadata>();

                await factoryIndexer.DeleteAsync(r => r.In(a => a.Id, @event.FolderIds.ToArray()), RefreshImmediately);
                await factoryIndexerFolderMetadata.DeleteAsync(r => r.In(a => a.Id, @event.FolderIds.ToArray()), RefreshImmediately);
            }

            return;
        }

        var dbContextFactory = serviceProvider.GetRequiredService<IDbContextFactory<FilesDbContext>>();

        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        var dbFolder = await filesDbContext.FolderAsync(@event.TenantId, @event.FolderId);
        if (dbFolder != null)
        {
            await factoryIndexer.IndexAsync(dbFolder, RefreshImmediately, tooManyRequestsRetry);
        }
    }
}
