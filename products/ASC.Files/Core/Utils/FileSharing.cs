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

namespace ASC.Web.Files.Utils;

[Scope]
public class FileSharingAceHelper(
    FileSecurity fileSecurity,
    FileUtility fileUtility,
    UserManager userManager,
    AuthContext authContext,
    DocumentServiceHelper documentServiceHelper,
    FileMarker fileMarker,
    NotifyClient notifyClient,
    GlobalFolderHelper globalFolderHelper,
    PathProvider pathProvider,
    FileSharingHelper fileSharingHelper,
    FileTrackerHelper fileTracker,
    InvitationService invitationService,
    StudioNotifyService studioNotifyService,
    UserManagerWrapper userManagerWrapper,
    IUrlShortener urlShortener,
    IDistributedLockProvider distributedLockProvider,
    SocketManager socketManager,
    UserSocketManager usersocketManager,
    IDaoFactory daoFactory,
    ExternalShare externalShare,
    SettingsManager settingsManager,
    PasswordSettingsManager passwordSettingsManager,
    EncryptionLoginProvider encryptionLoginProvider,
    FilesMessageService filesMessageService,
    ShareLinkKeyDao shareLinkKeyDao,
    FilesSettingsHelper filesSettingsHelper,
    PrivateRoomsGate privateRoomsGate,
    RecoveryKeyManager recoveryKeyManager,
    ILogger<FileSharingAceHelper> logger)
{
    private const int MaxInvitationLinks = 1;

    /// <summary>
    /// What one request wrote about the members of a room. Finished once, after its last write
    /// (<see cref="FinishMemberChangesAsync{T}"/>).
    /// </summary>
    private sealed class MemberChanges<T>
    {
        /// <summary>
        /// The accounts that held the room before the request. Null when it adds nobody, when it marks nobody or when they
        /// could not be read.
        /// </summary>
        public Dictionary<Guid, FileShareRecord<T>> HoldersBefore { get; set; }

        /// <summary>The entries that gave access, in the order of the writes, and whether the subject had no record before.</summary>
        public List<(AceWrapper Ace, bool IsNew)> Given { get; } = [];

        /// <summary>The entries that took the access of a member or a group away.</summary>
        public List<AceWrapper> Removed { get; } = [];
    }

    /// <summary>What the <see cref="MemberChanges{T}"/> of a request mean for the accounts.</summary>
    private sealed class AccountChanges
    {
        /// <summary>The accounts the request brought into the room.</summary>
        public HashSet<Guid> Added { get; } = [];

        /// <summary>The accounts whose clients put the room on their list: the added ones and everybody invited personally.</summary>
        public HashSet<Guid> Listed { get; } = [];

        /// <summary>The accounts that lost a record of their own or the one of their group.</summary>
        public HashSet<Guid> Removed { get; } = [];

        /// <summary>The members of the groups that were in the room and got another role.</summary>
        public HashSet<Guid> InGroupsWithNewRole { get; } = [];

        /// <summary>
        /// The members of the groups the request added who held the room before, and the caller: the role each had, or null.
        /// </summary>
        public Dictionary<Guid, FileShare?> RolesBeforeNewGroups { get; } = [];

        /// <summary>The accounts whose own record got another role, and that role.</summary>
        public Dictionary<Guid, FileShare> OwnRoles { get; } = [];
    }

    public async Task<AceProcessingResult<T>> SetAceObjectAsync<T>(
        List<AceWrapper> aceWrappers,
        FileEntry<T> entry,
        bool notify,
        string message,
        string culture = null,
        bool socket = true,
        bool beforeOwnerChange = false,
        bool markAsNew = true,
        bool waiveCallerRight = false)
    {
        var changes = new MemberChanges<T>();

        try
        {
            return await SetAcesAsync(aceWrappers, entry, notify, message, culture, beforeOwnerChange, markAsNew, waiveCallerRight, changes);
        }
        finally
        {
            // Once for the whole request: an account that loses one entry and holds the room by another stays. Also after
            // a refusal, for the entries that were written before it.
            if (entry is Folder<T> { IsRoom: true } room)
            {
                await FinishMemberChangesAsync(room, changes, markAsNew, socket);
            }
        }
    }

    /// <summary>
    /// Writes the entries one by one, up to the first refusal, and collects in <paramref name="changes"/> what is left to
    /// finish once the members of the room are final.
    /// </summary>
    private async Task<AceProcessingResult<T>> SetAcesAsync<T>(
        List<AceWrapper> aceWrappers,
        FileEntry<T> entry,
        bool notify,
        string message,
        string culture,
        bool beforeOwnerChange,
        bool markAsNew,
        bool waiveCallerRight,
        MemberChanges<T> changes)
    {
        if (entry == null)
        {
            throw new ArgumentNullException(FilesCommonResource.ErrorMessage_BadRequest);
        }

        var cachedFolderDao = daoFactory.GetCacheFolderDao<T>();
        var folder = entry as Folder<T>;
        var file = entry as File<T>;
        var room = folder is { IsRoom: true } ? folder : null;

        // The private room the entry lies in, or the entry itself when it is one.
        var privateRoom = room != null
            ? DocSpaceHelper.LocatedInPrivateRoom(room) ? room : null
            : await fileSharingHelper.GetPrivateRoomOfItemAsync(entry);
        var isPrivate = privateRoom != null;
        var shares = await fileSecurity.GetPureSharesAsync(entry, aceWrappers.Select(a => a.Id)).ToDictionaryAsync(r => r.Subject);

        // Nobody shares a file or a folder of a private room with members (FileSecurity refuses EditAccess there), but
        // its external links belong to whoever manages the room's links. A request made of external links only is
        // checked against the room; one member ace keeps the check of the entry, which refuses it. The stored record
        // decides what a subject is, so a member cannot be passed off as a link.
        var accessEntry = privateRoom != null && room == null && aceWrappers.Count > 0
            && aceWrappers.TrueForAll(r => (shares.Get(r.Id)?.SubjectType ?? r.SubjectType) is SubjectType.ExternalLink or SubjectType.PrimaryExternalLink)
                ? (FileEntry<T>)privateRoom
                : entry;

        // TrueForAll is vacuously true on an empty list, which would skip the CanSetAccess guard for
        // callers whose requested shares were all filtered out upstream (e.g. a guest sharing to users).
        var selfLeave = aceWrappers.Count > 0 && aceWrappers.TrueForAll(r => r.Id == authContext.CurrentAccount.ID && r.Access == FileShare.None);

        if (!selfLeave &&
            !await aceWrappers.ToAsyncEnumerable().AnyAsync(async (r, _) =>
            {
                var roomType = room?.FolderType;

                if (roomType == null)
                {
                    var entryRoom = await cachedFolderDao.GetParentFoldersAsync(folder != null ? folder.Id : entry.ParentId).FirstOrDefaultAsync(f => f.IsRoom, cancellationToken: _);
                    roomType = entryRoom?.FolderType;
                }

                return roomType == FolderType.PublicRoom && r.SubjectType == SubjectType.PrimaryExternalLink && r.Access == FileShare.Read;
            }) &&
            !beforeOwnerChange &&
            !waiveCallerRight &&
            !await fileSharingHelper.CanSetAccessAsync(accessEntry))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        var handledAces = new List<ProcessedItem<T>>(aceWrappers.Count);

        var roomUrl = room != null
            ? room.FolderType == FolderType.AiRoom
                ? pathProvider.GetAgentUrl(room.Id.ToString())
                : pathProvider.GetRoomsUrl(room.Id.ToString(), false)
            : null;
        var entryType = entry.FileEntryType;
        var recipients = new Dictionary<Guid, FileShare>();
        var usersWithoutRight = new List<Guid>();
        var changed = false;
        string warning = null;

        // The accounts that held the room before this request: whoever the request adds besides them finds it new. An
        // import marks nobody and writes one record per request, so it does without them. Its create-folder then also
        // reaches the accounts that held the room, and they are not told a new role.
        if (room != null && markAsNew && aceWrappers.Exists(w => !w.IsLink && w.Access != FileShare.None && !shares.ContainsKey(w.Id)))
        {
            changes.HoldersBefore = await TryGetRoomHoldersAsync(room);
        }

        // Every refusal of a link of a private item comes before the first write of the request.
        if (isPrivate)
        {
            await ValidatePrivateLinksAsync(aceWrappers, entry, privateRoom, shares);
        }
        else
        {
            ClearPrivateLinkOptions(aceWrappers);
        }

        // Every key check of the request comes before its first write too, and whoever leaves loses their file keys
        // before their access goes, so that nobody is out of the room while still holding keys.
        if (room is { SettingsPrivate: true })
        {
            var usersLeavingPrivateRoom = await ValidatePrivateRoomMembersAsync(aceWrappers, room, shares, beforeOwnerChange);
            await RevokeFileKeysAsync(room, usersLeavingPrivateRoom);

            // A room manager who gets a lower role stays a member, but no longer manages the links: the wraps of their
            // secrets go before the role does. The owner keeps them whatever their own record says; a change of owner
            // deletes those of the former owner once the new one is stored.
            var demotedManagers = aceWrappers
                .Where(w => !w.IsLink && w.Id != room.CreateBy && w.Access is not (FileShare.RoomManager or FileShare.None) &&
                            shares.Get(w.Id) is { Share: FileShare.RoomManager })
                .Select(w => w.Id)
                .ToList();

            if (demotedManagers.Count > 0 && room.Id is int privateRoomId)
            {
                await shareLinkKeyDao.DeleteSecretWrapsInRoomAsync(privateRoomId, demotedManagers);
            }
        }

        foreach (var w in aceWrappers.OrderByDescending(ace => ace.SubjectGroup))
        {
            if (w.IsLink && entry.CreateBy == w.Id && (!beforeOwnerChange || w.Access != FileShare.RoomManager && w.Access != FileShare.ContentCreator))
            {
                continue;
            }

            var emailInvite = !string.IsNullOrEmpty(w.Email);
            var currentUser = await userManager.GetUsersAsync(w.Id, false);
            var existedShare = shares.Get(w.Id);
            if ((currentUser.Status == EmployeeStatus.Terminated || currentUser.Removed) && (w.Access != FileShare.None || existedShare == null))
            {
                continue;
            }

            var currentUserType = await userManager.GetUserTypeAsync(currentUser);
            var eventType = existedShare != null ? w.Access == FileShare.None ? EventType.Remove : EventType.Update : EventType.Create;

            if (existedShare != null)
            {
                w.SubjectType = existedShare.SubjectType;
            }

            if (existedShare == null && w.SubjectType == default)
            {
                var group = await userManager.GetGroupInfoAsync(w.Id);

                if (group.Removed)
                {
                    continue;
                }

                if (group.ID != Constants.LostGroupInfo.ID)
                {
                    w.SubjectType = SubjectType.Group;
                }
            }

            if (file != null)
            {
                if ((w.Access is not (FileShare.Read or FileShare.Restrict or FileShare.ReadWrite or FileShare.None) && !fileUtility.CanWebView(entry.Title))
                    || (entry.RootFolderType != FolderType.USER && entry.RootFolderType != FolderType.VirtualRooms && entry.RootFolderType != FolderType.AiAgents && entry.RootFolderType != FolderType.AiHub))
                {
                    continue;
                }

                var fileAccesses = await fileSecurity.GetAccesses(file, w.SubjectType);
                if (fileAccesses == null || !fileAccesses.TryGetValue(w.SubjectType, out var access) || !access.Contains(w.Access))
                {
                    throw new InvalidOperationException(FilesCommonResource.ErrorMessage_RoleNotAvailable);
                }
            }

            if (room != null)
            {
                // createIfNotExist: false — a missing room-templates root cannot be anyone's root
                if (folder.RootId is int root && root == await globalFolderHelper.GetFolderRoomTemplatesAsync(false))
                {
                    if (w.Access != FileShare.Read && w.Access != FileShare.None || w.SubjectType != SubjectType.User && w.SubjectType != SubjectType.Group)
                    {
                        throw new InvalidOperationException(FilesCommonResource.ErrorMessage_RoleNotAvailable);
                    }
                }
                else
                {
                    if (!FileSecurity.AvailableRoomAccesses.TryGetValue(folder.FolderType, out var subjectAccesses)
                        || !subjectAccesses.TryGetValue(w.SubjectType, out var accesses) || !accesses.Contains(w.Access))
                    {
                        throw new InvalidOperationException(FilesCommonResource.ErrorMessage_RoleNotAvailable);
                    }
                }

                if (w.FileShareOptions != null)
                {
                    if (w.SubjectType == SubjectType.PrimaryExternalLink && room is { FolderType: FolderType.PublicRoom or FolderType.FillingFormsRoom })
                    {
                        w.FileShareOptions.ExpirationDate = default;
                    }
                }
            }
            else if (folder != null)
            {
                // The access table lets only the folder's author revoke; a link of a private item is revoked by whoever
                // manages the room's links, which the guard above has checked against the room.
                var revokesPrivateLink = isPrivate && w.Access == FileShare.None && w.SubjectType is SubjectType.ExternalLink or SubjectType.PrimaryExternalLink;
                var folderAccesses = revokesPrivateLink ? null : await fileSecurity.GetAccesses(folder);
                if (!revokesPrivateLink && (folderAccesses == null || !folderAccesses.TryGetValue(w.SubjectType, out var access) || !access.Contains(w.Access)))
                {
                    throw new InvalidOperationException(FilesCommonResource.ErrorMessage_RoleNotAvailable);
                }
            }

            if (existedShare != null)
            {
                if (existedShare.Options?.Internal != w.FileShareOptions?.Internal && !await fileSecurity.CanEditInternalAsync(entry))
                {
                    continue;
                }

                if (existedShare.Options?.ExpirationDate != w.FileShareOptions?.ExpirationDate)
                {
                    if (folder?.FolderType == FolderType.PublicRoom && w.SubjectType == SubjectType.PrimaryExternalLink)
                    {
                        continue;
                    }

                    if (w.SubjectType != SubjectType.InvitationLink && !await fileSecurity.CanEditExpirationAsync(entry))
                    {
                        continue;
                    }
                }
            }

            if (w.SubjectType is SubjectType.PrimaryExternalLink or SubjectType.ExternalLink)
            {
                var roomType = room?.FolderType;

                if (roomType == null)
                {
                    var entryRoom = await cachedFolderDao.GetParentFoldersAsync(folder != null ? folder.Id : entry.ParentId).FirstOrDefaultAsync(f => f.IsRoom);
                    roomType = entryRoom?.FolderType;
                }

                w.FileShareOptions.Internal = roomType switch
                {
                    FolderType.VirtualDataRoom => true,
                    FolderType.PublicRoom => false,
                    _ => w.FileShareOptions.Internal
                };
            }

            if (!string.IsNullOrEmpty(w.FileShareOptions?.Password))
            {
                if (eventType != EventType.Remove)
                {
                    var settings = await settingsManager.LoadAsync<PasswordSettings>();
                    passwordSettingsManager.CheckPassword(w.FileShareOptions.Password, settings);
                }

                w.FileShareOptions.Password = await externalShare.CreatePasswordKeyAsync(w.FileShareOptions.Password);
            }

            if (room != null && !w.IsLink && (existedShare == null || (!existedShare.IsLink && existedShare.SubjectType != SubjectType.Group)))
            {
                if (room.FolderType == FolderType.AiRoom &&
                    currentUserType == EmployeeType.Guest &&
                    w.Access is FileShare.RoomManager or FileShare.ContentCreator)
                {
                    throw new InvalidOperationException(FilesCommonResource.ErrorMessage_RoleNotAvailable);
                }

                if (room.FolderType == FolderType.AiProjectRoom &&
                    w.SubjectType == SubjectType.User &&
                    w.Access != FileShare.None &&
                    (emailInvite ? await userManager.GetUserTypeAsync(await userManager.GetUserByEmailAsync(w.Email)) : currentUserType) == EmployeeType.Guest)
                {
                    throw new InvalidOperationException(FilesCommonResource.ErrorMessage_RoleNotAvailable);
                }

                if (room.RootId is int root &&
                    root != await globalFolderHelper.GetFolderRoomTemplatesAsync(false) &&
                    (!FileSecurity.AvailableUserAccesses.TryGetValue(currentUserType, out var userAccesses) ||
                     !userAccesses.Contains(w.Access)))
                {
                    throw new InvalidOperationException(FilesCommonResource.ErrorMessage_RoleNotAvailable);
                }

                if (emailInvite && w.Access != FileShare.None)
                {
                    var user = await userManager.GetUserByEmailAsync(w.Email);
                    if (!user.Equals(Constants.LostUser))
                    {
                        w.Id = user.Id;

                        existedShare = await fileSecurity.GetPureSharesAsync(entry, [w.Id]).FirstOrDefaultAsync();

                        if (existedShare != null)
                        {
                            eventType = w.Access == FileShare.None ? EventType.Remove : EventType.Update;
                        }

                        await userManager.AddUserRelationAsync(authContext.CurrentAccount.ID, user.Id);

                        if (user.ActivationStatus != EmployeeActivationStatus.Pending)
                        {
                            emailInvite = false;
                        }
                    }
                    else
                    {
                        try
                        {
                            user = await userManagerWrapper.AddInvitedUserAsync(w.Email, EmployeeType.Guest, culture, false);
                            await usersocketManager.AddGuestAsync(user);
                            w.Id = user.Id;
                        }
                        catch (Exception e)
                        {
                            warning ??= e.Message;
                            continue;
                        }
                    }
                }
                else
                {
                    if (w.Access != FileShare.None)
                    {
                        var user = await userManager.GetUserByEmailAsync(w.Email);
                        if (await userManager.IsGuestAsync(user)
                            && !await userManager.IsUserInGroupAsync(user.Id, currentUser.Id)
                            && !await userManager.IsDocSpaceAdminAsync(user))
                        {
                            await usersocketManager.AddGuestAsync(user, false);
                        }
                    }
                }
            }

            if (existedShare != null && !w.IsLink && eventType == EventType.Update && existedShare.Share == w.Access)
            {
                continue;
            }

            var subjects = await fileSecurity.GetUserSubjectsAsync(w.Id);

            if (entry.RootFolderType == FolderType.COMMON && subjects.Contains(Constants.GroupAdmin.ID))
            {
                continue;
            }

            var share = w.Access;

            IDistributedLockHandle handle = null;

            try
            {
                if (w.IsLink && eventType == EventType.Create)
                {
                    var additionalLinksSettings = await fileSecurity.GetLinksSettings(entry, SubjectType.ExternalLink, isPrivate);
                    var primaryLinksSettings = await fileSecurity.GetLinksSettings(entry, SubjectType.PrimaryExternalLink, isPrivate);

                    if (primaryLinksSettings == 0)
                    {
                        primaryLinksSettings = additionalLinksSettings;
                    }

                    var (filter, maxCount) = w.SubjectType switch
                    {
                        SubjectType.InvitationLink => (ShareFilterType.InvitationLink, MaxInvitationLinks),
                        SubjectType.ExternalLink => (ShareFilterType.AdditionalExternalLink, additionalLinksSettings),
                        SubjectType.PrimaryExternalLink => (ShareFilterType.PrimaryExternalLink, primaryLinksSettings),
                        _ => (ShareFilterType.Link, -1)
                    };

                    if (maxCount >= 0)
                    {
                        handle = await distributedLockProvider.TryAcquireFairLockAsync($"{entry.Id}_{entry.FileEntryType}_links");

                        var linksCount = await fileSecurity.GetPureSharesCountAsync(entry, filter, null, null);
                        if (linksCount >= maxCount)
                        {
                            warning ??= string.Format(FilesCommonResource.ErrorMessage_MaxLinksCount, maxCount);
                            continue;
                        }
                    }
                }

                if (share == FileShare.None && w.SubjectType is SubjectType.PrimaryExternalLink or SubjectType.ExternalLink)
                {
                    var tagDao = daoFactory.GetTagDao<T>();
                    var tags = await tagDao.GetTagsAsync(entry.Id, entry.FileEntryType, TagType.RecentByLink, null, w.Id.ToString())
                        .ToListAsync();

                    if (tags.Count > 0)
                    {
                        await socketManager.RemoveFromSharedAsync(entry, tags.Select(t => t.Owner));
                    }
                }

                if (isPrivate && share == FileShare.None && existedShare is { SubjectType: SubjectType.ExternalLink or SubjectType.PrimaryExternalLink })
                {
                    // Only a link record of this entry proves the id is its link: the store also holds the file keys of
                    // users under their own ids.
                    await RevokePrivateLinkAsync(entry, entryType, w, existedShare);
                }
                else if (isPrivate && w.IsLink && share != FileShare.None)
                {
                    await SetPrivateLinkAsync(entry, entryType, w, share, existedShare);
                }
                else if (share == FileShare.None &&
                    !beforeOwnerChange &&
                    existedShare is { SubjectType: SubjectType.User } &&
                    room is { FolderType: FolderType.AiProjectRoom, Id: int projectId } &&
                    room.CreateBy != w.Id)
                {
                    await fileSecurity.RemoveAiProjectMemberAsync(w.Id, projectId);
                }
                else if (waiveCallerRight)
                {
                    // The organization only adds: a role another route gave since the records were read stays.
                    if (existedShare != null || !await fileSecurity.AddUserShareAsync(entry.Id, entryType, w.Id, share))
                    {
                        continue;
                    }
                }
                else
                {
                    await fileSecurity.ShareAsync(entry.Id, entryType, w.Id, share, w.SubjectType, w.FileShareOptions, owner: existedShare?.Owner);
                }
            }
            finally
            {
                if (handle != null)
                {
                    await handle.ReleaseAsync();
                }
            }

            if (room != null && !w.IsLink)
            {
                if (share == FileShare.None)
                {
                    // Whoever had no access lost none. An earlier entry of the same request may have given it. A change of
                    // owner ends the mark on its own.
                    if (!beforeOwnerChange && (existedShare != null || handledAces.Exists(a => a.Ace.Id == w.Id && a.Ace.Access != FileShare.None)))
                    {
                        changes.Removed.Add(w);
                    }
                }
                else
                {
                    changes.Given.Add((w, existedShare == null));
                }
            }

            changed = true;
            handledAces.Add(new ProcessedItem<T>(eventType, existedShare, w, file != null ? file : folder));

            if (emailInvite && share != FileShare.None)
            {
                var inviteType = FileSecurity.GetTypeByShare(share);
                var isAgent = entry is IFolder { FolderType: FolderType.AiRoom };

                // a repeat of the same invitation within the period builds no link and spends no invitation
                await using var acceptance = await studioNotifyService.TryAcceptEmailRoomInviteAsync(w.Email, entry.UniqID, inviteType, isAgent);
                if (acceptance.Accepted)
                {
                    var link = invitationService.GetInvitationLink(w.Email, share, authContext.CurrentAccount.ID, entry.Id.ToString(), culture);
                    var shortenLink = await urlShortener.GetShortenLinkAsync(link);

                    await studioNotifyService.SendEmailRoomInviteAsync(
                        w.Email,
                        entry.UniqID,
                        entry is Folder<T> { SettingsPrivate: true } ? null : entry.Title,
                        shortenLink,
                        inviteType,
                        isAgent,
                        culture,
                        true,
                        acceptance);
                }
            }
            else
            {
                if (notify && room != null && eventType == EventType.Create && !w.IsLink)
                {
                    var user = await userManager.GetUsersAsync(w.Id);

                    await studioNotifyService.SendEmailRoomInviteExistingUserAsync(user, room.UniqID, room.SettingsPrivate ? null : room.Title, roomUrl, room.FolderType is FolderType.AiRoom);
                }
            }

            entry.Access = share;

            var listUsersId = new List<Guid>();

            if (w.SubjectGroup)
            {
                listUsersId = (await userManager.GetUsersByGroupAsync(w.Id)).Select(ui => ui.Id).ToList();
            }
            else
            {
                listUsersId.Add(w.Id);
            }

            //if not leaving the room
            if (!(entryType == FileEntryType.Folder && share == FileShare.None && w.SubjectType is SubjectType.User && folder is { IsRoom: true }))
            {
                listUsersId.Remove(authContext.CurrentAccount.ID);
            }

            if (entryType == FileEntryType.File)
            {
                foreach (var uId in listUsersId)
                {
                    await fileTracker.ChangeRight(entry.Id, uId, true);
                }
            }

            var addRecipient = share == FileShare.Read
                               || share == FileShare.CustomFilter
                               || share == FileShare.ReadWrite
                               || share == FileShare.Review
                               || share == FileShare.FillForms
                               || share == FileShare.Comment
                               || share == FileShare.RoomManager
                               || share == FileShare.Editing
                               || share == FileShare.ContentCreator
                               || (share == FileShare.None && entry.RootFolderType == FolderType.COMMON);

            var removeNew = share == FileShare.Restrict || (share == FileShare.None
                                                            && entry.RootFolderType is FolderType.USER or FolderType.VirtualRooms or FolderType.Archive);

            listUsersId.ForEach(id =>
            {
                recipients.Remove(id);
                if (addRecipient)
                {
                    recipients.Add(id, share);
                }
                else if (removeNew)
                {
                    usersWithoutRight.Add(id);
                }
            });


            if (usersWithoutRight.Count > 0)
            {
                if (share == FileShare.None && w.SubjectType is SubjectType.User or SubjectType.Group)
                {
                    var tagDao = daoFactory.GetTagDao<T>();
                    var tags = await tagDao.GetTagsAsync(entry.Id, entry.FileEntryType, TagType.RecentByLink).Select(r => r.Owner).Distinct().ToListAsync();
                    usersWithoutRight = usersWithoutRight.Except(tags).ToList();

                    if (tags.Count > 0)
                    {
                        await socketManager.AddToSharedAsync(entry, users: tags);
                    }

                    var usersShares = await fileSecurity.GetPureSharesAsync(entry, ShareFilterType.User, null, null).Select(r => r.Subject).ToListAsync();
                    usersWithoutRight = usersWithoutRight.Except(usersShares).ToList();
                }

                if (share == FileShare.Restrict && w.SubjectType is SubjectType.Group)
                {
                    var usersShares = await fileSecurity.GetPureSharesAsync(entry, ShareFilterType.User, null, null).Select(r => r.Subject).ToListAsync();
                    usersWithoutRight = usersWithoutRight.Except(usersShares).ToList();
                }
            }
        }

        if (entryType == FileEntryType.File)
        {
            await documentServiceHelper.CheckUsersForDropAsync((File<T>)entry);
        }
        else if (entry is Folder<T> { IsRoom: true, SettingsPrivate: true } sharedRoom)
        {
            await documentServiceHelper.CheckRoomUsersForDropAsync(sharedRoom);
        }

        if (recipients.Count > 0 && entry.RootFolderType is FolderType.USER or FolderType.Privacy)
        {
            var recipientIds = recipients.Keys.ToList();

            if (file != null || folder != null || entry.ProviderEntry)
            {
                await fileMarker.MarkAsNewAsync(entry, recipientIds);
            }

            await socketManager.AddToSharedAsync(entry, users: recipientIds);

            if (notify)
            {
                await notifyClient.SendShareNoticeAsync(entry, recipients, message, culture);
            }
        }

        foreach (var userId in usersWithoutRight)
        {
            await fileMarker.RemoveMarkAsNewAsync(entry, userId);
        }

        if (usersWithoutRight.Count > 0 && entry.RootFolderType is FolderType.USER or FolderType.Privacy)
        {
            await socketManager.RemoveFromSharedAsync(entry, users: usersWithoutRight);
        }

        return new AceProcessingResult<T>(changed, warning, handledAces);
    }

    public async Task RemoveAceAsync<T>(FileEntry<T> entry)
    {
        if ((entry.RootFolderType != FolderType.USER && entry.RootFolderType != FolderType.Privacy && entry.RootFolderType != FolderType.VirtualRooms)
            || Equals(entry.RootId, await globalFolderHelper.FolderMyAsync)
            || Equals(entry.RootId, await globalFolderHelper.FolderPrivacyAsync))
        {
            return;
        }

        var currentId = authContext.CurrentAccount.ID;
        var entryType = entry.FileEntryType;
        var tagDao = daoFactory.GetTagDao<T>();

        var tagRecent = await tagDao.GetTagsAsync(entry.Id, entry.FileEntryType, TagType.RecentByLink).ToListAsync();
        List<Tag> tags = [Tag.Favorite(currentId, entry), Tag.Recent(currentId, entry), .. tagRecent];

        var currentShare = await fileSecurity.GetSharesAsync(entry, [currentId]);
        var currentShareIsNullOrEmpty = currentShare == null || !currentShare.Any();

        // The keys go before the access does, so that nobody is out of the room while still holding them. The owner
        // stays the owner whatever their own list says, and still has to open the files.
        if (entry is Folder<T> { IsRoom: true, SettingsPrivate: true } leftRoom && leftRoom.CreateBy != currentId)
        {
            await RevokeFileKeysAsync(leftRoom, [currentId]);
        }

        if (!currentShareIsNullOrEmpty || entry is Folder<T>)
        {
            var defaultShare = entry.RootFolderType == FolderType.USER
                ? fileSecurity.DefaultMyShare
                : fileSecurity.DefaultPrivacyShare;

            if (entry is Folder<T> folder)
            {
                if (folder.IsRoom || currentShareIsNullOrEmpty && tagRecent.Count != 0)
                {
                    defaultShare = FileShare.None;
                }
            }

            await fileSecurity.ShareAsync(entry.Id, entryType, currentId, defaultShare);

            // Also after an administrator took everybody else out of the room (removeSecurityInfo), which calls this last
            if (entry is Folder<T> { IsRoom: true, RootFolderType: FolderType.VirtualRooms } roomLeft)
            {
                await RemoveNewRoomMarksOfFormerMembersAsync(roomLeft);
            }

            await socketManager.SelfRestrictionAsync(entry, currentId, defaultShare);
        }

        if (entryType == FileEntryType.File)
        {
            await documentServiceHelper.CheckUsersForDropAsync((File<T>)entry);
        }
        else if (entry is Folder<T> { IsRoom: true, SettingsPrivate: true } privateRoom)
        {
            await documentServiceHelper.CheckRoomUsersForDropAsync(privateRoom);
        }

        await fileMarker.RemoveMarkAsNewAsync(entry);

        await tagDao.RemoveTagsAsync(entry, tags.Select(t => t.Id).ToList());
        await socketManager.RemoveFromFavoritesAsync(entry, [currentId]);
        await socketManager.RemoveFromRecentAsync(entry, [currentId]);

        if (entry.RootFolderType is FolderType.USER or FolderType.Privacy or FolderType.VirtualRooms)
        {
            await socketManager.RemoveFromSharedAsync(entry, users: [currentId]);
        }
    }

    /// <summary>
    /// The accounts that hold the room: its owner, the members invited personally and the members of the groups invited
    /// into it, each with the record its role comes from (none for the owner): its own one, otherwise the one among its
    /// groups that the access check chooses. Best effort for the marks and events it decides on: a failure
    /// is logged and answers null, so that nobody is marked and no mark is cleared, and the change of the members goes on.
    /// </summary>
    private async Task<Dictionary<Guid, FileShareRecord<T>>> TryGetRoomHoldersAsync<T>(Folder<T> room)
    {
        try
        {
            var holders = new Dictionary<Guid, FileShareRecord<T>> { { room.CreateBy, null } };
            var records = await fileSecurity.GetPureSharesAsync(room, ShareFilterType.UserOrGroup, null, null).ToListAsync();

            var members = await userManager.GetMemberIdsByGroupsAsync(records.Where(r => r.SubjectType == SubjectType.Group).Select(r => r.Subject));

            foreach (var record in records
                         .OrderBy(r => r.SubjectType == SubjectType.Group)
                         .ThenBy(r => r.Share, new FileShareRecord<T>.ShareComparer(room.RootFolderType)))
            {
                if (record.SubjectType == SubjectType.Group)
                {
                    foreach (var id in members[record.Subject])
                    {
                        holders.TryAdd(id, record);
                    }
                }
                else
                {
                    holders.TryAdd(record.Subject, record);
                }
            }

            return holders;
        }
        catch (Exception e)
        {
            logger.WarningRoomHolders(room.Id.ToString(), e);

            return null;
        }
    }

    /// <summary>
    /// The accounts behind the entries of a request, by the id of the entry: the subject, or the members of a group (a room
    /// invitation names a group by its subject type, not by SubjectGroup). Clients listen under the id of their account, so
    /// an event about a group goes to these. Of a room template only the accounts that may read one: a User or a Guest
    /// cannot, whatever record they have on it. Read together, once every entry has its final id and subject type.
    /// </summary>
    private async Task<Dictionary<Guid, List<Guid>>> GetAccountsAsync<T>(Folder<T> room, List<AceWrapper> aces)
    {
        var accounts = await userManager.GetMemberIdsByGroupsAsync(aces.Where(w => w.SubjectType == SubjectType.Group).Select(w => w.Id));

        foreach (var w in aces.Where(w => w.SubjectType != SubjectType.Group))
        {
            accounts[w.Id] = [w.Id];
        }

        if (room.RootFolderType == FolderType.RoomTemplates)
        {
            // This system group holds every account that is neither a User nor a Guest, the DocSpace admins too
            var readers = (await userManager.GetUsersByGroupAsync(Constants.GroupRoomAdmin.ID)).Select(u => u.Id).ToHashSet();

            foreach (var ids in accounts.Values)
            {
                ids.RemoveAll(id => !readers.Contains(id));
            }
        }

        return accounts;
    }

    /// <summary>
    /// Turns the entries of a request into what they mean for the accounts. The accounts a new entry adds to the room join
    /// the holders, so that a later entry about them adds nobody. The caller and whoever held the room before are not added
    /// but may have another role now. Without the holders, every account but the caller counts as added.
    /// </summary>
    private async Task<AccountChanges> GetAccountChangesAsync<T>(Folder<T> room, MemberChanges<T> changes)
    {
        var accounts = await GetAccountsAsync(room, [.. changes.Given.Select(g => g.Ace), .. changes.Removed]);
        var callerId = authContext.CurrentAccount.ID;
        var result = new AccountChanges();

        foreach (var (w, isNew) in changes.Given)
        {
            var ofAGroup = w.SubjectType == SubjectType.Group;

            if (!isNew)
            {
                if (ofAGroup)
                {
                    result.InGroupsWithNewRole.UnionWith(accounts[w.Id]);
                }
                else
                {
                    result.OwnRoles[w.Id] = w.Access;
                }

                continue;
            }

            foreach (var id in accounts[w.Id])
            {
                if (id != callerId && changes.HoldersBefore?.ContainsKey(id) != true)
                {
                    result.Added.Add(id);
                    result.Listed.Add(id);
                    changes.HoldersBefore?.Add(id, null);

                    continue;
                }

                if (!ofAGroup)
                {
                    result.Listed.Add(id);
                }

                if (id == room.CreateBy)
                {
                    continue;
                }

                var before = changes.HoldersBefore?.GetValueOrDefault(id)?.Share;

                if (ofAGroup)
                {
                    result.RolesBeforeNewGroups.TryAdd(id, before);
                }
                else if (before != w.Access)
                {
                    result.OwnRoles[id] = w.Access;
                }
                else
                {
                    // The last entry about the account is the stored one: it takes back the role an earlier entry gave
                    result.OwnRoles.Remove(id);
                }
            }
        }

        foreach (var w in changes.Removed)
        {
            result.Removed.UnionWith(accounts[w.Id]);
        }

        return result;
    }

    /// <summary>
    /// Finishes a request that changed the members of the room, by who holds it after the last write: marks the room as new
    /// for the added accounts, clears the marks of the removed ones and tells the clients. The accounts behind the entries
    /// are read and marked once for the whole request, and the holders are read for the events only when a removal or the
    /// role of a group needs them. An account that opens the room before the request ends is marked all the same, until it
    /// opens the room again. Best effort: the access is already written, so a failure is logged.
    /// </summary>
    private async Task FinishMemberChangesAsync<T>(Folder<T> room, MemberChanges<T> changes, bool markAsNew, bool socket)
    {
        if (changes.Given.Count == 0 && changes.Removed.Count == 0)
        {
            return;
        }

        AccountChanges accounts = null;

        try
        {
            accounts = await GetAccountChangesAsync(room, changes);
        }
        catch (Exception e)
        {
            logger.WarningChangedMembers(room.Id.ToString(), e);
        }

        // Marked before the room reaches their lists through create-folder, so that it arrives marked
        if (accounts != null && markAsNew && changes.HoldersBefore != null && room.RootFolderType == FolderType.VirtualRooms)
        {
            await fileMarker.MarkRoomAsNewAsync(room, accounts.Added);
        }

        if (changes.Removed.Count > 0 && room.RootFolderType == FolderType.VirtualRooms)
        {
            await ClearNewRoomMarksOfFormerMembersAsync(room);
        }

        if (accounts == null || !socket)
        {
            return;
        }

        await SendCreationAsync(room, accounts);

        var needsHolders = accounts.Removed.Count > 0 || accounts.InGroupsWithNewRole.Count > 0 || accounts.RolesBeforeNewGroups.Count > 0;
        var holders = needsHolders ? await TryGetRoomHoldersAsync(room) ?? [] : [];

        await SendRemovalAsync(room, accounts, holders);
        await SendRolesAsync(room, accounts, holders);
    }

    /// <summary>Sends <c>create-folder</c> to the accounts that find the room on their list. Best effort: a failure is logged.</summary>
    private async Task SendCreationAsync<T>(Folder<T> room, AccountChanges accounts)
    {
        if (accounts.Listed.Count == 0)
        {
            return;
        }

        try
        {
            await socketManager.CreateFolderAsync(room, accounts.Listed);
        }
        catch (Exception e)
        {
            logger.WarningNotifyMembers(room.Id.ToString(), e);
        }
    }

    /// <summary>
    /// Tells the removed accounts what became of the room. An account whose room list no longer holds the room gets
    /// <c>delete-folder</c>, the others <c>update-folder</c>: they hold it by another record, joined it through a link, or
    /// are DocSpace admins who list every room of the kind (<see cref="IsListedToAdmins"/>). Whoever has another role now
    /// also gets <c>change-access-rights-folder</c>. Without the holders nobody counts as holding the room by another
    /// record. Best effort: a failure is logged.
    /// </summary>
    private async Task SendRemovalAsync<T>(Folder<T> room, AccountChanges accounts, Dictionary<Guid, FileShareRecord<T>> holders)
    {
        if (accounts.Removed.Count == 0)
        {
            return;
        }

        try
        {
            // The links and the admins matter only to an account that no longer holds the room
            var anyoneLeft = accounts.Removed.Any(id => !holders.ContainsKey(id));
            var linkRoles = anyoneLeft ? await GetLinkRolesAsync(room) : [];
            var admins = anyoneLeft ? await GetDocSpaceAdminsAsync() : [];
            var gone = new List<Guid>();
            var listing = new List<Guid>();

            foreach (var id in accounts.Removed)
            {
                if (holders.TryGetValue(id, out var record))
                {
                    listing.Add(id);

                    // The role of a member with a record of their own did not change: that record stands above the group
                    if (record is { SubjectType: SubjectType.Group })
                    {
                        await socketManager.ChangeAccessRightsAsync(room, id, record.Share);
                    }
                }
                else if (admins.Contains(id))
                {
                    (IsListedToAdmins(room) ? listing : gone).Add(id);
                    await socketManager.ChangeAccessRightsAsync(room, id, FileShare.None);
                }
                else if (linkRoles.TryGetValue(id, out var linkRole))
                {
                    listing.Add(id);
                    await socketManager.ChangeAccessRightsAsync(room, id, linkRole);
                }
                else
                {
                    gone.Add(id);
                }
            }

            await socketManager.DeleteFolder(room, gone);
            await socketManager.UpdateFolderAsync(room, listing);
        }
        catch (Exception e)
        {
            logger.WarningNotifyMembers(room.Id.ToString(), e);
        }
    }

    /// <summary>
    /// Sends <c>change-access-rights-folder</c> to the accounts that have another role after the request, except the ones
    /// <see cref="SendRemovalAsync"/> tells. The role of a group does not reach the owner of the room, who has no record,
    /// and the members with a record of their own, which stands above it; without the holders it reaches nobody. Best
    /// effort: a failure is logged.
    /// </summary>
    private async Task SendRolesAsync<T>(Folder<T> room, AccountChanges accounts, Dictionary<Guid, FileShareRecord<T>> holders)
    {
        try
        {
            foreach (var (id, access) in accounts.OwnRoles)
            {
                // An account removed by one entry may have got its record back by another one
                if (!accounts.Removed.Contains(id) || holders.GetValueOrDefault(id) is { SubjectType: not SubjectType.Group })
                {
                    await socketManager.ChangeAccessRightsAsync(room, id, access);
                }
            }

            var throughGroups = accounts.RolesBeforeNewGroups
                .Where(r => holders.GetValueOrDefault(r.Key)?.Share != r.Value)
                .Select(r => r.Key)
                .Union(accounts.InGroupsWithNewRole)
                .Except(accounts.Removed);

            foreach (var id in throughGroups)
            {
                if (holders.GetValueOrDefault(id) is { SubjectType: SubjectType.Group } record)
                {
                    await socketManager.ChangeAccessRightsAsync(room, id, record.Share);
                }
            }
        }
        catch (Exception e)
        {
            logger.WarningNotifyMembers(room.Id.ToString(), e);
        }
    }

    /// <summary>The DocSpace admins of the portal, read as one list for a loop over accounts.</summary>
    private async Task<HashSet<Guid>> GetDocSpaceAdminsAsync()
    {
        return [.. (await userManager.GetUsersByGroupAsync(Constants.GroupAdmin.ID)).Select(u => u.Id)];
    }

    /// <summary>
    /// Whether the room list of a DocSpace admin holds the room without a membership. A private room, a room of the AI rooms
    /// section and a room template are listed to their members only (<see cref="FileSecurity"/>, the room listing).
    /// </summary>
    private static bool IsListedToAdmins<T>(Folder<T> room)
    {
        return !room.SettingsPrivate && room.RootFolderType is FolderType.VirtualRooms or FolderType.Archive or FolderType.AiAgents;
    }

    /// <summary>
    /// The accounts that joined the room through an external link it still has, with the access of the link. The room list
    /// holds the room for them without a membership, until it is archived. A private room is listed to its members only.
    /// </summary>
    private async Task<Dictionary<Guid, FileShare>> GetLinkRolesAsync<T>(Folder<T> room)
    {
        var roles = new Dictionary<Guid, FileShare>();

        if (room.RootFolderType != FolderType.VirtualRooms || room.SettingsPrivate)
        {
            return roles;
        }

        var links = await fileSecurity.GetPureSharesAsync(room, ShareFilterType.ExternalLink, null, null)
            .Where(r => r.Share != FileShare.Restrict)
            .ToDictionaryAsync(r => r.Subject.ToString(), r => r.Share);

        if (links.Count == 0)
        {
            return roles;
        }

        await foreach (var visit in daoFactory.GetTagDao<T>().GetTagsAsync(room.Id, FileEntryType.Folder, TagType.RecentByLink))
        {
            if (links.TryGetValue(visit.Name, out var share))
            {
                roles[visit.Owner] = share;
            }
        }

        return roles;
    }

    /// <summary>
    /// Clears the new-room marks of the accounts that no longer hold the room after a change of its members. The DocSpace
    /// admins among them go on listing the room, so <c>update-folder</c> tells their clients to read it again; a private
    /// room is listed to its members only and sends nothing. Best effort: the change of the members stands, so a failure
    /// is logged.
    /// </summary>
    public async Task RemoveNewRoomMarksOfFormerMembersAsync<T>(Folder<T> room)
    {
        try
        {
            var former = await ClearNewRoomMarksOfFormerMembersAsync(room);

            if (former.Count == 0 || !IsListedToAdmins(room))
            {
                return;
            }

            var admins = await GetDocSpaceAdminsAsync();

            await socketManager.UpdateFolderAsync(room, former.Where(admins.Contains));
        }
        catch (Exception e)
        {
            logger.WarningNotifyMembers(room.Id.ToString(), e);
        }
    }

    /// <summary>
    /// Clears the new-room marks of the accounts that no longer hold the room and answers these accounts. Best effort: a
    /// failure is logged and answers nobody.
    /// </summary>
    private async Task<List<Guid>> ClearNewRoomMarksOfFormerMembersAsync<T>(Folder<T> room)
    {
        try
        {
            // The marks before the holders: an invitation writes the access before the mark, so whoever is marked by now
            // is among the holders read next, also when invited by another request at the same time
            var tagDao = daoFactory.GetTagDao<T>();
            var marks = await tagDao.GetTagsAsync(room.Id, FileEntryType.Folder, TagType.NewRoom).ToListAsync();
            var holders = marks.Count > 0 ? await TryGetRoomHoldersAsync(room) : null;

            if (holders == null)
            {
                return [];
            }

            marks.RemoveAll(mark => holders.ContainsKey(mark.Owner));

            if (marks.Count > 0)
            {
                await tagDao.RemoveTagsAsync(room, marks.Select(mark => mark.Id).ToList());
            }

            return [.. marks.Select(mark => mark.Owner)];
        }
        catch (Exception e)
        {
            logger.WarningRemoveNewRoomMark(room.Id.ToString(), e);

            return [];
        }
    }

    /// <summary>
    /// Somebody who leaves a private room has no business keeping the wrapped keys of its files. Done by the server, so it
    /// does not depend on a client being online. Coming back means having the keys issued again.
    /// </summary>
    public async Task RevokeFileKeysAsync<T>(Folder<T> room, List<Guid> userIds)
    {
        if (userIds.Count == 0)
        {
            return;
        }

        List<Guid> holders;
        var fileDao = daoFactory.GetFileDao<T>();
        if (room.Id is int internalRoomId && daoFactory.GetFileDao<int>() is FileDao internalFileDao)
        {
            // One statement for the whole room, without listing its files: an account leaving many rooms pays per room.
            holders = await internalFileDao.DeleteFileKeysInRoomAsync(internalRoomId, userIds);
        }
        else
        {
            var fileIds = await fileDao.GetFilesAsync(room.Id, new OrderBy(SortedByType.AZ, true), FilterType.FilesOnly, false, Guid.Empty, string.Empty, null, false, withSubfolders: true)
                .Select(f => f.Id)
                .ToListAsync();

            holders = await fileDao.DeleteFileKeysAsync(fileIds, userIds);
        }

        // Whoever leaves no longer manages the links either: the wraps of their secrets go, and the links stay.
        if (room is { SettingsPrivate: true, Id: int roomId })
        {
            await shareLinkKeyDao.DeleteSecretWrapsInRoomAsync(roomId, userIds);
        }

        // The record names the members who held a file key when the deletion looked, not the list read before: a member
        // who held none is not named, also next to one who held some, and of an API action and the Files worker revoking
        // the keys of one account one after the other, only the first names it. Two that run at the same moment may
        // both find the rows and both name the account.
        if (holders.Count == 0)
        {
            return;
        }

        // the array overload records the revocation outside a request too (the Files worker revokes the keys of an account
        // disabled by a directory synchronization); the two-string one drops the record when there is no request
        await filesMessageService.SendAsync(MessageAction.RoomFileKeysRevoked, room, [room.Title, string.Join(", ", holders)]);
    }

    /// <summary>
    /// Checks the people and groups of a request on a private room before anything of the request is written, and
    /// returns the members it takes out of the room. A key is asked of a user only when the request gives them access
    /// to the room for the first time: a member without a key can still leave, be removed or get another role, and the
    /// owner, also the previous one during a change of owner, is never asked. A group is refused, because file keys
    /// are issued per user; revoking a group stays possible.
    /// </summary>
    private static void ThrowIfRoomRoleNotAvailable<T>(Folder<T> room, SubjectType subjectType, FileShare access)
    {
        if (!FileSecurity.AvailableRoomAccesses.TryGetValue(room.FolderType, out var subjectAccesses)
            || !subjectAccesses.TryGetValue(subjectType, out var roomAccesses) || !roomAccesses.Contains(access))
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_RoleNotAvailable);
        }
    }

    private async Task<List<Guid>> ValidatePrivateRoomMembersAsync<T>(
        List<AceWrapper> aceWrappers,
        Folder<T> room,
        Dictionary<Guid, FileShareRecord<T>> shares,
        bool beforeOwnerChange)
    {
        var leaving = new List<Guid>();

        foreach (var w in aceWrappers)
        {
            if (w.IsLink)
            {
                continue;
            }

            var existedShare = shares.Get(w.Id);
            if (existedShare is { IsLink: true })
            {
                // The write loop checks an entry whose stored record is a link by the link's kind.
                ThrowIfRoomRoleNotAvailable(room, existedShare.SubjectType, w.Access);
                continue;
            }

            var isGroup = w.SubjectGroup || existedShare?.SubjectType == SubjectType.Group;
            if (!isGroup && existedShare == null && string.IsNullOrEmpty(w.Email))
            {
                var group = await userManager.GetGroupInfoAsync(w.Id);
                isGroup = group.ID != Constants.LostGroupInfo.ID && !group.Removed;
            }

            if (isGroup)
            {
                if (w.Access != FileShare.None)
                {
                    throw new InvalidOperationException(FilesCommonResource.ErrorMessage_GroupInPrivateRoom);
                }

                ThrowIfRoomRoleNotAvailable(room, SubjectType.Group, w.Access);
                continue;
            }

            var userId = w.Id;
            UserInfo user = null;

            if (string.IsNullOrEmpty(w.Email))
            {
                // The loop skips a disabled or deleted user before any check when the entry gives access or the user has
                // no record, so nothing is asked of them here either.
                user = await userManager.GetUsersAsync(userId, false);
                if ((user.Status == EmployeeStatus.Terminated || user.Removed) && (w.Access != FileShare.None || existedShare == null))
                {
                    continue;
                }
            }

            // The role checks of the write loop are made here too, for every entry the loop checks (the owner's own entry
            // and a removal included), before the revocation that follows this pass: a request that the loop refuses
            // revokes nobody's keys. The loop takes the type of the user its entry names by id, also for an entry by
            // address, whose id names no account as a rule; this pass does the same.
            ThrowIfRoomRoleNotAvailable(room, existedShare?.SubjectType ?? SubjectType.User, w.Access);

            if (!FileSecurity.AvailableUserAccesses.TryGetValue(await userManager.GetUserTypeAsync(user ?? await userManager.GetUsersAsync(userId, false)), out var userAccesses)
                || !userAccesses.Contains(w.Access))
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_RoleNotAvailable);
            }

            if (w.Id == room.CreateBy)
            {
                continue;
            }

            if (w.Access == FileShare.None)
            {
                // Before a change of owner the new owner's own share is what gets removed: they are not leaving.
                if (existedShare != null && !beforeOwnerChange)
                {
                    leaving.Add(w.Id);
                }

                continue;
            }

            if (user != null)
            {
                if (existedShare != null)
                {
                    continue;
                }
            }
            else
            {
                if (existedShare != null)
                {
                    continue;
                }

                // Somebody invited by an address that names no account yet holds no key either.
                userId = (await userManager.GetUserByEmailAsync(w.Email)).Id;

                if (userId != Constants.LostUser.Id && await fileSecurity.GetPureSharesAsync(room, [userId]).AnyAsync())
                {
                    continue;
                }
            }

            await encryptionLoginProvider.ThrowIfKeysAreNotSetAsync(userId);
        }

        return leaving;
    }

    /// <summary>
    /// Checks every external link of the request on an item of a private room, before anything of the request is
    /// written. Somebody who enters through a link holds no key of their own, so a link is accepted only with key
    /// material made for it by the creator's browser, for reading only, and by those who manage the room's links.
    /// Revoking a link is always possible.
    /// </summary>
    private async Task ValidatePrivateLinksAsync<T>(
        List<AceWrapper> aceWrappers,
        FileEntry<T> entry,
        Folder<T> privateRoom,
        Dictionary<Guid, FileShareRecord<T>> shares)
    {
        var links = aceWrappers.Where(r => r.IsLink && r.Access != FileShare.None).ToList();

        if (links.Count == 0)
        {
            return;
        }

        // A content creator may share what they created elsewhere, but the links of a private room belong to whoever
        // manages its members: those are the people the link's secret is wrapped for.
        // Checked here too: a change of owner skips the guard of SetAceObjectAsync.
        if (!await fileSharingHelper.CanSetAccessAsync(privateRoom))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        // The gates that close a stored link (ExternalShare) refuse a new one too; revoking stays possible.
        if (!await filesSettingsHelper.GetPrivateRoomLinks() || !await privateRoomsGate.IsEnabledAsync() ||
            !ExternalShare.IsPrivateLinkAllowedIn(privateRoom))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        // Read once for all the links of the request, and only when a new one comes.
        var recoveryKeyIds = links.Any(w => shares.Get(w.Id) == null) ? await recoveryKeyManager.ReadReservedIdsAsync() : [];

        foreach (var w in links)
        {
            var existedShare = shares.Get(w.Id);
            var subjectType = existedShare?.SubjectType ?? w.SubjectType;
            var options = w.FileShareOptions;

            if (subjectType is not (SubjectType.ExternalLink or SubjectType.PrimaryExternalLink) || options == null)
            {
                throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
            }

            var storedKey = await shareLinkKeyDao.GetAsync(w.Id);

            // A new link takes an id nobody holds: another link would lose its key material or its record to this one,
            // and a user or a group would have their file keys deleted with the link.
            if (existedShare == null && (storedKey != null || await IsUserOrGroupAsync(w.Id) || await IsShareSubjectAsync<T>(w.Id) ||
                                         recoveryKeyIds.Contains(w.Id)))
            {
                throw new ArgumentException(null, "linkId");
            }

            if (w.KeyMaterial is not { HasKeys: true })
            {
                // A change of an existing link may leave its key material as it is; a new link has to bring it.
                if (storedKey == null)
                {
                    throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
                }
            }

            if (w.KeyMaterial != null)
            {
                w.KeyMaterial.Validate();

                // A new password seals the same key pair again: the wraps made for the link stay valid only with
                // the same public key.
                if (w.KeyMaterial.HasKeys && storedKey != null && storedKey.PublicKey != w.KeyMaterial.PublicKey)
                {
                    throw new ArgumentException(null, "linkPublicKey");
                }

                // The secret is wrapped only for those who manage the room's links: nobody else may copy the address.
                if (w.KeyMaterial.SecretWraps.Count > 0)
                {
                    var managers = await fileSharingHelper.GetLinkManagersAsync(privateRoom);
                    if (w.KeyMaterial.SecretWraps.Any(r => !managers.Contains(r.UserId)))
                    {
                        throw new ArgumentException(null, "linkSecretWraps");
                    }
                }
            }

            if (w.Access != FileShare.Read || options.DenyDownload)
            {
                throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
            }

            if (!string.IsNullOrEmpty(options.Password))
            {
                throw new ArgumentException(null, "password");
            }

            // Whether a visitor types a password is sealed into the key material: the flag changes only with a new sealed
            // key and proof hash, or managers and visitors would be told of a protection the link does not have.
            if (existedShare?.Options?.PasswordRequired is { } storedPasswordRequired && options.PasswordRequired is { } sentPasswordRequired &&
                sentPasswordRequired != storedPasswordRequired && w.KeyMaterial is not { HasKeys: true })
            {
                throw new ArgumentException(null, "passwordRequired");
            }

            var passwordRequired = options.PasswordRequired ?? existedShare?.Options?.PasswordRequired ?? true;
            options.PasswordRequired = passwordRequired;

            if (!passwordRequired && !(entry is File<T> && options.ExpirationDate != default))
            {
                throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
            }
        }

    }

    private async Task<bool> IsShareSubjectAsync<T>(Guid id)
    {
        return await daoFactory.GetSecurityDao<T>().GetSharesAsync([id]).AnyAsync();
    }

    private async Task<bool> IsRecoveryKeyAsync(Guid id)
    {
        return (await recoveryKeyManager.ReadReservedIdsAsync()).Contains(id);
    }

    private async Task<bool> IsUserOrGroupAsync(Guid id)
    {
        return !Equals(await userManager.GetUsersAsync(id, false), Constants.LostUser)
               || (await userManager.GetGroupInfoAsync(id)).ID != Constants.LostGroupInfo.ID;
    }

    /// <summary>
    /// An ordinary link keeps no key material and no <see cref="FileShareOptions.PasswordRequired"/>, whatever the
    /// request sent.
    /// </summary>
    private static void ClearPrivateLinkOptions(List<AceWrapper> aceWrappers)
    {
        foreach (var w in aceWrappers.Where(r => r.IsLink && r.FileShareOptions != null))
        {
            w.FileShareOptions.PasswordRequired = null;
        }
    }

    /// <summary>
    /// Writes a link of a private item. The key material goes first: until the share record exists the link resolves
    /// to nothing, so a key row alone opens nothing. If the record cannot be written, the key material is put back as
    /// it was right before this request wrote it. Every write of a private link - set, change and revoke - holds the
    /// lock of the link, so no other write of it falls between the two steps.
    /// </summary>
    private async Task SetPrivateLinkAsync<T>(
        FileEntry<T> entry,
        FileEntryType entryType,
        AceWrapper w,
        FileShare share,
        FileShareRecord<T> existedShare)
    {
        var handle = await distributedLockProvider.TryAcquireFairLockAsync(PrivateLinkLockKey(w.Id));

        try
        {
            var storedKey = await shareLinkKeyDao.GetAsync(w.Id);

            // ValidatePrivateLinksAsync checked the id before the lock: a concurrent request may have taken it since.
            if (existedShare == null && (storedKey != null || await IsRecoveryKeyAsync(w.Id)))
            {
                throw new ArgumentException(null, "linkId");
            }

            // A change of a link read before the lock: a concurrent revocation may have removed it since, and writing it
            // again would bring back a revoked link.
            if (existedShare != null && !await fileSecurity.GetPureSharesAsync(entry, [w.Id]).AnyAsync())
            {
                throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_PrivateLinkRevoked);
            }

            if (w.KeyMaterial is not { HasKeys: true })
            {
                await fileSecurity.ShareAsync(entry.Id, entryType, w.Id, share, w.SubjectType, w.FileShareOptions, owner: existedShare?.Owner);
                await SaveLinkSecretWrapsAsync(w);

                return;
            }

            await shareLinkKeyDao.SaveAsync(w.Id, w.KeyMaterial);

            try
            {
                await fileSecurity.ShareAsync(entry.Id, entryType, w.Id, share, w.SubjectType, w.FileShareOptions, owner: existedShare?.Owner);
            }
            catch
            {
                await PutBackLinkKeyAsync(w.Id, storedKey);

                throw;
            }

            await SaveLinkSecretWrapsAsync(w);
        }
        finally
        {
            if (handle != null)
            {
                await handle.ReleaseAsync();
            }
        }
    }

    /// <summary>
    /// Revokes a link of a private item under the lock of the link. The key material goes before the share record, so
    /// a failure in between leaves a link that opens nothing and that a repeated revocation removes.
    /// </summary>
    private async Task RevokePrivateLinkAsync<T>(FileEntry<T> entry, FileEntryType entryType, AceWrapper w, FileShareRecord<T> existedShare)
    {
        var handle = await distributedLockProvider.TryAcquireFairLockAsync(PrivateLinkLockKey(w.Id));

        try
        {
            await shareLinkKeyDao.DeleteAsync(w.Id);
            await fileSecurity.ShareAsync(entry.Id, entryType, w.Id, FileShare.None, w.SubjectType, w.FileShareOptions, owner: existedShare.Owner);
        }
        finally
        {
            if (handle != null)
            {
                await handle.ReleaseAsync();
            }
        }
    }

    private static string PrivateLinkLockKey(Guid linkId) => $"{linkId}_private_link";

    /// <summary>
    /// Stores the wraps of the link's secret the request sent, after the share record: a wrap without its link opens
    /// nothing, and a failure here leaves a working link that a repeated request gives the wraps.
    /// </summary>
    private async Task SaveLinkSecretWrapsAsync(AceWrapper w)
    {
        if (w.KeyMaterial is { SecretWraps.Count: > 0 })
        {
            await shareLinkKeyDao.SaveSecretWrapsAsync(w.Id, w.KeyMaterial.SecretWraps);
        }
    }


    private async Task PutBackLinkKeyAsync(Guid linkId, DbFilesShareLinkKey storedKey)
    {
        try
        {
            if (storedKey == null)
            {
                await shareLinkKeyDao.DeleteAsync(linkId);
            }
            else
            {
                await shareLinkKeyDao.SaveAsync(linkId, storedKey.ToKeyMaterial());
            }
        }
        catch (Exception rollback)
        {
            // The share record failure is what the caller has to see. A key row left behind for a new link opens nothing,
            // since no share record names it; for a changed link it is the new key material under the old record, so the
            // link opens only against the proof of the new secret until a repeated request writes the record again.
            logger.WarningPrivateLinkKeyRollbackFailed(linkId, rollback);
        }
    }
}

