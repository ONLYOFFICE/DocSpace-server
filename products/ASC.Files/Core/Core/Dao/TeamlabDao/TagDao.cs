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

internal abstract class BaseTagDao<T>(
    IDaoFactory daoFactory,
    UserManager userManager,
    IDbContextFactory<FilesDbContext> dbContextManager,
    TenantManager tenantManager,
    TenantUtil tenantUtil,
    SetupInfo setupInfo,
    MaxTotalSizeStatistic maxTotalSizeStatistic,
    SettingsManager settingsManager,
    AuthContext authContext,
    IServiceProvider serviceProvider,
    IDistributedLockProvider distributedLockProvider,
    GlobalFolder globalFolder,
    SocketManager socketManager,
    NewTagOwnerMemo newTagOwnerMemo,
    GetRequestReads getRequestReads)
    : AbstractDao(dbContextManager,
        userManager,
        tenantManager,
        tenantUtil,
        setupInfo,
        maxTotalSizeStatistic,
        settingsManager,
        authContext,
        serviceProvider,
        distributedLockProvider), ITagDao<T>
{
    /// <summary>How many owners, or links, one query of a batch names.</summary>
    private const int OwnersBatchSize = 1000;

    private const int MaxRecentTagsCount = 1000;
    public async IAsyncEnumerable<Tag> GetTagsAsync(Guid subject, IEnumerable<TagType> tagType, IEnumerable<FileEntry<T>> fileEntries)
    {
        var mapping = daoFactory.GetMapping<T>();
        var filesId = new HashSet<string>();
        var foldersId = new HashSet<string>();

        foreach (var f in fileEntries)
        {
            var (id, _) = await mapping.MappingIdAsync(f.Id);
            if (f.FileEntryType == FileEntryType.File)
            {
                filesId.Add(id);
            }
            else if (f.FileEntryType == FileEntryType.Folder)
            {
                foldersId.Add(id);
            }
        }

        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var fromDb = await filesDbContext.TagsAsync(tenantId, subject == Guid.Empty ? null : subject, tagType, filesId, foldersId).ToListAsync();


        foreach (var e in fromDb)
        {
            yield return await ToTagAsync(filesDbContext, tenantId, e);
        }
    }

    public IAsyncEnumerable<Tag> GetTagsAsync(IEnumerable<TagType> tagType, IEnumerable<FileEntry<T>> fileEntries)
    {
        return GetTagsAsync(Guid.Empty, tagType, fileEntries);
    }

    public async IAsyncEnumerable<Tag> GetMarksAsync(Guid account, IEnumerable<TagType> commonTypes, IEnumerable<TagType> ownTypes, IEnumerable<TagType> heldTypes, IEnumerable<FileEntry<T>> fileEntries)
    {
        var mapping = daoFactory.GetMapping<T>();
        var filesId = new HashSet<string>();
        var foldersId = new HashSet<string>();

        foreach (var f in fileEntries)
        {
            var (id, _) = await mapping.MappingIdAsync(f.Id);
            if (f.FileEntryType == FileEntryType.File)
            {
                filesId.Add(id);
            }
            else if (f.FileEntryType == FileEntryType.Folder)
            {
                foldersId.Add(id);
            }
        }

        if (filesId.Count == 0 && foldersId.Count == 0)
        {
            yield break;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var fromDb = await filesDbContext.EntryMarksAsync(tenantId, account == Guid.Empty ? null : account, commonTypes, ownTypes, heldTypes, filesId, foldersId).ToListAsync();

        foreach (var e in fromDb)
        {
            yield return await ToTagAsync(filesDbContext, tenantId, e);
        }
    }

    public async Task<IReadOnlySet<string>> GetPinnedStoredIdsAsync(Guid account)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        // Each section of rooms of a start page asks for the pins of the account, some of them at the same time, and
        // they are the same for each: a GET request reads them once. The set is shared by its callers and only looked into.
        return await getRequestReads.GetAsync((nameof(FilesDbContext.PinnedFolderIdsAsync), tenantId, account), async () =>
        {
            await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

            return await filesDbContext.PinnedFolderIdsAsync(tenantId, account).ToHashSetAsync();
        });
    }

    public async Task<HashSet<T>> GetPinnedAsync(Guid account, IReadOnlyCollection<Folder<T>> folders)
    {
        var pinned = new HashSet<T>();

        if (folders.Count == 0)
        {
            return pinned;
        }

        var pinnedIds = await GetPinnedStoredIdsAsync(account);

        if (pinnedIds.Count == 0)
        {
            return pinned;
        }

        // the stored id of each folder, by the mapping GetMarksAsync sends its ids through
        var mapping = daoFactory.GetMapping<T>();

        foreach (var folder in folders)
        {
            var (id, _) = await mapping.MappingIdAsync(folder.Id);

            if (pinnedIds.Contains(id))
            {
                pinned.Add(folder.Id);
            }
        }

        return pinned;
    }

    public async IAsyncEnumerable<Tag> GetTagsAsync(T entryId, FileEntryType entryType, TagType? tagType, Guid? owner = null, string name = null)
    {
        var mapping = daoFactory.GetMapping<T>();
        var (mappedId, _) = await mapping.MappingIdAsync(entryId);

        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var q = filesDbContext.GetTagsByEntryTypeAsync(tenantId, tagType, entryType, mappedId, owner, name);
        var fromDb = await q.ToListAsync();

        foreach (var e in fromDb)
        {
            yield return await ToTagAsync(filesDbContext, tenantId, e);
        }
    }

    public async IAsyncEnumerable<Tag> GetTagsAsync(Guid owner, T entryId, params IEnumerable<TagType> tagType)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var fromDb = await filesDbContext.TagsByOwnerAsync(tenantId, owner, Equals(entryId, default(T)) ? null : entryId.ToString(), tagType).ToListAsync();

        foreach (var e in fromDb)
        {
            yield return await ToTagAsync(filesDbContext, tenantId, e);
        }
    }

    public abstract IAsyncEnumerable<Tag> GetNewTagsAsync(Guid subject, Folder<T> parentFolder, bool deepSearch);

    public virtual async Task<Dictionary<T, List<Tag>>> GetNewTagsOfFoldersAsync(Guid subject, IReadOnlyCollection<Folder<T>> folders)
    {
        var result = new Dictionary<T, List<Tag>>(folders.Count);

        foreach (var folder in folders)
        {
            result[folder.Id] = await GetNewTagsAsync(subject, folder, false).ToListAsync();
        }

        return result;
    }

    public Task<bool> OwnsNewTagAsync(Guid subject, bool readNow = false)
    {
        _readOwnsNewTag ??= ReadOwnsNewTagAsync;

        return newTagOwnerMemo.GetAsync(_tenantManager.GetCurrentTenantId(), subject, _readOwnsNewTag, readNow);
    }

    public void NoteNewTagOwner(Guid subject)
    {
        newTagOwnerMemo.Note(_tenantManager.GetCurrentTenantId(), subject);
    }

    private Func<int, Guid, Task<bool>> _readOwnsNewTag;

    private async Task<bool> ReadOwnsNewTagAsync(int tenantId, Guid subject)
    {
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.AnyNewTagAsync(tenantId, subject);
    }

    public async IAsyncEnumerable<TagInfo> GetTagsInfoAsync(string searchText, TagType tagType, bool byName, int from = 0, int count = 0)
    {
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var q = Query(filesDbContext.Tag).Where(r => r.Type == tagType);

        if (byName)
        {
            q = q.Where(r => r.Name == searchText);
        }
        else if (!string.IsNullOrEmpty(searchText))
        {
            var lowerText = searchText.ToLower().Trim().Replace("%", "\\%").Replace("_", "\\_");
            q = q.Where(r => r.Name.ToLower().Contains(lowerText));
        }

        q = q.OrderByDescending(r => r.Id);

        q = q.Skip(from);

        if (count != 0)
        {
            q = q.Take(count);
        }

        await foreach (var tag in q.AsAsyncEnumerable())
        {
            yield return tag.MapToTagInfo();
        }
    }

    public async IAsyncEnumerable<TagInfo> GetTagsInfoAsync(IEnumerable<string> names, TagType type)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var q = filesDbContext.TagsInfoAsync(tenantId, names, type);

        await foreach (var tag in q)
        {
            yield return await ToTagAsyncInfo(filesDbContext, tenantId, tag);
        }
    }

    public async Task<TagInfo> SaveTagInfoAsync(TagInfo tagInfo)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var tagDb = tagInfo.MapToDbFilesTag();
        tagDb.TenantId = tenantId;

        var tag = await filesDbContext.Tag.AddAsync(tagDb);
        await filesDbContext.SaveChangesAsync();

        return tag.Entity.MapToTagInfo();
    }

    public async Task<TagInfo> UpdateTagInfoAsync(TagInfo tagInfo)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var existingTag = await filesDbContext.Tag
            .FirstOrDefaultAsync(t => t.Id == tagInfo.Id && t.TenantId == tenantId);

        if (existingTag == null)
        {
            throw new ItemNotFoundException($"Tag with id {tagInfo.Id} not found");
        }

        existingTag.Name = tagInfo.Name;
        existingTag.Owner = tagInfo.Owner;
        existingTag.Type = tagInfo.Type;

        filesDbContext.Tag.Update(existingTag);
        await filesDbContext.SaveChangesAsync();

        var folderDao = daoFactory.GetFolderDao<int>();
        var folderThirdPartyDao = daoFactory.GetFolderDao<string>();

        var rooms = await folderDao.GetRoomsAsync([await globalFolder.GetFolderVirtualRoomsAsync(daoFactory)], null, new List<string> { tagInfo.Name }, Guid.Empty, null, false, false, false, ProviderFilter.None, Guid.Empty, null, QuotaFilter.All).ToListAsync();
        var thirdPartyRooms = await folderThirdPartyDao.GetProviderBasedRoomsAsync(SearchArea.Active, null, new List<string> { tagInfo.Name }, Guid.Empty, null, false, false, ProviderFilter.None, Guid.Empty, null).ToListAsync();

        var tasks = rooms.Select(room => socketManager.UpdateFolderAsync(room))
             .Concat(thirdPartyRooms.Select(room => socketManager.UpdateFolderAsync(room)));
        await Task.WhenAll(tasks);

        return existingTag.MapToTagInfo();
    }
    public async Task<bool> HasTagLinksAsync(TagInfo tag)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        return await filesDbContext.AnyTagLinkByIdsAsync(tenantId, new List<int> { tag.Id });
    }

    public async Task<IEnumerable<Tag>> SaveTagsAsync(IEnumerable<Tag> tags, Guid createdBy = default)
    {
        // a saved tag may be the first "new" one its owner has linked
        using var linking = newTagOwnerMemo.Linking();

        var result = new List<Tag>();

        if (tags == null)
        {
            return result;
        }

        tags = tags.Where(x => x != null && !x.EntryId.Equals(null) && !x.EntryId.Equals(0)).ToArray();

        if (!tags.Any())
        {
            return result;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();

        await using (await _distributedLockProvider.TryAcquireLockAsync(GetLockKey(tenantId), TimeSpan.FromMinutes(5)))
        {
            await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
            var strategy = filesDbContext.Database.CreateExecutionStrategy();

            await strategy.ExecuteAsync(async () =>
            {
                await using var internalFilesDbContext = await _dbContextFactory.CreateDbContextAsync();
                await using var tx = await internalFilesDbContext.Database.BeginTransactionAsync();

                await DeleteTagsBeforeSave(internalFilesDbContext, tenantId);
                var createOn = _tenantUtil.DateTimeToUtc(_tenantUtil.DateTimeNow());
                result.Clear();
                var savedKeys = new HashSet<string>();
                var links = new List<DbFilesTagLink>();

                // the tags of all the owners in one read: a new file of a room gives a tag to every member
                var tagIds = new Dictionary<(Guid, string, TagType), int>();
                var names = tags.Select(t => t.Name).Distinct().ToList();
                var types = tags.Select(t => t.Type).Distinct().ToList();

                foreach (var owners in tags.Select(t => t.Owner).Distinct().Chunk(OwnersBatchSize))
                {
                    await foreach (var known in internalFilesDbContext.TagsOfOwnersAsync(tenantId, owners, names, types))
                    {
                        tagIds.TryAdd((known.Owner, known.Name, known.Type), known.Id);
                    }
                }

                foreach (var t in tags)
                {
                    if (!savedKeys.Add(GetCacheKey(t, tenantId)))
                    {
                        continue;
                    }

                    if (!tagIds.TryGetValue((t.Owner, t.Name, t.Type), out var id))
                    {
                        // the database compares the names by its collation, so a tag missed above may still be there
                        id = await internalFilesDbContext.FirstTagIdAsync(tenantId, t.Owner, t.Name, t.Type);

                        if (id == 0)
                        {
                            var toAdd = internalFilesDbContext.Tag.Add(new DbFilesTag
                            {
                                Name = t.Name,
                                Owner = t.Owner,
                                Type = t.Type,
                                TenantId = tenantId
                            }).Entity;
                            await internalFilesDbContext.SaveChangesAsync();
                            id = toAdd.Id;
                        }

                        tagIds.Add((t.Owner, t.Name, t.Type), id);
                    }

                    links.Add(new DbFilesTagLink
                    {
                        TenantId = tenantId,
                        TagId = id,
                        EntryId = int.TryParse(t.EntryId.ToString(), out var n) ? n.ToString() : (await MappingIdAsync(internalFilesDbContext, tenantId, t.EntryId, true)).ToString(),
                        EntryType = t.EntryType,
                        CreateBy = createdBy != Guid.Empty ? createdBy : _authContext.CurrentAccount.ID,
                        CreateOn = createOn,
                        Count = t.Count
                    });
                    result.Add(t);
                }

                var savedLinks = new HashSet<(int, string, FileEntryType)>();

                foreach (var batch in links.Chunk(OwnersBatchSize))
                {
                    await foreach (var l in internalFilesDbContext.TagLinksAsync(tenantId, batch.Select(l => l.TagId).Distinct().ToList(), batch.Select(l => l.EntryId).Distinct().ToList()))
                    {
                        savedLinks.Add((l.TagId, l.EntryId, l.EntryType));
                    }
                }

                // the last of the tags that lead to one link wins, as when each was written by itself
                foreach (var link in links.GroupBy(l => (l.TagId, l.EntryId, l.EntryType)).Select(g => g.Last()))
                {
                    if (savedLinks.Contains((link.TagId, link.EntryId, link.EntryType)))
                    {
                        internalFilesDbContext.TagLink.Update(link);
                    }
                    else
                    {
                        internalFilesDbContext.TagLink.Add(link);
                    }
                }

                await internalFilesDbContext.SaveChangesAsync();
                await tx.CommitAsync();
            });
        }

        return result;
    }

    public async Task<IEnumerable<Tag>> SaveTagsAsync(Tag tag, Guid createdBy = default)
    {
        // a saved tag may be the first "new" one its owner has linked
        using var linking = newTagOwnerMemo.Linking();

        var result = new List<Tag>();

        if (tag == null)
        {
            return result;
        }

        if (tag.EntryId.Equals(null) || tag.EntryId.Equals(0))
        {
            return result;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();

        await using (await _distributedLockProvider.TryAcquireLockAsync(GetLockKey(tenantId)))
        {
            await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
            var strategy = filesDbContext.Database.CreateExecutionStrategy();

            await strategy.ExecuteAsync(async () =>
            {
                await using var internalFilesDbContext = await _dbContextFactory.CreateDbContextAsync();
                await using var tx = await internalFilesDbContext.Database.BeginTransactionAsync();

                await DeleteTagsBeforeSave(internalFilesDbContext, tenantId);

                var createOn = _tenantUtil.DateTimeToUtc(_tenantUtil.DateTimeNow());
                var cacheTagId = new Dictionary<string, int>();

                result.Add(await SaveTagAsync(internalFilesDbContext, tenantId, tag, cacheTagId, createOn));

                if (tag.Type is TagType.Recent or TagType.RecentByLink && createdBy != Guid.Empty)
                {
                    await internalFilesDbContext.Tag.Where(r => r.TenantId == tenantId)
                        .Join(internalFilesDbContext.TagLink, r => r.Id, l => l.TagId, (t, l) => new TagLinkData { Tag = t, Link = l })
                        .Where(r => r.Link.TenantId == r.Tag.TenantId)
                        .Where(r => (r.Tag.Type == TagType.Recent || r.Tag.Type == TagType.RecentByLink) && r.Link.CreateBy == createdBy)
                        .Select(r => r.Link)
                        .OrderByDescending(r => r.CreateOn)
                        .Skip(MaxRecentTagsCount - 1)
                        .ExecuteDeleteAsync();
                }

                await tx.CommitAsync();
            });
        }

        return result;
    }

    public async Task SaveNewRoomMarksAsync(Folder<T> room, IEnumerable<Guid> accounts)
    {
        var marks = accounts.Distinct().Select(account => Tag.NewRoom(account, room)).ToList();

        if (marks.Count == 0)
        {
            return;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();

        await using (await _distributedLockProvider.TryAcquireLockAsync(GetLockKey(tenantId), TimeSpan.FromMinutes(5)))
        {
            await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
            var strategy = filesDbContext.Database.CreateExecutionStrategy();

            await strategy.ExecuteAsync(async () =>
            {
                await using var internalFilesDbContext = await _dbContextFactory.CreateDbContextAsync();
                await using var tx = await internalFilesDbContext.Database.BeginTransactionAsync();

                await DeleteTagsBeforeSave(internalFilesDbContext, tenantId);

                var entryId = (await MappingIdAsync(internalFilesDbContext, tenantId, room.Id, true)).ToString();
                var stored = await internalFilesDbContext.TagsOfOwnersAsync(tenantId, marks.Select(m => m.Owner), [marks[0].Name], [TagType.NewRoom]).ToListAsync();
                var owners = stored.Select(t => t.Owner).ToHashSet();

                var missing = marks
                    .Where(m => !owners.Contains(m.Owner))
                    .Select(m => new DbFilesTag { TenantId = tenantId, Name = m.Name, Owner = m.Owner, Type = m.Type })
                    .ToList();

                internalFilesDbContext.Tag.AddRange(missing);
                await internalFilesDbContext.SaveChangesAsync();

                var tagIds = stored.DistinctBy(t => t.Owner).Concat(missing).Select(t => t.Id).ToList();
                var linked = await internalFilesDbContext.LinkedIdsOfTagsAsync(tenantId, tagIds, entryId, FileEntryType.Folder).ToHashSetAsync();
                var createOn = _tenantUtil.DateTimeToUtc(_tenantUtil.DateTimeNow());

                internalFilesDbContext.TagLink.AddRange(tagIds.Where(id => !linked.Contains(id)).Select(id => new DbFilesTagLink
                {
                    TenantId = tenantId,
                    TagId = id,
                    EntryId = entryId,
                    EntryType = FileEntryType.Folder,
                    CreateBy = _authContext.CurrentAccount.ID,
                    CreateOn = createOn
                }));

                await internalFilesDbContext.SaveChangesAsync();
                await tx.CommitAsync();
            });
        }
    }

    private async Task DeleteTagsBeforeSave(FilesDbContext filesDbContext, int tenantId)
    {
        var date = _tenantUtil.DateTimeNow().AddMonths(-1);
        await filesDbContext.MustBeDeletedFilesAsync(tenantId, _tenantUtil.DateTimeToUtc(date));
        await filesDbContext.DeleteTagAsync();
    }

    private async Task<Tag> SaveTagAsync(FilesDbContext filesDbContext, int tenantId, Tag t, Dictionary<string, int> cacheTagId, DateTime createOn, Guid createdBy = default)
    {
        var cacheTagIdKey = string.Join("/", tenantId.ToString(), t.Owner.ToString(), t.Name, ((int)t.Type).ToString(CultureInfo.InvariantCulture));

        if (!cacheTagId.TryGetValue(cacheTagIdKey, out var id))
        {
            id = await filesDbContext.FirstTagIdAsync(tenantId, t.Owner, t.Name, t.Type);

            if (id == 0)
            {
                var toAdd = new DbFilesTag
                {
                    Id = 0,
                    Name = t.Name,
                    Owner = t.Owner,
                    Type = t.Type,
                    TenantId = tenantId
                };

                toAdd = filesDbContext.Tag.Add(toAdd).Entity;
                await filesDbContext.SaveChangesAsync();
                id = toAdd.Id;
            }

            cacheTagId.Add(cacheTagIdKey, id);
        }

        t.Id = id;

        var linkToInsert = new DbFilesTagLink
        {
            TenantId = tenantId,
            TagId = id,
            EntryId = (await MappingIdAsync(filesDbContext, tenantId, t.EntryId, true)).ToString(),
            EntryType = t.EntryType,
            CreateBy = createdBy != Guid.Empty ? createdBy : _authContext.CurrentAccount.ID,
            CreateOn = createOn,
            Count = t.Count
        };

        await filesDbContext.AddOrUpdateAsync(r => r.TagLink, linkToInsert);
        await filesDbContext.SaveChangesAsync();

        return t;
    }

    public async Task IncrementNewTagsAsync(IEnumerable<Tag> tags, Guid createdBy = default)
    {
        if (tags == null || !tags.Any())
        {
            return;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();

        await using (await _distributedLockProvider.TryAcquireLockAsync(GetLockKey(tenantId), TimeSpan.FromMinutes(5)))
        {
            await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
            var strategy = filesDbContext.Database.CreateExecutionStrategy();

            await strategy.ExecuteAsync(async () =>
            {
                await using var internalFilesDbContext = await _dbContextFactory.CreateDbContextAsync();
                await using var tx = await internalFilesDbContext.Database.BeginTransactionAsync();

                var createOn = _tenantUtil.DateTimeToUtc(_tenantUtil.DateTimeNow());

                foreach (var tagsGroup in tags.GroupBy(t => new { t.EntryId, t.EntryType }))
                {
                    var mappedId = (await MappingIdAsync(internalFilesDbContext, tenantId, tagsGroup.Key.EntryId)).ToString();

                    await filesDbContext.IncrementNewTagsAsync(tenantId, tagsGroup.Select(t => t.Id), tagsGroup.Key.EntryType, mappedId, createdBy, createOn);
                }

                await tx.CommitAsync();
            });
        }
    }

    public async Task UpdateNewTags(IEnumerable<Tag> tags, Guid createdBy = default)
    {
        if (tags == null || !tags.Any())
        {
            return;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();

        await using (await _distributedLockProvider.TryAcquireLockAsync(GetLockKey(tenantId), TimeSpan.FromMinutes(5)))
        {
            await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
            var strategy = filesDbContext.Database.CreateExecutionStrategy();

            await strategy.ExecuteAsync(async () =>
            {
                await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
                await using var tx = await filesDbContext.Database.BeginTransactionAsync();

                var createOn = _tenantUtil.DateTimeToUtc(_tenantUtil.DateTimeNow());

                foreach (var tag in tags)
                {
                    await UpdateNewTagsInDbAsync(tag, createOn, createdBy);
                }

                await tx.CommitAsync();
            });
        }
    }

    public async Task UpdateNewTags(Tag tag)
    {
        if (tag == null)
        {
            return;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();

        await using (await _distributedLockProvider.TryAcquireLockAsync(GetLockKey(tenantId)))
        {
            var createOn = _tenantUtil.DateTimeToUtc(_tenantUtil.DateTimeNow());

            await UpdateNewTagsInDbAsync(tag, createOn);
        }
    }

    private async ValueTask UpdateNewTagsInDbAsync(Tag tag, DateTime createOn, Guid createdBy = default)
    {
        if (tag == null)
        {
            return;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var mappedId = (await MappingIdAsync(filesDbContext, tenantId, tag.EntryId)).ToString();
        var tagId = tag.Id;
        var tagEntryType = tag.EntryType;

        await filesDbContext.UpdateTagLinkAsync(tenantId, tagId, tagEntryType, mappedId,
            createdBy != Guid.Empty ? createdBy : _authContext.CurrentAccount.ID,
            createOn, tag.Count);
    }

    public async Task RemoveTagsAsync(Tag tag)
    {
        if (tag == null)
        {
            return;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();

        await using (await _distributedLockProvider.TryAcquireLockAsync(GetLockKey(tenantId)))
        {
            await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
            var strategy = filesDbContext.Database.CreateExecutionStrategy();

            await strategy.ExecuteAsync(async () =>
            {
                await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
                await using var tx = await dbContext.Database.BeginTransactionAsync();
                await RemoveTagInDbAsync(tag);

                await tx.CommitAsync();
            });
        }
    }

    public async Task RemoveTagsAsync(FileEntry<T> entry, IEnumerable<int> tagsIds)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        var (entryId, _) = await daoFactory.GetMapping<T>().MappingIdAsync(entry.Id);
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        await filesDbContext.DeleteTagLinksAsync(tenantId, tagsIds, entryId, entry.FileEntryType);
    }

    public async Task RemoveTagsAsync(IEnumerable<Tag> tags)
    {
        if (tags == null || !tags.Any())
        {
            return;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();

        await using (await _distributedLockProvider.TryAcquireLockAsync(GetLockKey(tenantId), TimeSpan.FromMinutes(5)))
        {
            await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
            var strategy = filesDbContext.Database.CreateExecutionStrategy();

            await strategy.ExecuteAsync(async () =>
            {
                await using var ctx = await _dbContextFactory.CreateDbContextAsync();
                await using var tx = await ctx.Database.BeginTransactionAsync();

                foreach (var t in tags)
                {
                    await RemoveTagInDbAsync(t);
                }

                await tx.CommitAsync();
            });
        }
    }

    public Task RemoveTagLinksAsync(IEnumerable<Tag> tags)
    {
        return UpdateNewTagsAndRemoveLinksAsync(null, tags);
    }

    public async Task UpdateNewTagsAndRemoveLinksAsync(IEnumerable<Tag> toUpdate, IEnumerable<Tag> tags)
    {
        var updates = toUpdate?.Where(t => t != null).ToList() ?? [];
        var toDetach = tags?.Where(t => t.EntryId != null).ToList() ?? [];

        if (updates.Count == 0 && toDetach.Count == 0)
        {
            return;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();

        await using (await _distributedLockProvider.TryAcquireLockAsync(GetLockKey(tenantId), TimeSpan.FromMinutes(5)))
        {
            await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

            // The tag id is often absent: several of these are built in memory (Tag.New(...)) rather
            // than read back, so resolve it the same way RemoveTagInDbAsync does - by owner, name and
            // type - and then delete only these entries' links to it.
            var resolved = new Dictionary<(Guid Owner, string Name, TagType Type), int>();
            var batches = new Dictionary<(int TagId, FileEntryType EntryType), HashSet<string>>();

            foreach (var tag in toDetach)
            {
                var key = (tag.Owner, tag.Name, tag.Type);

                if (!resolved.TryGetValue(key, out var tagId))
                {
                    tagId = tag.Id != 0
                        ? tag.Id
                        : await filesDbContext.FirstTagIdAsync(tenantId, tag.Owner, tag.Name, tag.Type);

                    resolved[key] = tagId;
                }

                if (tagId == 0)
                {
                    continue;
                }

                // files_tag_link holds the mapped id, not the provider's own - UpdateNewTagsInDbAsync
                // maps on the way in. For T = int the two are the same string, but a third-party entry
                // stored under its mapped id would never match a raw one, and the delete would report
                // success while removing nothing.
                var mappedId = (await MappingIdAsync(filesDbContext, tenantId, tag.EntryId)).ToString();

                if (!batches.TryGetValue((tagId, tag.EntryType), out var entryIds))
                {
                    entryIds = [];
                    batches[(tagId, tag.EntryType)] = entryIds;
                }

                entryIds.Add(mappedId);
            }

            // the links to update, resolved before the transaction as the ones to delete are
            var counters = new List<(Tag Tag, string MappedId)>(updates.Count);

            foreach (var tag in updates)
            {
                counters.Add((tag, (await MappingIdAsync(filesDbContext, tenantId, tag.EntryId)).ToString()));
            }

            if (batches.Count == 0 && counters.Count == 0)
            {
                return;
            }

            var updatedBy = _authContext.CurrentAccount.ID;
            var updatedOn = _tenantUtil.DateTimeToUtc(_tenantUtil.DateTimeNow());

            // One statement per (tag, entry type) rather than one per entry. Marking a section as read
            // detaches many entries from a single "new" tag row, so this is the difference between one
            // round-trip and one per file - all of it under a held distributed lock. Transaction and
            // execution strategy as in RemoveTagsAsync: several batches must not half-apply, and a
            // transient database failure should be retried rather than surface as a partial unmark.
            var strategy = filesDbContext.Database.CreateExecutionStrategy();

            await strategy.ExecuteAsync(async () =>
            {
                await using var ctx = await _dbContextFactory.CreateDbContextAsync();
                await using var tx = await ctx.Database.BeginTransactionAsync();

                // The counters first, as two calls made them. Both kinds of statements go through this context, so
                // they cost one commit and the lock of the portal's tags is taken once: every tag write of the portal
                // waits for that lock.
                foreach (var (tag, mappedId) in counters)
                {
                    await ctx.UpdateTagLinkAsync(tenantId, tag.Id, tag.EntryType, mappedId, updatedBy, updatedOn, tag.Count);
                }

                foreach (var ((tagId, entryType), entryIds) in batches)
                {
                    await ctx.DeleteTagLinksForEntriesAsync(tenantId, tagId, entryIds, entryType);
                }

                await tx.CommitAsync();
            });
        }
    }

    public async Task<int> RemoveTagLinksAsync(T entryId, FileEntryType entryType, TagType tagType)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var (mappedId, _) = await daoFactory.GetMapping<T>().MappingIdAsync(entryId);

        return await filesDbContext.DeleteTagLinksByEntryIdAsync(tenantId, mappedId, entryType, tagType);

    }

    private async ValueTask RemoveTagInDbAsync(Tag tag)
    {
        if (tag == null)
        {
            return;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var id = await filesDbContext.FirstTagIdAsync(tenantId, tag.Owner, tag.Name, tag.Type);

        if (id != 0)
        {
            var folderDao = daoFactory.GetFolderDao<int>();
            var folderThirdPartyDao = daoFactory.GetFolderDao<string>();

            var rooms = await folderDao.GetRoomsAsync([await globalFolder.GetFolderVirtualRoomsAsync(daoFactory)], null, new List<string> { tag.Name }, Guid.Empty, null, false, false, false, ProviderFilter.None, Guid.Empty, null, QuotaFilter.All).ToListAsync();
            var thirdPartyRooms = await folderThirdPartyDao.GetProviderBasedRoomsAsync(SearchArea.Active, null, new List<string> { tag.Name }, Guid.Empty, null, false, false, ProviderFilter.None, Guid.Empty, null).ToListAsync();

            await filesDbContext.DeleteTagLinksByTagIdAsync(tenantId, id);
            await filesDbContext.DeleteTagByIdAsync(tenantId, id);

            var tasks = rooms.Select(room => socketManager.UpdateFolderAsync(room))
                 .Concat(thirdPartyRooms.Select(room => socketManager.UpdateFolderAsync(room)));
            await Task.WhenAll(tasks);
        }
    }

    public IAsyncEnumerable<Tag> GetNewTagsAsync(Guid subject, FileEntry<T> fileEntry)
    {
        return GetNewTagsAsync(subject, new List<FileEntry<T>>(1) { fileEntry });
    }

    public async IAsyncEnumerable<Tag> GetNewTagsAsync(IReadOnlyCollection<Guid> subjects, IEnumerable<FileEntry<T>> fileEntries)
    {
        var (filesId, foldersId) = await GetMappedIdsAsync(fileEntries);

        if (filesId.Count == 0 && foldersId.Count == 0)
        {
            yield break;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        foreach (var owners in subjects.Chunk(OwnersBatchSize))
        {
            var fromDb = await filesDbContext.NewTagLinksOfOwnersAsync(tenantId, filesId, foldersId, owners).ToListAsync();

            foreach (var e in fromDb)
            {
                yield return await ToTagAsync(filesDbContext, tenantId, e);
            }
        }
    }

    private async Task<(HashSet<string> FilesId, HashSet<string> FoldersId)> GetMappedIdsAsync(IEnumerable<FileEntry<T>> fileEntries)
    {
        var filesId = new HashSet<string>();
        var foldersId = new HashSet<string>();

        foreach (var r in fileEntries)
        {
            var (id, _) = await daoFactory.GetMapping<T>().MappingIdAsync(r.Id);

            (r.FileEntryType == FileEntryType.File ? filesId : foldersId).Add(id);
        }

        return (filesId, foldersId);
    }

    public async IAsyncEnumerable<Tag> GetNewTagsAsync(Guid subject, IEnumerable<FileEntry<T>> fileEntries)
    {
        var (filesId, foldersId) = await GetMappedIdsAsync(fileEntries);

        if (filesId.Count > 0 || foldersId.Count > 0)
        {
            var tenantId = _tenantManager.GetCurrentTenantId();
            await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
            var fromDb = await filesDbContext.TagLinkDataAsync(tenantId, filesId, foldersId, subject).ToListAsync();

            foreach (var e in fromDb)
            {
                yield return await ToTagAsync(filesDbContext, tenantId, e);
            }
        }
    }

    protected async ValueTask<Tag> ToTagAsync(FilesDbContext filesDbContext, int tenantId, TagLinkData r)
    {
        var result = r.Tag.Map();
        TagMapper.ApplyUpdate(r.Link, result);

        if (result == null)
        {
            return null;
        }

        result.EntryId = await MappingIdAsync(filesDbContext, tenantId, r.Link.EntryId);

        return result;
    }

    private async ValueTask<TagInfo> ToTagAsyncInfo(FilesDbContext filesDbContext, int tenantId, TagFirstLinkData r)
    {
        var result = r.Tag.MapToTagInfo();

        if (r.EntryId == null)
        {
            return result;
        }

        result.EntryId = await MappingIdAsync(filesDbContext, tenantId, r.EntryId);
        result.EntryType = r.EntryType.GetValueOrDefault();

        return result;
    }
    private string GetCacheKey(Tag tag, int tenantId)
    {
        return string.Join("/", tenantId.ToString(), tag.Owner.ToString(), tag.Name, ((int)tag.Type).ToString(CultureInfo.InvariantCulture), tag.EntryId, tag.EntryType);
    }

    private static string GetLockKey(int tenantId)
    {
        return $"tags_{tenantId}";
    }

    private ValueTask<object> MappingIdAsync(FilesDbContext filesDbContext, int tenantId, object id, bool saveIfNotExist = false)
    {
        if (id == null)
        {
            return ValueTask.FromResult<object>(null);
        }

        var isNumeric = int.TryParse(id.ToString(), out var n);

        if (isNumeric)
        {
            return ValueTask.FromResult<object>(n);
        }

        return InternalMappingIdAsync(filesDbContext, tenantId, id, saveIfNotExist);
    }

    private async ValueTask<object> InternalMappingIdAsync(FilesDbContext filesDbContext, int tenantId, object id, bool saveIfNotExist = false)
    {
        object result;

        var sId = id.ToString();
        if (Selectors.All.Exists(s => sId.StartsWith(s.Id)))
        {
            result = Regex.Replace(BitConverter.ToString(Hasher.Hash(id.ToString(), HashAlg.MD5)), "-", "").ToLower();
        }
        else
        {
            result = await filesDbContext.IdAsync(tenantId, id.ToString());
        }

        if (saveIfNotExist)
        {
            var newItem = new DbFilesThirdpartyIdMapping
            {
                Id = id.ToString(),
                HashId = result.ToString(),
                TenantId = tenantId
            };

            await filesDbContext.AddOrUpdateAsync(r => r.ThirdpartyIdMapping, newItem);
            await filesDbContext.SaveChangesAsync();
        }

        return result;
    }
}


[Scope(typeof(ITagDao<int>))]
internal class TagDao(
    IDaoFactory daoFactory,
    UserManager userManager,
    IDbContextFactory<FilesDbContext> dbContextManager,
    TenantManager tenantManager,
    TenantUtil tenantUtil,
    SetupInfo setupInfo,
    MaxTotalSizeStatistic maxTotalSizeStatistic,
    SettingsManager settingsManager,
    AuthContext authContext,
    IServiceProvider serviceProvider,
    IDistributedLockProvider distributedLockProvider,
    GlobalFolder globalFolder,
    SocketManager socketManager,
    NewTagOwnerMemo newTagOwnerMemo,
    GetRequestReads getRequestReads)
    : BaseTagDao<int>(
        daoFactory,
        userManager,
          dbContextManager,
          tenantManager,
          tenantUtil,
          setupInfo,
          maxTotalSizeStatistic,
          settingsManager,
          authContext,
          serviceProvider,
          distributedLockProvider,
          globalFolder,
          socketManager,
          newTagOwnerMemo,
          getRequestReads)
{
    public override IAsyncEnumerable<Tag> GetNewTagsAsync(Guid subject, Folder<int> parentFolder, bool deepSearch)
    {
        if (parentFolder == null || EqualityComparer<int>.Default.Equals(parentFolder.Id, 0))
        {
            throw new ArgumentException("folderId");
        }

        return InternalGetNewTagsAsync(subject, parentFolder, deepSearch);
    }

    private async IAsyncEnumerable<Tag> InternalGetNewTagsAsync(Guid subject, Folder<int> parentFolder, bool deepSearch)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        if (subject != Guid.Empty)
        {
            // Every query below starts from the "new" tags the subject owns and from the links of those tags. A subject
            // without a linked one gets nothing from any of them, which one lookup by the tag index tells. The answer
            // is kept while the request is served and shared by its listings; NewTagOwnerMemo says when it is read again.
            if (!await OwnsNewTagAsync(subject))
            {
                yield break;
            }
        }

        var tempTags = AsyncEnumerable.Empty<TagLinkData>();
        var monitorFolderIds = new List<object> { parentFolder.Id };

        List<TagLinkData> fromDb;
        await using (var filesDbContext = await _dbContextFactory.CreateDbContextAsync())
        {
            if (parentFolder.FolderType == FolderType.SHARE)
            {
                tempTags = tempTags.Concat(filesDbContext.TmpShareFileTagsAsync(tenantId, subject, FolderType.USER));
                tempTags = tempTags.Concat(filesDbContext.TmpShareFolderTagsAsync(tenantId, subject, FolderType.USER));
                tempTags = tempTags.Concat(filesDbContext.TmpShareSBoxTagsAsync(tenantId, subject, Selectors.All.Select(s => s.Id).ToList()));
            }
            else if (parentFolder.FolderType == FolderType.Privacy)
            {
                tempTags = tempTags.Concat(filesDbContext.TmpShareFileTagsAsync(tenantId, subject, FolderType.Privacy));
                tempTags = tempTags.Concat(filesDbContext.TmpShareFolderTagsAsync(tenantId, subject, FolderType.Privacy));
            }
            else if (parentFolder.FolderType == FolderType.Projects)
            {
                tempTags = tempTags.Concat(filesDbContext.ProjectsAsync(tenantId, subject));
            }

            fromDb = await tempTags.ToListAsync();
        }

        await using (var filesDbContext = await _dbContextFactory.CreateDbContextAsync())
        {
            foreach (var e in fromDb)
            {
                var tag = await ToTagAsync(filesDbContext, tenantId, e);
                yield return tag;

                if (tag.EntryType == FileEntryType.Folder)
                {
                    monitorFolderIds.Add(tag.EntryId);
                }
            }
        }

        var monitorFolderIdsInt = monitorFolderIds.OfType<int>().ToList();
        var monitorFolderIdsStrings = monitorFolderIds.ConvertAll(r => r.ToString());
        List<TagLinkData> result;

        await using (var filesDbContext = await _dbContextFactory.CreateDbContextAsync())
        {
            result = await filesDbContext.NewTagsUnderFoldersAsync(tenantId, subject, parentFolder.Id.ToString(), monitorFolderIdsInt, monitorFolderIdsStrings, deepSearch)
                .OrderBy(r => r.Link.EntryType) // the marks of folders go first
                .ToListAsync();

            result.AddRange(await ReadThirdPartyNewTagsAsync(filesDbContext, tenantId, subject, parentFolder.FolderType));
        }

        await using (var filesDbContext = await _dbContextFactory.CreateDbContextAsync())
        {
            foreach (var e in result)
            {
                yield return await ToTagAsync(filesDbContext, tenantId, e);
            }
        }
    }

    /// <summary>What the storages connected to a section, or as rooms, add to its "new" marks.</summary>
    private static async Task<List<TagLinkData>> ReadThirdPartyNewTagsAsync(FilesDbContext filesDbContext, int tenantId, Guid subject, FolderType folderType)
    {
        if (folderType is FolderType.USER or FolderType.COMMON)
        {
            var folderIds = await filesDbContext.ThirdpartyAccountAsync(tenantId, folderType, subject).ToListAsync();

            var thirdpartyFolderIds = folderIds.ConvertAll(r => $"{Selectors.WebDav.Id}-" + r)
                .Concat(folderIds.ConvertAll(r => $"{Selectors.Box.Id}-{r}"))
                .Concat(folderIds.ConvertAll(r => $"{Selectors.Dropbox.Id}-{r}"))
                .Concat(folderIds.ConvertAll(r => $"{Selectors.SharePoint.Id}-{r}"))
                .Concat(folderIds.ConvertAll(r => $"{Selectors.GoogleDrive.Id}-{r}"))
                .Concat(folderIds.ConvertAll(r => $"{Selectors.OneDrive.Id}-{r}"))
                .ToList();

            if (thirdpartyFolderIds.Count > 0)
            {
                return await filesDbContext.NewTagsForSBoxAsync(tenantId, subject, thirdpartyFolderIds).ToListAsync();
            }
        }

        if (folderType == FolderType.VirtualRooms)
        {
            return await filesDbContext.NewTagsThirdpartyRoomsAsync(tenantId, subject).ToListAsync();
        }

        return [];
    }

    public override async Task<Dictionary<int, List<Tag>>> GetNewTagsOfFoldersAsync(Guid subject, IReadOnlyCollection<Folder<int>> folders)
    {
        // what is shared with the account is found by the owner of the entries, so these sections have reads of their own
        var apart = folders.Where(r => r.FolderType is FolderType.SHARE or FolderType.Privacy or FolderType.Projects).ToList();
        var together = folders.Except(apart).DistinctBy(r => r.Id).ToList();

        var result = await base.GetNewTagsOfFoldersAsync(subject, apart);

        foreach (var folder in together)
        {
            result[folder.Id] = [];
        }

        // OwnsNewTagAsync: a subject without a linked "new" tag has nothing in any of the folders
        if (together.Count == 0 || (subject != Guid.Empty && !await OwnsNewTagAsync(subject)))
        {
            return result;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();
        var folderIds = together.ConvertAll(r => r.Id);

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var placed = await filesDbContext.NewTagsWithParentsAsync(tenantId, subject, folderIds, folderIds.ConvertAll(r => r.ToString()))
            .OrderBy(r => r.Mark.Link.EntryType) // the marks of folders go first
            .ToListAsync();

        foreach (var row in placed)
        {
            var tag = await ToTagAsync(filesDbContext, tenantId, row.Mark);

            if (tag.EntryType == FileEntryType.Folder && tag.EntryId is int id && result.TryGetValue(id, out var own))
            {
                own.Add(tag);
            }

            if (row.ParentId is { } parentId && result.TryGetValue(parentId, out var tags))
            {
                tags.Add(tag);
            }
        }

        foreach (var folder in together)
        {
            foreach (var mark in await ReadThirdPartyNewTagsAsync(filesDbContext, tenantId, subject, folder.FolderType))
            {
                result[folder.Id].Add(await ToTagAsync(filesDbContext, tenantId, mark));
            }
        }

        return result;
    }
}

[Scope(typeof(ITagDao<string>))]
internal class ThirdPartyTagDao(
    IDaoFactory daoFactory,
    UserManager userManager,
        IDbContextFactory<FilesDbContext> dbContextManager,
        TenantManager tenantManager,
        TenantUtil tenantUtil,
        SetupInfo setupInfo,
        MaxTotalSizeStatistic maxTotalSizeStatistic,
        SettingsManager settingsManager,
        AuthContext authContext,
        IServiceProvider serviceProvider,
        IThirdPartyTagDao thirdPartyTagDao,
        IDistributedLockProvider distributedLockProvider,
        GlobalFolder globalFolder,
        SocketManager socketManager,
        NewTagOwnerMemo newTagOwnerMemo,
        GetRequestReads getRequestReads)
    : BaseTagDao<string>(
        daoFactory,
        userManager,
          dbContextManager,
          tenantManager,
          tenantUtil,
          setupInfo,
          maxTotalSizeStatistic,
          settingsManager,
          authContext,
          serviceProvider,
          distributedLockProvider,
          globalFolder,
          socketManager,
          newTagOwnerMemo,
          getRequestReads)
{
    public override IAsyncEnumerable<Tag> GetNewTagsAsync(Guid subject, Folder<string> parentFolder, bool deepSearch)
    {
        return thirdPartyTagDao.GetNewTagsAsync(subject, parentFolder, deepSearch);
    }
}

/// <summary>
/// A tag with the entry of its first link, the first by entry id and then entry type; both are null for a tag
/// that has no link.
/// </summary>
public class TagFirstLinkData
{
    public DbFilesTag Tag { get; init; }
    public string EntryId { get; init; }
    public FileEntryType? EntryType { get; init; }
}

public class TagLinkData
{
    public DbFilesTag Tag { get; init; }
    public DbFilesTagLink Link { get; init; }
}

/// <summary>A mark and the folder its entry lies in: none for a top folder.</summary>
public class PlacedTagLinkData
{
    public TagLinkData Mark { get; init; }
    public int? ParentId { get; init; }
}
