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
public class AiProjectRoomDao(IDbContextFactory<FilesDbContext> dbContextFactory, FolderMapper folderMapper)
{
    public async Task<List<int>> GetRoomIdsAsync(int tenantId, int projectId)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.AiProjectRoomIdsAsync(tenantId, projectId).ToListAsync();
    }

    public async Task<Dictionary<int, FolderType>> GetLinkedRoomsAsync(int tenantId, int projectId, int roomsFolderId)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.AiProjectLinkedRoomsAsync(tenantId, projectId, roomsFolderId).ToDictionaryAsync(f => f.Id, f => f.FolderType);
    }

    public async Task<List<AiProjectLinkedRoom>> GetLinkedRoomsAsync(int tenantId, IEnumerable<int> projectIds, int roomsFolderId)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.AiProjectsLinkedRoomsAsync(tenantId, projectIds, roomsFolderId).ToListAsync();
    }

    public async Task<Dictionary<int, FolderType>> GetLinkableRoomsAsync(int tenantId, int roomsFolderId, IEnumerable<int> roomIds)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.AiProjectLinkableRoomsAsync(tenantId, roomsFolderId, roomIds).ToDictionaryAsync(f => f.Id, f => f.FolderType);
    }

    public async Task<Dictionary<int, int>> GetProjectsCountsAsync(int tenantId, IEnumerable<int> roomIds)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.AiRoomProjectsCountsAsync(tenantId, roomIds).ToDictionaryAsync(r => r.RoomId, r => r.Count);
    }

    /// <summary>
    /// Returns, once per room and state, each indexing state that a website of the rooms or a current file version queued
    /// for indexing and not taken out of the index is in, with the number of websites in that state: a room may have two rows
    /// for one state, the one of its files with no websites.
    /// </summary>
    public async Task<List<AiRoomVectorizationStatus>> GetVectorizationStatusesAsync(int tenantId, IEnumerable<int> roomIds)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        var statuses = await filesDbContext.AiRoomsVectorizationStatusesAsync(tenantId, roomIds).ToListAsync();
        statuses.AddRange(await filesDbContext.KnowledgeWebsitesVectorizationStatusesAsync(tenantId, roomIds).ToListAsync());

        return statuses;
    }

    public async Task<List<Folder<int>>> GetProjectsAsync(int tenantId, int roomId, int roomsFolderId, Guid userId, int offset, int count)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.AiRoomProjectsAsync(tenantId, roomId, roomsFolderId, userId, offset, count)
            .Select(folderMapper.MapDbFolderQueryToDbFolderInternal)
            .ToListAsync();
    }

    public async Task<int> GetProjectsTotalAsync(int tenantId, int roomId, int roomsFolderId, Guid userId)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.AiRoomProjectsTotalAsync(tenantId, roomId, roomsFolderId, userId);
    }

    public async Task AddRoomsAsync(int tenantId, int projectId, IEnumerable<int> roomIds)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        filesDbContext.AiProjectRooms.AddRange(roomIds.Select(roomId => new DbFilesAiProjectRoom
        {
            TenantId = tenantId,
            ProjectId = projectId,
            RoomId = roomId
        }));

        await filesDbContext.SaveChangesAsync();
    }

    public async Task RemoveRoomsAsync(int tenantId, int projectId, IEnumerable<int> roomIds)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        await filesDbContext.DeleteAiProjectRoomsAsync(tenantId, projectId, roomIds);
    }

    /// <summary>
    /// Stores the address in the Knowledge room and returns the stored website, or null when the room already holds this
    /// address. The unique key decides, so of two requests that add one address at the same time only one stores it. The
    /// date and the author of the last change of the room move with the website, and stay when none is stored.
    /// </summary>
    public virtual async Task<KnowledgeWebsite> AddKnowledgeWebsiteAsync(int tenantId, int roomId, string url, Guid createBy)
    {
        try
        {
            var stored = await StoreKnowledgeWebsitesAsync(tenantId, roomId, [(url, null)], createBy, VectorizationStatus.InProgress);

            return stored.Single();
        }
        catch (DbUpdateException e) when (MetadataDao.IsDuplicateKey(e))
        {
            return null;
        }
    }

    /// <summary>
    /// Copies the websites of a Knowledge room, with their titles, to its duplicate and returns the copies in the order the
    /// originals were added. They are stored in one transaction: all of them or none.
    /// </summary>
    public async Task<List<KnowledgeWebsite>> CopyKnowledgeWebsitesAsync(int tenantId, int fromRoomId, int toRoomId, Guid createBy, VectorizationStatus status)
    {
        List<(string Url, string Title)> originals;

        await using (var filesDbContext = await dbContextFactory.CreateDbContextAsync())
        {
            originals = await filesDbContext.KnowledgeWebsitesByCreatedAsync(tenantId, fromRoomId, null, false, [], false, 0, int.MaxValue)
                .Select(website => (website.Url, website.Title))
                .ToListAsync();
        }

        return originals.Count == 0 ? [] : await StoreKnowledgeWebsitesAsync(tenantId, toRoomId, originals, createBy, status);
    }

    /// <summary>
    /// Stores the websites and moves the date and the author of the last change of the room and of the folders above it, as
    /// saving a file in the room does, in one transaction.
    /// </summary>
    private async Task<List<KnowledgeWebsite>> StoreKnowledgeWebsitesAsync(int tenantId, int roomId, List<(string Url, string Title)> websites, Guid createBy, VectorizationStatus status)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        var strategy = filesDbContext.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            await using var context = await dbContextFactory.CreateDbContextAsync();
            await using var tx = await context.Database.BeginTransactionAsync();

            var createOn = DateTime.UtcNow;
            var rows = websites.ConvertAll(website => new DbFilesKnowledgeWebsite
            {
                TenantId = tenantId,
                RoomId = roomId,
                Url = website.Url,
                UrlHash = KnowledgeWebsiteUrlHash(website.Url),
                Title = website.Title,
                CreateBy = createBy,
                CreateOn = createOn,
                VectorizationStatus = status
            });

            context.KnowledgeWebsites.AddRange(rows);
            await context.SaveChangesAsync();

            var folders = await context.DbFolderTreesAsync(roomId).ToListAsync();
            await context.UpdateFoldersAsync(folders.Select(r => r.ParentId).ToList(), createOn, createBy, tenantId);

            await tx.CommitAsync();

            return rows.ConvertAll(website => website.Map());
        });
    }

    /// <summary>
    /// Returns one page of the websites of the Knowledge room: those whose address or page title holds <paramref name="text"/>, case-insensitive,
    /// and, with <paramref name="creators"/>, those they added (or, with <paramref name="excludeCreators"/>, those they did not add).
    /// <see cref="SortedByType.AZ"/> sorts by title, or by address without its scheme while there is none, <see cref="SortedByType.Author"/> by creator, any other value by creation
    /// time; ties by id in the same direction. A <paramref name="count"/> of 0 returns nothing, a negative one every website
    /// from <paramref name="offset"/> on, as the folder and file pages do.
    /// </summary>
    public async Task<List<KnowledgeWebsite>> GetKnowledgeWebsitesAsync(int tenantId, int roomId, string text, IReadOnlyCollection<Guid> creators,
        bool excludeCreators, OrderBy orderBy, int offset, int count)
    {
        if (count == 0)
        {
            return [];
        }

        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        return await filesDbContext
            .KnowledgeWebsitesAsync(tenantId, roomId, ToLowerText(text), creators != null, creators ?? [], excludeCreators, orderBy, offset, count < 0 ? int.MaxValue : count)
            .Select(row => row.Map())
            .ToListAsync();
    }

    /// <summary>
    /// Returns the number of websites of the Knowledge room that <see cref="GetKnowledgeWebsitesAsync"/> pages over for the same filter.
    /// </summary>
    public async Task<int> GetKnowledgeWebsitesTotalAsync(int tenantId, int roomId, string text, IReadOnlyCollection<Guid> creators, bool excludeCreators)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.KnowledgeWebsitesTotalAsync(tenantId, roomId, ToLowerText(text), creators != null, creators ?? [], excludeCreators);
    }

    /// <summary>
    /// Returns the website of the Knowledge room with this id, or null when the room holds no website with it.
    /// </summary>
    public async Task<KnowledgeWebsite> GetKnowledgeWebsiteAsync(int tenantId, int roomId, int id)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        var row = await filesDbContext.KnowledgeWebsiteAsync(tenantId, roomId, id);

        return row?.Map();
    }

    /// <summary>
    /// Returns the websites of the Knowledge room with these ids; an id the room does not hold is not in the answer.
    /// </summary>
    public async Task<List<KnowledgeWebsite>> GetKnowledgeWebsitesByIdsAsync(int tenantId, int roomId, IEnumerable<int> ids)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.KnowledgeWebsitesByIdsAsync(tenantId, roomId, ids).Select(row => row.Map()).ToListAsync();
    }

    /// <summary>
    /// Marks the website of the Knowledge room with this id deleted and answers whether a row was marked, so of two requests
    /// that delete one website at the same time only one answers true. A marked website is gone for every reader; its row
    /// stays until the AI worker removes it after its chunks.
    /// </summary>
    public async Task<bool> DeleteKnowledgeWebsiteAsync(int tenantId, int roomId, int id)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.MarkKnowledgeWebsiteDeletedAsync(tenantId, roomId, id) > 0;
    }

    /// <summary>
    /// Moves the website from <see cref="VectorizationStatus.InProgress"/> to <paramref name="status"/> and answers whether
    /// it found it there. A website in another state, or deleted, is left as it is.
    /// </summary>
    public async Task<bool> SetKnowledgeWebsiteVectorizationStatusAsync(int tenantId, int roomId, int id, VectorizationStatus status)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.UpdateKnowledgeWebsiteVectorizationStatusAsync(tenantId, roomId, id, status) > 0;
    }

    /// <summary>
    /// Moves the website from <see cref="VectorizationStatus.InProgress"/> to <see cref="VectorizationStatus.Completed"/>
    /// together with the title of the page that was indexed, and answers whether it found it there. The title is stored as
    /// given, so the caller passes the result of <see cref="KnowledgeWebsite.NormalizeTitle"/>; null clears the stored one.
    /// A website in another state, or deleted, is left as it is.
    /// </summary>
    public async Task<bool> CompleteKnowledgeWebsiteVectorizationAsync(int tenantId, int roomId, int id, string title)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.CompleteKnowledgeWebsiteVectorizationAsync(tenantId, roomId, id, title) > 0;
    }

    /// <summary>
    /// Moves to <see cref="VectorizationStatus.InProgress"/> each of the websites of the Knowledge room that is in the state
    /// <paramref name="expected"/> names for its id, in one transaction for the whole list: the rows are locked, read and
    /// then updated together. Returns the ids it moved and the websites it left as they are, read under the lock; a website
    /// deleted meanwhile is in neither. So of two requests that index one failed website again at the same time only one
    /// has it among the moved ones. A failure moves none.
    /// </summary>
    public async Task<(IReadOnlySet<int> Moved, List<KnowledgeWebsite> Left)> RequeueKnowledgeWebsitesAsync(int tenantId, int roomId,
        IReadOnlyDictionary<int, VectorizationStatus> expected)
    {
        if (expected.Count == 0)
        {
            return (new HashSet<int>(), []);
        }

        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        var strategy = filesDbContext.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            await using var context = await dbContextFactory.CreateDbContextAsync();
            await using var tx = await context.Database.BeginTransactionAsync();

            // in the order of the ids, so that two requests over the same websites take the locks in one order
            var ids = expected.Keys.Order().ToList();

            await context.LockKnowledgeWebsitesAsync(tenantId, ids);

            var rows = await context.KnowledgeWebsitesByIdsAsync(tenantId, roomId, ids).ToListAsync();
            var moved = rows.Where(row => row.VectorizationStatus == expected[row.Id]).Select(row => row.Id).ToHashSet();

            if (moved.Count > 0)
            {
                await context.RequeueKnowledgeWebsitesAsync(tenantId, roomId, moved);
            }

            await tx.CommitAsync();

            return ((IReadOnlySet<int>)moved, rows.Where(row => !moved.Contains(row.Id)).Select(row => row.Map()).ToList());
        });
    }

    /// <summary>
    /// Gives the websites the user added to the Knowledge rooms to the owner of each room. A website marked deleted is left
    /// as it is.
    /// </summary>
    public async Task ReassignKnowledgeWebsitesToRoomOwnersAsync(int tenantId, Guid userFromId)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        await filesDbContext.ReassignKnowledgeWebsitesToRoomOwnersAsync(tenantId, userFromId);
    }

    /// <summary>
    /// Gives the websites the user added to the Knowledge rooms to another user. A website marked deleted is left as it is.
    /// </summary>
    public async Task ReassignKnowledgeWebsitesAsync(int tenantId, Guid userFromId, Guid userToId)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        await filesDbContext.ReassignKnowledgeWebsitesAsync(tenantId, userFromId, userToId);
    }

    private static string ToLowerText(string text)
    {
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim().ToLowerInvariant();
    }

    private static string KnowledgeWebsiteUrlHash(string url)
    {
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(url)));
    }
}
