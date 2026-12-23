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

[Scope]
public class AiHubService(
    IDaoFactory daoFactory,
    AiProjectRoomDao aiProjectRoomDao,
    SkillDao skillDao,
    AssignmentsStorage assignmentsStorage,
    AiProjectThreadsService projectThreadsService,
    ProfileReader profileReader,
    FileSecurity fileSecurity,
    AuthContext authContext,
    TenantManager tenantManager,
    GlobalFolderHelper globalFolderHelper,
    FilesSettingsHelper filesSettingsHelper,
    FileConverter fileConverter,
    IDistributedLockProvider distributedLockProvider,
    FilesMessageService filesMessageService,
    SocketManager socketManager,
    WebhookManager webhookManager,
    IUrlValidator urlValidator,
    VectorizationHelper vectorizationHelper,
    IEventBus eventBus,
    ILogger<AiHubService> logger)
{
    public const int MaxRoomsPerType = 20;

    public async Task<List<Folder<int>>> GetSourcesAsync(int projectId)
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        await GetProjectAsync(projectId);

        var linked = await aiProjectRoomDao.GetLinkedRoomsAsync(tenantId, projectId, await globalFolderHelper.GetFolderAiHubAsync());
        if (linked.Count == 0)
        {
            return [];
        }

        return await daoFactory.GetFolderDao<int>().GetFoldersAsync(linked.Keys).ToListAsync();
    }

    public async Task<List<RoomSkills>> GetSkillsAsync(IReadOnlySet<int> roomIds)
    {
        var tenantId = tenantManager.GetCurrentTenantId();

        var rooms = await daoFactory.GetFolderDao<int>().GetFoldersAsync(roomIds)
            .Where(r => r is { IsRoom: true, FolderType: FolderType.InstructionsRoom, RootFolderType: FolderType.AiHub })
            .ToListAsync();

        var readable = await fileSecurity.FilterReadAsync(rooms.ToAsyncEnumerable())
            .Select(r => (Folder<int>)r)
            .ToListAsync();

        return await BuildRoomSkillsAsync(tenantId, readable);
    }

    public async Task<List<RoomSkills>> GetSkillsAsync(int roomId)
    {
        var tenantId = tenantManager.GetCurrentTenantId();

        var room = await daoFactory.GetFolderDao<int>().GetFolderAsync(roomId);
        if (room is not { FolderType: FolderType.InstructionsRoom or FolderType.AiProjectRoom, RootFolderType: FolderType.AiHub })
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (!await fileSecurity.CanReadAsync(room))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_ReadFolder);
        }

        if (room.FolderType == FolderType.InstructionsRoom)
        {
            return await BuildRoomSkillsAsync(tenantId, [room]);
        }

        var linked = await aiProjectRoomDao.GetLinkedRoomsAsync(tenantId, roomId, await globalFolderHelper.GetFolderAiHubAsync());
        var roomIds = linked.Where(r => r.Value == FolderType.InstructionsRoom).Select(r => r.Key).ToList();
        if (roomIds.Count == 0)
        {
            return [];
        }

        var rooms = await daoFactory.GetFolderDao<int>().GetFoldersAsync(roomIds).ToListAsync();

        return await BuildRoomSkillsAsync(tenantId, rooms);
    }

    public async Task<(List<Folder<int>> Projects, int Total)> GetRoomProjectsAsync(int roomId, int startIndex, int count)
    {
        var tenantId = tenantManager.GetCurrentTenantId();

        var room = await daoFactory.GetFolderDao<int>().GetFolderAsync(roomId);
        if (room is not { FolderType: FolderType.KnowledgeRoom or FolderType.InstructionsRoom, RootFolderType: FolderType.AiHub })
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (!await fileSecurity.CanReadAsync(room))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_ReadFolder);
        }

        var roomsFolderId = await globalFolderHelper.GetFolderAiHubAsync();
        var userId = authContext.CurrentAccount.ID;

        var total = await aiProjectRoomDao.GetProjectsTotalAsync(tenantId, roomId, roomsFolderId, userId);
        if (startIndex >= total)
        {
            return ([], total);
        }

        var projects = await aiProjectRoomDao.GetProjectsAsync(tenantId, roomId, roomsFolderId, userId, startIndex, count);

        return (projects, total);
    }

    public async Task LinkSourcesAsync(int projectId, IReadOnlySet<int> roomIds)
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        var project = await GetProjectForEditAsync(projectId);
        var roomsFolderId = await globalFolderHelper.GetFolderAiHubAsync();

        var linkable = await aiProjectRoomDao.GetLinkableRoomsAsync(tenantId, roomsFolderId, roomIds);
        ThrowIfNotLinkable([.. roomIds.Where(id => !linkable.ContainsKey(id))]);

        var rooms = await daoFactory.GetFolderDao<int>().GetFoldersAsync(linkable.Keys).ToListAsync();

        var readableIds = await fileSecurity.FilterReadAsync(rooms.ToAsyncEnumerable())
            .Where(r => r.ShareRecord is not { SubjectType: SubjectType.AiProject })
            .Select(r => r.Id)
            .ToHashSetAsync();

        ThrowIfNotLinkable([.. roomIds.Where(id => !readableIds.Contains(id))]);

        List<Folder<int>> added;

        await using (await distributedLockProvider.TryAcquireFairLockAsync(LockKeyHelper.GetAiProjectRoomsKey(tenantId, projectId)))
        {
            var linked = await aiProjectRoomDao.GetLinkedRoomsAsync(tenantId, projectId, roomsFolderId);

            added = [.. rooms.Where(r => !linked.ContainsKey(r.Id))];

            CheckLimit(linked, added, FolderType.InstructionsRoom, FilesCommonResource.ErrorMessage_AiProjectInstructionsRoomsLimit);
            CheckLimit(linked, added, FolderType.KnowledgeRoom, FilesCommonResource.ErrorMessage_AiProjectKnowledgeRoomsLimit);

            if (added.Count > 0)
            {
                await aiProjectRoomDao.AddRoomsAsync(tenantId, projectId, added.Select(r => r.Id));
            }
        }

        if (added.Count == 0)
        {
            return;
        }

        await filesMessageService.SendAsync(MessageAction.RoomsLinkedToAiProject, project, project.Title, string.Join(", ", added.Select(r => r.Title)));

        await socketManager.UpdateFolderAsync(project);

        await webhookManager.PublishAsync(WebhookTrigger.AgentUpdated, project);

        await NotifyRoomsUpdatedAsync(added);
    }

    public async Task UnlinkSourcesAsync(int projectId, IReadOnlySet<int> roomIds)
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        var project = await GetProjectForEditAsync(projectId);

        List<int> removed;

        await using (await distributedLockProvider.TryAcquireFairLockAsync(LockKeyHelper.GetAiProjectRoomsKey(tenantId, projectId)))
        {
            var linkedIds = await aiProjectRoomDao.GetRoomIdsAsync(tenantId, projectId);

            removed = [.. linkedIds.Where(roomIds.Contains)];
            if (removed.Count > 0)
            {
                await aiProjectRoomDao.RemoveRoomsAsync(tenantId, projectId, removed);
            }
        }

        if (removed.Count == 0)
        {
            return;
        }

        var rooms = await daoFactory.GetFolderDao<int>().GetFoldersAsync(removed).ToListAsync();
        await filesMessageService.SendAsync(MessageAction.RoomsUnlinkedFromAiProject, project, project.Title, string.Join(", ", rooms.Select(r => r.Title)));

        await socketManager.UpdateFolderAsync(project);

        await webhookManager.PublishAsync(WebhookTrigger.AgentUpdated, project);

        await NotifyRoomsUpdatedAsync(rooms);
    }

    public async Task<Profile> GetModelAsync(int projectId)
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        await GetProjectAsync(projectId);

        var profileId = await assignmentsStorage.ReadByTypeAsync(tenantId, ActionType.Chat, projectId);
        if (profileId is null)
        {
            return null;
        }

        return await profileReader.ReadByIdAsync(tenantId, profileId.Value);
    }

    public async Task<Profile> SetModelAsync(int projectId, Guid profileId)
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        var project = await GetProjectForEditAsync(projectId);

        var profile = await profileReader.ReadByIdAsync(tenantId, profileId);

        if (profile is null || profile.Capabilities is { } capabilities && capabilities != Capabilities.None && !capabilities.HasFlag(Capabilities.Chat))
        {
            throw new ArgumentException(FilesCommonResource.ErrorMessage_BadRequest, nameof(profileId));
        }

        if (await assignmentsStorage.ReadByTypeAsync(tenantId, ActionType.Chat, projectId) == profile.Id)
        {
            return profile;
        }

        await assignmentsStorage.UpsertManyAsync(tenantId, new Dictionary<ActionType, Guid> { [ActionType.Chat] = profile.Id }, projectId);

        await filesMessageService.SendAsync(MessageAction.AiProjectProfileAssigned, project, project.Title, profile.Name);

        await socketManager.UpdateFolderAsync(project);

        await webhookManager.PublishAsync(WebhookTrigger.AgentUpdated, project);

        return profile;
    }

    public async Task<ThreadFiles> GetThreadFilesAsync(int projectId, Guid threadId, ThreadFolderKind kind, OrderBy orderBy, string text, int offset, int count)
    {
        var project = await GetProjectAsync(projectId);
        var thread = await projectThreadsService.GetForReadAsync(projectId, threadId);

        var folderId = kind == ThreadFolderKind.Artifacts ? thread.ArtifactsFolderId : thread.AttachmentsFolderId;
        if (folderId is null)
        {
            return new ThreadFiles(null, [], 0);
        }

        orderBy ??= await filesSettingsHelper.GetDefaultOrder();

        var fileDao = daoFactory.GetFileDao<int>();
        var folderTask = daoFactory.GetFolderDao<int>().GetFolderAsync(folderId.Value);
        var totalTask = fileDao.GetFilesCountAsync(folderId.Value, FilterType.None, false, Guid.Empty, text, null, false);
        var files = await fileDao.GetFilesAsync(folderId.Value, orderBy, FilterType.None, false, Guid.Empty, text, null, false, offset: offset, count: count).ToListAsync();

        var folder = await folderTask ?? throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        var total = await totalTask;

        var listed = new List<File<int>>(files.Count);
        foreach (var file in files)
        {
            if (await fileConverter.IsConverting(file))
            {
                total--;
                continue;
            }

            file.ParentRoomType = project.FolderType;
            file.ParentRoomCreatedBy = project.CreateBy;
            listed.Add(file);
        }

        return new ThreadFiles(folder, listed, total);
    }

    /// <summary>
    /// Adds the address to the Knowledge room, queues the indexing of its page and returns the room with the stored website,
    /// or with null when the room already holds it. A website whose indexing could not be queued is returned <see cref="VectorizationStatus.Failed"/>,
    /// in the state its indexing left it in when the publish threw after delivering the event, or as it was stored when the
    /// failure could not be written. When the room was deleted before the website was stored, the website is marked deleted
    /// and the room is not found.
    /// </summary>
    public async Task<(Folder<int> Room, KnowledgeWebsite Website)> AddKnowledgeWebsiteAsync(int roomId, string url)
    {
        var room = await GetKnowledgeRoomAsync(roomId);

        if (!await fileSecurity.CanCreateWebsiteAsync(room))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }

        var address = KnowledgeWebsite.NormalizeUrl(url)
            ?? throw new ArgumentException(string.Format(FilesCommonResource.ErrorMessage_KnowledgeWebsiteInvalidUrl, KnowledgeWebsite.MaxUrlLength), nameof(url));

        var hostCheck = await urlValidator.ValidateAsync(address, new UrlValidationOptions { RequireHttps = false });
        if (hostCheck.Blacklisted || hostCheck.HostNotFound)
        {
            throw new ArgumentException(FilesCommonResource.ErrorMessage_KnowledgeWebsiteHostNotAllowed, nameof(url));
        }

        if (!hostCheck.IsValid)
        {
            throw new ArgumentException(FilesCommonResource.ErrorMessage_KnowledgeWebsiteHostNotChecked, nameof(url));
        }

        var tenantId = tenantManager.GetCurrentTenantId();
        var userId = authContext.CurrentAccount.ID;

        var website = await aiProjectRoomDao.AddKnowledgeWebsiteAsync(tenantId, room.Id, address, userId);
        if (website is null)
        {
            return (room, null);
        }

        if (await daoFactory.GetFolderDao<int>().GetFolderAsync(room.Id) is null)
        {
            await aiProjectRoomDao.DeleteKnowledgeWebsiteAsync(tenantId, room.Id, website.Id);
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        try
        {
            await filesMessageService.SendAsync(MessageAction.KnowledgeWebsiteAdded, room, room.Title, website.Id.ToString(CultureInfo.InvariantCulture), website.Url);
        }
        catch (Exception e)
        {
            logger.WarningKnowledgeWebsiteAuditNotWritten(e, room.Id, website.Id);
        }

        try
        {
            await socketManager.CreateKnowledgeWebsiteAsync(room, website.Id);
        }
        catch (Exception e)
        {
            logger.WarningKnowledgeWebsiteEventNotSent(e, room.Id, website.Id);
        }

        await NotifyRoomsUpdatedAsync([room]);

        List<KnowledgeWebsite> queued = [website];
        await QueueKnowledgeWebsitesVectorizationAsync(tenantId, room, queued);

        return (room, queued.FirstOrDefault() ?? website);
    }

    /// <summary>
    /// Queues the indexing of each of the websites of the Knowledge room that
    /// <see cref="VectorizationHelper.CanIndexKnowledgeWebsiteAgain"/> allows and skips the others. Returns the room with the
    /// websites, ordered by id, in the state the call left them in; a website deleted meanwhile is not in the answer, and one
    /// whose indexing could not be queued is <see cref="VectorizationStatus.Failed"/>, unless that could not be written.
    /// </summary>
    public async Task<(Folder<int> Room, List<KnowledgeWebsite> Websites)> RetryKnowledgeWebsitesVectorizationAsync(int roomId, IReadOnlySet<int> websiteIds)
    {
        var room = await GetKnowledgeRoomAsync(roomId);

        if (!await fileSecurity.CanCreateWebsiteAsync(room))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }

        var tenantId = tenantManager.GetCurrentTenantId();

        var websites = await aiProjectRoomDao.GetKnowledgeWebsitesByIdsAsync(tenantId, room.Id, websiteIds);
        if (websites.Count != websiteIds.Count)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_KnowledgeWebsiteNotFound);
        }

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
            await QueueRequeuedKnowledgeWebsitesAsync(tenantId, room, moved);
        }

        var reread = unchanged.Count == 0
            ? []
            : await aiProjectRoomDao.GetKnowledgeWebsitesByIdsAsync(tenantId, room.Id, unchanged);

        var skipped = websites.Where(w => !toIndex.Contains(w.Id));

        return (room, [.. moved.Concat(reread).Concat(skipped).OrderBy(w => w.Id)]);
    }

    /// <summary>
    /// Deletes the website of the Knowledge room. Whoever may delete any file of the room (the owner, a Room manager) may
    /// delete it, and so may its creator while they may create content in the room.
    /// </summary>
    public async Task DeleteKnowledgeWebsiteAsync(int roomId, int websiteId)
    {
        var room = await GetKnowledgeRoomAsync(roomId);

        if (!await fileSecurity.CanReadAsync(room))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_ReadFolder);
        }

        var tenantId = tenantManager.GetCurrentTenantId();

        var website = await aiProjectRoomDao.GetKnowledgeWebsiteAsync(tenantId, room.Id, websiteId)
            ?? throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_KnowledgeWebsiteNotFound);

        var mayDelete = await fileSecurity.CanEditRoomAsync(room) ||
            website.CreateBy == authContext.CurrentAccount.ID && await fileSecurity.CanCreateAsync(room);

        if (!mayDelete)
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        if (!await aiProjectRoomDao.DeleteKnowledgeWebsiteAsync(tenantId, room.Id, website.Id))
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_KnowledgeWebsiteNotFound);
        }

        try
        {
            await filesMessageService.SendAsync(MessageAction.KnowledgeWebsiteDeleted, room, room.Title, website.Id.ToString(CultureInfo.InvariantCulture), website.Url);
        }
        catch (Exception e)
        {
            logger.WarningKnowledgeWebsiteDeleteAuditNotWritten(e, room.Id, website.Id);
        }

        try
        {
            await socketManager.DeleteKnowledgeWebsiteAsync(room, website.Id);
        }
        catch (Exception e)
        {
            logger.WarningKnowledgeWebsiteEventNotSent(e, room.Id, website.Id);
        }

        await NotifyRoomsUpdatedAsync([room]);

        try
        {
            await eventBus.PublishAsync(new KnowledgeWebsiteVectorsDeletionIntegrationEvent(authContext.CurrentAccount.ID, tenantId)
            {
                WebsiteId = website.Id
            });
        }
        catch (Exception e)
        {
            logger.WarningKnowledgeWebsiteVectorsDeletionNotQueued(e, room.Id, website.Id);
        }
    }

    /// <summary>
    /// Returns the Knowledge room with one page of its websites whose address or page title holds <paramref name="text"/>,
    /// and their number.
    /// </summary>
    public async Task<(Folder<int> Room, List<KnowledgeWebsite> Websites, int Total)> GetKnowledgeWebsitesAsync(int roomId, int startIndex, int count, OrderBy orderBy, string text)
    {
        var room = await GetKnowledgeRoomAsync(roomId);

        if (!await fileSecurity.CanReadAsync(room))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_ReadFolder);
        }

        var tenantId = tenantManager.GetCurrentTenantId();

        var total = await aiProjectRoomDao.GetKnowledgeWebsitesTotalAsync(tenantId, room.Id, text, null, false);
        if (startIndex >= total)
        {
            return (room, [], total);
        }

        var websites = await aiProjectRoomDao.GetKnowledgeWebsitesAsync(tenantId, room.Id, text, null, false, orderBy, startIndex, count);

        return (room, websites, total);
    }

    /// <summary>
    /// Queues the indexing of each of the websites and leaves <paramref name="websites"/> in the state the call left them
    /// in, without the ones deleted meanwhile. The clients are told of all the websites that could not be queued at once.
    /// </summary>
    private async Task QueueKnowledgeWebsitesVectorizationAsync(int tenantId, Folder<int> room, List<KnowledgeWebsite> websites)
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

                (websites[i], var changed) = await FailKnowledgeWebsiteVectorizationAsync(tenantId, room, website);
                if (changed)
                {
                    failed.Add(websites[i]);
                }
            }
        }

        websites.RemoveAll(w => w is null);

        await NotifyKnowledgeWebsitesUpdatedAsync(room, failed);
    }

    private async Task QueueRequeuedKnowledgeWebsitesAsync(int tenantId, Folder<int> room, List<KnowledgeWebsite> websites)
    {
        await NotifyKnowledgeWebsitesUpdatedAsync(room, websites);

        await QueueKnowledgeWebsitesVectorizationAsync(tenantId, room, websites);
    }

    /// <summary>
    /// Writes that the indexing of the website failed and returns the website in the state it is in, and whether this call
    /// changed it: a publish that threw may have delivered its event, and the indexing may have ended. The website is null
    /// when it was deleted meanwhile.
    /// </summary>
    private async Task<(KnowledgeWebsite Website, bool Changed)> FailKnowledgeWebsiteVectorizationAsync(int tenantId, Folder<int> room, KnowledgeWebsite website)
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

    private async Task NotifyKnowledgeWebsitesUpdatedAsync(Folder<int> room, List<KnowledgeWebsite> websites)
    {
        if (websites.Count == 0)
        {
            return;
        }

        await SendKnowledgeWebsiteUpdatesAsync(room, websites);

        await NotifyRoomsUpdatedAsync([room]);
    }

    private async Task SendKnowledgeWebsiteUpdatesAsync(Folder<int> room, List<KnowledgeWebsite> websites)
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

    private async Task NotifyRoomsUpdatedAsync(List<Folder<int>> rooms)
    {
        foreach (var room in rooms)
        {
            try
            {
                await socketManager.UpdateFolderAsync(room);
            }
            catch (Exception e)
            {
                logger.WarningRoomUpdateEventNotSent(e, room.Id);
            }
        }
    }

    private async Task<List<RoomSkills>> BuildRoomSkillsAsync(int tenantId, List<Folder<int>> rooms)
    {
        if (rooms.Count == 0)
        {
            return [];
        }

        var skills = await skillDao.GetSkillsAsync(tenantId, rooms.Select(r => r.Id));

        return
        [
            .. rooms
                .OrderBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(r => r.Id)
                .Select(r => new RoomSkills(r, skills.GetValueOrDefault(r.Id) ?? []))
        ];
    }

    private async Task<Folder<int>> GetProjectAsync(int projectId)
    {
        var project = await daoFactory.GetFolderDao<int>().GetFolderAsync(projectId);
        if (project is not { FolderType: FolderType.AiProjectRoom })
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (!await fileSecurity.CanReadAsync(project))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_ReadFolder);
        }

        return project;
    }

    private async Task<Folder<int>> GetKnowledgeRoomAsync(int roomId)
    {
        var room = await daoFactory.GetFolderDao<int>().GetFolderAsync(roomId);
        if (room is not { FolderType: FolderType.KnowledgeRoom, RootFolderType: FolderType.AiHub })
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        return room;
    }

    private async Task<Folder<int>> GetProjectForEditAsync(int projectId)
    {
        var project = await GetProjectAsync(projectId);
        if (!await fileSecurity.CanEditRoomAsync(project))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_EditRoom);
        }

        return project;
    }

    private static void ThrowIfNotLinkable(List<int> roomIds)
    {
        if (roomIds.Count > 0)
        {
            throw new ArgumentException(string.Format(FilesCommonResource.ErrorMessage_AiProjectRoomsNotLinkable, string.Join(", ", roomIds)));
        }
    }

    private static void CheckLimit(Dictionary<int, FolderType> linked, List<Folder<int>> added, FolderType roomType, string message)
    {
        if (linked.Values.Count(t => t == roomType) + added.Count(r => r.FolderType == roomType) > MaxRoomsPerType)
        {
            throw new ArgumentException(string.Format(message, MaxRoomsPerType));
        }
    }
}
