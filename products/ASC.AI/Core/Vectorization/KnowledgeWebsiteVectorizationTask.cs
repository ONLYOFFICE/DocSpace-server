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

namespace ASC.AI.Core.Vectorization;

/// <summary>
/// Indexes the page of one Knowledge room website: reads it through the portal's web-search provider, splits its text
/// into chunks, embeds them and stores them in <see cref="KnowledgeWebsiteVectors.IndexName"/>, then writes
/// <see cref="VectorizationStatus.Completed"/> and the page's title on the website, or
/// <see cref="VectorizationStatus.Failed"/> with no chunk left. A website deleted while it is indexed loses the chunks written so far and gets no status.
/// </summary>
[Transient]
public class KnowledgeWebsiteVectorizationTask : DistributedTaskProgress
{
    private const string SourceType = "KnowledgeBase";
    private const string PagesSeparator = "\n\n";

    private readonly IServiceScopeFactory _serviceScopeFactory = null!;
    private int _tenantId;
    private Guid _userId;
    private int _roomId;
    private int _websiteId;
    private string? _pageTitle;

    private static TimeSpan Timeout => TimeSpan.FromMinutes(3);
    private static TimeSpan PulseInterval => Timeout / 3;

    public KnowledgeWebsiteVectorizationTask() { }

    public KnowledgeWebsiteVectorizationTask(IServiceScopeFactory serviceScopeFactory)
    {
        _serviceScopeFactory = serviceScopeFactory;
    }

    public void Init(int tenantId, Guid userId, int roomId, int websiteId)
    {
        _tenantId = tenantId;
        _userId = userId;
        _roomId = roomId;
        _websiteId = websiteId;
    }

    protected override async Task DoJob()
    {
        await using var scope = _serviceScopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var logger = services.GetRequiredService<ILogger<KnowledgeWebsiteVectorizationTask>>();
        var websiteDao = services.GetRequiredService<AiProjectRoomDao>();
        var vectors = services.GetRequiredService<KnowledgeWebsiteVectors>();

        IHeartBeat? heartBeat = null;
        var heldByAnotherRun = false;

        try
        {
            Outcome outcome;
            try
            {
                var heartBeatFactory = services.GetRequiredService<IHeartBeatFactory>();
                heartBeat = await heartBeatFactory.CreateAsync(KnowledgeWebsiteVectors.GetHeartBeatKey(_websiteId), Timeout, PulseInterval, CancellationToken);

                outcome = await IndexAsync(services, websiteDao, vectors, logger);
            }
            catch (HeartBeatExistsException)
            {
                heldByAnotherRun = true;
                throw;
            }
            catch (Exception e)
            {
                logger.ErrorKnowledgeWebsiteVectorizationFailed(_websiteId, e);
                Exception = e;
                outcome = Outcome.Failed;
            }

            var held = heartBeat;
            heartBeat = null;

            await EndAsync(outcome, held, services, websiteDao, vectors, logger);
        }
        finally
        {
            IsCompleted = true;
            Percentage = 100;

            try
            {
                if (!heldByAnotherRun && await websiteDao.GetKnowledgeWebsiteAsync(_tenantId, _roomId, _websiteId) is null)
                {
                    logger.InformationKnowledgeWebsiteDeletedWhileIndexed(_websiteId);
                    await vectors.DeleteByWebsiteAsync(_tenantId, _websiteId);
                }

                await PublishChanges();

                if (heartBeat != null)
                {
                    await heartBeat.StopAsync();
                }
            }
            catch (Exception e)
            {
                logger.ErrorWithException(e);
            }
        }
    }

