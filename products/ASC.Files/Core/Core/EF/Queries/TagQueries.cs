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
    /// <summary>
    /// The "new" marks a subject has on the watched folders, on what lies in them and, for the first of them, on its files;
    /// with <paramref name="deepSearch"/> at any depth of every watched folder. The query is written from the marks of the
    /// subject, not from the content of the folders: a section can hold every room of the portal, an account has marks
    /// on a few of them.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<TagLinkData> NewTagsUnderFoldersAsync(int tenantId, Guid subject, string parentId, IEnumerable<int> folderIds, IEnumerable<string> entryIds, bool deepSearch)
    {
        return TagQueries.NewTagsUnderFoldersAsync(this, tenantId, subject, parentId, folderIds, entryIds, deepSearch);
    }

    /// <summary>
    /// The ids of the folders that carry a custom tag of each given name. The database compares each name on its own, so its collation decides what equals a name.
    /// The names are counted in one grouped query: with a nested condition per name a request of 100 names ended in a 500 after 30 seconds.
    /// </summary>
    public IQueryable<string> FolderIdsCarryingAllTags(int tenantId, IEnumerable<string> names)
    {
        var distinctNames = names.Distinct(StringComparer.Ordinal).ToList();

        // Not precompiled on purpose: one HAVING condition per requested name, composed into the room queries built per call
        var folders = TagLink
            .Where(l => l.TenantId == tenantId && l.EntryType == FileEntryType.Folder)
            .Join(Tag, l => l.TagId, t => t.Id, (link, tag) => new { link.EntryId, tag })
            .Where(r => r.tag.TenantId == tenantId && r.tag.Type == TagType.Custom && distinctNames.Contains(r.tag.Name))
            .GroupBy(r => r.EntryId, r => r.tag.Name);

        foreach (var name in distinctNames)
        {
            folders = folders.Where(g => g.Count(n => n == name) > 0);
        }

        return folders.Select(g => g.Key);
    }

    /// <summary>Whether the subject owns a "new" mark on any entry of the portal.</summary>
    [PreCompileQuery]
    public Task<bool> AnyNewTagAsync(int tenantId, Guid subject)
    {
        return TagQueries.AnyNewTagAsync(this, tenantId, subject);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<TagLinkData> TmpShareFileTagsAsync(int tenantId, Guid subject, FolderType folderType)
    {
        return TagQueries.TmpShareFileTagsAsync(this, tenantId, subject, folderType);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<TagLinkData> TmpShareFolderTagsAsync(int tenantId, Guid subject, FolderType folderType)
    {
        return TagQueries.TmpShareFolderTagsAsync(this, tenantId, subject, folderType);
    }

    //[PreCompileQuery]
    public IAsyncEnumerable<TagLinkData> TmpShareSBoxTagsAsync(int tenantId, Guid subject, IEnumerable<string> selectorsIds)
    {
        return TagQueries.TmpShareSBoxTagsAsync(this, tenantId, subject, selectorsIds);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<TagLinkData> ProjectsAsync(int tenantId, Guid subject)
    {
        return TagQueries.ProjectsAsync(this, tenantId, subject);
    }

    /// <summary>
    /// The "new" marks a subject has on the folders and on what lies directly in them, each with the folder its entry
    /// lies in. Written from the marks, as <see cref="NewTagsUnderFoldersAsync"/> is.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<PlacedTagLinkData> NewTagsWithParentsAsync(int tenantId, Guid subject, IEnumerable<int> folderIds, IEnumerable<string> folderIdsAsText)
    {
        return TagQueries.NewTagsWithParentsAsync(this, tenantId, subject, folderIds, folderIdsAsText);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<TagLinkData> NewTagsForSBoxAsync(int tenantId, Guid subject, IEnumerable<string> thirdpartyFolderIds)
    {
        return TagQueries.NewTagsForSBoxAsync(this, tenantId, subject, thirdpartyFolderIds);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<TagLinkData> NewTagsThirdpartyRoomsAsync(int tenantId, Guid subject)
    {
        return TagQueries.NewTagsThirdpartyRoomsAsync(this, tenantId, subject);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> ThirdpartyAccountAsync(int tenantId, FolderType folderType, Guid subject)
    {
        return TagQueries.ThirdpartyAccountAsync(this, tenantId, folderType, subject);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<TagLinkData> TagsAsync(int tenantId, Guid? subject, IEnumerable<TagType> tagType, IEnumerable<string> filesId, IEnumerable<string> foldersId)
    {
        return TagQueries.TagsAsync(this, tenantId, subject, tagType, filesId, foldersId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<TagLinkData> EntryMarksAsync(int tenantId, Guid? account, IEnumerable<TagType> commonTypes, IEnumerable<TagType> ownTypes, IEnumerable<TagType> heldTypes, IEnumerable<string> filesId, IEnumerable<string> foldersId)
    {
        return TagQueries.EntryMarksAsync(this, tenantId, account, commonTypes, ownTypes, heldTypes, filesId, foldersId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<TagLinkData> GetTagsByEntryTypeAsync(int tenantId, TagType? tagType, FileEntryType entryType, string mappedId, Guid? owner, string name)
    {
        return TagQueries.GetTagsByEntryTypeAsync(this, tenantId, tagType, entryType, mappedId, owner, name);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<string> PinnedFolderIdsAsync(int tenantId, Guid account)
    {
        return TagQueries.PinnedFolderIdsAsync(this, tenantId, account);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<TagLinkData> TagsByOwnerAsync(int tenantId, Guid owner, string entryId, params IEnumerable<TagType> tagType)
    {
        return TagQueries.TagsByOwnerAsync(this, tenantId, owner, entryId, tagType);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<TagFirstLinkData> TagsInfoAsync(int tenantId, IEnumerable<string> names, TagType type)
    {
        return TagQueries.TagsInfoAsync(this, tenantId, names, type);
    }

    [PreCompileQuery]
    public Task<int> MustBeDeletedFilesAsync(int tenantId, DateTime date)
    {
        return TagQueries.MustBeDeletedFilesAsync(this, tenantId, date);
    }

    [PreCompileQuery]
    public Task<bool> AnyTagLinkByIdsAsync(int tenantId, IEnumerable<int> tagsIds)
    {
        return TagQueries.AnyTagLinkByIdsAsync(this, tenantId, tagsIds);
    }

    [PreCompileQuery]
    public Task<int> FirstTagIdAsync(int tenantId, Guid owner, string name, TagType type)
    {
        return TagQueries.FirstTagIdAsync(this, tenantId, owner, name, type);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesTag> TagsOfOwnersAsync(int tenantId, IEnumerable<Guid> owners, IEnumerable<string> names, IEnumerable<TagType> types)
    {
        return TagQueries.TagsOfOwnersAsync(this, tenantId, owners, names, types);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesTagLink> TagLinksAsync(int tenantId, IEnumerable<int> tagIds, IEnumerable<string> entryIds)
    {
        return TagQueries.TagLinksAsync(this, tenantId, tagIds, entryIds);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> LinkedIdsOfTagsAsync(int tenantId, IEnumerable<int> tagIds, string entryId, FileEntryType entryType)
    {
        return TagQueries.LinkedIdsOfTagsAsync(this, tenantId, tagIds, entryId, entryType);
    }

    [PreCompileQuery]
    public Task<int> DeleteTagAsync()
    {
        return TagQueries.DeleteTagAsync(this);
    }

    [PreCompileQuery]
    public Task<int> UpdateTagLinkAsync(int tenantId, int tagId, FileEntryType tagEntryType, string mappedId, Guid createdBy, DateTime createOn, int count)
    {
        return TagQueries.UpdateTagLinkAsync(this, tenantId, tagId, tagEntryType, mappedId, createdBy, createOn, count);
    }


    [PreCompileQuery]
    public Task<int> DeleteTagLinksAsync(int tenantId, IEnumerable<int> tagsIds, string entryId, FileEntryType type)
    {
        return TagQueries.DeleteTagLinksAsync(this, tenantId, tagsIds, entryId, type);
    }

    [PreCompileQuery]
    public Task<int> DeleteTagLinksForEntriesAsync(int tenantId, int tagId, IEnumerable<string> entryIds, FileEntryType type)
    {
        return TagQueries.DeleteTagLinksForEntriesAsync(this, tenantId, tagId, entryIds, type);
    }

    [PreCompileQuery]
    public Task<int> DeleteTagLinksByEntryIdAsync(int tenantId, string mappedId, FileEntryType entryType, TagType tagType)
    {
        return TagQueries.DeleteTagLinksByEntryIdAsync(this, tenantId, mappedId, entryType, tagType);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> LinkedTagIdsAsync(int tenantId, string entryId, FileEntryType entryType, TagType type, string name)
    {
        return TagQueries.LinkedTagIdsAsync(this, tenantId, entryId, entryType, type, name);
    }

    [PreCompileQuery]
    public Task<int> DeleteUnlinkedTagsAsync(int tenantId, IEnumerable<int> tagsIds)
    {
        return TagQueries.DeleteUnlinkedTagsAsync(this, tenantId, tagsIds);
    }

    /// <summary>
    /// Detaches the tags of the type (and of the name, when one is given) from the entry and deletes those of them
    /// nothing else is linked to. An entry without such tags costs one read by the index and locks no row.
    /// </summary>
    // Not precompiled on purpose: several statements, each of them a compiled query.
    public async Task DeleteTagsOfEntryAsync(int tenantId, string entryId, FileEntryType entryType, TagType type, string name = null)
    {
        var tagsIds = await LinkedTagIdsAsync(tenantId, entryId, entryType, type, name).ToListAsync();

        if (tagsIds.Count == 0)
        {
            return;
        }

        // an entry has one such tag per account that opened it by a link, and MySQL gets the ids in the text of the statement
        foreach (var portion in tagsIds.Chunk(1000))
        {
            await DeleteTagLinksAsync(tenantId, portion, entryId, entryType);
            await DeleteUnlinkedTagsAsync(tenantId, portion);
        }
    }

    /// <summary>
    /// <see cref="DeleteTagsOfEntryAsync"/> for many entries of one kind: one read for all of them, and no write when
    /// none of them has such a tag.
    /// </summary>
    // Not precompiled on purpose: several statements, each of them a compiled query.
    public async Task DeleteTagsOfEntriesAsync(int tenantId, IReadOnlyCollection<string> entryIds, FileEntryType entryType, TagType type)
    {
        if (entryIds.Count == 0)
        {
            return;
        }

        var tagsIds = await LinkedTagIdsOfEntriesAsync(tenantId, entryIds, entryType, type).Distinct().ToListAsync();

        // MySQL gets the ids in the text of the statement
        foreach (var portion in tagsIds.Chunk(1000))
        {
            await DeleteTagLinksOfEntriesAsync(tenantId, portion, entryIds, entryType);
            await DeleteUnlinkedTagsAsync(tenantId, portion);
        }
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> LinkedTagIdsOfEntriesAsync(int tenantId, IEnumerable<string> entryIds, FileEntryType entryType, TagType type)
    {
        return TagQueries.LinkedTagIdsOfEntriesAsync(this, tenantId, entryIds, entryType, type);
    }

    [PreCompileQuery]
    public Task<int> DeleteTagLinksOfEntriesAsync(int tenantId, IEnumerable<int> tagsIds, IEnumerable<string> entryIds, FileEntryType type)
    {
        return TagQueries.DeleteTagLinksOfEntriesAsync(this, tenantId, tagsIds, entryIds, type);
    }

    [PreCompileQuery]
    public Task<int> DeleteTagLinksByTagIdAsync(int tenantId, int id)
    {
        return TagQueries.DeleteTagLinksByTagIdAsync(this, tenantId, id);
    }

    [PreCompileQuery]
    public Task<int> DeleteTagByIdAsync(int tenantId, int id)
    {
        return TagQueries.DeleteTagByIdAsync(this, tenantId, id);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<TagLinkData> TagLinkDataAsync(int tenantId, IEnumerable<string> filesId, IEnumerable<string> foldersId, Guid subject)
    {
        return TagQueries.TagLinkDataAsync(this, tenantId, filesId, foldersId, subject);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<TagLinkData> NewTagLinksOfOwnersAsync(int tenantId, IEnumerable<string> filesId, IEnumerable<string> foldersId, IEnumerable<Guid> owners)
    {
        return TagQueries.NewTagLinksOfOwnersAsync(this, tenantId, filesId, foldersId, owners);
    }

    [PreCompileQuery]
    public Task<int> IncrementNewTagsAsync(int tenantId, IEnumerable<int> tagsIds, FileEntryType tagEntryType, string mappedId, Guid createdBy, DateTime createOn)
    {
        return TagQueries.IncrementNewTagsAsync(this, tenantId, tagsIds, tagEntryType, mappedId, createdBy, createOn);
    }
}

static file class TagQueries
{
    // The parent of a file is compared as text on purpose, do not compare it by the number: on MySQL the comparison by
    // the number can read the files of the folder again for each mark. Not checked on PostgreSQL.
    public static readonly Func<FilesDbContext, int, Guid, string, IEnumerable<int>, IEnumerable<string>, bool, IAsyncEnumerable<TagLinkData>> NewTagsUnderFoldersAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid subject, string parentId, IEnumerable<int> folderIds, IEnumerable<string> entryIds, bool deepSearch) =>
                ctx.Tag
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => subject == Guid.Empty || r.Owner == subject)
                    .Where(r => r.Type == TagType.New)
                    .Join(ctx.TagLink, r => r.Id, l => l.TagId,
                        (tag, link) => new TagLinkData { Tag = tag, Link = link })
                    .Where(r => r.Link.TenantId == r.Tag.TenantId)
                    .Where(r =>
                        r.Link.EntryType == FileEntryType.Folder &&
                            (entryIds.Contains(r.Link.EntryId) ||
                             ctx.Tree.Any(t =>
                                 t.FolderId == (Regex.IsMatch(r.Link.EntryId, "^[0-9]+$") ? Convert.ToInt32(r.Link.EntryId) : -1) &&
                                 folderIds.Contains(t.ParentId) &&
                                 (deepSearch || t.Level == 1))) ||
                        r.Link.EntryType == FileEntryType.File &&
                            ctx.Files.Any(f =>
                                f.TenantId == tenantId &&
                                f.Id == (Regex.IsMatch(r.Link.EntryId, "^[0-9]+$") ? Convert.ToInt32(r.Link.EntryId) : -1) &&
                                (f.ParentId.ToString() == parentId ||
                                 deepSearch && ctx.Tree.Any(t => t.FolderId == f.ParentId && folderIds.Contains(t.ParentId))))));

    public static readonly Func<FilesDbContext, int, Guid, IEnumerable<int>, IEnumerable<string>, IAsyncEnumerable<PlacedTagLinkData>> NewTagsWithParentsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid subject, IEnumerable<int> folderIds, IEnumerable<string> folderIdsAsText) =>
                ctx.Tag
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => subject == Guid.Empty || r.Owner == subject)
                    .Where(r => r.Type == TagType.New)
                    .Join(ctx.TagLink, r => r.Id, l => l.TagId,
                        (tag, link) => new TagLinkData { Tag = tag, Link = link })
                    .Where(r => r.Link.TenantId == r.Tag.TenantId)
                    .Where(r =>
                        r.Link.EntryType == FileEntryType.Folder &&
                            (folderIdsAsText.Contains(r.Link.EntryId) ||
                             ctx.Tree.Any(t =>
                                 t.FolderId == (Regex.IsMatch(r.Link.EntryId, "^[0-9]+$") ? Convert.ToInt32(r.Link.EntryId) : -1) &&
                                 folderIds.Contains(t.ParentId) &&
                                 t.Level == 1)) ||
                        r.Link.EntryType == FileEntryType.File &&
                            ctx.Files.Any(f =>
                                f.TenantId == tenantId &&
                                f.Id == (Regex.IsMatch(r.Link.EntryId, "^[0-9]+$") ? Convert.ToInt32(r.Link.EntryId) : -1) &&
                                folderIdsAsText.Contains(f.ParentId.ToString())))
                    .Select(r => new PlacedTagLinkData
                    {
                        Mark = r,
                        ParentId = r.Link.EntryType == FileEntryType.Folder
                            ? ctx.Tree
                                .Where(t => t.FolderId == (Regex.IsMatch(r.Link.EntryId, "^[0-9]+$") ? Convert.ToInt32(r.Link.EntryId) : -1) && t.Level == 1)
                                .Select(t => (int?)t.ParentId)
                                .FirstOrDefault()
                            : ctx.Files
                                .Where(f => f.TenantId == tenantId && f.Id == (Regex.IsMatch(r.Link.EntryId, "^[0-9]+$") ? Convert.ToInt32(r.Link.EntryId) : -1))
                                .Select(f => (int?)f.ParentId)
                                .FirstOrDefault()
                    }));

    public static readonly Func<FilesDbContext, int, Guid, Task<bool>> AnyNewTagAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid subject) =>
                ctx.Tag
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.Owner == subject)
                    .Where(r => r.Type == TagType.New)
                    .Any(r => ctx.TagLink.Any(l => l.TenantId == r.TenantId && l.TagId == r.Id)));

    public static readonly Func<FilesDbContext, int, Guid, FolderType, IAsyncEnumerable<TagLinkData>> TmpShareFileTagsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid subject, FolderType folderType) =>
                ctx.Tag

                    .Where(r => r.TenantId == tenantId)
                    .Where(r => subject == Guid.Empty || r.Owner == subject)
                    .Where(r => r.Type == TagType.New)
                    .Join(ctx.TagLink, r => r.Id, l => l.TagId,
                        (tag, link) => new TagLinkData { Tag = tag, Link = link })
                    .Where(r => r.Link.TenantId == r.Tag.TenantId)
                    .Where(r => ctx.Security.Any(a =>
                        a.TenantId == tenantId && a.EntryId == r.Link.EntryId && a.EntryType == r.Link.EntryType))
                    .Join(ctx.Files,
                        r => Regex.IsMatch(r.Link.EntryId, "^[0-9]+$") ? Convert.ToInt32(r.Link.EntryId) : -1,
                        f => f.Id, (tagLink, file) => new { tagLink, file })
                    .Where(r => r.file.TenantId == tenantId && r.file.CreateBy != subject &&
                                r.tagLink.Link.EntryType == FileEntryType.File)
                    .Select(r => new
                    {
                        r.tagLink,
                        root = ctx.Folders
                            .Join(ctx.Tree, a => a.Id, b => b.ParentId, (folder, tree) => new { folder, tree })
                            .Where(x => x.folder.TenantId == tenantId && x.tree.FolderId == r.file.ParentId)
                            .OrderByDescending(r1 => r1.tree.Level)
                            .Select(r1 => r1.folder)
                            .Take(1)
                            .FirstOrDefault()
                    })
                    .Where(r => r.root.FolderType == folderType)
                    .Select(r => r.tagLink)
                    .Distinct());

    public static readonly Func<FilesDbContext, int, Guid, FolderType, IAsyncEnumerable<TagLinkData>> TmpShareFolderTagsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid subject, FolderType folderType) =>
                ctx.Tag

                    .Where(r => r.TenantId == tenantId)
                    .Where(r => subject == Guid.Empty || r.Owner == subject)
                    .Where(r => r.Type == TagType.New)
                    .Join(ctx.TagLink, r => r.Id, l => l.TagId,
                        (tag, link) => new TagLinkData { Tag = tag, Link = link })
                    .Where(r => r.Link.TenantId == r.Tag.TenantId)
                    .Where(r => ctx.Security.Any(a =>
                        a.TenantId == tenantId && a.EntryId == r.Link.EntryId && a.EntryType == r.Link.EntryType))
                    .Join(ctx.Folders,
                        r => Regex.IsMatch(r.Link.EntryId, "^[0-9]+$") ? Convert.ToInt32(r.Link.EntryId) : -1,
                        f => f.Id, (tagLink, folder) => new { tagLink, folder })
                    .Where(r => r.folder.TenantId == tenantId && r.folder.CreateBy != subject &&
                                r.tagLink.Link.EntryType == FileEntryType.Folder)
                    .Select(r => new
                    {
                        r.tagLink,
                        root = ctx.Folders
                            .Join(ctx.Tree, a => a.Id, b => b.ParentId, (folder, tree) => new { folder, tree })
                            .Where(x => x.folder.TenantId == tenantId)
                            .Where(x => x.tree.FolderId == r.folder.ParentId)
                            .OrderByDescending(r1 => r1.tree.Level)
                            .Select(r1 => r1.folder)
                            .Take(1)
                            .FirstOrDefault()
                    })
                    .Where(r => r.root.FolderType == folderType)
                    .Select(r => r.tagLink)
                    .Distinct());

    public static readonly Func<FilesDbContext, int, Guid, IEnumerable<string>, IAsyncEnumerable<TagLinkData>> TmpShareSBoxTagsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid subject, IEnumerable<string> selectorsIds) =>
                ctx.Tag
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => subject == Guid.Empty || r.Owner == subject)
                    .Where(r => r.Type == TagType.New)
                    .Join(ctx.TagLink, r => r.Id, l => l.TagId, (tag, link) => new TagLinkData { Tag = tag, Link = link })
                    .Where(r => r.Link.TenantId == r.Tag.TenantId)
                    .Where(r => ctx.Security.Any(a => a.TenantId == tenantId && a.EntryId == r.Link.EntryId && a.EntryType == r.Link.EntryType))
                    .Join(ctx.ThirdpartyIdMapping, r => r.Link.EntryId, r => r.HashId, (tagLink, mapping) => new { tagLink, mapping })
                    .Where(r => r.mapping.TenantId == r.tagLink.Link.TenantId)
                    .Join(ctx.ThirdpartyAccount, r => r.mapping.TenantId, r => r.TenantId, (tagLinkMapping, account) => new { tagLinkMapping.tagLink, tagLinkMapping.mapping, account })
                    .Where(r => r.account.UserId != subject &&
                                r.account.FolderType == FolderType.USER &&
                                selectorsIds.Any(id => r.mapping.Id.StartsWith(id + "-" + r.account.Id)))
                    .Select(r => r.tagLink)
                    .Distinct());

    public static readonly Func<FilesDbContext, int, Guid, IAsyncEnumerable<TagLinkData>> ProjectsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid subject) =>
                ctx.Tag

                    .Where(r => r.TenantId == tenantId)
                    .Where(r => subject == Guid.Empty || r.Owner == subject)
                    .Where(r => r.Type == TagType.New)
                    .Join(ctx.TagLink, r => r.Id, l => l.TagId,
                        (tag, link) => new TagLinkData { Tag = tag, Link = link })
                    .Where(r => r.Link.TenantId == r.Tag.TenantId)
                    .Join(ctx.BunchObjects, r => r.Link.TenantId, r => r.TenantId,
                        (tagLink, bunch) => new { tagLink, bunch })
                    .Where(r => r.bunch.LeftNode == r.tagLink.Link.EntryId &&
                                r.tagLink.Link.EntryType == FileEntryType.Folder &&
                                r.bunch.RightNode.StartsWith("projects/project/"))
                    .Select(r => r.tagLink)
                    .Distinct());

    public static readonly Func<FilesDbContext, int, Guid, IEnumerable<string>, IAsyncEnumerable<TagLinkData>> NewTagsForSBoxAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid subject, IEnumerable<string> thirdpartyFolderIds) =>
                ctx.Tag

                    .Where(r => r.TenantId == tenantId)
                    .Where(r => subject == Guid.Empty || r.Owner == subject)
                    .Where(r => r.Type == TagType.New)
                    .Join(ctx.TagLink, r => r.Id, l => l.TagId,
                        (tag, link) => new TagLinkData { Tag = tag, Link = link })
                    .Where(r => r.Link.TenantId == r.Tag.TenantId)
                    .Join(ctx.ThirdpartyIdMapping, r => r.Link.EntryId, r => r.HashId,
                        (tagLink, mapping) => new { tagLink, mapping })
                    .Where(r => r.mapping.TenantId == tenantId &&
                                thirdpartyFolderIds.Contains(r.mapping.Id) &&
                                r.tagLink.Tag.Owner == subject &&
                                r.tagLink.Link.EntryType == FileEntryType.Folder)
                    .Select(r => r.tagLink)
                    .Distinct());

    public static readonly Func<FilesDbContext, int, Guid, IAsyncEnumerable<TagLinkData>> NewTagsThirdpartyRoomsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid subject) =>
                ctx.Tag

                    .Where(r => r.TenantId == tenantId)
                    .Where(r => subject == Guid.Empty || r.Owner == subject)
                    .Where(r => r.Type == TagType.New)
                    .Join(ctx.TagLink, r => r.Id, l => l.TagId,
                        (tag, link) => new TagLinkData { Tag = tag, Link = link })
                    .Where(r => r.Link.TenantId == r.Tag.TenantId)
                    .Join(ctx.ThirdpartyIdMapping, r => r.Link.EntryId, r => r.HashId,
                        (tagLink, mapping) => new { tagLink, mapping })
                    .Where(r => r.mapping.TenantId == tenantId && r.tagLink.Tag.Owner == subject &&
                                r.tagLink.Link.EntryType == FileEntryType.Folder)
                    .Join(ctx.ThirdpartyAccount, r => r.mapping.Id, r => r.FolderId,
                        (tagLinkData, account) => new { tagLinkData, account })
                    .Where(r => r.tagLinkData.mapping.Id == r.account.FolderId &&
                                r.account.FolderType == FolderType.VirtualRooms)
                    .Select(r => r.tagLinkData.tagLink).Distinct());

    public static readonly Func<FilesDbContext, int, FolderType, Guid, IAsyncEnumerable<int>> ThirdpartyAccountAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, FolderType folderType, Guid subject) =>
                ctx.ThirdpartyAccount
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.FolderType == folderType)
                    .Where(r => folderType != FolderType.USER || r.UserId == subject)
                    .Select(r => r.Id));

    // subject: null for the links of every account, otherwise only the links the account made
    public static readonly Func<FilesDbContext, int, Guid?, IEnumerable<TagType>, IEnumerable<string>, IEnumerable<string>, IAsyncEnumerable<TagLinkData>> TagsAsync =
            Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid? subject, IEnumerable<TagType> tagType, IEnumerable<string> filesId, IEnumerable<string> foldersId) =>
                ctx.Tag.Where(r => r.TenantId == tenantId)
                    .Join(ctx.TagLink, r => r.Id, l => l.TagId,
                        (tag, link) => new TagLinkData { Tag = tag, Link = link })
                    .Where(r => r.Link.TenantId == r.Tag.TenantId)
                    .Where(r => subject == null || r.Link.CreateBy == subject)
                    .Where(r => tagType.Contains(r.Tag.Type))
                    .Where(r => r.Link.EntryType == FileEntryType.File && filesId.Contains(r.Link.EntryId)
                                || r.Link.EntryType == FileEntryType.Folder && foldersId.Contains(r.Link.EntryId)));

    // The marks a list of entries shows, in one statement instead of one per kind of mark. The three kinds differ in
    // whose mark counts: a tag of commonTypes whoever linked it (TagsAsync without a subject), a tag of ownTypes by the
    // account that made the link (TagsAsync with a subject), a tag of heldTypes - a "new" mark, a new room - by the
    // owner of the tag (TagLinkDataAsync), since another account makes those links for it.
    // account: null for every account, as the subject of those two queries.
    // The link is joined to itself on purpose, do not fold the two joins into one. The first use of the link takes its
    // key alone (tenant, tag, entry, type), the tag then tells whether the link counts, and the second use reads the
    // row of a link whose tag counts: an entry has a "new" mark for each member, and one is asked for.
    // On MySQL the first use can be answered from the index of the entries (entry_id) without the rows of the links: an
    // InnoDB index holds the primary key, which is the key of a link. Not checked on PostgreSQL, whose index of the
    // entries (idx_entry_id) has no tag_id.
    public static readonly Func<FilesDbContext, int, Guid?, IEnumerable<TagType>, IEnumerable<TagType>, IEnumerable<TagType>, IEnumerable<string>, IEnumerable<string>, IAsyncEnumerable<TagLinkData>> EntryMarksAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid? account, IEnumerable<TagType> commonTypes, IEnumerable<TagType> ownTypes, IEnumerable<TagType> heldTypes, IEnumerable<string> filesId, IEnumerable<string> foldersId) =>
                ctx.TagLink.Where(k => k.TenantId == tenantId)
                    .Where(k => k.EntryType == FileEntryType.File && filesId.Contains(k.EntryId)
                                || k.EntryType == FileEntryType.Folder && foldersId.Contains(k.EntryId))
                    .Join(ctx.Tag, k => k.TagId, r => r.Id, (key, tag) => new { key, tag })
                    .Where(r => r.tag.TenantId == tenantId)
                    .Where(r => commonTypes.Contains(r.tag.Type)
                                || ownTypes.Contains(r.tag.Type)
                                || heldTypes.Contains(r.tag.Type) && (account == null || r.tag.Owner == account))
                    .Join(ctx.TagLink,
                        r => new { r.key.TenantId, r.key.TagId, r.key.EntryId, r.key.EntryType },
                        l => new { l.TenantId, l.TagId, l.EntryId, l.EntryType },
                        (r, link) => new TagLinkData { Tag = r.tag, Link = link })
                    .Where(r => commonTypes.Contains(r.Tag.Type)
                                || ownTypes.Contains(r.Tag.Type) && (account == null || r.Link.CreateBy == account)
                                || heldTypes.Contains(r.Tag.Type) && (account == null || r.Tag.Owner == account)));

    public static readonly Func<FilesDbContext, int, TagType?, FileEntryType, string, Guid?, string, IAsyncEnumerable<TagLinkData>> GetTagsByEntryTypeAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
        (FilesDbContext ctx, int tenantId, TagType? tagType, FileEntryType entryType, string mappedId, Guid? owner, string name) =>
            ctx.Tag.Where(r => r.TenantId == tenantId)
            .Join(ctx.TagLink, r => r.Id, l => l.TagId, (tag, link) => new TagLinkData { Tag = tag, Link = link })
            .Where(r => r.Link.TenantId == r.Tag.TenantId)
            .Where(r => tagType == null || r.Tag.Type == tagType.Value)
            .Where(r => owner == null || r.Tag.Owner == owner.Value)
            .Where(r => r.Link.EntryType == entryType)
            .Where(r => r.Link.EntryId == mappedId)
            .Where(r => name == null || r.Tag.Name == name));

    // The stored ids of the folders the account pinned: the links the account made (the rule EntryMarksAsync reads a
    // pin by) to its own pin tag, which is the tag a pin is written to and removed from. No list of entries goes in.
    public static readonly Func<FilesDbContext, int, Guid, IAsyncEnumerable<string>> PinnedFolderIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid account) =>
                ctx.Tag.Where(r => r.TenantId == tenantId && r.Owner == account && r.Type == TagType.Pin)
                    .Join(ctx.TagLink, r => r.Id, l => l.TagId,
                        (tag, link) => new TagLinkData { Tag = tag, Link = link })
                    .Where(r => r.Link.TenantId == r.Tag.TenantId)
                    .Where(r => r.Link.EntryType == FileEntryType.Folder && r.Link.CreateBy == account)
                    .Select(r => r.Link.EntryId));

    public static readonly Func<FilesDbContext, int, Guid, string, IEnumerable<TagType>, IAsyncEnumerable<TagLinkData>> TagsByOwnerAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid owner, string entryId, IEnumerable<TagType> tagType) =>
                ctx.Tag.Where(r => r.TenantId == tenantId)
                    .Join(ctx.TagLink, r => r.Id, l => l.TagId,
                        (tag, link) => new TagLinkData { Tag = tag, Link = link })
                    .Where(r => r.Link.TenantId == r.Tag.TenantId)
                    .Where(r => entryId == null || r.Link.EntryId == entryId)
                    .Where(r => tagType.Contains(r.Tag.Type))
                    .Where(r => owner == Guid.Empty || r.Tag.Owner == owner)
                    .OrderByDescending(r => r.Link.CreateOn)
                    .AsQueryable());

    // The first link of a tag is read as two scalar subqueries, each a lookup by the primary key of the links
    // (tenant, tag, entry, entry type). Selecting the link row itself made MySQL number every row of the link
    // table, of every tenant, for each call.
    public static readonly Func<FilesDbContext, int, IEnumerable<string>, TagType, IAsyncEnumerable<TagFirstLinkData>> TagsInfoAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<string> names, TagType type) =>
                ctx.Tag.Where(r => r.TenantId == tenantId && r.Type == type && names.Contains(r.Name))
                .Select(r => new TagFirstLinkData
                {
                    Tag = r,
                    EntryId = ctx.TagLink
                        .Where(l => l.TenantId == tenantId && l.TagId == r.Id)
                        .OrderBy(l => l.EntryId)
                        .ThenBy(l => l.EntryType)
                        .Select(l => l.EntryId)
                        .FirstOrDefault(),
                    EntryType = ctx.TagLink
                        .Where(l => l.TenantId == tenantId && l.TagId == r.Id)
                        .OrderBy(l => l.EntryId)
                        .ThenBy(l => l.EntryType)
                        .Select(l => (FileEntryType?)l.EntryType)
                        .FirstOrDefault()
                }));

    public static readonly Func<FilesDbContext, int, DateTime, Task<int>> MustBeDeletedFilesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, DateTime date) =>
                ctx.Tag.Where(r => r.TenantId == tenantId)
                    .Join(ctx.TagLink, r => r.Id, l => l.TagId, (tag, link) => new TagLinkData { Tag = tag, Link = link })
                    .Where(r => r.Link.TenantId == r.Tag.TenantId)
                    .Where(r => (r.Tag.Type == TagType.New || r.Tag.Type == TagType.Recent) && r.Link.CreateOn <= date)
                    .Select(r => r.Link)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, Task<bool>> AnyTagLinkByIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> tagsIds) =>
                ctx.TagLink.Any(r => r.TenantId == tenantId && tagsIds.Contains(r.TagId)));

    public static readonly Func<FilesDbContext, int, IEnumerable<Guid>, IEnumerable<string>, IEnumerable<TagType>, IAsyncEnumerable<DbFilesTag>> TagsOfOwnersAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<Guid> owners, IEnumerable<string> names, IEnumerable<TagType> types) =>
                ctx.Tag
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => owners.Contains(r.Owner) && types.Contains(r.Type) && names.Contains(r.Name)));

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IEnumerable<string>, IAsyncEnumerable<DbFilesTagLink>> TagLinksAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> tagIds, IEnumerable<string> entryIds) =>
                ctx.TagLink
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => tagIds.Contains(r.TagId) && entryIds.Contains(r.EntryId)));

    public static readonly Func<FilesDbContext, int, Guid, string, TagType, Task<int>> FirstTagIdAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid owner, string name, TagType type) =>
                ctx.Tag
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.Owner == owner)
                    .Where(r => r.Name == name)
                    .Where(r => r.Type == type)
                    .Select(r => r.Id)
                    .FirstOrDefault());

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, string, FileEntryType, IAsyncEnumerable<int>> LinkedIdsOfTagsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> tagIds, string entryId, FileEntryType entryType) =>
                ctx.TagLink
                    .Where(r => r.TenantId == tenantId && tagIds.Contains(r.TagId) && r.EntryId == entryId && r.EntryType == entryType)
                    .Select(r => r.TagId));

    public static readonly Func<FilesDbContext, Task<int>> DeleteTagAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx) =>
                (from ft in ctx.Tag
                 join ftl in ctx.TagLink.DefaultIfEmpty() on new { ft.TenantId, ft.Id } equals new
                 {
                     ftl.TenantId,
                     Id = ftl.TagId
                 }
                 where ftl == null
                 select ft).ExecuteDelete());


    public static readonly Func<FilesDbContext, int, int, FileEntryType, string, Guid, DateTime, int, Task<int>> UpdateTagLinkAsync =
        (FilesDbContext ctx, int tenantId, int tagId, FileEntryType tagEntryType, string mappedId, Guid createdBy, DateTime createOn, int count) =>
            ctx.TagLink
                .Where(r => r.TenantId == tenantId)
                .Where(r => r.TagId == tagId)
                .Where(r => r.EntryType == tagEntryType)
                .Where(r => r.EntryId == mappedId)
                .ExecuteUpdateAsync(f => f
                    .SetProperty(p => p.CreateBy, createdBy)
                    .SetProperty(p => p.CreateOn, createOn)
                    .SetProperty(p => p.Count, count));

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, string, FileEntryType, Task<int>>
        DeleteTagLinksAsync = Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> tagsIds, string entryId, FileEntryType type) =>
                ctx.TagLink
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => tagsIds.Contains(r.TagId) && r.EntryId == entryId && r.EntryType == type)
                    .ExecuteDelete());

    // One tag, many entries - the shape RemoveTagLinksAsync needs. Keyed on a single tag id rather
    // than a set of them on purpose: a set on both sides would delete the cross-product, including
    // (tag, entry) pairs the caller never asked to detach.
    public static readonly Func<FilesDbContext, int, int, IEnumerable<string>, FileEntryType, Task<int>>
        DeleteTagLinksForEntriesAsync = Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int tagId, IEnumerable<string> entryIds, FileEntryType type) =>
                ctx.TagLink
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.TagId == tagId && entryIds.Contains(r.EntryId) && r.EntryType == type)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, string, FileEntryType, TagType, Task<int>> DeleteTagLinksByEntryIdAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, string mappedId, FileEntryType entryType, TagType tagType) =>
                ctx.TagLink
                    .Where(r => r.TenantId == tenantId)
                    .Where(l => l.EntryId == mappedId && l.EntryType == entryType)
                    .Join(ctx.Tag, l => l.TagId, t => t.Id, (l, t) => new { l, t.Type })
                    .Where(r => r.Type == tagType)
                    .Select(r => r.l)
                    .ExecuteDelete());

    // The tenant is named on the link as well as on the tag: the index of the links starts with it, and without it
    // every link of every portal is read.
    public static readonly Func<FilesDbContext, int, string, FileEntryType, TagType, string, IAsyncEnumerable<int>> LinkedTagIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, string entryId, FileEntryType entryType, TagType type, string name) =>
                ctx.TagLink
                    .Where(l => l.TenantId == tenantId && l.EntryId == entryId && l.EntryType == entryType)
                    .Join(ctx.Tag, l => l.TagId, t => t.Id, (l, t) => t)
                    .Where(t => t.TenantId == tenantId && t.Type == type)
                    .Where(t => string.IsNullOrEmpty(name) || t.Name == name)
                    .Select(t => t.Id));

    public static readonly Func<FilesDbContext, int, IEnumerable<string>, FileEntryType, TagType, IAsyncEnumerable<int>> LinkedTagIdsOfEntriesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<string> entryIds, FileEntryType entryType, TagType type) =>
                ctx.TagLink
                    .Where(l => l.TenantId == tenantId && entryIds.Contains(l.EntryId) && l.EntryType == entryType)
                    .Join(ctx.Tag, l => l.TagId, t => t.Id, (l, t) => t)
                    .Where(t => t.TenantId == tenantId && t.Type == type)
                    .Select(t => t.Id));

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IEnumerable<string>, FileEntryType, Task<int>> DeleteTagLinksOfEntriesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> tagsIds, IEnumerable<string> entryIds, FileEntryType type) =>
                ctx.TagLink
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => tagsIds.Contains(r.TagId) && entryIds.Contains(r.EntryId) && r.EntryType == type)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, Task<int>> DeleteUnlinkedTagsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> tagsIds) =>
                ctx.Tag
                    .Where(r => r.TenantId == tenantId && tagsIds.Contains(r.Id))
                    .Where(r => !ctx.TagLink.Any(a => a.TenantId == tenantId && a.TagId == r.Id))
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, int, Task<int>> DeleteTagLinksByTagIdAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int id) =>
                ctx.TagLink
                    .Where(r => r.TenantId == tenantId &&
                                r.TagId == id)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, int, Task<int>> DeleteTagByIdAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int id) =>
                ctx.Tag
                    .Where(r => r.TenantId == tenantId && r.Id == id)
                    .ExecuteDelete());

    public static readonly
        Func<FilesDbContext, int, IEnumerable<string>, IEnumerable<string>, Guid, IAsyncEnumerable<TagLinkData>> TagLinkDataAsync =
            Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<string> filesId, IEnumerable<string> foldersId, Guid subject) =>
                ctx.Tag
                    .Where(r => r.TenantId == tenantId)
                    .Join(ctx.TagLink, r => r.Id, l => l.TagId,
                        (tag, link) => new TagLinkData { Tag = tag, Link = link })
                    .Where(r => r.Link.TenantId == r.Tag.TenantId)
                    .Where(r => r.Tag.Type == TagType.New)
                    .Where(x => x.Link.EntryId != null)
                    // a file and a folder can have the same id, so each id is looked up with its own type
                    .Where(r => r.Link.EntryType == FileEntryType.File && filesId.Contains(r.Link.EntryId)
                                || r.Link.EntryType == FileEntryType.Folder && foldersId.Contains(r.Link.EntryId))
                    .Where(r => subject == Guid.Empty || r.Tag.Owner == subject));

    public static readonly Func<FilesDbContext, int, IEnumerable<string>, IEnumerable<string>, IEnumerable<Guid>, IAsyncEnumerable<TagLinkData>> NewTagLinksOfOwnersAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<string> filesId, IEnumerable<string> foldersId, IEnumerable<Guid> owners) =>
                ctx.Tag
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.Type == TagType.New && owners.Contains(r.Owner))
                    .Join(ctx.TagLink, r => r.Id, l => l.TagId,
                        (tag, link) => new TagLinkData { Tag = tag, Link = link })
                    .Where(r => r.Link.TenantId == r.Tag.TenantId)
                    .Where(r => r.Link.EntryType == FileEntryType.File && filesId.Contains(r.Link.EntryId)
                                || r.Link.EntryType == FileEntryType.Folder && foldersId.Contains(r.Link.EntryId)));

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, FileEntryType, string, Guid, DateTime, Task<int>>
        IncrementNewTagsAsync = (FilesDbContext ctx, int tenantId, IEnumerable<int> tagsIds, FileEntryType tagEntryType, string mappedId, Guid createdBy, DateTime createOn) =>
            ctx.TagLink
                .Where(r => r.TenantId == tenantId)
                .Where(r => tagsIds.Contains(r.TagId))
                .Where(r => r.EntryType == tagEntryType)
                .Where(r => r.EntryId == mappedId)
                .ExecuteUpdateAsync(f => f
                    .SetProperty(p => p.CreateBy, createdBy)
                    .SetProperty(p => p.CreateOn, createOn)
                    .SetProperty(p => p.Count, p => p.Count + 1));
}
