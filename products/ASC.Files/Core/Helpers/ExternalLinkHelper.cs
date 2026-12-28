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

using Status = ASC.Files.Core.Security.Status;

namespace ASC.Files.Core.Helpers;

[Scope]
public class ExternalLinkHelper(
    ExternalShare externalShare,
    SecurityContext securityContext,
    IDaoFactory daoFactory,
    UserManager userManager,
    FileSecurity fileSecurity,
    FileMarker fileMarker,
    SocketManager socketManager,
    GlobalFolderHelper globalFolderHelper,
    FilesMessageService filesMessageService)
{
    /// <summary>
    /// Validates a link token. For a link of an item in a private room, <paramref name="proof"/> takes the place of the
    /// password; a proof that opens the link also brings back the link's sealed private key.
    /// </summary>
    public async Task<ValidationInfo> ValidateAsync(string key, string password = null, string fileId = null, string folderId = null, string proof = null)
    {
        var result = new ValidationInfo { Status = Status.Invalid, Access = FileShare.Restrict };

        var isAuth = securityContext.IsAuthenticated;
        result.IsAuthenticated = isAuth;

        var data = await externalShare.ParseShareKeyAsync(key);
        var securityDao = daoFactory.GetSecurityDao<string>();

        var record = await securityDao.GetShareKeyLinksAsync([data.Id]).FirstOrDefaultAsync();
        if (record == null)
        {
            return result;
        }

        var status = await externalShare.ValidateRecordAsync(record, password, isAuth, proof: proof);
        result.Status = status;

        // Only a link of an item in a private room stores PasswordRequired.
        if (record.Options?.PasswordRequired is { } passwordRequired)
        {
            result.IsPrivate = true;
            result.PasswordRequired = passwordRequired;
        }

        if (status != Status.Ok && status != Status.RequiredPassword)
        {
            return result;
        }

        var entryId = record.EntryId;

        var entry = int.TryParse(entryId, out var id)
            ? await GetEntryAndProcessAsync(id, record.EntryType, result)
            : await GetEntryAndProcessAsync(entryId, record.EntryType, result);

        if (!string.IsNullOrEmpty(fileId))
        {
            if (int.TryParse(fileId, out var entityId))
            {
                await GetSubFileAndProcessAsync(entityId, entryId, result);
            }
            else
            {
                await GetSubFileAndProcessAsync(fileId, entryId, result);
            }
        }
        else if (!string.IsNullOrEmpty(folderId))
        {
            if (int.TryParse(folderId, out var entityId))
            {
                await GetSubFolderAndProcessAsync(entityId, entryId, result);
            }
            else
            {
                await GetSubFolderAndProcessAsync(folderId, entryId, result);
            }
        }

        // An archived room is served through its links, read-only by the Archive rules of the file security; a link of an archived private room was answered Invalid by the gate of private links above.
        if (entry == null || entry.RootFolderType is FolderType.TRASH)
        {
            result.Status = Status.Invalid;
            return result;
        }

        if (status == Status.Ok && !isAuth && !record.Options.Internal)
        {
            if (await externalShare.IsGloballyRestrictedAsync(entry))
            {
                result.Status = Status.ExternalAccessDenied;
                return result;
            }
        }

        if (status == Status.RequiredPassword)
        {
            if (isAuth)
            {
                var canReadWithoutPassword = entry switch
                {
                    Folder<int> entryInt => entryInt.IsRoom && await fileSecurity.CanReadAsync(entryInt),
                    Folder<string> entryString => entryString.IsRoom && await fileSecurity.CanReadAsync(entryString),
                    _ => false
                };

                if (canReadWithoutPassword)
                {
                    result.Status = Status.Ok;
                }
            }

            // What a private room holds stays hidden while the link still asks for its proof: without the ids a holder
            // of the bare token cannot probe folderId/fileId for the entries inside. A member of the room reading a
            // link of the room got Ok above; a member reading a link of an item inside keeps them, since the visitor's
            // page sends a member to the item in the room by its id and type.
            if (result.IsPrivate == true && result.Status == Status.RequiredPassword && !result.IsRoomMember)
            {
                result.Id = null;
                result.Title = null;
                result.Type = null;
                result.IsRoom = null;
                result.EntityId = null;
                result.EntityTitle = null;
                result.EntityType = null;
            }

            return result;
        }

        // The sealed key goes only to the request whose proof opened the link, and only once every check of the entry
        // passed; a session opened earlier gets the content, not the key again.
        if (result.IsPrivate == true && !string.IsNullOrEmpty(proof))
        {
            result.LinkPrivateKeyEnc = (await externalShare.GetValidatedLinkKeyAsync(record.Subject))?.PrivateKeyEnc;

            // A matching proof opens a link session, and the reads of that session are not recorded one by one. The
            // audit trail names a private room and its items by the neutral titles of FilesMessageService.
            if (result.LinkPrivateKeyEnc != null && entry is FileEntry<int> privateEntry)
            {
                await filesMessageService.SendAsync(MessageAction.PrivateLinkOpened, privateEntry, privateEntry.Title, record.Options?.Title);
            }
        }

        result.Access = record.Share;
        result.TenantId = record.TenantId;
        result.LinkId = data.Id;

        if (isAuth)
        {
            var userId = securityContext.CurrentAccount.ID;
            var isDocSpaceAdmin = await userManager.IsDocSpaceAdminAsync(userId);

            if (entry.CreateBy.Equals(userId))
            {
                result.Shared = true;
            }
            else
            {
                result.Shared = entry switch
                {
                    FileEntry<int> entryInt => await IsSharedAsync(entryInt, userId, isDocSpaceAdmin),
                    FileEntry<string> entryString => await IsSharedAsync(entryString, userId, isDocSpaceAdmin),
                    _ => false
                };
            }

            // An archived room and its items are only read through the link: they do not join the caller's lists
            if (!result.Shared && result.Status == Status.Ok && entry.RootFolderType is not FolderType.Archive)
            {
                result.Shared = entry switch
                {
                    Folder<int> folderInt => await MarkAsync(folderInt, data.Id, userId),
                    Folder<string> folderString => await MarkAsync(folderString, data.Id, userId),
                    File<int> fileInt => await MarkAsync(fileInt, data.Id, userId),
                    File<string> fileString => await MarkAsync(fileString, data.Id, userId),
                    _ => false
                };
            }

            if (!string.IsNullOrEmpty(password) && entry is IFolder { IsRoom: true } && entry.RootFolderType is not FolderType.Archive)
            {
                switch (entry)
                {
                    case Folder<int> folderInt:
                        await socketManager.UpdateFolderAsync(folderInt, [userId]);
                        break;
                    case Folder<string> folderString:
                        await socketManager.UpdateFolderAsync(folderString, [userId]);
                        break;
                }
            }
        }

        if (isAuth || !string.IsNullOrEmpty(externalShare.GetAnonymousSessionKey()))
        {
            return result;
        }

        await externalShare.SetAnonymousSessionKeyAsync();

        return result;
    }

    private async Task<FileEntry> GetEntryAndProcessAsync<T>(T id, FileEntryType entryType, ValidationInfo info)
    {
        FileEntry<T> entry;
        if (entryType == FileEntryType.Folder)
        {
            entry = await daoFactory.GetFolderDao<T>().GetFolderAsync(id);
            if (entry == null)
            {
                return null;
            }

            info.Id = entry.Id.ToString();
            info.Title = entry.Title;
            info.Type = FileEntryType.Folder;
            info.IsRoom = ((Folder<T>)entry).IsRoom;
        }
        else
        {
            entry = await daoFactory.GetFileDao<T>().GetFileAsync(id);
            if (entry == null)
            {
                return null;
            }

            info.Id = entry.Id.ToString();
            info.Title = entry.Title;
            info.Type = FileEntryType.File;
        }

        // The room of a file is looked up from its folder: the file's own id is no folder id, and read as one it named
        // another folder, whose room could be one the caller is a member of.
        var folderId = entry is File<T> file ? file.ParentId : entry.Id;
        FileEntry<T> room = await daoFactory.GetCacheFolderDao<T>().GetParentFoldersAsync(folderId).FirstOrDefaultAsync(f => f.IsRoom);
        if (info.IsAuthenticated && room != null)
        {
            info.IsRoomMember = (await daoFactory.GetSecurityDao<T>().GetSharesAsync(room, [securityContext.CurrentAccount.ID])).Select(r => r.EntryId).Any();
        }

        return entry;
    }

    private async Task GetSubFileAndProcessAsync<T>(T id, string rootId, ValidationInfo info)
    {
        var file = await daoFactory.GetFileDao<T>().GetFileAsync(id);
        if (file == null)
        {
            return;
        }

        var parentFolder = await daoFactory.GetCacheFolderDao<T>().GetParentFoldersAsync(file.ParentId).FirstOrDefaultAsync(f => f.Id.ToString() == rootId);

        if (parentFolder == null || Equals(parentFolder.Id, null))
        {
            return;
        }

        info.EntityId = file.Id.ToString();
        info.EntityTitle = file.Title;
        info.EntityType = FileEntryType.File;
    }

    private async Task GetSubFolderAndProcessAsync<T>(T id, string rootId, ValidationInfo info)
    {
        var folder = await daoFactory.GetFolderDao<T>().GetFolderAsync(id);
        if (folder == null)
        {
            return;
        }

        var parentFolder = await daoFactory.GetCacheFolderDao<T>().GetParentFoldersAsync(folder.Id).FirstOrDefaultAsync(f => f.Id.ToString() == rootId);

        if (parentFolder == null || Equals(parentFolder.Id, null))
        {
            return;
        }

        info.EntityId = folder.Id.ToString();
        info.EntityTitle = folder.Title;
        info.EntityType = FileEntryType.Folder;
    }

    private async Task<bool> MarkAsync<T>(Folder<T> room, Guid linkId, Guid userId)
    {
        await fileMarker.MarkAsRecentByLink(room, linkId);

        if (room.IsRoom)
        {
            room.FolderIdDisplay = IdConverter.Convert<T>(await globalFolderHelper.FolderVirtualRoomsAsync);
            await socketManager.CreateFolderAsync(room, [userId]);
        }
        else
        {
            await socketManager.AddToSharedAsync(room, [userId]);
        }

        return true;
    }

    private async Task<bool> MarkAsync<T>(File<T> file, Guid linkId, Guid userId)
    {
        await fileMarker.MarkAsRecentByLink(file, linkId);
        await socketManager.AddToSharedAsync(file, [userId]);

        return true;
    }

    private async Task<bool> IsSharedAsync<T>(FileEntry<T> entry, Guid userId, bool isDocSpaceAdmin)
    {
        var record = await fileSecurity.GetCurrentShareAsync(entry, userId, isDocSpaceAdmin);
        return record != null && record.Share != FileShare.Restrict && !record.IsLink;
    }

}