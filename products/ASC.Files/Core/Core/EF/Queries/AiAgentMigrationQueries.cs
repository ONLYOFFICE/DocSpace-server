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
    public IAsyncEnumerable<int> LegacyAiAgentRoomIdsAsync(int tenantId, IEnumerable<int> parentIds)
    {
        return AiAgentMigrationQueries.LegacyAiAgentRoomIdsAsync(this, tenantId, parentIds);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFolder> LegacyAiAgentChildFoldersAsync(int tenantId, int roomId)
    {
        return AiAgentMigrationQueries.LegacyAiAgentChildFoldersAsync(this, tenantId, roomId);
    }

    [PreCompileQuery]
    public Task<DbFolder> LegacyAiAgentKnowledgeFolderAsync(int tenantId, int roomId)
    {
        return AiAgentMigrationQueries.LegacyAiAgentKnowledgeFolderAsync(this, tenantId, roomId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> LegacyAiAgentKnowledgeFileIdsAsync(int tenantId, int folderId)
    {
        return AiAgentMigrationQueries.LegacyAiAgentKnowledgeFileIdsAsync(this, tenantId, folderId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> LegacyAiAgentNestedFileIdsAsync(int tenantId, int folderId)
    {
        return AiAgentMigrationQueries.LegacyAiAgentNestedFileIdsAsync(this, tenantId, folderId);
    }

    [PreCompileQuery]
    public Task<int> TouchLegacyAiAgentSubtreeFilesAsync(int tenantId, int folderId, DateTime modifiedOn)
    {
        return AiAgentMigrationQueries.TouchLegacyAiAgentSubtreeFilesAsync(this, tenantId, folderId, modifiedOn);
    }

    [PreCompileQuery]
    public Task<int> TouchLegacyAiAgentSubtreeFoldersAsync(int tenantId, int folderId, DateTime modifiedOn)
    {
        return AiAgentMigrationQueries.TouchLegacyAiAgentSubtreeFoldersAsync(this, tenantId, folderId, modifiedOn);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> LegacyAiAgentSubtreeFolderIdsAsync(int tenantId, int folderId)
    {
        return AiAgentMigrationQueries.LegacyAiAgentSubtreeFolderIdsAsync(this, tenantId, folderId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> LegacyAiAgentSubtreeFileIdsAsync(int tenantId, int folderId)
    {
        return AiAgentMigrationQueries.LegacyAiAgentSubtreeFileIdsAsync(this, tenantId, folderId);
    }

    [PreCompileQuery]
    public Task<int> ClaimLegacyAiAgentRoomAsync(int tenantId, int roomId, string title, Guid modifiedBy, DateTime modifiedOn)
    {
        return AiAgentMigrationQueries.ClaimLegacyAiAgentRoomAsync(this, tenantId, roomId, title, modifiedBy, modifiedOn);
    }

    public Task<int> ResetLegacyAiAgentRoomSettingsAsync(int tenantId, int roomId)
    {
        return AiAgentMigrationQueries.ResetLegacyAiAgentRoomSettingsAsync(this, tenantId, roomId);
    }

    [PreCompileQuery]
    public Task<int> DeleteLegacyAiAgentKnowledgeFolderAsync(int tenantId, int folderId)
    {
        return AiAgentMigrationQueries.DeleteLegacyAiAgentKnowledgeFolderAsync(this, tenantId, folderId);
    }

    [PreCompileQuery]
    public Task<int> MoveLegacyAiAgentKnowledgeFilesAsync(int tenantId, IEnumerable<int> fileIds, int knowledgeFolderId, int roomId, DateTime modifiedOn)
    {
        return AiAgentMigrationQueries.MoveLegacyAiAgentKnowledgeFilesAsync(this, tenantId, fileIds, knowledgeFolderId, roomId, modifiedOn);
    }

    [PreCompileQuery]
    public Task<int> MoveLegacyAiAgentThreadsAsync(int tenantId, int roomId, int agentId)
    {
        return AiAgentMigrationQueries.MoveLegacyAiAgentThreadsAsync(this, tenantId, roomId, agentId);
    }

    [PreCompileQuery]
    public Task<int> MoveLegacyAiAgentAssignmentsAsync(int tenantId, int roomId, int agentId)
    {
        return AiAgentMigrationQueries.MoveLegacyAiAgentAssignmentsAsync(this, tenantId, roomId, agentId);
    }

    [PreCompileQuery]
    public Task<int> MoveLegacyAiAgentToolPrefsAsync(int tenantId, int roomId, int agentId)
    {
        return AiAgentMigrationQueries.MoveLegacyAiAgentToolPrefsAsync(this, tenantId, roomId, agentId);
    }

    [PreCompileQuery]
    public Task<int> MoveLegacyAiAgentMcpServersAsync(int tenantId, int roomId, int agentId)
    {
        return AiAgentMigrationQueries.MoveLegacyAiAgentMcpServersAsync(this, tenantId, roomId, agentId);
    }

    [PreCompileQuery]
    public Task<int> MoveLegacyAiAgentPreferencesAsync(int tenantId, int roomId, int agentId)
    {
        return AiAgentMigrationQueries.MoveLegacyAiAgentPreferencesAsync(this, tenantId, roomId, agentId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesSecurity> LegacyAiAgentMemberSharesAsync(int tenantId, int roomId)
    {
        return AiAgentMigrationQueries.LegacyAiAgentMemberSharesAsync(this, tenantId, roomId);
    }

    [PreCompileQuery]
    public Task<int> DeleteLegacyAiAgentRoomSharesAsync(int tenantId, int roomId)
    {
        return AiAgentMigrationQueries.DeleteLegacyAiAgentRoomSharesAsync(this, tenantId, roomId);
    }

    [PreCompileQuery]
    public Task<int> DeleteLegacyAiAgentFileSharesAsync(int tenantId, IEnumerable<int> fileIds)
    {
        return AiAgentMigrationQueries.DeleteLegacyAiAgentFileSharesAsync(this, tenantId, fileIds);
    }

    [PreCompileQuery]
    public Task<int> MoveLegacyAiAgentTagLinksAsync(int tenantId, string roomId, string agentId, IEnumerable<TagType> tagTypes)
    {
        return AiAgentMigrationQueries.MoveLegacyAiAgentTagLinksAsync(this, tenantId, roomId, agentId, tagTypes);
    }

    [PreCompileQuery]
    public Task<int> DeleteLegacyAiAgentTagLinksAsync(int tenantId, string roomId, IEnumerable<TagType> tagTypes)
    {
        return AiAgentMigrationQueries.DeleteLegacyAiAgentTagLinksAsync(this, tenantId, roomId, tagTypes);
    }
}

static file class AiAgentMigrationQueries
{
    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IAsyncEnumerable<int>> LegacyAiAgentRoomIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> parentIds) =>
                ctx.Folders
                    .Where(f => f.TenantId == tenantId && parentIds.Contains(f.ParentId) && f.FolderType == FolderType.LegacyAiRoom)
                    .Select(f => f.Id));

    public static readonly Func<FilesDbContext, int, int, IAsyncEnumerable<DbFolder>> LegacyAiAgentChildFoldersAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId) =>
                ctx.Folders
                    .AsNoTracking()
                    .Where(f => f.TenantId == tenantId && f.ParentId == roomId));

    public static readonly Func<FilesDbContext, int, int, Task<DbFolder>> LegacyAiAgentKnowledgeFolderAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId) =>
                ctx.Folders
                    .AsNoTracking()
                    .Where(f => f.TenantId == tenantId && f.ParentId == roomId && f.FolderType == FolderType.LegacyKnowledge)
                    .OrderBy(f => f.Id)
                    .FirstOrDefault());

    public static readonly Func<FilesDbContext, int, int, IAsyncEnumerable<int>> LegacyAiAgentKnowledgeFileIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int folderId) =>
                ctx.Files
                    .Where(f => f.TenantId == tenantId && f.ParentId == folderId)
                    .Select(f => f.Id)
                    .Distinct());

    public static readonly Func<FilesDbContext, int, int, IAsyncEnumerable<int>> LegacyAiAgentNestedFileIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int folderId) =>
                ctx.Files
                    .Where(f => f.TenantId == tenantId &&
                                ctx.Tree.Any(t => t.ParentId == folderId && t.FolderId == f.ParentId && t.Level > 0))
                    .Select(f => f.Id)
                    .Distinct());

    // Not precompiled on purpose: ExecuteUpdate does not translate inside EF.CompileAsyncQuery.
    public static readonly Func<FilesDbContext, int, int, DateTime, Task<int>> TouchLegacyAiAgentSubtreeFilesAsync =
        (FilesDbContext ctx, int tenantId, int folderId, DateTime modifiedOn) =>
            ctx.Files
                .Where(f => f.TenantId == tenantId && (f.CurrentVersion || f.Version == 1) && ctx.Tree.Any(t => t.ParentId == folderId && t.FolderId == f.ParentId))
                .ExecuteUpdateAsync(f => f.SetProperty(p => p.ModifiedOn, modifiedOn));

    // Not precompiled on purpose: ExecuteUpdate does not translate inside EF.CompileAsyncQuery.
    public static readonly Func<FilesDbContext, int, int, DateTime, Task<int>> TouchLegacyAiAgentSubtreeFoldersAsync =
        (FilesDbContext ctx, int tenantId, int folderId, DateTime modifiedOn) =>
            ctx.Folders
                .Where(f => f.TenantId == tenantId && f.Id != folderId && ctx.Tree.Any(t => t.ParentId == folderId && t.FolderId == f.Id))
                .ExecuteUpdateAsync(f => f.SetProperty(p => p.ModifiedOn, modifiedOn));

    public static readonly Func<FilesDbContext, int, int, IAsyncEnumerable<int>> LegacyAiAgentSubtreeFolderIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int folderId) =>
                ctx.Folders
                    .Where(f => f.TenantId == tenantId && f.Id != folderId && ctx.Tree.Any(t => t.ParentId == folderId && t.FolderId == f.Id))
                    .Select(f => f.Id));

    public static readonly Func<FilesDbContext, int, int, IAsyncEnumerable<int>> LegacyAiAgentSubtreeFileIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int folderId) =>
                ctx.Files
                    .Where(f => f.TenantId == tenantId && ctx.Tree.Any(t => t.ParentId == folderId && t.FolderId == f.ParentId))
                    .Select(f => f.Id)
                    .Distinct());

    // Not precompiled on purpose: ExecuteUpdate does not translate inside EF.CompileAsyncQuery.
    // The type in the predicate makes the statement the claim of the conversion: it changes no row once
    // the room is no longer an agent, whoever converted it.
    public static readonly Func<FilesDbContext, int, int, string, Guid, DateTime, Task<int>> ClaimLegacyAiAgentRoomAsync =
        (FilesDbContext ctx, int tenantId, int roomId, string title, Guid modifiedBy, DateTime modifiedOn) =>
            ctx.Folders
                .Where(f => f.TenantId == tenantId && f.Id == roomId && f.FolderType == FolderType.LegacyAiRoom)
                .ExecuteUpdateAsync(f => f
                    .SetProperty(p => p.FolderType, FolderType.KnowledgeBase)
                    .SetProperty(p => p.Title, p => title ?? p.Title)
                    .SetProperty(p => p.ModifiedBy, modifiedBy)
                    .SetProperty(p => p.ModifiedOn, modifiedOn));

    public static readonly Func<FilesDbContext, int, int, Task<int>> ResetLegacyAiAgentRoomSettingsAsync =
        (FilesDbContext ctx, int tenantId, int roomId) =>
            ctx.RoomSettings
                .Where(s => s.TenantId == tenantId && s.RoomId == roomId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.Private, false)
                    .SetProperty(p => p.SendFormToExternalDB, false)
                    .SetProperty(p => p.SaveFormAsXLSX, false)
                    .SetProperty(p => p.Indexing, false)
                    .SetProperty(p => p.DenyDownload, false)
                    .SetProperty(p => p.Lifetime, (DbRoomDataLifetime)null)
                    .SetProperty(p => p.Watermark, (DbRoomWatermark)null));

    public static readonly Func<FilesDbContext, int, int, Task<int>> DeleteLegacyAiAgentKnowledgeFolderAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int folderId) =>
                ctx.Folders
                    .Where(f => f.TenantId == tenantId && f.Id == folderId && f.FolderType == FolderType.LegacyKnowledge)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, int, int, DateTime, Task<int>> MoveLegacyAiAgentKnowledgeFilesAsync =
        (FilesDbContext ctx, int tenantId, IEnumerable<int> fileIds, int knowledgeFolderId, int roomId, DateTime modifiedOn) =>
            ctx.Files
                .Where(f => f.TenantId == tenantId && fileIds.Contains(f.Id) && f.ParentId == knowledgeFolderId)
                .ExecuteUpdateAsync(f => f
                    .SetProperty(p => p.ParentId, roomId)
                    .SetProperty(p => p.ModifiedOn, p => p.CurrentVersion || p.Version == 1 ? modifiedOn : p.ModifiedOn));

    // Not precompiled on purpose: ExecuteUpdate does not translate inside EF.CompileAsyncQuery.
    public static readonly Func<FilesDbContext, int, int, int, Task<int>> MoveLegacyAiAgentThreadsAsync =
        (FilesDbContext ctx, int tenantId, int roomId, int agentId) =>
            ctx.Threads
                .Where(x => x.TenantId == tenantId && x.EntryId == roomId)
                .ExecuteUpdateAsync(x => x.SetProperty(y => y.EntryId, agentId));

    // Not precompiled on purpose: ExecuteUpdate does not translate inside EF.CompileAsyncQuery.
    public static readonly Func<FilesDbContext, int, int, int, Task<int>> MoveLegacyAiAgentAssignmentsAsync =
        (FilesDbContext ctx, int tenantId, int roomId, int agentId) =>
            ctx.Assignments
                .Where(x => x.TenantId == tenantId && x.EntryId == roomId)
                .ExecuteUpdateAsync(x => x.SetProperty(y => y.EntryId, agentId));

    // Not precompiled on purpose: ExecuteUpdate does not translate inside EF.CompileAsyncQuery.
    public static readonly Func<FilesDbContext, int, int, int, Task<int>> MoveLegacyAiAgentToolPrefsAsync =
        (FilesDbContext ctx, int tenantId, int roomId, int agentId) =>
            ctx.ToolPrefs
                .Where(x => x.TenantId == tenantId && x.EntryId == roomId)
                .ExecuteUpdateAsync(x => x.SetProperty(y => y.EntryId, agentId));

    // Not precompiled on purpose: ExecuteUpdate does not translate inside EF.CompileAsyncQuery.
    public static readonly Func<FilesDbContext, int, int, int, Task<int>> MoveLegacyAiAgentMcpServersAsync =
        (FilesDbContext ctx, int tenantId, int roomId, int agentId) =>
            ctx.McpServers
                .Where(x => x.TenantId == tenantId && x.EntryId == roomId)
                .ExecuteUpdateAsync(x => x.SetProperty(y => y.EntryId, agentId));

    // Not precompiled on purpose: ExecuteUpdate does not translate inside EF.CompileAsyncQuery.
    public static readonly Func<FilesDbContext, int, int, int, Task<int>> MoveLegacyAiAgentPreferencesAsync =
        (FilesDbContext ctx, int tenantId, int roomId, int agentId) =>
            ctx.Preferences
                .Where(x => x.TenantId == tenantId && x.EntryId == roomId)
                .ExecuteUpdateAsync(x => x.SetProperty(y => y.EntryId, agentId));

    public static readonly Func<FilesDbContext, int, int, IAsyncEnumerable<DbFilesSecurity>> LegacyAiAgentMemberSharesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId) =>
                ctx.Security
                    .AsNoTracking()
                    .Where(s => s.TenantId == tenantId && s.EntryType == FileEntryType.Folder && s.InternalEntryId == roomId)
                    .Where(s => s.SubjectType == SubjectType.User || s.SubjectType == SubjectType.Group));

    public static readonly Func<FilesDbContext, int, int, Task<int>> DeleteLegacyAiAgentRoomSharesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId) =>
                ctx.Security
                    .Where(s => s.TenantId == tenantId && s.EntryType == FileEntryType.Folder && s.InternalEntryId == roomId)
                    .Where(s => !((s.SubjectType == SubjectType.User || s.SubjectType == SubjectType.Group)
                                  && (s.Share == FileShare.RoomManager || s.Share == FileShare.ContentCreator)))
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, Task<int>> DeleteLegacyAiAgentFileSharesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> fileIds) =>
                ctx.Security
                    .Where(s => s.TenantId == tenantId && s.EntryType == FileEntryType.File && fileIds.Contains(s.InternalEntryId))
                    .ExecuteDelete());

    // Not precompiled on purpose: ExecuteUpdate does not translate inside EF.CompileAsyncQuery.
    public static readonly Func<FilesDbContext, int, string, string, IEnumerable<TagType>, Task<int>> MoveLegacyAiAgentTagLinksAsync =
        (FilesDbContext ctx, int tenantId, string roomId, string agentId, IEnumerable<TagType> tagTypes) =>
            ctx.TagLink
                .Where(l => l.TenantId == tenantId && l.EntryType == FileEntryType.Folder && l.EntryId == roomId)
                .Where(l => ctx.Tag.Any(t => t.TenantId == tenantId && t.Id == l.TagId && tagTypes.Contains(t.Type)))
                .ExecuteUpdateAsync(l => l.SetProperty(p => p.EntryId, agentId));

    public static readonly Func<FilesDbContext, int, string, IEnumerable<TagType>, Task<int>> DeleteLegacyAiAgentTagLinksAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, string roomId, IEnumerable<TagType> tagTypes) =>
                ctx.TagLink
                    .Where(l => l.TenantId == tenantId && l.EntryType == FileEntryType.Folder && l.EntryId == roomId)
                    .Where(l => ctx.Tag.Any(t => t.TenantId == tenantId && t.Id == l.TagId && tagTypes.Contains(t.Type)))
                    .ExecuteDelete());
}
