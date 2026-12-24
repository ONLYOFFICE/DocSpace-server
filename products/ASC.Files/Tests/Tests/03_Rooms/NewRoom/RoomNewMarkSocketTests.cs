// Copyright (C) Ascensio System SIA, 2009-2026
//
// This program is a free software product. You can redistribute it and/or
// modify it under the terms of the GNU Affero General Public License (AGPL)
// version 3 as published by the Free Software Foundation, together with the
// additional terms provided in the LICENSE file.
//
// This program is distributed WITHOUT ANY WARRANTY; without even the implied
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

using ASC.Files.Tests.Tests._05_Features.Socket;

namespace ASC.Files.Tests.Tests._03_Rooms.NewRoom;

/// <summary>
/// What a change of the new-room mark pushes to open clients: whoever watches the room list and gets or loses the mark
/// while the room stays in that list is told about the room, on the events of <c>s:modify-folder</c>.
/// </summary>
[Trait("Category", "Socket")]
[Trait("Bug", "76802")]
public class RoomNewMarkSocketTests(AspireAppFixture fixture) : SocketTestBase(fixture)
{
    [Fact]
    public async Task InvitedAdmin_WhoAlreadyListsTheRoom_ReceivesCreateFolder()
    {
        var room = await CreateCustomRoom("Autotest New Room Socket Admin");
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await using var socket = await ConnectAndWatch(admin, room.ParentId);

        await InviteToRoom(room.Id, admin, FileShare.Read);

        await WaitForModified(socket, "create", "folder", room.Id);
    }

    [Fact]
    public async Task InvitedGroup_ItsMemberReceivesCreateFolder()
    {
        var room = await CreateCustomRoom("Autotest New Room Socket Group");
        var member = await InviteMember(EmployeeType.User);
        var groupId = await CreateGroupOf(member);
        await using var socket = await ConnectAndWatch(member, room.ParentId);

        await SetGroupAccess(room.Id, groupId, FileShare.Read);

        await WaitForModified(socket, "create", "folder", room.Id);
    }

    [Fact]
    public async Task RemovedAdmin_WhoStillListsTheRoom_ReceivesUpdateFolder()
    {
        var room = await CreateCustomRoom("Autotest New Room Socket Removed");
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await InviteToRoom(room.Id, admin, FileShare.Read);
        await using var socket = await ConnectAndWatch(admin, room.ParentId);

        await InviteToRoom(room.Id, admin, FileShare.None);

        await WaitForModified(socket, "update", "folder", room.Id);
    }

    [Fact]
    public async Task RemovedGroup_ItsAdminWhoStillListsTheRoom_ReceivesUpdateFolder()
    {
        var room = await CreateCustomRoom("Autotest New Room Socket Group Removed");
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        var groupId = await CreateGroupOf(admin);
        await SetGroupAccess(room.Id, groupId, FileShare.Read);
        await using var socket = await ConnectAndWatch(admin, room.ParentId);

        await SetGroupAccess(room.Id, groupId, FileShare.None);

        await WaitForModified(socket, "update", "folder", room.Id);
    }

    [Fact]
    public async Task OpeningTheRoom_ReachesTheMemberAlone()
    {
        var room = await CreateCustomRoom("Autotest New Room Socket Opened");
        var member = await InviteMember(EmployeeType.User);
        var other = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);
        await InviteToRoom(room.Id, other, FileShare.Read);
        await using var socket = await ConnectAndWatch(member, room.ParentId);
        await using var otherSocket = await ConnectAndWatch(other, room.ParentId);

        await _filesClient.Authenticate(member);
        await _roomsApi.GetRoomInfoAsync(room.Id, TestContext.Current.CancellationToken);

        await WaitForModified(socket, "update", "folder", room.Id);
        (await otherSocket.ArrivesWithinAsync(ModifyFolder, Modified("update", "folder", room.Id), _noDeliveryWindow, TestContext.Current.CancellationToken))
            .Should().BeFalse("the mark of the other member did not change");
    }

    private async Task<Guid> CreateGroupOf(User member)
    {
        return (await _groupApi.AddGroupAsync(
            new GroupRequestDto([member.Id], Owner.Id, $"Autotest New Room Socket {Guid.NewGuid():N}"),
            TestContext.Current.CancellationToken)).Response.Id;
    }

    private async Task SetGroupAccess(int roomId, Guid groupId, FileShare access)
    {
        await _roomsApi.SetRoomSecurityAsync(
            roomId,
            new RoomInvitationRequest { Invitations = [new RoomInvitation { Id = groupId, Access = access }], Notify = false },
            TestContext.Current.CancellationToken);
    }
}
