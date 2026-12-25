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


namespace ASC.Files.Core.Core.AI;

/// <summary>
/// Stores the websites of a Knowledge room, queues the indexing of their pages and tells the clients. The callers check
/// the rights and the address.
/// </summary>
[Scope]
public class KnowledgeWebsiteManager(
    IDaoFactory daoFactory,
    AiProjectRoomDao aiProjectRoomDao,
    AiAccessibility aiAccessibility,
    AuthContext authContext,
    TenantManager tenantManager,
    FilesMessageService filesMessageService,
    SocketManager socketManager,
    VectorizationHelper vectorizationHelper,
    IEventBus eventBus,
    ILogger<KnowledgeWebsiteManager> logger)
{
    /// <summary>
    /// Stores the address in the Knowledge room and queues the indexing of its page. Returns null when the room already
    /// holds the address, else the website in the state the queueing left it in. The clients are told of the room as the
    /// add left it. When the room was deleted before the website was stored, or cannot be read after it, the website is
    /// marked deleted and the call fails; a mark that fails is logged and does not replace that failure.
    /// </summary>
    public async Task<KnowledgeWebsite> AddAsync(Folder<int> room, string url)
    {
        var tenantId = tenantManager.GetCurrentTenantId();

        var website = await aiProjectRoomDao.AddKnowledgeWebsiteAsync(tenantId, room.Id, url, authContext.CurrentAccount.ID);
        if (website is null)
        {
            return null;
        }

        Folder<int> changedRoom;

        try
        {
            changedRoom = await daoFactory.GetFolderDao<int>().GetFolderAsync(room.Id);
        }
        catch
        {
            await ReleaseAsync(tenantId, room.Id, website.Id);
            throw;
        }

        if (changedRoom is null)
        {
            await ReleaseAsync(tenantId, room.Id, website.Id);
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        await WriteAddedAuditAsync(changedRoom, website, null);

        try
        {
            await socketManager.CreateKnowledgeWebsiteAsync(changedRoom, website.Id);
        }
        catch (Exception e)
        {
            logger.WarningKnowledgeWebsiteEventNotSent(e, room.Id, website.Id);
        }

        await socketManager.UpdateRoomsAsync([changedRoom], logger);

        List<KnowledgeWebsite> queued = [website];
        await QueueVectorizationAsync(tenantId, changedRoom, queued);

        return queued.FirstOrDefault() ?? website;
    }

    /// <summary>
    /// Adds the websites of a Knowledge room to its duplicate and queues the indexing of each, whatever state the original
    /// is in. While web search is off they are stored <see cref="VectorizationStatus.Failed"/> and none is queued. The
    /// caller has read both rooms, checked the rights and tells the clients of the duplicate.
    /// </summary>
    public async Task CopyAsync(Folder<int> original, Folder<int> duplicate, IDictionary<string, StringValues> headers)
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        var status = await aiAccessibility.IsWebSearchEnabledAsync() ? VectorizationStatus.InProgress : VectorizationStatus.Failed;

        var copies = await aiProjectRoomDao.CopyKnowledgeWebsitesAsync(tenantId, original.Id, duplicate.Id, authContext.CurrentAccount.ID, status);

        foreach (var website in copies)
        {
            await WriteAddedAuditAsync(duplicate, website, headers);
        }

        if (status == VectorizationStatus.InProgress)
        {
            await QueueVectorizationAsync(tenantId, duplicate, copies);
        }
    }

    /// <summary>
    /// Queues the indexing of each of the websites that <see cref="VectorizationHelper.CanIndexKnowledgeWebsiteAgain"/>
    /// allows and skips the others. Returns the websites, ordered by id, in the state the call left them in, without the
    /// ones deleted meanwhile.
    /// </summary>
    public async Task<List<KnowledgeWebsite>> RetryVectorizationAsync(Folder<int> room, List<KnowledgeWebsite> websites)
    {
        var tenantId = tenantManager.GetCurrentTenantId();

        var toIndex = await vectorizationHelper.GetKnowledgeWebsitesToIndexAgainAsync(websites);

        var moved = new List<KnowledgeWebsite>(toIndex.Count);
        var unchanged = new List<int>();

        try
        {
            foreach (var website in websites.Where(w => toIndex.Contains(w.Id)))
            {
                if (await aiProjectRoomDao.RequeueKnowledgeWebsiteAsync(tenantId, room.Id, website.Id, website.VectorizationStatus))
                {
                    moved.Add(website with { VectorizationStatus = VectorizationStatus.InProgress });
                }
                else
                {
                    unchanged.Add(website.Id);
                }
            }
        }
        finally
        {
            await QueueRequeuedAsync(tenantId, room, moved);
        }

        var reread = unchanged.Count == 0
            ? []
            : await aiProjectRoomDao.GetKnowledgeWebsitesByIdsAsync(tenantId, room.Id, unchanged);

        var skipped = websites.Where(w => !toIndex.Contains(w.Id));

        return [.. moved.Concat(reread).Concat(skipped).OrderBy(w => w.Id)];
    }

    private async Task ReleaseAsync(int tenantId, int roomId, int websiteId)
    {
        try
        {
            await aiProjectRoomDao.DeleteKnowledgeWebsiteAsync(tenantId, roomId, websiteId);
        }
        catch (Exception e)
        {
            logger.WarningKnowledgeWebsiteNotReleased(e, roomId, websiteId);
        }
    }

    /// <summary>
    /// Records the stored website in the audit trail. A background operation passes the <paramref name="headers"/> of the
    /// request that started it.
    /// </summary>
    private async Task WriteAddedAuditAsync(Folder<int> room, KnowledgeWebsite website, IDictionary<string, StringValues> headers)
    {
        try
        {
            string[] description = [room.Title, website.Id.ToString(CultureInfo.InvariantCulture), website.Url];

            if (headers is null)
            {
                await filesMessageService.SendAsync(MessageAction.KnowledgeWebsiteAdded, room, description);
            }
            else
            {
                await filesMessageService.SendAsync(MessageAction.KnowledgeWebsiteAdded, room, headers, description);
            }
        }
        catch (Exception e)
        {
            logger.WarningKnowledgeWebsiteAuditNotWritten(e, room.Id, website.Id);
        }
    }

    /// <summary>
    /// Queues the indexing of each of the websites and leaves <paramref name="websites"/> in the state the call left them
    /// in, without the ones deleted meanwhile. The clients are told of all the websites that could not be queued at once.
    /// </summary>
    private async Task QueueVectorizationAsync(int tenantId, Folder<int> room, List<KnowledgeWebsite> websites)
    {
        var userId = authContext.CurrentAccount.ID;
        var failed = new List<KnowledgeWebsite>();

        for (var i = 0; i < websites.Count; i++)
        {
            var website = websites[i];

            try
            {
                await eventBus.PublishAsync(new KnowledgeWebsiteVectorizationIntegrationEvent(userId, tenantId)
                {
                    WebsiteId = website.Id,
                    RoomId = room.Id
                });
            }
            catch (Exception e)
            {
                logger.WarningKnowledgeWebsiteVectorizationNotQueued(e, room.Id, website.Id);

                (websites[i], var changed) = await FailVectorizationAsync(tenantId, room, website);
                if (changed)
                {
                    failed.Add(websites[i]);
                }
            }
        }

        websites.RemoveAll(w => w is null);

        await NotifyUpdatedAsync(room, failed);
    }

    private async Task QueueRequeuedAsync(int tenantId, Folder<int> room, List<KnowledgeWebsite> websites)
    {
        await NotifyUpdatedAsync(room, websites);

        await QueueVectorizationAsync(tenantId, room, websites);
    }

    /// <summary>
    /// Writes that the indexing of the website failed and returns the website in the state it is in, and whether this call
    /// changed it: a publish that threw may have delivered its event, and the indexing may have ended. The website is null
    /// when it was deleted meanwhile.
    /// </summary>
    private async Task<(KnowledgeWebsite Website, bool Changed)> FailVectorizationAsync(int tenantId, Folder<int> room, KnowledgeWebsite website)
    {
        try
        {
            if (!await aiProjectRoomDao.SetKnowledgeWebsiteVectorizationStatusAsync(tenantId, room.Id, website.Id, VectorizationStatus.Failed))
            {
                return (await aiProjectRoomDao.GetKnowledgeWebsiteAsync(tenantId, room.Id, website.Id), false);
            }
        }
        catch (Exception e)
        {
            logger.WarningKnowledgeWebsiteFailedStatusNotWritten(e, room.Id, website.Id);
            return (website, false);
        }

        return (website with { VectorizationStatus = VectorizationStatus.Failed }, true);
    }

    private async Task NotifyUpdatedAsync(Folder<int> room, List<KnowledgeWebsite> websites)
    {
        if (websites.Count == 0)
        {
            return;
        }

        await SendUpdatesAsync(room, websites);

        await socketManager.UpdateRoomsAsync([room], logger);
    }

    private async Task SendUpdatesAsync(Folder<int> room, List<KnowledgeWebsite> websites)
    {
        List<Guid> readers;

        try
        {
            readers = await socketManager.GetKnowledgeWebsiteReadersAsync(room);
        }
        catch (Exception e)
        {
            foreach (var website in websites)
            {
                logger.WarningKnowledgeWebsiteEventNotSent(e, room.Id, website.Id);
            }

            return;
        }

        foreach (var website in websites)
        {
            try
            {
                await socketManager.UpdateKnowledgeWebsiteAsync(room, website, readers);
            }
            catch (Exception e)
            {
                logger.WarningKnowledgeWebsiteEventNotSent(e, room.Id, website.Id);
            }
        }
    }
}