[Scope]
public class FileSharingHelper(
    Global global,
    GlobalFolderHelper globalFolderHelper,
    FileSecurity fileSecurity,
    AuthContext authContext,
    UserManager userManager,
    IDaoFactory daoFactory,
    TenantManager tenantManager)
{
    /// <summary>
    /// Those who manage the links of a private room, and so the only users a link's secret is wrapped for: its owner and
    /// its room managers. Read once per room and request.
    /// </summary>
    public async Task<HashSet<Guid>> GetLinkManagersAsync<T>(Folder<T> room)
    {
        var key = room.Id.ToString();
        if (_linkManagers.TryGetValue(key, out var managers))
        {
            return managers;
        }

        managers = [room.CreateBy];
        await foreach (var r in fileSecurity.GetPureSharesAsync(room, ShareFilterType.UserOrGroup, null, null))
        {
            if (r is { SubjectType: SubjectType.User, Share: FileShare.RoomManager })
            {
                managers.Add(r.Subject);
            }
        }

        // The DTOs of a listing are built in parallel, so two entries of one room can get here at the same time.
        return _linkManagers.GetOrAdd(key, managers);
    }

    private readonly ConcurrentDictionary<string, HashSet<Guid>> _linkManagers = new();

    /// <summary>
    /// Whether the current user may set or revoke an external link of the entry. Nobody manages the access of a file
    /// or a folder of a private room (<see cref="FileSecurity"/> refuses EditAccess there), so its links belong to
    /// whoever manages the room's links; anywhere else this is <see cref="CanSetAccessAsync{T}"/> of the entry.
    /// </summary>
    public async Task<bool> CanSetLinkAsync<T>(FileEntry<T> entry)
    {
        return await CanSetAccessAsync(await GetPrivateRoomOfItemAsync(entry) ?? entry);
    }

    /// <summary>
    /// The private room a file or a folder lies in; null for a room itself and for an entry outside private rooms.
    /// </summary>
    public async Task<Folder<T>> GetPrivateRoomOfItemAsync<T>(FileEntry<T> entry)
    {
        // Private rooms live under the rooms root, or the archive once archived: anything else is outside them.
        if (entry is null or Folder<T> { IsRoom: true } || entry.RootFolderType is not (FolderType.VirtualRooms or FolderType.Archive))
        {
            return null;
        }

        var room = await DocSpaceHelper.GetParentRoom(entry, daoFactory.GetCacheFolderDao<T>());

        return DocSpaceHelper.LocatedInPrivateRoom(room) ? room : null;
    }

    // Whether the calling account is a guest: asked once for the account while a request is served, not for every
    // entry of a page.
    private readonly AccountMemo<bool> _isGuest = new();

    public async Task<bool> CanSetAccessAsync<T>(FileEntry<T> entry)
    {
        if (entry == null)
        {
            return false;
        }

        var account = authContext.CurrentAccount.ID;
        var tenantId = tenantManager.GetCurrentTenantId();

        if (!_isGuest.TryGet(tenantId, account, out var isGuest))
        {
            isGuest = _isGuest.Keep(tenantId, account, await userManager.IsGuestAsync(account), fileSecurity.InRequest);
        }

        if (isGuest)
        {
            return false;
        }

        if (entry.RootFolderType == FolderType.COMMON && await global.IsDocSpaceAdministratorAsync)
        {
            return true;
        }

        if (entry.RootFolderType is FolderType.Archive
            && entry is not IFolder { IsRoom: true })
        {
            return false;
        }

        if (await fileSecurity.CanEditAccessAsync(entry))
        {
            return true;
        }


        return entry.RootFolderType == FolderType.Privacy
               && entry is File<T>
               && (Equals(entry.RootId, await globalFolderHelper.FolderPrivacyAsync) || await fileSecurity.CanShareAsync(entry));
    }
}

