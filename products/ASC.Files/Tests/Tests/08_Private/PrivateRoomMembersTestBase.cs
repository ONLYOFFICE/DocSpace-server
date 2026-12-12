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


namespace ASC.Files.Tests.Tests._08_Privacy;

/// <summary>
/// Shared setup for the suites that change who is in a private room: statuses instead of exceptions for the
/// membership calls, the member list with the roles, and a room staged with people, one encrypted file and a
/// wrapped key for each of them.
/// </summary>
public abstract class PrivateRoomMembersTestBase(AspireAppFixture fixture) : PrivateRoomContentTestBase(fixture)
{
    protected sealed record Staged(int RoomId, int FolderId, int FileId);

    /// <summary>Every account in the room's access list with its role, read as whoever the client is.</summary>
    protected async Task<Dictionary<Guid, FileShare>> Accesses(int roomId)
    {
        var shares = (await _roomsApi.GetRoomSecurityInfoAsync(roomId, cancellationToken: TestContext.Current.CancellationToken)).Response;

        return shares.Where(s => s.SharedToUser != null).ToDictionary(s => s.SharedToUser!.Id, s => s.Access ?? FileShare.None);
    }

    /// <summary>The member ids as the list carries them, so that a duplicate stays visible.</summary>
    protected async Task<List<Guid>> MemberIds(int roomId)
    {
        var shares = (await _roomsApi.GetRoomSecurityInfoAsync(roomId, cancellationToken: TestContext.Current.CancellationToken)).Response;

        return [.. shares.Where(s => s.SharedToUser != null).Select(s => s.SharedToUser!.Id)];
    }

    /// <summary>Sets the role of one account in the room as whoever the client is; returns the status of the answer.</summary>
    protected Task<int> InviteStatus(int roomId, Guid userId, FileShare access) =>
        StatusOf(() => _roomsApi.SetRoomSecurityWithHttpInfoAsync(roomId, Invitations((userId, access)), TestContext.Current.CancellationToken));

    protected static RoomInvitationRequest Invitations(params (Guid Id, FileShare Access)[] entries) => new()
    {
        Invitations = [.. entries.Select(e => new RoomInvitation { Id = e.Id, Access = e.Access })],
        Notify = false
    };

    /// <summary><c>DELETE files/share</c> on the room: a member leaves, whoever may change the access clears it.</summary>
    protected Task<int> LeaveStatus(int roomId) =>
        StatusOf(() => _sharingApi.RemoveSecurityInfoWithHttpInfoAsync(new BaseBatchRequestDto(folderIds: [new(roomId)]), TestContext.Current.CancellationToken));

    protected Task<int> RoomInfoStatus(int roomId) =>
        StatusOf(() => _roomsApi.GetRoomInfoWithHttpInfoAsync(roomId, TestContext.Current.CancellationToken));

    protected Task<int> KeySetStatus(int roomId) =>
        StatusOf(() => _privacyRoomApi.GetUserKeysForRoomWithHttpInfoAsync(roomId, TestContext.Current.CancellationToken));

    protected Task<int> FileInfoStatus(int fileId) =>
        StatusOf(() => _filesApi.GetFileInfoWithHttpInfoAsync(fileId, cancellationToken: TestContext.Current.CancellationToken));

    protected Task<int> FolderContentStatus(int folderId) =>
        StatusOf(() => _foldersApi.GetFolderByFolderIdWithHttpInfoAsync(folderId, cancellationToken: TestContext.Current.CancellationToken));

    /// <summary>What the caller reaches of a room: the room, its content, a nested folder and a file in it.</summary>
    protected async Task<int[]> Reach(Staged scene)
    {
        return
        [
            await RoomInfoStatus(scene.RoomId),
            await FolderContentStatus(scene.RoomId),
            await FolderContentStatus(scene.FolderId),
            await FileInfoStatus(scene.FileId)
        ];
    }

    /// <summary>The caller's own wrapped keys of a file, as one comparable text.</summary>
    protected async Task<string> OwnFileKeys(int fileId) => string.Join("|", await FileKeyValues(fileId));

    /// <summary>
    /// A private room of the portal owner with a subfolder, one encrypted file in it and a key issued for each of
    /// <paramref name="people"/>, who are invited with the given role. The client is the portal owner afterwards.
    /// </summary>
    protected async Task<Staged> StagePrivate(params (User User, FileShare Access)[] people)
    {
        var roomId = await OwnerRoom();
        var folder = await CreateSubfolder(roomId, "Nested");

        foreach (var (user, access) in people)
        {
            await InviteToRoom(roomId, user, access);
        }

        var file = await UploadBytes(folder.Id, MarkedBytes("MEMBERS"));

        foreach (var (user, _) in people)
        {
            await IssueFileKey(file.Id, user.Id, "fk-" + user.Id.ToString("N")[..6]);
        }

        return new Staged(roomId, folder.Id, file.Id);
    }

    /// <summary>An ordinary Custom room with the same people, for the control of a rule that must not depend on privacy.</summary>
    protected async Task<Staged> StageOrdinary(params (User User, FileShare Access)[] people)
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest ordinary " + Guid.NewGuid().ToString("N")[..6]);
        var folder = await CreateSubfolder(room.Id, "Nested");

        foreach (var (user, access) in people)
        {
            await InviteToRoom(room.Id, user, access);
        }

        var file = (await CreateFile("Plain.docx", folder.Id)).Id;

        return new Staged(room.Id, folder.Id, file);
    }
}
