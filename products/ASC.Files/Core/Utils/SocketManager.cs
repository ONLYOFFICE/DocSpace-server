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

using System.Threading.Channels;

namespace ASC.Web.Files.Utils;

public class SocketManager(
    TenantManager tenantManager,
    ChannelWriter<SocketData> channelWriter,
    ExternalShare externalShare,
    FileSecurity fileSecurity,
    UserManager userManager,
    IDaoFactory daoFactory,
    FileSharing fileSharing,
    GlobalFolderHelper globalFolderHelper)
    : SocketServiceClient(tenantManager, channelWriter)
{
    protected override string Hub => "files";

    public async Task StartEditAsync<T>(T fileId, Dictionary<Guid, string> editingBy)
    {
        var room = FileRoom(fileId);
        await MakeRequest("start-edit", new { room, fileId, editingBy });
    }

    public async Task StopEditAsync<T>(T fileId)
    {
        var room = FileRoom(fileId);
        await MakeRequest("stop-edit", new { room, fileId });
    }

    public async Task CreateFileAsync<T>(File<T> file, IEnumerable<Guid> users = null)
    {
        if (users == null && file.IsPdf)
        {
            users = await GetRecipientListForForm(file);
        }
        await MakeRequest("create-file", file, true, users);
    }

    public async Task CreateFormAsync<T>(File<T> file, Guid user, bool isOneMember)
    {
        await MakeCreateFormRequest("create-form", file, new List<Guid> { user }, isOneMember);
    }

    public async Task CreateFolderAsync<T>(Folder<T> folder, IEnumerable<Guid> users = null)
    {
        users ??= await GetRecipientListForFolder(folder);
        await MakeRequest("create-folder", folder, true, users);
    }

    public async Task CreateThreadFileAsync(int projectId, Guid threadId, ThreadFolderKind kind, int fileId, IEnumerable<Guid> users)
    {
        var room = FolderRoom(projectId);
        await MakeRequest("create-thread-file", new
        {
            room,
            id = fileId,
            threadId,
            kind = kind == ThreadFolderKind.Artifacts ? "artifacts" : "attachments",
            userIds = users
        });
    }

    public async Task CreateKnowledgeWebsiteAsync(Folder<int> room, int websiteId)
    {
        await MakeKnowledgeWebsiteRequest("create-knowledge-website", room, websiteId);
    }

    public async Task DeleteKnowledgeWebsiteAsync(Folder<int> room, int websiteId)
    {
        await MakeKnowledgeWebsiteRequest("delete-knowledge-website", room, websiteId);
    }

    /// <summary>
    /// Sends the state of the website's indexing and its title to <paramref name="users"/>, or to the accounts
    /// <see cref="GetKnowledgeWebsiteReadersAsync"/> finds when none are given.
    /// </summary>
    public async Task UpdateKnowledgeWebsiteAsync(Folder<int> room, KnowledgeWebsite website, IEnumerable<Guid> users = null)
    {
        await MakeKnowledgeWebsiteRequest("update-knowledge-website", room, website.Id, website.VectorizationStatus, website.Title, users);
    }

    /// <summary>
    /// Returns the accounts that get the events of the room's websites, to be computed once for several events.
    /// </summary>
    public async Task<List<Guid>> GetKnowledgeWebsiteReadersAsync(Folder<int> room)
    {
        var (users, sharedUsers) = await WhoCanRead(room, room.Id);

        return [.. users, .. sharedUsers];
    }

    public async Task UpdateFileAsync<T>(File<T> file, IEnumerable<Guid> users = null)
    {
        await MakeRequest("update-file", file, true, users: users);
    }

    public async Task UpdateFolderAsync<T>(Folder<T> folder, IEnumerable<Guid> users = null)
    {
        await MakeRequest("update-folder", folder, true, users: users);
    }

    public async Task DeleteFileAsync<T>(File<T> file, Func<Task> action = null, IEnumerable<Guid> users = null, IEnumerable<Guid> sharedUsers = null)
    {
        await MakeRequest("delete-file", file, users: users, action: action, sharedUsers: sharedUsers);
    }

    // recipients are resolved from files_security, so when an entry is deleted in bulk
    // they must be captured before the deletion removes the security records
    public async Task<(IEnumerable<Guid> users, IEnumerable<Guid> sharedUsers)> GetDeleteRecipientsAsync<T>(FileEntry<T> entry)
    {
        return await WhoCanRead(entry, entry.FolderIdDisplay);
    }

    public async Task DeleteFolder<T>(Folder<T> folder, IEnumerable<Guid> users = null, Func<Task> action = null, IEnumerable<Guid> sharedUsers = null)
    {
        await MakeRequest("delete-folder", folder, users: users, action: action, sharedUsers: sharedUsers);
    }

    public async Task ExecMarkAsNewFilesAsync(IEnumerable<Tag> tags)
    {
        var result = new List<object>();

        foreach (var g in tags.GroupBy(r => r.EntryId))
        {
            var room = FileRoom(g.Key);
            result.Add(new { room, fileId = g.Key });
        }

        await MakeRequest("mark-as-new-file", result);
    }

    public async Task ExecMarkAsNewFoldersAsync(IEnumerable<Tag> tags)
    {
        var result = new List<object>();

        foreach (var g in tags.GroupBy(r => r.EntryId))
        {
            var room = FolderRoom(g.Key);
            result.Add(
                new
                {
                    room,
                    folderId = g.Key,
                    userIds = g.Select(r => new { owner = r.Owner, count = r.Count }).DistinctBy(r => r.owner).ToList()
                });
        }

        await MakeRequest("mark-as-new-folder", result);
    }

    public async Task BackupProgressAsync(int percentage, bool dump)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await MakeRequest("backup-progress", new { tenantId, dump, percentage });
    }

    public async Task EndBackupAsync<T>(T result, bool dump)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await MakeRequest("end-backup", new { tenantId, dump, result });
    }

    public async Task RestoreProgressAsync(int tenantId, bool dump, int percentage)
    {
        await MakeRequest("restore-progress", new { tenantId, dump, percentage });
    }

    public async Task EndRestoreAsync<T>(int tenantId, bool dump, T result)
    {
        await MakeRequest("end-restore", new { tenantId, dump, result });
    }

    /// <summary>Shows a file in Recent. Recent lists files only, so a folder sends nothing.</summary>
    public async Task AddToRecentAsync<T>(FileEntry<T> fileEntry, IEnumerable<Guid> users = null)
    {
        if (fileEntry.FileEntryType != FileEntryType.File)
        {
            return;
        }

        await MakeRequest("add-recent-file", fileEntry, true, users, folderIdDisplay: await globalFolderHelper.GetFolderRecentAsync<T>());
    }

    /// <summary>Takes a file off Recent. Recent lists files only, so a folder sends nothing.</summary>
    public async Task RemoveFromRecentAsync<T>(FileEntry<T> fileEntry, IEnumerable<Guid> users = null)
    {
        if (fileEntry.FileEntryType != FileEntryType.File)
        {
            return;
        }

        await MakeRequest("delete-recent-file", fileEntry, true, users, folderIdDisplay: await globalFolderHelper.GetFolderRecentAsync<T>());
    }

    public async Task AddToFavoritesAsync<T>(FileEntry<T> fileEntry, IEnumerable<Guid> users = null)
    {
        await MakeRequest($"add-favorites-{fileEntry.FileEntryType.ToStringLowerFast()}", fileEntry, true, users, folderIdDisplay: await globalFolderHelper.GetFolderFavoritesAsync<T>());
    }

    public async Task RemoveFromFavoritesAsync<T>(FileEntry<T> fileEntry, IEnumerable<Guid> users = null)
    {
        await MakeRequest($"delete-favorites-{fileEntry.FileEntryType.ToStringLowerFast()}", fileEntry, true, users, folderIdDisplay: await globalFolderHelper.GetFolderFavoritesAsync<T>());
    }

    public async Task AddToSharedAsync<T>(FileEntry<T> fileEntry, IEnumerable<Guid> users = null)
    {
        await MakeRequest($"add-shared-{fileEntry.FileEntryType.ToStringLowerFast()}", fileEntry, true, users, folderIdDisplay: await globalFolderHelper.GetFolderShareAsync<T>());
    }

    public async Task RemoveFromSharedAsync<T>(FileEntry<T> fileEntry, IEnumerable<Guid> users = null)
    {
        await MakeRequest($"delete-shared-{fileEntry.FileEntryType.ToStringLowerFast()}", fileEntry, true, users, folderIdDisplay: await globalFolderHelper.GetFolderShareAsync<T>());
    }

    public async Task SelfRestrictionAsync<T>(FileEntry<T> fileEntry, Guid subject, FileShare access)
    {
        var room = fileEntry.FileEntryType == FileEntryType.File ? FileRoom(fileEntry.Id) : FolderRoom(fileEntry.Id);
        var data = JsonSerializer.Serialize(new Dictionary<Guid, FileShare> { { subject, access } });

        await base.MakeRequest($"self-restriction-{fileEntry.FileEntryType.ToStringLowerFast()}", new
        {
            room,
            fileEntry.Id,
            data
        });
    }

    public async Task ChangeAccessRightsAsync<T>(FileEntry<T> fileEntry, Guid userId, FileShare access)
    {
        var room = fileEntry.FileEntryType == FileEntryType.File ? FileRoom(fileEntry.Id) : FolderRoom(fileEntry.Id);
        var data = JsonSerializer.Serialize(new Dictionary<Guid, FileShare> { { userId, access } });

        await base.MakeRequest($"change-access-rights-{fileEntry.FileEntryType.ToStringLowerFast()}", new
        {
            room,
            fileEntry.Id,
            data,
            userId
        });
    }

    private async Task<IEnumerable<Guid>> GetRecipientListForForm<T>(File<T> form)
    {
        List<Guid> users = null;

        var folderDao = daoFactory.GetFolderDao<T>();
        var room = await folderDao.GetFirstParentTypeFromFileEntryAsync(form);
        if (room is { FolderType: FolderType.VirtualDataRoom or FolderType.FillingFormsRoom })
        {
            var aces = await fileSharing.GetSharedInfoAsync(room);
            users = aces.Where(ace => ace.Access != FileShare.FillForms)
            .Select(ace => ace.Id).ToList();
        }

        return users;
    }

    private async Task<IEnumerable<Guid>> GetRecipientListForFolder<T>(Folder<T> folder)
    {
        List<Guid> users = null;

        var folderDao = daoFactory.GetFolderDao<T>();
        var room = await folderDao.GetFirstParentTypeFromFileEntryAsync(folder);
        if (room is { FolderType: FolderType.VirtualDataRoom or FolderType.FillingFormsRoom })
        {
            var aces = await fileSharing.GetSharedInfoAsync(room);
            users = aces.Where(ace => ace.Access != FileShare.FillForms)
                .Select(ace => ace.Id).ToList();
        }

        return users;
    }
    private async Task MakeCreateFormRequest<T>(string method, FileEntry<T> entry, IEnumerable<Guid> userIds, bool isOneMember)
    {
        var room = FolderRoom(entry.FolderIdDisplay);
        var data = await Serialize(entry);

        await base.MakeRequest(method, new
        {
            room,
            entry.Id,
            data,
            userIds,
            isOneMember
        });

    }
    private async Task MakeRequest<T>(string method, FileEntry<T> entry, bool withData = false, IEnumerable<Guid> users = null, Func<Task> action = null, T folderIdDisplay = default, IEnumerable<Guid> sharedUsers = null)
    {
        if (Equals(folderIdDisplay, default(T)))
        {
            folderIdDisplay = entry.FolderIdDisplay;
        }

        var room = FolderRoom(folderIdDisplay);

        if (users == null)
        {
            (users, sharedUsers) = await WhoCanRead(entry, folderIdDisplay);
        }

        if (action != null)
        {
            await action();
        }

        var parentId = entry.ParentId;
        switch (method)
        {
            case "add-recent-file":
            case "add-favorites-file":
            case "add-shared-file":
                method = "create-file";
                entry.ParentId = folderIdDisplay;
                break;
            case "delete-recent-file":
            case "delete-favorites-file":
            case "delete-shared-file":
                method = "delete-file";
                entry.ParentId = folderIdDisplay;
                break;
            case "add-favorites-folder":
            case "add-shared-folder":
                method = "create-folder";
                entry.ParentId = folderIdDisplay;
                break;
            case "delete-favorites-folder":
            case "delete-shared-folder":
                method = "delete-folder";
                entry.ParentId = folderIdDisplay;
                break;
        }

        var data = "";

        if (withData)
        {
            data = await Serialize(entry);
        }

        foreach (var userIds in users.Chunk(1000))
        {
            await base.MakeRequest(method, new
            {
                room,
                entry.Id,
                data,
                userIds
            });
        }

        if (sharedUsers != null && sharedUsers.Any())
        {
            var sharedFolder = await globalFolderHelper.GetFolderShareAsync<T>();
            room = FolderRoom(sharedFolder);

            if (withData)
            {
                entry.ParentId = sharedFolder;
                data = await Serialize(entry);
            }

            foreach (var userIds in sharedUsers.Chunk(1000))
            {
                await base.MakeRequest(method, new
                {
                    room,
                    entry.Id,
                    data,
                    userIds
                });
            }
        }

        entry.ParentId = parentId;
    }

    private async Task MakeKnowledgeWebsiteRequest(string method, Folder<int> room, int websiteId, VectorizationStatus? vectorizationStatus = null, string title = null, IEnumerable<Guid> users = null)
    {
        users ??= await GetKnowledgeWebsiteReadersAsync(room);
        var socketRoom = FolderRoom(room.Id);

        foreach (var userIds in users.Chunk(1000))
        {
            await base.MakeRequest(method, new
            {
                room = socketRoom,
                id = websiteId,
                roomId = room.Id,
                vectorizationStatus,
                title,
                userIds
            });
        }
    }

    private string FileRoom<T>(T fileId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        return $"{tenantId}-FILE-{fileId}";
    }

    private string FolderRoom<T>(T folderId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        return $"{tenantId}-DIR-{folderId}";
    }

    private async Task<string> Serialize<T>(FileEntry<T> entry)
    {
        var externalMediaAccess = entry.ShareRecord is { IsShareKeyLink: true };
        string requestToken = null;

        if (externalMediaAccess)
        {
            requestToken = await externalShare.CreateShareKeyAsync(entry.ShareRecord.Subject);
        }

        return entry switch
        {
            File<T> file => JsonSerializer.Serialize(new FileDto<T>
            {
                Id = file.Id,
                FolderId = file.ParentId,
                Title = file.Title,
                Version = file.Version,
                VersionGroup = file.VersionGroup,
                RequestToken = requestToken
            }, _jsonSerializerOptions),
            Folder<T> folder => JsonSerializer.Serialize(new FolderDto<T>
            {
                Id = folder.Id,
                ParentId = folder.ParentId,
                Title = folder.Title,
                RoomType = DocSpaceHelper.MapToRoomType(folder.FolderType),
                CreatedBy = new EmployeeDto
                {
                    Id = folder.CreateBy
                },
                RequestToken = requestToken
            }, _jsonSerializerOptions),
            _ => string.Empty
        };
    }

    private async Task<(IEnumerable<Guid> directAccess, IEnumerable<Guid> sharedAccess)> WhoCanRead<T>(FileEntry<T> entry, T parentFolderId)
    {
        var (direct, shared) = await fileSecurity.WhoCanReadSeparatelyAsync(entry);

        // an administrator who is not a member of a private room or of a room of the AI rooms section has no access to it,
        // so its title must not reach them either
        if ((entry.RootFolderType is FolderType.VirtualRooms or FolderType.Archive || entry is Folder<T> { FolderType: FolderType.AiHub }) &&
            entry is not Folder<T> { IsRoom: true, SettingsPrivate: true } &&
            !await DocSpaceHelper.LocatedInPrivateRoomAsync(entry, daoFactory.GetCacheFolderDao<T>()))
        {
            var admins = await Admins();
            direct = direct.Concat(admins);
        }

        var directAccess = new HashSet<Guid>(direct)
        {
            entry.CreateBy
        };

        var sharedAccess = new HashSet<Guid>(shared.Where(x => !directAccess.Contains(x)));

        if (sharedAccess.Count == 0)
        {
            return (directAccess, sharedAccess);
        }

        var parent = await daoFactory.GetFolderDao<T>().GetFolderAsync(parentFolderId);
        var whoCanReadParent = (await fileSecurity.WhoCanReadAsync(parent, true)).ToList();
        var sharedAccessWhoCantReadParent = new List<Guid>();
        foreach (var s in sharedAccess)
        {
            if (whoCanReadParent.Contains(s))
            {
                directAccess.Add(s);
            }
            else
            {
                sharedAccessWhoCantReadParent.Add(s);
            }
        }

        return (directAccess, sharedAccessWhoCantReadParent);
    }

    private List<Guid> _admins;
    private readonly JsonSerializerOptions _jsonSerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault
    };

    private Task<IEnumerable<Guid>> Admins()
    {
        return _admins != null
            ? Task.FromResult<IEnumerable<Guid>>(_admins)
            : AdminsFromDb();
    }

    private async Task<IEnumerable<Guid>> AdminsFromDb()
    {
        _admins = (await userManager.GetUsersByGroupAsync(Constants.GroupAdmin.ID))
            .Select(x => x.Id)
            .ToList();

        _admins.Add(_tenantManager.GetCurrentTenant().OwnerId);

        return _admins;
    }
}
