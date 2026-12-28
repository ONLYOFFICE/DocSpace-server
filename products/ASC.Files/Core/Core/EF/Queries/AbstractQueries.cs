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
    public IAsyncEnumerable<DbFolder> FoldersAsync(int tenantId, IEnumerable<int> folderId)
    {
        return AbstractQueries.FoldersAsync(this, tenantId, folderId);
    }

    [PreCompileQuery]
    public Task<int> FilesCountAsync(int tenantId, int folderId)
    {
        return AbstractQueries.FilesCountAsync(this, tenantId, folderId);
    }

    [PreCompileQuery]
    public Task<string> IdAsync(int tenantId, string hashId)
    {
        return AbstractQueries.IdAsync(this, tenantId, hashId);
    }

    [PreCompileQuery]
    public Task<bool> IsIndexingAsync(int tenantId, int parentFolderId, FileEntryType entryType)
    {
        return AbstractQueries.IsIndexingAsync(this, tenantId, parentFolderId, entryType);
    }

    [PreCompileQuery]
    public Task<DbFileOrder> GetFileOrderAsync(int tenantId, int entryId, FileEntryType entryType)
    {
        return AbstractQueries.GetFileOrderAsync(this, tenantId, entryId, entryType);
    }

    [PreCompileQuery]
    public Task<int> GetLastFileOrderAsync(int tenantId, int parentFolderId)
    {
        return AbstractQueries.GetLastFileOrderAsync(this, tenantId, parentFolderId);
    }

    [PreCompileQuery]
    public Task IncreaseFileOrderAsync(int tenantId, int parentFolderId, int newOrder, int currentOrder)
    {
        return AbstractQueries.IncreaseFileOrderAsync(this, tenantId, parentFolderId, newOrder, currentOrder);
    }

    [PreCompileQuery]
    public Task DecreaseFileOrderAsync(int tenantId, int parentFolderId, int newOrder, int currentOrder)
    {
        return AbstractQueries.DecreaseFileOrderAsync(this, tenantId, parentFolderId, newOrder, currentOrder);
    }

    [PreCompileQuery]
    public Task ChangeFilesCountAsync(int tenantId, int folderId, int counter)
    {
        return AbstractQueries.ChangeFilesCountAsync(this, tenantId, folderId, counter);
    }

    [PreCompileQuery]
    public Task ChangeFoldersCountAsync(int tenantId, int folderId, int counter)
    {
        return AbstractQueries.ChangeFoldersCountAsync(this, tenantId, folderId, counter);
    }

    [PreCompileQuery]
    public Task<int> DeleteLinksAsync(int tenantId, int entryId, FileEntryType entryType)
    {
        return AbstractQueries.DeleteLinksAsync(this, tenantId, entryId, entryType);
    }

    [PreCompileQuery]
    public Task<int> MarkAuditReferencesAsCorruptedAsync(IEnumerable<int> eventsIds)
    {
        return AbstractQueries.MarkAuditReferencesAsCorruptedAsync(this, eventsIds);
    }

    /// <summary>The ones of the users who hold a key for a file of a room, at any depth.</summary>
    [PreCompileQuery]
    public IAsyncEnumerable<Guid> FileKeyHoldersInRoomAsync(int tenantId, int roomId, IEnumerable<Guid> userIds)
    {
        return AbstractQueries.FileKeyHoldersInRoomAsync(this, tenantId, roomId, userIds);
    }

    /// <summary>The ones of the users who hold a key for one of the files.</summary>
    [PreCompileQuery]
    public IAsyncEnumerable<Guid> FileKeyHoldersAsync(int tenantId, IEnumerable<int> fileIds, IEnumerable<Guid> userIds)
    {
        return AbstractQueries.FileKeyHoldersAsync(this, tenantId, fileIds, userIds);
    }

    /// <summary>Deletes the keys the users hold for the files of a room, at any depth, and returns how many it deleted.</summary>
    [PreCompileQuery]
    public Task<int> DeleteFileKeysOfUsersInRoomAsync(int tenantId, int roomId, IEnumerable<Guid> userIds)
    {
        return AbstractQueries.DeleteFileKeysOfUsersInRoomAsync(this, tenantId, roomId, userIds);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> FileIdsWithKeyAsync(int tenantId, IEnumerable<int> fileIds, Guid userId)
    {
        return AbstractQueries.FileIdsWithKeyAsync(this, tenantId, fileIds, userId);
    }

    [PreCompileQuery]
    public Task<int> DeleteFileKeysOfUsersAsync(int tenantId, IEnumerable<int> fileIds, IEnumerable<Guid> userIds)
    {
        return AbstractQueries.DeleteFileKeysOfUsersAsync(this, tenantId, fileIds, userIds);
    }

    /// <summary>
    /// Removes the key the file holds for the user when it was made for <paramref name="storedKeyId"/>, unless that is one of
    /// the key pairs named and the key holds none of <paramref name="formerSenders"/>.
    /// </summary>
    [PreCompileQuery]
    public Task<int> DeleteFileKeyUnlessUnderAsync(int tenantId, int fileId, Guid userId, Guid storedKeyId, IEnumerable<Guid> keyIds, IEnumerable<string> formerSenders)
    {
        return AbstractQueries.DeleteFileKeyUnlessUnderAsync(this, tenantId, fileId, userId, storedKeyId, keyIds, formerSenders);
    }

    [PreCompileQuery]
    public Task<int> DeleteAllFileKeysOfUserAsync(int tenantId, Guid userId)
    {
        return AbstractQueries.DeleteAllFileKeysOfUserAsync(this, tenantId, userId);
    }

    /// <summary>The first files that hold a key for the user.</summary>
    [PreCompileQuery]
    public IAsyncEnumerable<int> FileIdsWithKeyOfUserAsync(int tenantId, Guid userId, int count)
    {
        return AbstractQueries.FileIdsWithKeyOfUserAsync(this, tenantId, userId, count);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFileKeys> FileKeysOfUserAsync(int tenantId, IEnumerable<int> fileIds, Guid userId)
    {
        return AbstractQueries.FileKeysOfUserAsync(this, tenantId, fileIds, userId);
    }

    /// <summary>Who the file holds a key for, and the key pair each was made for.</summary>
    [PreCompileQuery]
    public IAsyncEnumerable<FileKeys> FileKeyRecipientsAsync(int tenantId, int fileId)
    {
        return AbstractQueries.FileKeyRecipientsAsync(this, tenantId, fileId);
    }

    /// <summary>The keys the file holds for any of the recipients.</summary>
    [PreCompileQuery]
    public IAsyncEnumerable<DbFileKeys> FileKeysOfRecipientsAsync(int tenantId, int fileId, IEnumerable<Guid> userIds)
    {
        return AbstractQueries.FileKeysOfRecipientsAsync(this, tenantId, fileId, userIds);
    }

    /// <summary>For whom any of <paramref name="fileIds"/> holds a key among <paramref name="userIds"/>, and the key pair of each.</summary>
    [PreCompileQuery]
    public IAsyncEnumerable<FileKeys> FileKeysOfRecipientsInFilesAsync(int tenantId, IEnumerable<int> fileIds, IEnumerable<Guid> userIds)
    {
        return AbstractQueries.FileKeysOfRecipientsInFilesAsync(this, tenantId, fileIds, userIds);
    }

    [PreCompileQuery]
    public Task DeleteFileKeysAsync(int tenantId, int fileId, IEnumerable<Guid> userIds)
    {
        return AbstractQueries.DeleteFileKeysByUsersAsync(this, tenantId, fileId, userIds);
    }

    /// <summary>
    /// The encrypted current files of a room, at any depth, that hold a key for the holder and none for the recipient,
    /// after a file id, ascending.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<int> FilesWithoutKeyOfAsync(int tenantId, int roomId, Guid holderId, Guid recipientId, int afterFileId, int count)
    {
        return AbstractQueries.FilesWithoutKeyOfAsync(this, tenantId, roomId, holderId, recipientId, afterFileId, count);
    }

    /// <summary>Whether any file of the portal holds a key for the recipient.</summary>
    [PreCompileQuery]
    public Task<bool> HasFileKeysAsync(int tenantId, Guid recipientId)
    {
        return AbstractQueries.HasFileKeysAsync(this, tenantId, recipientId);
    }

    /// <summary>
    /// The private rooms of the portal in Rooms or in the archive, with their encrypted current files at any depth and
    /// those of them without a key of the recipient. The title is read here, not through the room listing. The rooms have
    /// an id greater than <paramref name="afterRoomId"/>, ascending, at most <paramref name="count"/> after the first <paramref name="skip"/>; with
    /// <paramref name="uncoveredOnly"/> those that have a file without a key of the recipient. A key stored at
    /// <paramref name="uncheckedFrom"/> (the portal's time) or later counts as unchecked. Files without a key of the
    /// recipient that have one of <paramref name="formerRecipientId"/> are counted as well.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<RecoveryKeyRoomCoverage> PrivateRoomsCoveragePageAsync(int tenantId, Guid recipientId, Guid formerRecipientId, DateTime uncheckedFrom, bool uncoveredOnly, int afterRoomId, int skip, int count)
    {
        return AbstractQueries.PrivateRoomsCoveragePageAsync(this, tenantId, recipientId, formerRecipientId, uncheckedFrom, uncoveredOnly, afterRoomId, skip, count);
    }

    /// <summary>
    /// The counts of <see cref="PrivateRoomsCoveragePageAsync"/> over all private rooms, or null when they hold no
    /// encrypted file.
    /// </summary>
    [PreCompileQuery]
    public Task<RecoveryKeyCoverageTotals> PrivateRoomsCoverageTotalsAsync(int tenantId, Guid recipientId, Guid formerRecipientId, DateTime uncheckedFrom)
    {
        return AbstractQueries.PrivateRoomsCoverageTotalsAsync(this, tenantId, recipientId, formerRecipientId, uncheckedFrom);
    }

    /// <summary>The number of the private rooms of the portal in Rooms or in the archive.</summary>
    [PreCompileQuery]
    public Task<int> PrivateRoomsCountAsync(int tenantId)
    {
        return AbstractQueries.PrivateRoomsCountAsync(this, tenantId);
    }

    /// <summary>
    /// Every private room, active or archived, with its encrypted current files at any depth that need recovery for the
    /// user (no key of the user under one of <paramref name="keyIds"/> that holds none of <paramref name="formerSenders"/>), and
    /// those of them with a wrap for the recovery key.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<RecoveryRoom> RecoveryRoomsAsync(int tenantId, Guid userId, IEnumerable<Guid> keyIds, IEnumerable<string> formerSenders, Guid recoveryKeyId)
    {
        return AbstractQueries.RecoveryRoomsAsync(this, tenantId, userId, keyIds, formerSenders, recoveryKeyId);
    }

    /// <summary>
    /// The encrypted current files of a room, at any depth, for which the user holds no key under one of the key ids, or no
    /// key at all with <paramref name="anyKey"/>, ascending by id.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<int> FilesWithoutCurrentKeyAsync(int tenantId, int roomId, Guid userId, IEnumerable<Guid> keyIds, bool anyKey)
    {
        return AbstractQueries.FilesWithoutCurrentKeyAsync(this, tenantId, roomId, userId, keyIds, anyKey);
    }

    /// <summary>
    /// The encrypted current files of a room, at any depth, that need recovery for the user and hold a wrap for the
    /// recovery key, after a file id, ascending.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<int> RecoveryFilesAsync(int tenantId, int roomId, Guid userId, IEnumerable<Guid> keyIds, IEnumerable<string> formerSenders, Guid recoveryKeyId, int afterFileId, int count)
    {
        return AbstractQueries.RecoveryFilesAsync(this, tenantId, roomId, userId, keyIds, formerSenders, recoveryKeyId, afterFileId, count);
    }

    /// <summary>
    /// The wraps of the recovery key of the named files that are encrypted current files of a room, at any depth, and
    /// need recovery for the user.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<RecoveryWrap> RecoveryWrapsAsync(int tenantId, int roomId, Guid userId, IEnumerable<Guid> keyIds, IEnumerable<string> formerSenders, Guid recoveryKeyId, IEnumerable<int> fileIds)
    {
        return AbstractQueries.RecoveryWrapsAsync(this, tenantId, roomId, userId, keyIds, formerSenders, recoveryKeyId, fileIds);
    }

    /// <summary>
    /// The wraps of the recovery key of the encrypted current files of a room, at any depth, after a file id, ascending;
    /// without the files that hold a wrap for <paramref name="exceptKeyId"/>.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<RecoveryWrap> RoomRecoveryWrapsAsync(int tenantId, int roomId, Guid recoveryKeyId, Guid exceptKeyId, int afterFileId, int count)
    {
        return AbstractQueries.RoomRecoveryWrapsAsync(this, tenantId, roomId, recoveryKeyId, exceptKeyId, afterFileId, count);
    }

    /// <summary>
    /// The named files that are encrypted current files of a room, at any depth, and hold a wrap of the recovery key and
    /// none for <paramref name="exceptKeyId"/>, ascending.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<int> RoomWrappedFilesAsync(int tenantId, int roomId, Guid recoveryKeyId, Guid exceptKeyId, IEnumerable<int> fileIds)
    {
        return AbstractQueries.RoomWrappedFilesAsync(this, tenantId, roomId, recoveryKeyId, exceptKeyId, fileIds);
    }

    /// <summary>
    /// The named files that are encrypted current files of a room, at any depth, and hold a wrap for the recovery key,
    /// each with whether it needs recovery for the user.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<RecoveryTarget> RecoveryTargetsAsync(int tenantId, int roomId, Guid userId, IEnumerable<Guid> keyIds, IEnumerable<string> formerSenders, Guid recoveryKeyId, IEnumerable<int> fileIds)
    {
        return AbstractQueries.RecoveryTargetsAsync(this, tenantId, roomId, userId, keyIds, formerSenders, recoveryKeyId, fileIds);
    }

    /// <summary>
    /// The users who hold keys that hold one of <paramref name="formerSenders"/>, each with the number of such keys of
    /// encrypted current files of private rooms in Rooms or in the archive.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<IssuedKeysHolder> IssuedKeysHoldersAsync(int tenantId, IEnumerable<string> formerSenders)
    {
        return AbstractQueries.IssuedKeysHoldersAsync(this, tenantId, formerSenders);
    }
}

static file class AbstractQueries
{
    public static readonly Func<FilesDbContext, int, int, IEnumerable<Guid>, IAsyncEnumerable<Guid>> FileKeyHoldersInRoomAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery((FilesDbContext ctx, int tenantId, int roomId, IEnumerable<Guid> userIds) =>
            ctx.DbFileKeys
                .Where(x => x.TenantId == tenantId)
                .Where(x => userIds.Contains(x.UserId))
                .Where(x => ctx.Files.Any(f => f.TenantId == tenantId && f.Id == x.FileId &&
                                               ctx.Tree.Any(t => t.FolderId == f.ParentId && t.ParentId == roomId)))
                .Select(x => x.UserId)
                .Distinct());

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IEnumerable<Guid>, IAsyncEnumerable<Guid>> FileKeyHoldersAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery((FilesDbContext ctx, int tenantId, IEnumerable<int> fileIds, IEnumerable<Guid> userIds) =>
            ctx.DbFileKeys
                .Where(x => x.TenantId == tenantId)
                .Where(x => fileIds.Contains(x.FileId))
                .Where(x => userIds.Contains(x.UserId))
                .Select(x => x.UserId)
                .Distinct());

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IEnumerable<Guid>, Task<int>> DeleteFileKeysOfUsersAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery((FilesDbContext ctx, int tenantId, IEnumerable<int> fileIds, IEnumerable<Guid> userIds) =>
            ctx.DbFileKeys
                .Where(x => x.TenantId == tenantId)
                .Where(x => fileIds.Contains(x.FileId))
                .Where(x => userIds.Contains(x.UserId))
                .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, int, IEnumerable<Guid>, Task<int>> DeleteFileKeysOfUsersInRoomAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery((FilesDbContext ctx, int tenantId, int roomId, IEnumerable<Guid> userIds) =>
            ctx.DbFileKeys
                .Where(x => x.TenantId == tenantId)
                .Where(x => userIds.Contains(x.UserId))
                .Where(x => ctx.Files.Any(f => f.TenantId == tenantId && f.Id == x.FileId &&
                                               ctx.Tree.Any(t => t.FolderId == f.ParentId && t.ParentId == roomId)))
                .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, int, Guid, Guid, int, int, IAsyncEnumerable<int>> FilesWithoutKeyOfAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, Guid holderId, Guid recipientId, int afterFileId, int count) =>
                ctx.Files
                    .Where(f => f.TenantId == tenantId && f.CurrentVersion && f.Encrypted && f.Id > afterFileId)
                    .Where(f => ctx.Tree.Any(t => t.FolderId == f.ParentId && t.ParentId == roomId))
                    .Where(f => ctx.DbFileKeys.Any(k => k.TenantId == tenantId && k.FileId == f.Id && k.UserId == holderId))
                    .Where(f => !ctx.DbFileKeys.Any(k => k.TenantId == tenantId && k.FileId == f.Id && k.UserId == recipientId))
                    .OrderBy(f => f.Id)
                    .Select(f => f.Id)
                    .Take(count));

    public static readonly Func<FilesDbContext, int, Guid, Task<bool>> HasFileKeysAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid recipientId) =>
                ctx.DbFileKeys.Any(k => k.TenantId == tenantId && k.UserId == recipientId));

    public static readonly Func<FilesDbContext, int, Guid, Guid, DateTime, bool, int, int, int, IAsyncEnumerable<RecoveryKeyRoomCoverage>> PrivateRoomsCoveragePageAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid recipientId, Guid formerRecipientId, DateTime uncheckedFrom, bool uncoveredOnly, int afterRoomId, int skip, int count) =>
                ctx.Folders
                    .Where(r => r.TenantId == tenantId && r.Id > afterRoomId)
                    .Where(r => ctx.RoomSettings.Any(s => s.TenantId == tenantId && s.RoomId == r.Id && s.Private))
                    .Where(r => ctx.Folders.Any(p => p.TenantId == tenantId && p.Id == r.ParentId &&
                                                     (p.FolderType == FolderType.VirtualRooms || p.FolderType == FolderType.Archive)))
                    .Where(r => !uncoveredOnly || ctx.Files.Any(f => f.TenantId == tenantId && f.CurrentVersion && f.Encrypted &&
                                                                     ctx.Tree.Any(t => t.FolderId == f.ParentId && t.ParentId == r.Id) &&
                                                                     !ctx.DbFileKeys.Any(k => k.TenantId == tenantId && k.FileId == f.Id && k.UserId == recipientId)))
                    .OrderBy(r => r.Id)
                    .Skip(skip)
                    .Take(count)
                    .Select(r => new RecoveryKeyRoomCoverage
                    {
                        RoomId = r.Id,
                        Title = r.Title,
                        OwnerId = r.CreateBy,
                        Archived = ctx.Folders.Any(p => p.TenantId == tenantId && p.Id == r.ParentId && p.FolderType == FolderType.Archive),
                        TotalFiles = ctx.Files.Count(f => f.TenantId == tenantId && f.CurrentVersion && f.Encrypted &&
                                                          ctx.Tree.Any(t => t.FolderId == f.ParentId && t.ParentId == r.Id)),
                        UncoveredFiles = ctx.Files.Count(f => f.TenantId == tenantId && f.CurrentVersion && f.Encrypted &&
                                                              ctx.Tree.Any(t => t.FolderId == f.ParentId && t.ParentId == r.Id) &&
                                                              !ctx.DbFileKeys.Any(k => k.TenantId == tenantId && k.FileId == f.Id && k.UserId == recipientId)),
                        UncheckedFiles = ctx.Files.Count(f => f.TenantId == tenantId && f.CurrentVersion && f.Encrypted &&
                                                              ctx.Tree.Any(t => t.FolderId == f.ParentId && t.ParentId == r.Id) &&
                                                              ctx.DbFileKeys.Any(k => k.TenantId == tenantId && k.FileId == f.Id && k.UserId == recipientId &&
                                                                                      k.CreateOn >= uncheckedFrom)),
                        FormerKeyFiles = ctx.Files.Count(f => f.TenantId == tenantId && f.CurrentVersion && f.Encrypted &&
                                                              ctx.Tree.Any(t => t.FolderId == f.ParentId && t.ParentId == r.Id) &&
                                                              ctx.DbFileKeys.Any(k => k.TenantId == tenantId && k.FileId == f.Id && k.UserId == formerRecipientId) &&
                                                              !ctx.DbFileKeys.Any(k => k.TenantId == tenantId && k.FileId == f.Id && k.UserId == recipientId))
                    }));

    public static readonly Func<FilesDbContext, int, Guid, Guid, DateTime, Task<RecoveryKeyCoverageTotals>> PrivateRoomsCoverageTotalsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid recipientId, Guid formerRecipientId, DateTime uncheckedFrom) =>
                ctx.Files
                    .Where(f => f.TenantId == tenantId && f.CurrentVersion && f.Encrypted)
                    .Where(f => ctx.Tree.Any(t => t.FolderId == f.ParentId &&
                                                  ctx.RoomSettings.Any(s => s.TenantId == tenantId && s.RoomId == t.ParentId && s.Private) &&
                                                  ctx.Folders.Any(r => r.TenantId == tenantId && r.Id == t.ParentId &&
                                                                       ctx.Folders.Any(p => p.TenantId == tenantId && p.Id == r.ParentId &&
                                                                                            (p.FolderType == FolderType.VirtualRooms || p.FolderType == FolderType.Archive)))))
                    .LeftJoin(ctx.DbFileKeys.Where(k => k.TenantId == tenantId && k.UserId == recipientId),
                        f => f.Id, k => k.FileId, (f, k) => new { f.Id, WrappedOn = (DateTime?)k.CreateOn })
                    .LeftJoin(ctx.DbFileKeys.Where(k => k.TenantId == tenantId && k.UserId == formerRecipientId),
                        f => f.Id, k => k.FileId, (f, k) => new { f.WrappedOn, FormerOn = (DateTime?)k.CreateOn })
                    .GroupBy(_ => 1)
                    .Select(g => new RecoveryKeyCoverageTotals(g.Count(), g.Count(x => x.WrappedOn == null), g.Count(x => x.WrappedOn >= uncheckedFrom),
                        g.Count(x => x.WrappedOn == null && x.FormerOn != null)))
                    .FirstOrDefault());

    public static readonly Func<FilesDbContext, int, Task<int>> PrivateRoomsCountAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId) =>
                ctx.Folders
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => ctx.RoomSettings.Any(s => s.TenantId == tenantId && s.RoomId == r.Id && s.Private))
                    .Count(r => ctx.Folders.Any(p => p.TenantId == tenantId && p.Id == r.ParentId &&
                                                     (p.FolderType == FolderType.VirtualRooms || p.FolderType == FolderType.Archive))));

    public static readonly Func<FilesDbContext, int, Guid, IEnumerable<Guid>, IEnumerable<string>, Guid, IAsyncEnumerable<RecoveryRoom>> RecoveryRoomsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid userId, IEnumerable<Guid> keyIds, IEnumerable<string> formerSenders, Guid recoveryKeyId) =>
                ctx.Folders
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => ctx.RoomSettings.Any(s => s.TenantId == tenantId && s.RoomId == r.Id && s.Private))
                    .Where(r => ctx.Folders.Any(p => p.TenantId == tenantId && p.Id == r.ParentId &&
                                                     (p.FolderType == FolderType.VirtualRooms || p.FolderType == FolderType.Archive)))
                    .OrderBy(r => r.Id)
                    .Select(r => new RecoveryRoom
                    {
                        RoomId = r.Id,
                        Title = r.Title,
                        Archived = ctx.Folders.Any(p => p.TenantId == tenantId && p.Id == r.ParentId && p.FolderType == FolderType.Archive),
                        FilesToRecover = ctx.Files.Count(f => f.TenantId == tenantId && f.CurrentVersion && f.Encrypted &&
                                                              ctx.Tree.Any(t => t.FolderId == f.ParentId && t.ParentId == r.Id) &&
                                                              !ctx.DbFileKeys.Any(k => k.TenantId == tenantId && k.FileId == f.Id && k.UserId == userId && keyIds.Contains(k.PublicKeyId) &&
                                                                                       !formerSenders.Contains(k.PrivateKeyEnc.Substring(RecoveryKeyManager.SenderTextStart, RecoveryKeyManager.SenderTextLength)))),
                        RecoverableFiles = ctx.Files.Count(f => f.TenantId == tenantId && f.CurrentVersion && f.Encrypted &&
                                                                ctx.Tree.Any(t => t.FolderId == f.ParentId && t.ParentId == r.Id) &&
                                                                !ctx.DbFileKeys.Any(k => k.TenantId == tenantId && k.FileId == f.Id && k.UserId == userId && keyIds.Contains(k.PublicKeyId) &&
                                                                                         !formerSenders.Contains(k.PrivateKeyEnc.Substring(RecoveryKeyManager.SenderTextStart, RecoveryKeyManager.SenderTextLength))) &&
                                                                ctx.DbFileKeys.Any(k => k.TenantId == tenantId && k.FileId == f.Id && k.UserId == recoveryKeyId))
                    }));

    public static readonly Func<FilesDbContext, int, int, Guid, IEnumerable<Guid>, bool, IAsyncEnumerable<int>> FilesWithoutCurrentKeyAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, Guid userId, IEnumerable<Guid> keyIds, bool anyKey) =>
                ctx.Files
                    .Where(f => f.TenantId == tenantId && f.CurrentVersion && f.Encrypted)
                    .Where(f => ctx.Tree.Any(t => t.FolderId == f.ParentId && t.ParentId == roomId))
                    .Where(f => !ctx.DbFileKeys.Any(k => k.TenantId == tenantId && k.FileId == f.Id && k.UserId == userId && (anyKey || keyIds.Contains(k.PublicKeyId))))
                    .OrderBy(f => f.Id)
                    .Select(f => f.Id));

    public static readonly Func<FilesDbContext, int, int, Guid, IEnumerable<Guid>, IEnumerable<string>, Guid, int, int, IAsyncEnumerable<int>> RecoveryFilesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, Guid userId, IEnumerable<Guid> keyIds, IEnumerable<string> formerSenders, Guid recoveryKeyId, int afterFileId, int count) =>
                ctx.Files
                    .Where(f => f.TenantId == tenantId && f.CurrentVersion && f.Encrypted && f.Id > afterFileId)
                    .Where(f => ctx.Tree.Any(t => t.FolderId == f.ParentId && t.ParentId == roomId))
                    .Where(f => !ctx.DbFileKeys.Any(k => k.TenantId == tenantId && k.FileId == f.Id && k.UserId == userId && keyIds.Contains(k.PublicKeyId) &&
                                                         !formerSenders.Contains(k.PrivateKeyEnc.Substring(RecoveryKeyManager.SenderTextStart, RecoveryKeyManager.SenderTextLength))))
                    .Where(f => ctx.DbFileKeys.Any(k => k.TenantId == tenantId && k.FileId == f.Id && k.UserId == recoveryKeyId))
                    .OrderBy(f => f.Id)
                    .Select(f => f.Id)
                    .Take(count));

    public static readonly Func<FilesDbContext, int, int, Guid, IEnumerable<Guid>, IEnumerable<string>, Guid, IEnumerable<int>, IAsyncEnumerable<RecoveryWrap>> RecoveryWrapsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, Guid userId, IEnumerable<Guid> keyIds, IEnumerable<string> formerSenders, Guid recoveryKeyId, IEnumerable<int> fileIds) =>
                ctx.DbFileKeys
                    .Where(k => k.TenantId == tenantId && k.UserId == recoveryKeyId && fileIds.Contains(k.FileId))
                    .Where(k => ctx.Files.Any(f => f.TenantId == tenantId && f.Id == k.FileId && f.CurrentVersion && f.Encrypted &&
                                                   ctx.Tree.Any(t => t.FolderId == f.ParentId && t.ParentId == roomId)))
                    .Where(k => !ctx.DbFileKeys.Any(u => u.TenantId == tenantId && u.FileId == k.FileId && u.UserId == userId && keyIds.Contains(u.PublicKeyId) &&
                                                         !formerSenders.Contains(u.PrivateKeyEnc.Substring(RecoveryKeyManager.SenderTextStart, RecoveryKeyManager.SenderTextLength))))
                    .OrderBy(k => k.FileId)
                    .Select(k => new RecoveryWrap { FileId = k.FileId, PrivateKeyEnc = k.PrivateKeyEnc }));

    public static readonly Func<FilesDbContext, int, int, Guid, Guid, int, int, IAsyncEnumerable<RecoveryWrap>> RoomRecoveryWrapsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, Guid recoveryKeyId, Guid exceptKeyId, int afterFileId, int count) =>
                ctx.DbFileKeys
                    .Where(k => k.TenantId == tenantId && k.UserId == recoveryKeyId && k.FileId > afterFileId)
                    .Where(k => !ctx.DbFileKeys.Any(e => e.TenantId == tenantId && e.FileId == k.FileId && e.UserId == exceptKeyId))
                    .Where(k => ctx.Files.Any(f => f.TenantId == tenantId && f.Id == k.FileId && f.CurrentVersion && f.Encrypted &&
                                                   ctx.Tree.Any(t => t.FolderId == f.ParentId && t.ParentId == roomId)))
                    .OrderBy(k => k.FileId)
                    .Select(k => new RecoveryWrap { FileId = k.FileId, PrivateKeyEnc = k.PrivateKeyEnc })
                    .Take(count));

    public static readonly Func<FilesDbContext, int, int, Guid, Guid, IEnumerable<int>, IAsyncEnumerable<int>> RoomWrappedFilesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, Guid recoveryKeyId, Guid exceptKeyId, IEnumerable<int> fileIds) =>
                ctx.DbFileKeys
                    .Where(k => k.TenantId == tenantId && k.UserId == recoveryKeyId && fileIds.Contains(k.FileId))
                    .Where(k => !ctx.DbFileKeys.Any(e => e.TenantId == tenantId && e.FileId == k.FileId && e.UserId == exceptKeyId))
                    .Where(k => ctx.Files.Any(f => f.TenantId == tenantId && f.Id == k.FileId && f.CurrentVersion && f.Encrypted &&
                                                   ctx.Tree.Any(t => t.FolderId == f.ParentId && t.ParentId == roomId)))
                    .OrderBy(k => k.FileId)
                    .Select(k => k.FileId));

    public static readonly Func<FilesDbContext, int, int, Guid, IEnumerable<Guid>, IEnumerable<string>, Guid, IEnumerable<int>, IAsyncEnumerable<RecoveryTarget>> RecoveryTargetsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int roomId, Guid userId, IEnumerable<Guid> keyIds, IEnumerable<string> formerSenders, Guid recoveryKeyId, IEnumerable<int> fileIds) =>
                ctx.Files
                    .Where(f => f.TenantId == tenantId && f.CurrentVersion && f.Encrypted && fileIds.Contains(f.Id))
                    .Where(f => ctx.Tree.Any(t => t.FolderId == f.ParentId && t.ParentId == roomId))
                    .Where(f => ctx.DbFileKeys.Any(k => k.TenantId == tenantId && k.FileId == f.Id && k.UserId == recoveryKeyId))
                    .Select(f => new RecoveryTarget
                    {
                        FileId = f.Id,
                        NeedsRecovery = !ctx.DbFileKeys.Any(k => k.TenantId == tenantId && k.FileId == f.Id && k.UserId == userId && keyIds.Contains(k.PublicKeyId) &&
                                                                 !formerSenders.Contains(k.PrivateKeyEnc.Substring(RecoveryKeyManager.SenderTextStart, RecoveryKeyManager.SenderTextLength)))
                    }));

    public static readonly Func<FilesDbContext, int, IEnumerable<string>, IAsyncEnumerable<IssuedKeysHolder>> IssuedKeysHoldersAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<string> formerSenders) =>
                ctx.DbFileKeys
                    .Where(k => k.TenantId == tenantId && formerSenders.Contains(k.PrivateKeyEnc.Substring(RecoveryKeyManager.SenderTextStart, RecoveryKeyManager.SenderTextLength)))
                    .Where(k => ctx.Files.Any(f => f.TenantId == tenantId && f.Id == k.FileId && f.CurrentVersion && f.Encrypted &&
                                                   ctx.Tree.Any(t => t.FolderId == f.ParentId &&
                                                                     ctx.RoomSettings.Any(s => s.TenantId == tenantId && s.RoomId == t.ParentId && s.Private) &&
                                                                     ctx.Folders.Any(r => r.TenantId == tenantId && r.Id == t.ParentId &&
                                                                                          ctx.Folders.Any(p => p.TenantId == tenantId && p.Id == r.ParentId &&
                                                                                                               (p.FolderType == FolderType.VirtualRooms || p.FolderType == FolderType.Archive))))))
                    .GroupBy(k => k.UserId)
                    .Select(g => new IssuedKeysHolder { UserId = g.Key, Files = g.Count() }));

    public static readonly Func<FilesDbContext, int, int, Guid, Guid, IEnumerable<Guid>, IEnumerable<string>, Task<int>> DeleteFileKeyUnlessUnderAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery((FilesDbContext ctx, int tenantId, int fileId, Guid userId, Guid storedKeyId, IEnumerable<Guid> keyIds, IEnumerable<string> formerSenders) =>
            ctx.DbFileKeys
                .Where(x => x.TenantId == tenantId && x.FileId == fileId && x.UserId == userId && x.PublicKeyId == storedKeyId)
                .Where(x => !keyIds.Contains(x.PublicKeyId) ||
                            formerSenders.Contains(x.PrivateKeyEnc.Substring(RecoveryKeyManager.SenderTextStart, RecoveryKeyManager.SenderTextLength)))
                .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, Guid, Task<int>> DeleteAllFileKeysOfUserAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery((FilesDbContext ctx, int tenantId, Guid userId) =>
            ctx.DbFileKeys
                .Where(x => x.TenantId == tenantId)
                .Where(x => x.UserId == userId)
                .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, Guid, int, IAsyncEnumerable<int>> FileIdsWithKeyOfUserAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery((FilesDbContext ctx, int tenantId, Guid userId, int count) =>
            ctx.DbFileKeys
                .Where(x => x.TenantId == tenantId && x.UserId == userId)
                .OrderBy(x => x.FileId)
                .Select(x => x.FileId)
                .Take(count));

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, Guid, IAsyncEnumerable<DbFileKeys>> FileKeysOfUserAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery((FilesDbContext ctx, int tenantId, IEnumerable<int> fileIds, Guid userId) =>
            ctx.DbFileKeys.Where(r => r.TenantId == tenantId && fileIds.Contains(r.FileId) && r.UserId == userId));

    public static readonly Func<FilesDbContext, int, int, IAsyncEnumerable<FileKeys>> FileKeyRecipientsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery((FilesDbContext ctx, int tenantId, int fileId) =>
            ctx.DbFileKeys
                .Where(r => r.TenantId == tenantId && r.FileId == fileId)
                .Select(r => new FileKeys { UserId = r.UserId, PublicKeyId = r.PublicKeyId }));

    public static readonly Func<FilesDbContext, int, int, IEnumerable<Guid>, IAsyncEnumerable<DbFileKeys>> FileKeysOfRecipientsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery((FilesDbContext ctx, int tenantId, int fileId, IEnumerable<Guid> userIds) =>
            ctx.DbFileKeys.AsNoTracking().Where(r => r.TenantId == tenantId && r.FileId == fileId && userIds.Contains(r.UserId)));

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IEnumerable<Guid>, IAsyncEnumerable<FileKeys>> FileKeysOfRecipientsInFilesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery((FilesDbContext ctx, int tenantId, IEnumerable<int> fileIds, IEnumerable<Guid> userIds) =>
            ctx.DbFileKeys
                .Where(r => r.TenantId == tenantId && fileIds.Contains(r.FileId) && userIds.Contains(r.UserId))
                .Select(r => new FileKeys { FileId = r.FileId, UserId = r.UserId, PublicKeyId = r.PublicKeyId }));

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, Guid, IAsyncEnumerable<int>> FileIdsWithKeyAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> fileIds, Guid userId) =>
                ctx.DbFileKeys
                    .Where(r => r.TenantId == tenantId && fileIds.Contains(r.FileId) && r.UserId == userId)
                    .Select(r => r.FileId)
                    .Distinct());

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IAsyncEnumerable<DbFolder>> FoldersAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> folderIds) =>
                ctx.Folders
                    .AsTracking()
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => ctx.Tree.Any(a => folderIds.Contains(a.FolderId) && a.ParentId == r.Id)));

    public static readonly Func<FilesDbContext, int, int, Task<int>> FilesCountAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int folderId) =>
                ctx.Files
                    .Join(ctx.Tree, a => a.ParentId, b => b.FolderId, (file, tree) => new { file, tree })
                    .Where(r => r.file.TenantId == tenantId)
                    .Where(r => r.tree.ParentId == folderId)
                    .Select(r => r.file.Id)
                    .Distinct()
                    .Count());

    public static readonly Func<FilesDbContext, int, string, Task<string>> IdAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, string hashId) =>
                ctx.ThirdpartyIdMapping
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.HashId == hashId)
                    .Select(r => r.Id)
                    .FirstOrDefault());

    public static readonly Func<FilesDbContext, int, int, FileEntryType, Task<bool>> IsIndexingAsync =
    Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
        (FilesDbContext ctx, int tenantId, int parentFolderId, FileEntryType entryType) =>
            (from rs in ctx.RoomSettings
             where rs.TenantId == tenantId && rs.RoomId ==
                 (from t in ctx.Tree
                  where t.FolderId == parentFolderId
                  orderby t.Level descending
                  select t.ParentId
                 ).Skip(1).FirstOrDefault()
             select rs.Indexing).FirstOrDefault());

    public static readonly Func<FilesDbContext, int, int, FileEntryType, Task<DbFileOrder>> GetFileOrderAsync =
    Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
        (FilesDbContext ctx, int tenantId, int entryId, FileEntryType entryType) =>
            ctx.FileOrder
                .AsTracking()
                .FirstOrDefault(r => r.TenantId == tenantId && r.EntryId == entryId && r.EntryType == entryType));


    public static readonly Func<FilesDbContext, int, int, Task<int>> GetLastFileOrderAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int parentFolderId) =>
                ctx.FileOrder
                    .AsTracking()
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.ParentFolderId == parentFolderId)
                    .OrderBy(r => r.Order)
                    .Select(r => r.Order)
                    .LastOrDefault());

    public static readonly Func<FilesDbContext, int, int, int, int, Task> IncreaseFileOrderAsync =
        (FilesDbContext ctx, int tenantId, int parentFolderId, int newOrder, int currentOrder) =>
            ctx.FileOrder
                .Where(r => r.TenantId == tenantId)
                .Where(r => r.ParentFolderId == parentFolderId)
                .Where(r => r.Order >= newOrder && r.Order < currentOrder)
                .ExecuteUpdateAsync(f => f.SetProperty(p => p.Order, p => p.Order + 1));

    public static readonly Func<FilesDbContext, int, int, int, int, Task> DecreaseFileOrderAsync =
        (FilesDbContext ctx, int tenantId, int parentFolderId, int newOrder, int currentOrder) =>
            ctx.FileOrder
                .Where(r => r.TenantId == tenantId)
                .Where(r => r.ParentFolderId == parentFolderId)
                .Where(r => r.Order <= newOrder && r.Order > currentOrder)
                .ExecuteUpdateAsync(f => f.SetProperty(p => p.Order, p => p.Order - 1));

    public static readonly Func<FilesDbContext, int, int, int, Task> ChangeFilesCountAsync =
        (FilesDbContext ctx, int tenantId, int folderId, int counter) =>
            ctx.Folders
                .Where(r => r.TenantId == tenantId && ctx.Tree.Any(a => a.FolderId == folderId && a.ParentId == r.Id))
                .ExecuteUpdateAsync(r => r.SetProperty(a => a.FilesCount, a => a.FilesCount + counter));

    public static readonly Func<FilesDbContext, int, int, int, Task> ChangeFoldersCountAsync =
        (FilesDbContext ctx, int tenantId, int folderId, int counter) =>
            ctx.Folders
                .Where(r => r.TenantId == tenantId && ctx.Tree.Any(a => a.FolderId == folderId && a.ParentId == r.Id))
                .ExecuteUpdateAsync(r => r.SetProperty(a => a.FoldersCount, a => a.FoldersCount + counter));

    public static readonly Func<FilesDbContext, int, int, FileEntryType, Task<int>> DeleteLinksAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int entryId, FileEntryType entryType) =>
                ctx.Security
                    .Where(x => x.TenantId == tenantId)
                    .Where(x => x.InternalEntryId == entryId)
                    .Where(x => x.EntryType == entryType)
                    .Where(x => x.SubjectType == SubjectType.PrimaryExternalLink || x.SubjectType == SubjectType.ExternalLink)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, IEnumerable<int>, Task<int>> MarkAuditReferencesAsCorruptedAsync =
        (FilesDbContext ctx, IEnumerable<int> eventsIds) =>
            ctx.FilesAuditReference.Where(x => eventsIds.Contains(x.AuditEventId))
                .ExecuteUpdateAsync(x =>
                    x.SetProperty(y => y.Corrupted, a => true))
    ;

    public static readonly Func<FilesDbContext, int, int, IEnumerable<Guid>, Task> DeleteFileKeysByUsersAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery((FilesDbContext ctx, int tenantId, int fileId, IEnumerable<Guid> userIds) =>
            ctx.DbFileKeys
                .Where(x => x.TenantId == tenantId)
                .Where(x => x.FileId == fileId)
                .Where(x => userIds.Contains(x.UserId))
                .ExecuteDelete());
}
