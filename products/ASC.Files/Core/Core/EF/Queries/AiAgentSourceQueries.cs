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


namespace ASC.Files.Core.EF;

public partial class FilesDbContext
{
    [PreCompileQuery]
    public IAsyncEnumerable<int> AiAgentSourceIdsAsync(int tenantId, int agentId)
    {
        return AiAgentSourceQueries.AiAgentSourceIdsAsync(this, tenantId, agentId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFolder> AiAgentLinkedRoomsAsync(int tenantId, int agentId, int roomsFolderId)
    {
        return AiAgentSourceQueries.AiAgentLinkedRoomsAsync(this, tenantId, agentId, roomsFolderId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<AiAgentLinkedRoom> AiAgentsLinkedRoomsAsync(int tenantId, IEnumerable<int> agentIds, int roomsFolderId)
    {
        return AiAgentSourceQueries.AiAgentsLinkedRoomsAsync(this, tenantId, agentIds, roomsFolderId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFolder> AiAgentLinkableRoomsAsync(int tenantId, int roomsFolderId, IEnumerable<int> roomIds)
    {
        return AiAgentSourceQueries.AiAgentLinkableRoomsAsync(this, tenantId, roomsFolderId, roomIds);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<AiRoomAgentsCount> AiRoomAgentsCountsAsync(int tenantId, IEnumerable<int> roomIds)
    {
        return AiAgentSourceQueries.AiRoomAgentsCountsAsync(this, tenantId, roomIds);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<AiRoomVectorizationStatus> AiRoomsVectorizationStatusesAsync(int tenantId, IEnumerable<int> roomIds)
    {
        return AiAgentSourceQueries.AiRoomsVectorizationStatusesAsync(this, tenantId, roomIds);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFolderQuery> AiRoomAgentsAsync(int tenantId, int roomId, int roomsFolderId, Guid userId, int offset, int count)
    {
        return AiAgentSourceQueries.AiRoomAgentsAsync(this, tenantId, roomId, roomsFolderId, userId, offset, count);
    }

    [PreCompileQuery]
    public Task<int> AiRoomAgentsTotalAsync(int tenantId, int roomId, int roomsFolderId, Guid userId)
    {
        return AiAgentSourceQueries.AiRoomAgentsTotalAsync(this, tenantId, roomId, roomsFolderId, userId);
    }

    [PreCompileQuery]
    public Task<int> DeleteAiAgentSourcesAsync(int tenantId, int agentId, IEnumerable<int> roomIds)
    {
        return AiAgentSourceQueries.DeleteAiAgentSourcesAsync(this, tenantId, agentId, roomIds);
    }

    [PreCompileQuery]
    public Task<int> DeleteAiAgentSourcesByRoomAsync(int tenantId, int roomId)
    {
        return AiAgentSourceQueries.DeleteAiAgentSourcesByRoomAsync(this, tenantId, roomId);
    }

    [PreCompileQuery]
    public Task<int> DeleteAiAgentSourcesByAgentAsync(int tenantId, int agentId)
    {
        return AiAgentSourceQueries.DeleteAiAgentSourcesByAgentAsync(this, tenantId, agentId);
    }
}

public class AiRoomAgentsCount
{
    public int RoomId { get; init; }
    public int Count { get; init; }
}

public class AiRoomVectorizationStatus
{
    public int RoomId { get; init; }
    public VectorizationStatus Status { get; init; }
}

public class AiAgentLinkedRoom
{
    public int AgentId { get; init; }
    public int RoomId { get; init; }
    public string Title { get; init; }
    public FolderType FolderType { get; init; }
}

static file class AiAgentSourceQueries
{
    public static readonly Func<FilesDbContext, int, IEnumerable<int>, int, IAsyncEnumerable<AiAgentLinkedRoom>> AiAgentsLinkedRoomsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> agentIds, int roomsFolderId) =>
                ctx.AiAgentSources
                    .Where(r => r.TenantId == tenantId && agentIds.Contains(r.AgentId))
                    .Join(ctx.Folders, r => new { r.TenantId, Id = r.RoomId }, f => new { f.TenantId, f.Id }, (r, f) => new { r.AgentId, Folder = f })
                    .Where(x => x.Folder.ParentId == roomsFolderId && (x.Folder.FolderType == FolderType.SkillSet || x.Folder.FolderType == FolderType.KnowledgeBase))
                    .Select(x => new AiAgentLinkedRoom
                    {
                        AgentId = x.AgentId,
                        RoomId = x.Folder.Id,
                        Title = x.Folder.Title,
                        FolderType = x.Folder.FolderType
                    }));

    public static readonly Func<FilesDbContext, int, int, IAsyncEnumerable<int>> AiAgentSourceIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int agentId) =>
                ctx.AiAgentSources
                    .Where(r => r.TenantId == tenantId && r.AgentId == agentId)
                    .Select(r => r.RoomId));

    public static readonly Func<FilesDbContext, int, int, int, IAsyncEnumerable<DbFolder>> AiAgentLinkedRoomsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int agentId, int roomsFolderId) =>
                ctx.AiAgentSources
                    .Where(r => r.TenantId == tenantId && r.AgentId == agentId)
                    .Join(ctx.Folders, r => new { r.TenantId, Id = r.RoomId }, f => new { f.TenantId, f.Id }, (_, f) => f)
                    .Where(f => f.ParentId == roomsFolderId && (f.FolderType == FolderType.SkillSet || f.FolderType == FolderType.KnowledgeBase)));

    public static readonly Func<FilesDbContext, int, int, IEnumerable<int>, IAsyncEnumerable<DbFolder>> AiAgentLinkableRoomsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomsFolderId, IEnumerable<int> roomIds) =>
                ctx.Folders
                    .Where(f => f.TenantId == tenantId && f.ParentId == roomsFolderId && roomIds.Contains(f.Id))
                    .Where(f => f.FolderType == FolderType.SkillSet || f.FolderType == FolderType.KnowledgeBase));

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IAsyncEnumerable<AiRoomAgentsCount>> AiRoomAgentsCountsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> roomIds) =>
                ctx.AiAgentSources
                    .Where(r => r.TenantId == tenantId && roomIds.Contains(r.RoomId))
                    .GroupBy(r => r.RoomId)
                    .Select(g => new AiRoomAgentsCount { RoomId = g.Key, Count = g.Count() }));

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IAsyncEnumerable<AiRoomVectorizationStatus>> AiRoomsVectorizationStatusesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> roomIds) =>
                ctx.Files
                    .Where(f => f.TenantId == tenantId && f.CurrentVersion && roomIds.Contains(f.ParentId))
                    .Join(ctx.FileVectorization,
                        f => new { f.TenantId, FileId = f.Id },
                        v => new { v.TenantId, v.FileId },
                        (f, v) => new { f.ParentId, v.Status, v.DeletedOn })
                    .Where(x => x.DeletedOn == null)
                    .GroupBy(x => new { x.ParentId, x.Status })
                    .Select(g => new AiRoomVectorizationStatus { RoomId = g.Key.ParentId, Status = g.Key.Status }));

    public static readonly Func<FilesDbContext, int, int, int, Guid, int, int, IAsyncEnumerable<DbFolderQuery>> AiRoomAgentsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, int roomsFolderId, Guid userId, int offset, int count) =>
                ctx.AiAgentSources
                    .Where(r => r.TenantId == tenantId && r.RoomId == roomId)
                    .Join(ctx.Folders, r => new { r.TenantId, Id = r.AgentId }, f => new { f.TenantId, f.Id }, (_, f) => f)
                    .Where(f => f.FolderType == FolderType.AiAgent && f.ParentId == roomsFolderId)
                    .Join(ctx.Folders,
                        f => new { f.TenantId, Id = f.ParentId },
                        root => new { root.TenantId, root.Id },
                        (f, root) => new { Folder = f, Root = root })
                    .GroupJoin(ctx.RoomSettings,
                        x => new { x.Folder.TenantId, RoomId = x.Folder.Id },
                        rs => new { rs.TenantId, rs.RoomId },
                        (x, settings) => new { x.Folder, x.Root, settings })
                    .SelectMany(x => x.settings.DefaultIfEmpty(), (x, rs) => new { x.Folder, x.Root, Settings = rs })
                    .Where(x => x.Folder.CreateBy == userId || ctx.Security.Any(s =>
                        s.TenantId == x.Folder.TenantId &&
                        s.InternalEntryId == x.Folder.Id &&
                        s.EntryType == FileEntryType.Folder &&
                        s.Subject == userId &&
                        s.Share != FileShare.Restrict))
                    .OrderBy(x => x.Folder.Title)
                    .ThenBy(x => x.Folder.Id)
                    .Skip(offset)
                    .Take(count)
                    .Select(x => new DbFolderQuery
                    {
                        Folder = x.Folder,
                        Root = x.Root,
                        Settings = x.Settings
                    }));

    public static readonly Func<FilesDbContext, int, int, int, Guid, Task<int>> AiRoomAgentsTotalAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, int roomsFolderId, Guid userId) =>
                ctx.AiAgentSources
                    .Where(r => r.TenantId == tenantId && r.RoomId == roomId)
                    .Join(ctx.Folders, r => new { r.TenantId, Id = r.AgentId }, f => new { f.TenantId, f.Id }, (_, f) => f)
                    .Where(f => f.FolderType == FolderType.AiAgent && f.ParentId == roomsFolderId)
                    .Count(f => f.CreateBy == userId || ctx.Security.Any(s =>
                        s.TenantId == f.TenantId &&
                        s.InternalEntryId == f.Id &&
                        s.EntryType == FileEntryType.Folder &&
                        s.Subject == userId &&
                        s.Share != FileShare.Restrict)));

    public static readonly Func<FilesDbContext, int, int, IEnumerable<int>, Task<int>> DeleteAiAgentSourcesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int agentId, IEnumerable<int> roomIds) =>
                ctx.AiAgentSources
                    .Where(r => r.TenantId == tenantId && r.AgentId == agentId && roomIds.Contains(r.RoomId))
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, int, Task<int>> DeleteAiAgentSourcesByRoomAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId) =>
                ctx.AiAgentSources
                    .Where(r => r.TenantId == tenantId && r.RoomId == roomId)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, int, Task<int>> DeleteAiAgentSourcesByAgentAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int agentId) =>
                ctx.AiAgentSources
                    .Where(r => r.TenantId == tenantId && r.AgentId == agentId)
                    .ExecuteDelete());
}
