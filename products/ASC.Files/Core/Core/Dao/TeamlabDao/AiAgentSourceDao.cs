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

namespace ASC.Files.Core.Data;

[Scope]
public class AiAgentSourceDao(IDbContextFactory<FilesDbContext> dbContextFactory, FolderMapper folderMapper)
{
    public async Task<List<int>> GetRoomIdsAsync(int tenantId, int agentId)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.AiAgentSourceIdsAsync(tenantId, agentId).ToListAsync();
    }

    public async Task<Dictionary<int, FolderType>> GetLinkedRoomsAsync(int tenantId, int agentId, int roomsFolderId)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.AiAgentLinkedRoomsAsync(tenantId, agentId, roomsFolderId).ToDictionaryAsync(f => f.Id, f => f.FolderType);
    }

    public async Task<List<AiAgentLinkedRoom>> GetLinkedRoomsAsync(int tenantId, IEnumerable<int> agentIds, int roomsFolderId)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.AiAgentsLinkedRoomsAsync(tenantId, agentIds, roomsFolderId).ToListAsync();
    }

    public async Task<Dictionary<int, FolderType>> GetLinkableRoomsAsync(int tenantId, int roomsFolderId, IEnumerable<int> roomIds)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.AiAgentLinkableRoomsAsync(tenantId, roomsFolderId, roomIds).ToDictionaryAsync(f => f.Id, f => f.FolderType);
    }

    public async Task<Dictionary<int, int>> GetAgentsCountsAsync(int tenantId, IEnumerable<int> roomIds)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.AiRoomAgentsCountsAsync(tenantId, roomIds).ToDictionaryAsync(r => r.RoomId, r => r.Count);
    }

    public async Task<List<AiRoomVectorizationStatus>> GetVectorizationStatusesAsync(int tenantId, IEnumerable<int> roomIds)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.AiRoomsVectorizationStatusesAsync(tenantId, roomIds).ToListAsync();
    }

    public async Task<List<Folder<int>>> GetAgentsAsync(int tenantId, int roomId, int roomsFolderId, Guid userId, int offset, int count)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.AiRoomAgentsAsync(tenantId, roomId, roomsFolderId, userId, offset, count)
            .Select(folderMapper.MapDbFolderQueryToDbFolderInternal)
            .ToListAsync();
    }

    public async Task<int> GetAgentsTotalAsync(int tenantId, int roomId, int roomsFolderId, Guid userId)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.AiRoomAgentsTotalAsync(tenantId, roomId, roomsFolderId, userId);
    }

    public async Task AddRoomsAsync(int tenantId, int agentId, IEnumerable<int> roomIds)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        filesDbContext.AiAgentSources.AddRange(roomIds.Select(roomId => new DbFilesAiAgentSource
        {
            TenantId = tenantId,
            AgentId = agentId,
            RoomId = roomId
        }));

        await filesDbContext.SaveChangesAsync();
    }

    public async Task RemoveRoomsAsync(int tenantId, int agentId, IEnumerable<int> roomIds)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        await filesDbContext.DeleteAiAgentSourcesAsync(tenantId, agentId, roomIds);
    }
}
