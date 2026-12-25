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
/// Indexes the page of one Knowledge room website: deletes the chunks an earlier run left, reads the page through the
/// portal's web-search provider, splits its text into chunks, embeds them and stores them in
/// <see cref="KnowledgeWebsiteVectors.IndexName"/>, then writes <see cref="VectorizationStatus.Completed"/> and the page's
/// title on the website. Before that write it asks whether it still holds the heartbeat of the website; a run that does
/// not, or cannot learn it, ends as a failed one. A failed run deletes the chunks, as far as that succeeds, and writes
/// <see cref="VectorizationStatus.Failed"/>. It leaves both the chunks and the status when another run holds the heartbeat
/// of the website or has indexed it, and keeps the chunks when it is not known who holds the heartbeat.
/// A website deleted while it is indexed loses the chunks written so far and gets no status.
/// A run leaves the chunks and the status as they are when it does not hold the heartbeat of the website, when it could not
/// read the website, and when the website is not <see cref="VectorizationStatus.InProgress"/>: its indexing has already ended.
/// A website left <see cref="VectorizationStatus.InProgress"/> so may be indexed again once nobody holds its heartbeat
/// (<see cref="VectorizationHelper.CanIndexKnowledgeWebsiteAgain"/>).
/// </summary>
[Transient]
public class KnowledgeWebsiteVectorizationTask : DistributedTaskProgress
{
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

