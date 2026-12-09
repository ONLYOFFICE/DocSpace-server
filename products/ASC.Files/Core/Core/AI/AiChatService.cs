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
public class AiChatService(
    IDaoFactory daoFactory,
    AiAgentSourceDao aiAgentSourceDao,
    SkillDao skillDao,
    AssignmentsStorage assignmentsStorage,
    AiAgentThreadsService agentThreadsService,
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
    ILogger<AiChatService> logger)
{
    public const int MaxRoomsPerType = 20;

    public async Task<List<Folder<int>>> GetSourcesAsync(int agentId)
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        await GetAgentAsync(agentId);

        var linked = await aiAgentSourceDao.GetLinkedRoomsAsync(tenantId, agentId, await globalFolderHelper.GetFolderAiChatAsync());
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
            .Where(r => r is { IsRoom: true, FolderType: FolderType.SkillSet, RootFolderType: FolderType.AiChat })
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
        if (room is not { FolderType: FolderType.SkillSet or FolderType.AiAgent, RootFolderType: FolderType.AiChat })
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (!await fileSecurity.CanReadAsync(room))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_ReadFolder);
        }

        if (room.FolderType == FolderType.SkillSet)
        {
            return await BuildRoomSkillsAsync(tenantId, [room]);
        }

        var linked = await aiAgentSourceDao.GetLinkedRoomsAsync(tenantId, roomId, await globalFolderHelper.GetFolderAiChatAsync());
        var roomIds = linked.Where(r => r.Value == FolderType.SkillSet).Select(r => r.Key).ToList();
        if (roomIds.Count == 0)
        {
            return [];
        }

        var rooms = await daoFactory.GetFolderDao<int>().GetFoldersAsync(roomIds).ToListAsync();

        return await BuildRoomSkillsAsync(tenantId, rooms);
    }

    public async Task<(List<Folder<int>> Agents, int Total)> GetRoomAgentsAsync(int roomId, int startIndex, int count)
    {
        var tenantId = tenantManager.GetCurrentTenantId();

        var room = await daoFactory.GetFolderDao<int>().GetFolderAsync(roomId);
        if (room is not { FolderType: FolderType.KnowledgeBase or FolderType.SkillSet, RootFolderType: FolderType.AiChat })
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (!await fileSecurity.CanReadAsync(room))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_ReadFolder);
        }

        var roomsFolderId = await globalFolderHelper.GetFolderAiChatAsync();
        var userId = authContext.CurrentAccount.ID;

        var total = await aiAgentSourceDao.GetAgentsTotalAsync(tenantId, roomId, roomsFolderId, userId);
        if (startIndex >= total)
        {
            return ([], total);
        }

        var agents = await aiAgentSourceDao.GetAgentsAsync(tenantId, roomId, roomsFolderId, userId, startIndex, count);

        return (agents, total);
    }

    public async Task LinkSourcesAsync(int agentId, IReadOnlySet<int> roomIds)
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        var agent = await GetAgentForEditAsync(agentId);
        var roomsFolderId = await globalFolderHelper.GetFolderAiChatAsync();

        var linkable = await aiAgentSourceDao.GetLinkableRoomsAsync(tenantId, roomsFolderId, roomIds);
        ThrowIfNotLinkable([.. roomIds.Where(id => !linkable.ContainsKey(id))]);

        var rooms = await daoFactory.GetFolderDao<int>().GetFoldersAsync(linkable.Keys).ToListAsync();

        var readableIds = await fileSecurity.FilterReadAsync(rooms.ToAsyncEnumerable())
            .Where(r => r.ShareRecord is not { SubjectType: SubjectType.AiAgent })
            .Select(r => r.Id)
            .ToHashSetAsync();

        ThrowIfNotLinkable([.. roomIds.Where(id => !readableIds.Contains(id))]);

        List<Folder<int>> added;

        await using (await distributedLockProvider.TryAcquireFairLockAsync(LockKeyHelper.GetAiAgentSourcesKey(tenantId, agentId)))
        {
            var linked = await aiAgentSourceDao.GetLinkedRoomsAsync(tenantId, agentId, roomsFolderId);

            added = [.. rooms.Where(r => !linked.ContainsKey(r.Id))];

            CheckLimit(linked, added, FolderType.SkillSet, FilesCommonResource.ErrorMessage_AiAgentSkillSetsLimit);
            CheckLimit(linked, added, FolderType.KnowledgeBase, FilesCommonResource.ErrorMessage_AiAgentKnowledgeBasesLimit);

            if (added.Count > 0)
            {
                await aiAgentSourceDao.AddRoomsAsync(tenantId, agentId, added.Select(r => r.Id));
            }
        }

        if (added.Count == 0)
        {
            return;
        }

        await filesMessageService.SendAsync(MessageAction.RoomsLinkedToAiAgent, agent, agent.Title, string.Join(", ", added.Select(r => r.Title)));

        await socketManager.UpdateFolderAsync(agent);

        await webhookManager.PublishAsync(WebhookTrigger.AgentUpdated, agent);

        await NotifyRoomsUpdatedAsync(added);
    }

    public async Task UnlinkSourcesAsync(int agentId, IReadOnlySet<int> roomIds)
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        var agent = await GetAgentForEditAsync(agentId);

        List<int> removed;

        await using (await distributedLockProvider.TryAcquireFairLockAsync(LockKeyHelper.GetAiAgentSourcesKey(tenantId, agentId)))
        {
            var linkedIds = await aiAgentSourceDao.GetRoomIdsAsync(tenantId, agentId);

            removed = [.. linkedIds.Where(roomIds.Contains)];
            if (removed.Count > 0)
            {
                await aiAgentSourceDao.RemoveRoomsAsync(tenantId, agentId, removed);
            }
        }

        if (removed.Count == 0)
        {
            return;
        }

        var rooms = await daoFactory.GetFolderDao<int>().GetFoldersAsync(removed).ToListAsync();
        await filesMessageService.SendAsync(MessageAction.RoomsUnlinkedFromAiAgent, agent, agent.Title, string.Join(", ", rooms.Select(r => r.Title)));

        await socketManager.UpdateFolderAsync(agent);

        await webhookManager.PublishAsync(WebhookTrigger.AgentUpdated, agent);

        await NotifyRoomsUpdatedAsync(rooms);
    }

    public async Task<Profile> GetModelAsync(int agentId)
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        await GetAgentAsync(agentId);

        var profileId = await assignmentsStorage.ReadByTypeAsync(tenantId, ActionType.Chat, agentId);
        if (profileId is null)
        {
            return null;
        }

        return await profileReader.ReadByIdAsync(tenantId, profileId.Value);
    }

    public async Task<Profile> SetModelAsync(int agentId, Guid profileId)
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        var agent = await GetAgentForEditAsync(agentId);

        var profile = await profileReader.ReadByIdAsync(tenantId, profileId);

        if (profile is null || profile.Capabilities is { } capabilities && capabilities != Capabilities.None && !capabilities.HasFlag(Capabilities.Chat))
        {
            throw new ArgumentException(FilesCommonResource.ErrorMessage_BadRequest, nameof(profileId));
        }

        if (await assignmentsStorage.ReadByTypeAsync(tenantId, ActionType.Chat, agentId) == profile.Id)
        {
            return profile;
        }

        await assignmentsStorage.UpsertManyAsync(tenantId, new Dictionary<ActionType, Guid> { [ActionType.Chat] = profile.Id }, agentId);

        await filesMessageService.SendAsync(MessageAction.AiAgentModelChanged, agent, agent.Title, profile.Name);

        await socketManager.UpdateFolderAsync(agent);

        await webhookManager.PublishAsync(WebhookTrigger.AgentUpdated, agent);

        return profile;
    }

    public async Task<ThreadFiles> GetThreadFilesAsync(int agentId, Guid threadId, ThreadFolderKind kind, OrderBy orderBy, string text, int offset, int count)
    {
        var agent = await GetAgentAsync(agentId);
        var thread = await agentThreadsService.GetForReadAsync(agentId, threadId);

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

            file.ParentRoomType = agent.FolderType;
            file.ParentRoomCreatedBy = agent.CreateBy;
            listed.Add(file);
        }

        return new ThreadFiles(folder, listed, total);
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

    private async Task<Folder<int>> GetAgentAsync(int agentId)
    {
        var agent = await daoFactory.GetFolderDao<int>().GetFolderAsync(agentId);
        if (agent is not { FolderType: FolderType.AiAgent })
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (!await fileSecurity.CanReadAsync(agent))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_ReadFolder);
        }

        return agent;
    }

    private async Task<Folder<int>> GetAgentForEditAsync(int agentId)
    {
        var agent = await GetAgentAsync(agentId);
        if (!await fileSecurity.CanEditRoomAsync(agent))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_EditRoom);
        }

        return agent;
    }

    private static void ThrowIfNotLinkable(List<int> roomIds)
    {
        if (roomIds.Count > 0)
        {
            throw new ArgumentException(string.Format(FilesCommonResource.ErrorMessage_AiAgentRoomsNotLinkable, string.Join(", ", roomIds)));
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
