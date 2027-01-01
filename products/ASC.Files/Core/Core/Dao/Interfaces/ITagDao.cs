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

namespace ASC.Files.Core;

public interface ITagDao<T>
{
    IAsyncEnumerable<Tag> GetTagsAsync(Guid subject, IEnumerable<TagType> tagType, IEnumerable<FileEntry<T>> fileEntries);
    IAsyncEnumerable<Tag> GetTagsAsync(T entryId, FileEntryType entryType, TagType? tagType, Guid? owner = null, string name = null);
    IAsyncEnumerable<Tag> GetTagsAsync(IEnumerable<TagType> tagType, IEnumerable<FileEntry<T>> fileEntries);
    IAsyncEnumerable<Tag> GetTagsAsync(Guid owner, T entryId, params IEnumerable<TagType> tagType);

    /// <summary>
    /// The marks of the entries in one read: the tags of <paramref name="commonTypes"/> whoever linked them, the tags
    /// of <paramref name="ownTypes"/> that <paramref name="account"/> linked, and the tags of
    /// <paramref name="heldTypes"/> that belong to the account whoever linked them - the "new" marks and the new-room
    /// marks, which another account makes for it. An empty account stands for every account, as it does in
    /// <see cref="GetTagsAsync(Guid, IEnumerable{TagType}, IEnumerable{FileEntry{T}})"/> and
    /// <see cref="GetNewTagsAsync(Guid, IEnumerable{FileEntry{T}})"/>, which this read replaces for a list.
    /// </summary>
    IAsyncEnumerable<Tag> GetMarksAsync(Guid account, IEnumerable<TagType> commonTypes, IEnumerable<TagType> ownTypes, IEnumerable<TagType> heldTypes, IEnumerable<FileEntry<T>> fileEntries);

    /// <summary>
    /// Returns the ids of the given folders that the account pinned. The pins of the account are read by one
    /// statement, without the list of the folders, so the cost does not grow with the list. A GET request sends that
    /// statement once per account, however many lists it asks about.
    /// </summary>
    /// <param name="account">The account whose pins are read.</param>
    /// <param name="folders">The folders to look up.</param>
    /// <returns>The ids of the pinned folders among the given ones.</returns>
    Task<HashSet<T>> GetPinnedAsync(Guid account, IReadOnlyCollection<Folder<T>> folders);

    /// <summary>
    /// The stored ids of the folders the account pinned, by the read <see cref="GetPinnedAsync"/> looks into: a GET
    /// request sends its statement once per account. The set is shared by its callers and only looked into.
    /// </summary>
    Task<IReadOnlySet<string>> GetPinnedStoredIdsAsync(Guid account);
    IAsyncEnumerable<Tag> GetNewTagsAsync(Guid subject, Folder<T> parentFolder, bool deepSearch);

    /// <summary>
    /// What <see cref="GetNewTagsAsync(Guid, Folder{T}, bool)"/> without the deep search returns for each of the folders,
    /// by the id of the folder. For the sections of a start page: stored folders are answered together.
    /// </summary>
    Task<Dictionary<T, List<Tag>>> GetNewTagsOfFoldersAsync(Guid subject, IReadOnlyCollection<Folder<T>> folders);
    IAsyncEnumerable<Tag> GetNewTagsAsync(Guid subject, IEnumerable<FileEntry<T>> fileEntries);
    IAsyncEnumerable<Tag> GetNewTagsAsync(Guid subject, FileEntry<T> fileEntry);

    /// <summary>
    /// Whether <paramref name="subject"/> owns a "new" tag linked to an entry. A subject that owns none has no "new"
    /// mark on any entry, so a caller with several marks to look up asks this first and skips them. While a request
    /// is served the answer is read once for it; with <paramref name="readNow"/> it is read again, for a caller that
    /// stores what it derives from the answer past the request.
    /// </summary>
    Task<bool> OwnsNewTagAsync(Guid subject, bool readNow = false);

    /// <summary>
    /// Tells the DAO that the caller has just read a linked "new" tag of <paramref name="subject"/>, so that
    /// <see cref="OwnsNewTagAsync"/> answers "owns one" for the request without a read. For a caller that goes on to
    /// decide a write from the marks it reads next.
    /// </summary>
    void NoteNewTagOwner(Guid subject);

    /// <summary>The "new" marks that the given accounts have on the entries.</summary>
    IAsyncEnumerable<Tag> GetNewTagsAsync(IReadOnlyCollection<Guid> subjects, IEnumerable<FileEntry<T>> fileEntries);
    Task<IEnumerable<Tag>> SaveTagsAsync(IEnumerable<Tag> tag, Guid createdBy = default);
    Task<IEnumerable<Tag>> SaveTagsAsync(Tag tag, Guid createdBy = default);

    /// <summary>
    /// Marks the room as new for each of the accounts (<see cref="TagType.NewRoom"/>). An invited group can bring in many
    /// accounts, so the stored tags and links are read together and the missing ones are inserted together.
    /// </summary>
    Task SaveNewRoomMarksAsync(Folder<T> room, IEnumerable<Guid> accounts);
    IAsyncEnumerable<TagInfo> GetTagsInfoAsync(string searchText, TagType tagType, bool byName, int from = 0, int count = 0);
    IAsyncEnumerable<TagInfo> GetTagsInfoAsync(IEnumerable<string> names, TagType type);
    Task<TagInfo> SaveTagInfoAsync(TagInfo tagInfo);
    Task<TagInfo> UpdateTagInfoAsync(TagInfo tagInfo);
    Task<bool> HasTagLinksAsync(TagInfo tagName);
    Task UpdateNewTags(IEnumerable<Tag> tag, Guid createdBy = default);
    Task UpdateNewTags(Tag tag);
    Task RemoveTagsAsync(FileEntry<T> entry, IEnumerable<int> tagsIds);
    Task RemoveTagsAsync(IEnumerable<Tag> tag);
    Task RemoveTagsAsync(Tag tag);

    /// <summary>
    /// Detaches the given tags from the entries they name, leaving the tag rows themselves alone.
    /// Use this for per-entry marks such as <see cref="TagType.New"/>, where one tag row is shared by
    /// every entry a user has marked: <see cref="RemoveTagsAsync(IEnumerable{Tag})"/> would delete
    /// that row and, with it, every other entry's mark.
    /// </summary>
    Task RemoveTagLinksAsync(IEnumerable<Tag> tags);

    /// <summary>
    /// Writes the counters of the given "new" tags, as <see cref="UpdateNewTags(IEnumerable{Tag}, Guid)"/> does for
    /// the current account, and detaches the other tags from their entries, as
    /// <see cref="RemoveTagLinksAsync(IEnumerable{Tag})"/> does, in one transaction under one hold of the lock of the
    /// portal's tags. Either list may be null or empty.
    /// </summary>
    Task UpdateNewTagsAndRemoveLinksAsync(IEnumerable<Tag> toUpdate, IEnumerable<Tag> toDetach);
    Task IncrementNewTagsAsync(IEnumerable<Tag> tags, Guid createdBy = default);
    Task<int> RemoveTagLinksAsync(T entryId, FileEntryType entryType, TagType tagType);
}