[Scope]
public class FileSharing(
    Global global,
    FileSecurity fileSecurity,
    AuthContext authContext,
    UserManager userManager,
    ILogger<FileSharing> logger,
    DisplayUserSettingsHelper displayUserSettingsHelper,
    IDaoFactory daoFactory,
    FileSharingHelper fileSharingHelper,
    InvitationService invitationService,
    ExternalShare externalShare,
    IUrlShortener urlShortener,
    PermissionContext permissionContext,
    ShareLinkKeyDao shareLinkKeyDao)
{
    public async Task<bool> CanSetAccessAsync<T>(FileEntry<T> entry)
    {
        return await fileSharingHelper.CanSetAccessAsync(entry);
    }

    /// <summary>
    /// Returns the subjects whose rooms decide which users the current user may pick when sharing - its own id and
    /// the ids of its groups - or <c>null</c> when it may pick from every user of the portal.
    /// A user or a guest has no access to the contacts of the portal, so it only gets the users it already works with.
    /// </summary>
    public async Task<IReadOnlyCollection<Guid>> GetKnownToSubjectsAsync()
    {
        var currentUserId = authContext.CurrentAccount.ID;

        if (!await userManager.IsWithoutContactsAccessAsync(currentUserId))
        {
            return null;
        }

        var groups = await userManager.GetUserGroupsAsync(currentUserId);

        return [currentUserId, .. groups.Select(g => g.ID)];
    }

    /// <summary>
    /// Whether the current user may pick any group of the portal when sharing; otherwise only the Everyone group is offered.
    /// A user or a guest never may, by the same test that limits its users in <see cref="GetKnownToSubjectsAsync"/>, so
    /// the two lists cannot drift apart. The permission to read the group list is checked as well, so the picker never
    /// offers groups the group list itself refuses.
    /// </summary>
    public async Task<bool> CanPickAnyGroupAsync()
    {
        return !await userManager.IsWithoutContactsAccessAsync(authContext.CurrentAccount.ID)
               && await permissionContext.CheckPermissionsAsync(Constants.Action_ReadGroups);
    }

    public async Task<bool> IsPublicAsync<T>(FileEntry<T> entry)
    {
        if (entry == null)
        {
            throw new ArgumentNullException(FilesCommonResource.ErrorMessage_BadRequest);
        }

        if (!await fileSecurity.CanReadAsync(entry))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        return await fileSecurity.IsPublicAsync(entry);
    }

    public async IAsyncEnumerable<AceWrapper> GetPureSharesAsync<T>(FileEntry<T> entry, IEnumerable<Guid> subjects)
    {
        if (entry == null)
        {
            throw new ArgumentNullException(FilesCommonResource.ErrorMessage_BadRequest);
        }

        if (!await fileSecurity.CanReadAsync(entry))
        {
            logger.InfoUserCanTGetSharedInfo(authContext.CurrentAccount.ID, entry.FileEntryType, entry.Id.ToString()!, FileSecurity.FilesSecurityActions.Read.ToString());

            yield break;
        }

        var canEditAccess = await fileSecurity.CanEditAccessAsync(entry);
        var canEditInternal = await fileSecurity.CanEditInternalAsync(entry);
        var canEditExpiration = await fileSecurity.CanEditExpirationAsync(entry);
        var records = await fileSecurity.GetPureSharesAsync(entry, subjects).ToListAsync();
        var linkMaterial = await GetPrivateLinkMaterialAsync(entry, records);
        foreach (var record in records)
        {
            yield return await ToAceAsync(entry, record, canEditAccess, canEditInternal, canEditExpiration, linkMaterial);
        }
    }

    public async IAsyncEnumerable<AceWrapper> GetPureSharesAsync<T>(FileEntry<T> entry, ShareFilterType filterType, EmployeeActivationStatus? status, string text, int offset, int count)
    {
        if (entry == null)
        {
            throw new ArgumentNullException(FilesCommonResource.ErrorMessage_BadRequest);
        }

        _ = await fileSecurity.SetSecurity(new[] { entry }.ToAsyncEnumerable()).ToListAsync();

        var (canEditAccess, canEditInternal, canEditExpiration) = await Task.WhenAll(
            fileSecurity.CanEditAccessAsync(entry),
            fileSecurity.CanEditInternalAsync(entry),
            fileSecurity.CanEditExpirationAsync(entry)
        ).ContinueWith(t => (t.Result[0], t.Result[1], t.Result[2]));

        if (!await CanSeeSharesAsync(entry, filterType, canEditAccess))
        {
            logger.InfoUserCanTGetSharedInfo(authContext.CurrentAccount.ID, entry.FileEntryType, entry.Id.ToString()!, filterType.ToString());

            yield break;
        }

        var allDefaultAces = await GetDefaultAcesAsync(entry, filterType, status, text).ToListAsync();
        var defaultAces = allDefaultAces.Skip(offset).Take(count).ToList();

        offset = Math.Max(defaultAces.Count > 0 ? 0 : offset - allDefaultAces.Count, 0);
        count -= defaultAces.Count;

        var records = await fileSecurity.GetPureSharesAsync(entry, filterType, status, text, offset, count).ToListAsync();
        var linkMaterial = await GetPrivateLinkMaterialAsync(entry, records);

        foreach (var record in defaultAces)
        {
            yield return record;
        }

        foreach (var record in records)
        {
            yield return await ToAceAsync(entry, record, canEditAccess, canEditInternal, canEditExpiration, linkMaterial);
        }
    }

    /// <summary>
    /// The subjects of the entry's access list with the access of each, as the current user sees that list: the same
    /// records as <see cref="GetPureSharesAsync{T}(FileEntry{T}, ShareFilterType, EmployeeActivationStatus?, string, int, int)"/>
    /// returns without a search text, and nothing for a caller that may not see the list. For a caller that needs
    /// the list as a set of ids: the full entries cost a user or a group lookup per record.
    /// </summary>
    public async Task<List<(Guid Id, FileShare Access)>> GetPureShareSubjectsAsync<T>(FileEntry<T> entry, ShareFilterType filterType, EmployeeActivationStatus? status)
    {
        if (entry == null)
        {
            throw new ArgumentNullException(FilesCommonResource.ErrorMessage_BadRequest);
        }

        _ = await fileSecurity.SetSecurity(new[] { entry }.ToAsyncEnumerable()).ToListAsync();

        if (!await CanSeeSharesAsync(entry, filterType))
        {
            logger.InfoUserCanTGetSharedInfo(authContext.CurrentAccount.ID, entry.FileEntryType, entry.Id.ToString()!, filterType.ToString());

            return [];
        }

        var subjects = new List<(Guid Id, FileShare Access)>();

        await foreach (var ace in GetDefaultAcesAsync(entry, filterType, status, null))
        {
            subjects.Add((ace.Id, ace.Access));
        }

        await foreach (var record in fileSecurity.GetPureSharesAsync(entry, filterType, status, null, 0, int.MaxValue))
        {
            subjects.Add((record.Subject, record.Share));
        }

        return subjects;
    }

    /// <summary>
    /// Whether the current user may see the access list of the entry (<see cref="GetPureSharesAsync{T}(FileEntry{T}, ShareFilterType, EmployeeActivationStatus?, string, int, int)"/>):
    /// for a room, or an entry of a public room, whoever may read it; otherwise only who may manage its access.
    /// Who has access to the entry, and who has not, is told only to those who may see that list.
    /// The room type of an entry is taken from <see cref="FileEntry.ParentRoomType"/> as the caller left it: an entry
    /// read from the DAO without it - as the account searches and the members of a group read theirs - counts as
    /// outside a public room, so there only who may manage the access is told.
    /// </summary>
    public async Task<bool> CanSeeSharesAsync<T>(FileEntry<T> entry, ShareFilterType filterType)
    {
        return await CanSeeSharesAsync(entry, filterType, await fileSecurity.CanEditAccessAsync(entry));
    }

    private async Task<bool> CanSeeSharesAsync<T>(FileEntry<T> entry, ShareFilterType filterType, bool canEditAccess)
    {
        if (entry is Folder<T> { IsRoom: true } || entry.ParentRoomType is FolderType.PublicRoom)
        {
            return await CheckAccessAsync(entry, filterType);
        }

        if (canEditAccess)
        {
            return true;
        }

        // Nobody manages the access of a file or a folder of a private room, but its links belong to whoever manages
        // the room's links (FileSharingAceHelper.SetAceObjectAsync): they see those links, and only the links.
        if (filterType == ShareFilterType.UserOrGroup || (filterType & ~ShareFilterType.Link) != 0)
        {
            return false;
        }

        return await fileSharingHelper.GetPrivateRoomOfItemAsync(entry) is { } privateRoom
               && await fileSharingHelper.CanSetAccessAsync(privateRoom);
    }

    public async Task<int> GetPureSharesCountAsync<T>(FileEntry<T> entry, ShareFilterType filterType, string text)
    {
        if (entry == null)
        {
            throw new ArgumentNullException(FilesCommonResource.ErrorMessage_BadRequest);
        }

        if (!await CheckAccessAsync(entry, filterType))
        {
            logger.InfoUserCanTGetSharedInfo(authContext.CurrentAccount.ID, entry.FileEntryType, entry.Id.ToString()!, filterType.ToString());

            return 0;
        }

        var defaultAces = await GetDefaultAcesAsync(entry, filterType, null, text).CountAsync();
        var sharesCount = await fileSecurity.GetPureSharesCountAsync(entry, filterType, null, text);

        return defaultAces + sharesCount;
    }

    public async Task<List<AceWrapper>> GetSharedInfoAsync<T>(FileEntry<T> entry)
    {
        if (entry == null)
        {
            throw new ArgumentNullException(FilesCommonResource.ErrorMessage_BadRequest);
        }

        if (!await fileSecurity.CanReadAsync(entry))
        {
            logger.InfoUserCanTGetSharedInfo(authContext.CurrentAccount.ID, entry.FileEntryType, entry.Id.ToString()!, FileSecurity.FilesSecurityActions.Read.ToString());

            return [];
        }

        var result = new List<AceWrapper>();
        var shares = await fileSecurity.GetSharesAsync(entry);
        var canEditAccess = await fileSecurity.CanEditAccessAsync(entry);
        var canEditInternal = await fileSecurity.CanEditInternalAsync(entry);
        var canEditExpiration = await fileSecurity.CanEditExpirationAsync(entry);
        var canReadLinks = await fileSecurity.CanReadLinksAsync(entry);

        var records = shares
            .GroupBy(r => r.Subject)
            .Select(g => g.OrderBy(r => r.Level)
                .ThenBy(r => r.Level)
                .ThenByDescending(r => r.Share, new FileShareRecord<T>.ShareComparer(entry.RootFolderType)).FirstOrDefault())
            .ToList();
        var linkMaterial = canReadLinks ? await GetPrivateLinkMaterialAsync(entry, records) : null;

        foreach (var r in records)
        {
            if (r == null)
            {
                continue;
            }

            if (r.IsLink && !canReadLinks)
            {
                continue;
            }

            var ace = await ToAceAsync(entry, r, canEditAccess, canEditInternal, canEditExpiration, linkMaterial);

            if (ace.SubjectType == SubjectType.Group && ace.Id == Constants.LostGroupInfo.ID)
            {
                await fileSecurity.RemoveSubjectAsync(r.Subject, true);
                continue;
            }


            result.Add(ace);
        }

        if (!result.Exists(w => w.Owner))
        {
            var ownerId = entry.RootFolderType == FolderType.USER ? entry.RootCreateBy : entry.CreateBy;
            var w = new AceWrapper
            {
                Id = ownerId,
                SubjectName = await global.GetUserNameAsync(ownerId),
                SubjectGroup = false,
                Access = FileShare.ReadWrite,
                Owner = true,
                CanEditAccess = false
            };

            result.Add(w);
        }

        if (result.Exists(w => w.Id == authContext.CurrentAccount.ID))
        {
            result.Single(w => w.Id == authContext.CurrentAccount.ID).LockedRights = true;
        }

        if (entry.RootFolderType == FolderType.COMMON)
        {
            if (result.TrueForAll(w => w.Id != Constants.GroupAdmin.ID))
            {
                var w = new AceWrapper
                {
                    Id = Constants.GroupAdmin.ID,
                    SubjectName = FilesCommonResource.Admin,
                    SubjectGroup = true,
                    Access = FileShare.ReadWrite,
                    Owner = false,
                    LockedRights = true
                };

                result.Add(w);
            }

            var index = result.FindIndex(w => w.Id == Constants.GroupEveryone.ID);
            if (index == -1)
            {
                var w = new AceWrapper
                {
                    Id = Constants.GroupEveryone.ID,
                    SubjectName = FilesCommonResource.Everyone,
                    SubjectGroup = true,
                    Access = fileSecurity.DefaultCommonShare,
                    Owner = false,
                    DisableRemove = true
                };

                result.Add(w);
            }
            else
            {
                result[index].DisableRemove = true;
            }
        }

        return result;
    }

    public async Task<List<AceWrapper>> GetSharedInfoAsync<T>(IEnumerable<T> fileIds, IEnumerable<T> folderIds)
    {
        if (!authContext.IsAuthenticated)
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        var result = new List<AceWrapper>();

        // A list known to be empty is not asked for: the query for it finds nothing by definition, and a caller
        // that has entries of one kind only (the editor asks for one file) passes the other list empty.
        List<File<T>> files = [];
        if (fileIds is not ICollection<T> { Count: 0 })
        {
            var fileDao = daoFactory.GetFileDao<T>();
            files = await fileDao.GetFilesAsync(fileIds).ToListAsync();
        }

        List<Folder<T>> folders = [];
        if (folderIds is not ICollection<T> { Count: 0 })
        {
            var folderDao = daoFactory.GetFolderDao<T>();
            folders = await folderDao.GetFoldersAsync(folderIds).ToListAsync();
        }

        var entries = files.Concat(folders.Select(FileEntry<T> (r) => r));

        foreach (var entry in entries)
        {
            // The single-entry overload degrades a denied entry to an empty list because background
            // consumers rely on that; the API batch must report the denial instead of hiding it.
            if (!await fileSecurity.CanReadAsync(entry))
            {
                throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_ReadFile);
            }

            IEnumerable<AceWrapper> acesForObject;
            try
            {
                acesForObject = await GetSharedInfoAsync(entry);
            }
            catch (Exception e)
            {
                logger.ErrorGetSharedInfo(e);

                throw new InvalidOperationException(e.Message, e);
            }

            foreach (var aceForObject in acesForObject)
            {
                var duplicate = result.Find(ace => ace.Id == aceForObject.Id);
                if (duplicate == null)
                {
                    if (result.Count > 0)
                    {
                        aceForObject.Owner = false;
                        aceForObject.Access = FileShare.Varies;
                    }

                    continue;
                }

                if (duplicate.Access != aceForObject.Access)
                {
                    aceForObject.Access = FileShare.Varies;
                }

                if (duplicate.Owner != aceForObject.Owner)
                {
                    aceForObject.Owner = false;
                    aceForObject.Access = FileShare.Varies;
                }

                result.Remove(duplicate);
            }

            var withoutAce = result.Where(ace =>
                acesForObject.FirstOrDefault(aceForObject =>
                    aceForObject.Id == ace.Id) == null);
            foreach (var ace in withoutAce)
            {
                ace.Access = FileShare.Varies;
            }

            var notOwner = result.Where(ace =>
                ace.Owner &&
                acesForObject.FirstOrDefault(aceForObject =>
                    aceForObject.Owner
                    && aceForObject.Id == ace.Id) == null);
            foreach (var ace in notOwner)
            {
                ace.Owner = false;
                ace.Access = FileShare.Varies;
            }

            result.AddRange(acesForObject);
        }


        var ownerAce = result.Find(ace => ace.Owner);
        result.Remove(ownerAce);

        var meAce = result.Find(ace => ace.Id == authContext.CurrentAccount.ID);
        result.Remove(meAce);

        result.Sort((x, y) => string.CompareOrdinal(x.SubjectName, y.SubjectName));

        if (ownerAce != null)
        {
            result = new List<AceWrapper> { ownerAce }.Concat(result).ToList();
        }

        if (meAce != null)
        {
            result = new List<AceWrapper> { meAce }.Concat(result).ToList();
        }

        return [.. result];
    }

    public async Task<List<AceShortDto>> GetSharedInfoShortFileAsync<T>(File<T> file)
    {
        var aces = await GetSharedInfoAsync([file.Id], []);
        var inRoom = file.RootFolderType is FolderType.VirtualRooms or FolderType.AiHub or FolderType.Archive;
        var inAgent = file.RootFolderType == FolderType.AiRoom;

        return
        [
            ..aces
                .Where(aceWrapper => aceWrapper.Access != FileShare.Restrict && aceWrapper.SubjectType != SubjectType.InvitationLink)
                .Select(aceWrapper => new AceShortDto(aceWrapper.SubjectName, FileShareExtensions.GetAccessString(aceWrapper.Access, inRoom, inAgent), aceWrapper.IsLink))
        ];
    }

    public async IAsyncEnumerable<GroupMemberSecurity> GetGroupMembersAsync<T>(FileEntry<T> entry, Guid groupId, string text, int offset, int count)
    {
        // The members of a group given access, each with its own access, are part of the entry's access list, so they
        // are shown only to who may see that list.
        if (entry == null || !await fileSecurity.CanReadAsync(entry) || !await CanSeeSharesAsync(entry, ShareFilterType.User))
        {
            yield break;
        }

        var securityDao = daoFactory.GetSecurityDao<T>();
        var canEditAccess = await fileSecurity.CanEditAccessAsync(entry);
        var userId = authContext.CurrentAccount.ID;

        await foreach (var member in securityDao.GetGroupMembersWithSecurityAsync(entry, groupId, text, offset, count))
        {
            var isOwner = entry.CreateBy == member.UserId;

            yield return new GroupMemberSecurity
            {
                User = await userManager.GetUsersAsync(member.UserId),
                GroupShare = member.GroupShare,
                UserShare = isOwner ? FileShare.RoomManager : member.UserShare,
                CanEditAccess = canEditAccess && !isOwner && userId != member.UserId,
                Owner = isOwner
            };
        }
    }

    public async Task<int> GetGroupMembersCountAsync<T>(FileEntry<T> entry, Guid groupId, string text)
    {
        if (entry == null || !await fileSecurity.CanReadAsync(entry) || !await CanSeeSharesAsync(entry, ShareFilterType.User))
        {
            return 0;
        }

        var securityDao = daoFactory.GetSecurityDao<T>();

        return await securityDao.GetGroupMembersWithSecurityCountAsync(entry, groupId, text);
    }

    /// <summary>
    /// Tells whether the current user may list the shares of <paramref name="entry"/> for the given
    /// filter. Not being able to read the entry at all is an access violation and throws, while a
    /// reader who simply may not see the links gets an empty list.
    /// </summary>
    private async Task<bool> CheckAccessAsync<T>(FileEntry<T> entry, ShareFilterType filterType)
    {
        if (!await fileSecurity.CanReadAsync(entry))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        switch (filterType)
        {
            case ShareFilterType.User or ShareFilterType.Group or ShareFilterType.UserOrGroup:
            case ShareFilterType.PrimaryExternalLink when entry.RootFolderType is FolderType.VirtualRooms:
                return true;
            default:
                return await fileSecurity.CanReadLinksAsync(entry);
        }
    }

    private async IAsyncEnumerable<AceWrapper> GetDefaultAcesAsync<T>(FileEntry<T> entry, ShareFilterType filterType, EmployeeActivationStatus? status, string text)
    {
        if (filterType is not (ShareFilterType.User or ShareFilterType.UserOrGroup))
        {
            yield break;
        }

        var cachedFolderDao = daoFactory.GetCacheFolderDao<T>();
        var parents = await cachedFolderDao.GetFirstParentTypeFromFileEntryAsync(entry);
        AceWrapper owner;

        if (parents is null)
        {
            owner = new AceWrapper
            {
                Id = entry.CreateBy,
                SubjectName = await global.GetUserNameAsync(entry.CreateBy),
                SubjectGroup = false,
                Access = FileShare.ReadWrite,
                Owner = true,
                CanEditAccess = false
            };
        }
        else
        {
            owner = new AceWrapper
            {
                Id = parents.CreateBy,
                SubjectName = await global.GetUserNameAsync(parents.CreateBy),
                SubjectGroup = false,
                Access = FileShare.ReadWrite,
                Owner = true,
                CanEditAccess = false
            };
        }

        if (await ValidateUserActivationAndSearch(owner.Id, filterType, status, text))
        {
            yield return owner;
        }
    }

    private async Task<bool> ValidateUserActivationAndSearch(Guid userId, ShareFilterType filterType, EmployeeActivationStatus? status, string text)
    {
        if (status.HasValue && filterType == ShareFilterType.User)
        {
            var user = await userManager.GetUsersAsync(userId);

            if (user.ActivationStatus != status.Value)
            {
                return false;
            }
        }

        if (!string.IsNullOrEmpty(text))
        {
            text = text.ToLower().Trim();

            var user = await userManager.GetUsersAsync(userId);

            if (!(user.FirstName.Contains(text, StringComparison.CurrentCultureIgnoreCase) ||
                  user.LastName.Contains(text, StringComparison.CurrentCultureIgnoreCase) ||
                  user.Email.Contains(text, StringComparison.CurrentCultureIgnoreCase)))
            {
                return false;
            }
        }

        return true;
    }

    private async Task<AceWrapper> ToAceAsync<T>(FileEntry<T> entry, FileShareRecord<T> record, bool canEditAccess, bool canEditInternal, bool canEditExpiration, PrivateLinkMaterial linkMaterial)
    {
        var w = new AceWrapper
        {
            Id = record.Subject,
            SubjectGroup = false,
            Access = record.Share,
            FileShareOptions = record.Options,
            SubjectType = record.SubjectType,
            CanEditInternal = canEditInternal,
            CanEditExpirationDate = canEditExpiration
        };

        w.CanEditAccess = authContext.CurrentAccount.ID != w.Id && w.SubjectType is SubjectType.User or SubjectType.Group && canEditAccess;

        if (!record.IsLink)
        {
            if (w.SubjectType == SubjectType.Group)
            {
                var group = await userManager.GetGroupInfoAsync(record.Subject);
                w.SubjectGroup = true;

                w.SubjectName = group.ID == Constants.GroupEveryone.ID ? FilesCommonResource.Everyone :
                    group.ID == Constants.GroupAdmin.ID ? FilesCommonResource.Admin : group.Name;
            }
            else
            {
                var user = await userManager.GetUsersAsync(record.Subject);
                w.SubjectName = user.DisplayUserName(false, displayUserSettingsHelper);
            }

            w.Owner = entry.RootFolderType == FolderType.USER
                ? entry.RootCreateBy == record.Subject
                : entry.CreateBy == record.Subject;
            w.LockedRights = record.Subject == authContext.CurrentAccount.ID;

            return w;
        }

        string link;

        if (record.SubjectType == SubjectType.InvitationLink)
        {
            link = invitationService.GetInvitationLink(record.Subject, authContext.CurrentAccount.ID);
        }
        else
        {
            var linkData = await externalShare.GetLinkDataAsync(entry, record.Subject);
            link = linkData.Url;
            w.RequestToken = linkData.Token;
        }

        w.SubjectName = record.Options.Title;
        w.Link = await urlShortener.GetShortenLinkAsync(link);
        w.SubjectGroup = true;
        w.CanEditAccess = false;
        w.FileShareOptions.Password = await externalShare.GetPasswordAsync(w.FileShareOptions.Password);
        w.SubjectType = record.SubjectType;
        var room = await daoFactory.GetCacheFolderDao<T>().GetParentFoldersAsync(entry is Folder<T> folder ? folder.Id : entry.ParentId).FirstOrDefaultAsync(f => f.IsRoom);
        if (room is { FolderType: FolderType.VirtualDataRoom })
        {
            w.CanEditDenyDownload = !room.SettingsDenyDownload;
        }

        if (room is { FolderType: FolderType.PublicRoom } && record.SubjectType == SubjectType.PrimaryExternalLink)
        {
            w.CanEditExpirationDate = false;
            w.CanRevoke = true;
        }

        if (room is { FolderType: FolderType.FillingFormsRoom })
        {
            w.CanRevoke = true;
        }

        // Only those who manage the room's links read them (FileSecurity), so the reader gets the wrap made for them.
        // The material of every link of the list was read in one batch before it (GetPrivateLinkMaterialAsync).
        if (linkMaterial != null && linkMaterial.LinkIds.Contains(record.Subject))
        {
            var wraps = linkMaterial.Wraps.GetValueOrDefault(record.Subject) ?? [];
            var currentId = authContext.CurrentAccount.ID;
            w.OwnLinkSecretWrap = wraps.Find(r => r.UserId == currentId)?.ToSecretWrap();
            w.ManagersWithoutLinkSecretWrap = [.. linkMaterial.Managers.Where(id => !wraps.Exists(r => r.UserId == id)).Order()];
            w.LinkPublicKey = linkMaterial.PublicKeys.GetValueOrDefault(record.Subject);
        }

        return w;
    }

    /// <summary>
    /// The key material of the links of a private item among the records, read in one batch for the whole list: their
    /// public keys, the wraps of their secrets, and who manages the room's links. Null when no record is such a link, and
    /// for a caller who may not read the links of the item, whichever list asked for it.
    /// </summary>
    private async Task<PrivateLinkMaterial> GetPrivateLinkMaterialAsync<T>(FileEntry<T> entry, IEnumerable<FileShareRecord<T>> records)
    {
        var linkIds = records
            .Where(r => r is { Options.PasswordRequired: not null, SubjectType: SubjectType.ExternalLink or SubjectType.PrimaryExternalLink })
            .Select(r => r.Subject)
            .ToHashSet();

        if (linkIds.Count == 0 || !await fileSecurity.CanReadLinksAsync(entry))
        {
            return null;
        }

        var room = await daoFactory.GetCacheFolderDao<T>().GetParentFoldersAsync(entry is Folder<T> folder ? folder.Id : entry.ParentId).FirstOrDefaultAsync(f => f.IsRoom);
        if (room is not { SettingsPrivate: true })
        {
            return null;
        }

        return new PrivateLinkMaterial(
            linkIds,
            await shareLinkKeyDao.GetPublicKeysAsync(linkIds),
            await shareLinkKeyDao.GetSecretWrapsOfLinksAsync(linkIds),
            [.. await fileSharingHelper.GetLinkManagersAsync(room)]);
    }

    private sealed record PrivateLinkMaterial(
        HashSet<Guid> LinkIds,
        Dictionary<Guid, string> PublicKeys,
        Dictionary<Guid, List<DbFilesShareLinkSecretWrap>> Wraps,
        List<Guid> Managers);
}

public record AceProcessingResult<T>(bool Changed, string Warning, List<ProcessedItem<T>> ProcessedItems);

public record ProcessedItem<T>(EventType EventType, FileShareRecord<T> PastRecord, AceWrapper Ace, FileEntry<T> Entry);

public enum EventType
{
    Update,
    Create,
    Remove
}