    private async Task<Outcome> IndexAsync(IServiceProvider services, AiProjectRoomDao websiteDao, KnowledgeWebsiteVectors vectors,
        ILogger<KnowledgeWebsiteVectorizationTask> logger)
    {
        var tenantManager = services.GetRequiredService<TenantManager>();
        await tenantManager.SetCurrentTenantAsync(_tenantId);

        var securityContext = services.GetRequiredService<ASC.Core.SecurityContext>();
        await securityContext.AuthenticateMeWithoutCookieAsync(_userId);

        var settingsManager = services.GetRequiredService<SettingsManager>();
        if (!(await settingsManager.LoadAsync<TenantAiAccessSettings>()).Enabled)
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_AiServicesDisabled);
        }

        var website = await websiteDao.GetKnowledgeWebsiteAsync(_tenantId, _roomId, _websiteId);
        if (website is null)
        {
            return Outcome.Deleted;
        }

        var room = await services.GetRequiredService<IDaoFactory>().GetFolderDao<int>().GetFolderAsync(_roomId)
            ?? throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);

        var embeddingGenerator = await services.GetRequiredService<EmbeddingGeneratorFactory>().CreateAsync(room);

        var crawl = await services.GetRequiredService<WebCrawlClient>().CrawlAsync(
            website.Url,
            new WebCrawlSource(room.Id.ToString(CultureInfo.InvariantCulture), SourceType, room.Title),
            CancellationToken);

        if (crawl is not WebCrawlResult.Ok ok)
        {
            logger.WarningKnowledgeWebsitePageNotRead(_websiteId, Describe(crawl), (crawl as WebCrawlResult.Unavailable)?.Exception);
            return Outcome.Failed;
        }

        var text = string.Join(PagesSeparator, ok.Pages.Select(p => p.Text).Where(t => !string.IsNullOrWhiteSpace(t)));
        if (text.Length == 0)
        {
            logger.WarningKnowledgeWebsitePageWithoutText(_websiteId);
            return Outcome.Failed;
        }

        var settings = services.GetRequiredService<VectorizationGlobalSettings>();

        var length = Encoding.UTF8.GetByteCount(text);
        if (length > settings.MaxContentLength)
        {
            logger.WarningKnowledgeWebsitePageTooLong(_websiteId, length, settings.MaxContentLength);
            return Outcome.Failed;
        }

        _pageTitle = ok.Pages.Select(p => p.Title).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));
        var title = _pageTitle ?? website.Url;

        var chunkerSettings = new ChunkerSettings
        {
            MaxTokensPerChunk = settings.ChunkSize,
            ChunkOverlap = settings.ChunkOverlap,
            TokenCounter = services.GetRequiredService<TokenizerFactory>().GetTokenCounter(settings.Model.Id)
        };

        var collection = vectors.GetCollection(new VectorCollectionOptions
        {
            Dimension = settings.Model.Dimension,
            ModelId = settings.Model.Id
        });

        await collection.EnsureCollectionExistsAsync(CancellationToken);
        await vectors.DeleteByWebsiteAsync(_tenantId, _websiteId, CancellationToken);

        foreach (var batch in TextChunkingHelper.Split(text, chunkerSettings).Chunk(settings.ChunksBatchSize))
        {
            var embeddings = await embeddingGenerator.GenerateAsync(batch, cancellationToken: CancellationToken);
            var chunks = batch.Select((chunk, index) => new WebsiteChunk
            {
                Id = Guid.CreateVersion7(),
                TenantId = _tenantId,
                RoomId = room.Id,
                WebsiteId = website.Id,
                Url = website.Url,
                Title = title,
                TextEmbedding = chunk,
                Embedding = embeddings[index].Vector.ToArray()
            }).ToList();

            await collection.UpsertAsync(chunks, CancellationToken);
            await PublishChanges();

            if (await websiteDao.GetKnowledgeWebsiteAsync(_tenantId, _roomId, _websiteId) is null)
            {
                return Outcome.Deleted;
            }
        }

        return Outcome.Completed;
    }

    /// <summary>
    /// Ends the run: deletes the chunks of a failed one, releases the heartbeat, then writes the outcome. A retry may
    /// start the next run as soon as <see cref="VectorizationStatus.Failed"/> is written, and that run has to find the
    /// heartbeat free.
    /// </summary>
    private async Task EndAsync(Outcome outcome, IHeartBeat? heartBeat, IServiceProvider services, AiProjectRoomDao websiteDao,
        KnowledgeWebsiteVectors vectors, ILogger<KnowledgeWebsiteVectorizationTask> logger)
    {
        if (outcome is Outcome.Failed)
        {
            Status = DistributedTaskStatus.Failted;

            try
            {
                await vectors.DeleteByWebsiteAsync(_tenantId, _websiteId);
            }
            catch (Exception e)
            {
                logger.WarningKnowledgeWebsiteChunksNotDeleted(_websiteId, e);
            }
        }

        if (heartBeat != null)
        {
            try
            {
                await heartBeat.StopAsync();
            }
            catch (Exception e)
            {
                logger.WarningKnowledgeWebsiteHeartBeatNotReleased(_websiteId, e);
            }
        }

        if (outcome is Outcome.Deleted)
        {
            return;
        }

        var status = outcome is Outcome.Failed ? VectorizationStatus.Failed : VectorizationStatus.Completed;

        try
        {
            var written = status is VectorizationStatus.Completed
                ? await websiteDao.CompleteKnowledgeWebsiteVectorizationAsync(_tenantId, _roomId, _websiteId, _pageTitle)
                : await websiteDao.SetKnowledgeWebsiteVectorizationStatusAsync(_tenantId, _roomId, _websiteId, status);

            if (!written)
            {
                return;
            }
        }
        catch (Exception e)
        {
            logger.WarningKnowledgeWebsiteStatusNotWritten(_websiteId, status, e);
            return;
        }

        await NotifyAsync(status, services, websiteDao, logger);
    }

    private async Task NotifyAsync(VectorizationStatus status, IServiceProvider services, AiProjectRoomDao websiteDao, ILogger<KnowledgeWebsiteVectorizationTask> logger)
    {
        var socketManager = services.GetRequiredService<SocketManager>();
        Folder<int>? room = null;

        try
        {
            room = await services.GetRequiredService<IDaoFactory>().GetFolderDao<int>().GetFolderAsync(_roomId);
            if (room is null)
            {
                return;
            }

            var website = await websiteDao.GetKnowledgeWebsiteAsync(_tenantId, _roomId, _websiteId);
            if (website != null)
            {
                await socketManager.UpdateKnowledgeWebsiteAsync(room, website with { VectorizationStatus = status });
            }
        }
        catch (Exception e)
        {
            logger.WarningKnowledgeWebsiteEventNotSent(_websiteId, e);
        }

        if (room is null)
        {
            return;
        }

        try
        {
            await socketManager.UpdateFolderAsync(room);
        }
        catch (Exception e)
        {
            logger.WarningKnowledgeWebsiteRoomUpdateNotSent(_roomId, _websiteId, e);
        }
    }

    private static string Describe(WebCrawlResult result)
    {
        return result switch
        {
            WebCrawlResult.ProviderFailed failed => $"{nameof(WebCrawlResult.ProviderFailed)} {failed.Error} {failed.Message}",
            WebCrawlResult.Unavailable unavailable => $"{nameof(WebCrawlResult.Unavailable)} {unavailable.Reason}",
            _ => result.GetType().Name
        };
    }

    private enum Outcome
    {
        Completed,
        Failed,
        Deleted
    }
}

[Singleton]
public class KnowledgeWebsiteVectorizationTaskQueue(IDistributedTaskQueueFactory queueFactory)
{
    private readonly DistributedTaskQueue<KnowledgeWebsiteVectorizationTask> _queue = queueFactory.CreateQueue<KnowledgeWebsiteVectorizationTask>();

    public Task PushAsync(KnowledgeWebsiteVectorizationTask task)
    {
        return _queue.EnqueueTask(task);
    }
}