    public static void DemandAiEnabled(TenantAiAccessSettings settings)
    {
        if (!settings.Enabled)
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_AiServicesDisabled);
        }
    }

    public static WebCrawlSource GetSource(Folder<int> room)
    {
        return new WebCrawlSource(room.Id.ToString(CultureInfo.InvariantCulture), BillingClient.KnowledgeBaseSourceType, room.Title);
    }

    protected override async Task DoJob()
    {
        await using var scope = _serviceScopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var logger = services.GetRequiredService<ILogger<KnowledgeWebsiteVectorizationTask>>();
        var websiteDao = services.GetRequiredService<AiProjectRoomDao>();
        var vectors = services.GetRequiredService<KnowledgeWebsiteVectors>();

        IHeartBeat? heartBeat = null;
        var held = false;

        try
        {
            KnowledgeWebsite? website;

            try
            {
                await PublishChanges();

                heartBeat = await TakeHeartBeatAsync(services, CancellationToken);
                held = true;

                website = await websiteDao.GetKnowledgeWebsiteAsync(_tenantId, _roomId, _websiteId);
            }
            catch (Exception e) when (e is not HeartBeatExistsException)
            {
                logger.ErrorKnowledgeWebsiteVectorizationNotStarted(_websiteId, e);
                throw;
            }

            if (website is { VectorizationStatus: not VectorizationStatus.InProgress })
            {
                logger.InformationKnowledgeWebsiteNotInProgress(_websiteId, website.VectorizationStatus);
                return;
            }

            Outcome outcome;
            try
            {
                outcome = website is null ? Outcome.Deleted : await IndexAsync(website, services, websiteDao, vectors, logger);
            }
            catch (Exception e)
            {
                logger.ErrorKnowledgeWebsiteVectorizationFailed(_websiteId, e);
                Exception = e;
                outcome = Outcome.Failed;
            }

            if (outcome == Outcome.Completed && !await HoldsAsync(heartBeat, logger))
            {
                outcome = Outcome.Failed;
            }

            var ended = heartBeat;
            heartBeat = null;

            await EndAsync(outcome, ended, services, websiteDao, vectors, logger);
        }
        finally
        {
            IsCompleted = true;
            Percentage = 100;

            await ReleaseAsync(heartBeat, logger);

            try
            {
                if (held && await websiteDao.GetKnowledgeWebsiteAsync(_tenantId, _roomId, _websiteId) is null)
                {
                    logger.InformationKnowledgeWebsiteDeletedWhileIndexed(_websiteId);
                    await vectors.DeleteByWebsiteAsync(_tenantId, _websiteId);
                }

                await PublishChanges();
            }
            catch (Exception e)
            {
                logger.ErrorWithException(e);
            }
        }
    }

    /// <summary>
    /// Reads, splits, embeds and stores the page of the website, whose heartbeat this run holds, and says how that ended;
    /// an exception is <see cref="Outcome.Failed"/>.
    /// </summary>
    protected virtual async Task<Outcome> IndexAsync(KnowledgeWebsite website, IServiceProvider services, AiProjectRoomDao websiteDao,
        KnowledgeWebsiteVectors vectors, ILogger<KnowledgeWebsiteVectorizationTask> logger)
    {
        var tenantManager = services.GetRequiredService<TenantManager>();
        await tenantManager.SetCurrentTenantAsync(_tenantId);

        var securityContext = services.GetRequiredService<ASC.Core.SecurityContext>();
        await securityContext.AuthenticateMeWithoutCookieAsync(_userId);

        var settingsManager = services.GetRequiredService<SettingsManager>();
        DemandAiEnabled(await settingsManager.LoadAsync<TenantAiAccessSettings>());

        var room = await services.GetRequiredService<IDaoFactory>().GetFolderDao<int>().GetFolderAsync(_roomId)
            ?? throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);

        var embeddingGenerator = await services.GetRequiredService<EmbeddingGeneratorFactory>().CreateAsync(room);

        var crawlClient = services.GetRequiredService<WebCrawlClient>();

        return await IndexPageAsync(
            website,
            () => crawlClient.CrawlAsync(website.Url, GetSource(room), CancellationToken),
            embeddingGenerator,
            services,
            websiteDao,
            vectors,
            logger);
    }

    protected async Task<Outcome> IndexPageAsync(KnowledgeWebsite website, Func<Task<WebCrawlResult>> crawl,
        IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator, IServiceProvider services, AiProjectRoomDao websiteDao,
        KnowledgeWebsiteVectors vectors, ILogger<KnowledgeWebsiteVectorizationTask> logger)
    {
        var settings = services.GetRequiredService<VectorizationGlobalSettings>();

        var collection = vectors.GetCollection(new VectorCollectionOptions
        {
            Dimension = settings.Model.Dimension,
            ModelId = settings.Model.Id
        });

        await collection.EnsureCollectionExistsAsync(CancellationToken);
        await vectors.DeleteByWebsiteAsync(_tenantId, _websiteId, CancellationToken);

        var crawled = await crawl();
        await PublishChanges();

        var read = KnowledgeWebsitePage.From(crawled, website.Url, settings.MaxContentLength);
        if (read is not KnowledgeWebsitePage.Readable page)
        {
            LogNotReadable(read, settings.MaxContentLength, logger);
            return Outcome.Failed;
        }

        _pageTitle = page.Title;

        var chunkerSettings = new ChunkerSettings
        {
            MaxTokensPerChunk = settings.ChunkSize,
            ChunkOverlap = settings.ChunkOverlap,
            TokenCounter = services.GetRequiredService<TokenizerFactory>().GetTokenCounter(settings.Model.Id)
        };

        foreach (var batch in TextChunkingHelper.Split(page.Text, chunkerSettings).Chunk(settings.ChunksBatchSize))
        {
            var embeddings = await embeddingGenerator.GenerateAsync(batch, cancellationToken: CancellationToken);
            var chunks = batch.Select((chunk, index) => new WebsiteChunk
            {
                Id = Guid.CreateVersion7(),
                TenantId = _tenantId,
                RoomId = _roomId,
                WebsiteId = website.Id,
                Url = website.Url,
                Title = page.ChunkTitle,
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
    /// Ends the run: writes the outcome of an indexed website, or deletes the chunks of a failed one, and releases the
    /// heartbeat. <see cref="VectorizationStatus.Completed"/> is written before the release: a run that takes the
    /// heartbeat next has to find the website indexed. <see cref="VectorizationStatus.Failed"/> is written after it: a
    /// retry may start the next run as soon as that is written, and that run has to find the heartbeat free.
    /// </summary>
    private async Task EndAsync(Outcome outcome, IHeartBeat? heartBeat, IServiceProvider services, AiProjectRoomDao websiteDao,
        KnowledgeWebsiteVectors vectors, ILogger<KnowledgeWebsiteVectorizationTask> logger)
    {
        switch (outcome)
        {
            case Outcome.Completed:
                var completed = await CompleteAsync(websiteDao, vectors, logger);
                await ReleaseAsync(heartBeat, logger);

                if (completed)
                {
                    await NotifyAsync(VectorizationStatus.Completed, services, websiteDao, logger);
                }

                break;
            case Outcome.Failed:
                Status = DistributedTaskStatus.Failted;

                if (await ReleaseFailedAsync(heartBeat, services, websiteDao, vectors, logger) && await FailAsync(websiteDao, logger))
                {
                    await NotifyAsync(VectorizationStatus.Failed, services, websiteDao, logger);
                }

                break;
            default:
                await ReleaseAsync(heartBeat, logger);
                break;
        }
    }

    /// <summary>
    /// Writes <see cref="VectorizationStatus.Completed"/> and answers whether the website was moved to it. One that became
    /// <see cref="VectorizationStatus.Failed"/> during the run, because the publish of its event threw after delivering it,
    /// stays so and loses its chunks.
    /// </summary>
    private async Task<bool> CompleteAsync(AiProjectRoomDao websiteDao, KnowledgeWebsiteVectors vectors, ILogger<KnowledgeWebsiteVectorizationTask> logger)
    {
        try
        {
            if (await websiteDao.CompleteKnowledgeWebsiteVectorizationAsync(_tenantId, _roomId, _websiteId, _pageTitle))
            {
                return true;
            }

            if (await websiteDao.GetKnowledgeWebsiteAsync(_tenantId, _roomId, _websiteId) is { VectorizationStatus: VectorizationStatus.Failed })
            {
                await DeleteChunksAsync(vectors, logger);
            }
        }
        catch (Exception e)
        {
            logger.WarningKnowledgeWebsiteStatusNotWritten(_websiteId, VectorizationStatus.Completed, e);
        }

        return false;
    }

    /// <summary>
    /// Whether the run that indexed the page still holds the heartbeat of the website. A run that lost it may have had its
    /// chunks deleted by the run that took the website over, so it cannot say that the website is indexed: it ends as a
    /// failed one. An answer that is not known is taken the same way.
    /// </summary>
    private async Task<bool> HoldsAsync(IHeartBeat heartBeat, ILogger<KnowledgeWebsiteVectorizationTask> logger)
    {
        try
        {
            if (await heartBeat.IsHeldAsync())
            {
                return true;
            }

            logger.WarningKnowledgeWebsiteHeartBeatLost(_websiteId, null);
        }
        catch (Exception e)
        {
            logger.WarningKnowledgeWebsiteHeartBeatLost(_websiteId, e);
        }

        return false;
    }

    private async Task<bool> FailAsync(AiProjectRoomDao websiteDao, ILogger<KnowledgeWebsiteVectorizationTask> logger)
    {
        try
        {
            return await websiteDao.SetKnowledgeWebsiteVectorizationStatusAsync(_tenantId, _roomId, _websiteId, VectorizationStatus.Failed);
        }
        catch (Exception e)
        {
            logger.WarningKnowledgeWebsiteStatusNotWritten(_websiteId, VectorizationStatus.Failed, e);
            return false;
        }
    }

    /// <summary>
    /// Releases the heartbeat of a failed run and deletes the chunks of the website while no other run has it: the heartbeat
    /// may have been lost during the run, so it is taken once more for the delete. The chunks stay when another run has
    /// indexed the website, and when it is not known whether one holds it. Answers false when another run holds the heartbeat:
    /// the status of the website is that run's to write.
    /// </summary>
    private async Task<bool> ReleaseFailedAsync(IHeartBeat? heartBeat, IServiceProvider services, AiProjectRoomDao websiteDao,
        KnowledgeWebsiteVectors vectors, ILogger<KnowledgeWebsiteVectorizationTask> logger)
    {
        if (!await ReleaseAsync(heartBeat, logger))
        {
            return true;
        }

        IHeartBeat? taken = null;

        try
        {
            taken = await TakeHeartBeatAsync(services, CancellationToken.None);

            if (await websiteDao.GetKnowledgeWebsiteAsync(_tenantId, _roomId, _websiteId) is { VectorizationStatus: not VectorizationStatus.Completed })
            {
                await vectors.DeleteByWebsiteAsync(_tenantId, _websiteId);
            }
        }
        catch (HeartBeatExistsException)
        {
            logger.InformationKnowledgeWebsiteTakenByAnotherRun(_websiteId);
            return false;
        }
        catch (Exception e)
        {
            logger.WarningKnowledgeWebsiteChunksNotDeleted(_websiteId, e);
        }
        finally
        {
            await ReleaseAsync(taken, logger);
        }

        return true;
    }

    private async Task<IHeartBeat> TakeHeartBeatAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        return await services.GetRequiredService<IHeartBeatFactory>()
            .CreateAsync(KnowledgeWebsiteVectors.GetHeartBeatKey(_websiteId), Timeout, PulseInterval, cancellationToken);
    }

    private async Task DeleteChunksAsync(KnowledgeWebsiteVectors vectors, ILogger<KnowledgeWebsiteVectorizationTask> logger)
    {
        try
        {
            await vectors.DeleteByWebsiteAsync(_tenantId, _websiteId);
        }
        catch (Exception e)
        {
            logger.WarningKnowledgeWebsiteChunksNotDeleted(_websiteId, e);
        }
    }

    private async Task<bool> ReleaseAsync(IHeartBeat? heartBeat, ILogger<KnowledgeWebsiteVectorizationTask> logger)
    {
        if (heartBeat is null)
        {
            return true;
        }

        try
        {
            await heartBeat.StopAsync();
            return true;
        }
        catch (Exception e)
        {
            logger.WarningKnowledgeWebsiteHeartBeatNotReleased(_websiteId, e);
            return false;
        }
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

    private void LogNotReadable(KnowledgeWebsitePage page, long maxContentLength, ILogger<KnowledgeWebsiteVectorizationTask> logger)
    {
        switch (page)
        {
            case KnowledgeWebsitePage.NotRead notRead:
                logger.WarningKnowledgeWebsitePageNotRead(_websiteId, notRead.Outcome, notRead.Exception);
                break;
            case KnowledgeWebsitePage.WithoutText:
                logger.WarningKnowledgeWebsitePageWithoutText(_websiteId);
                break;
            case KnowledgeWebsitePage.TooLong tooLong:
                logger.WarningKnowledgeWebsitePageTooLong(_websiteId, tooLong.Length, maxContentLength);
                break;
        }
    }

    protected enum Outcome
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
