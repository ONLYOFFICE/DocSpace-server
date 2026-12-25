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

namespace ASC.Files.Tests.Tests._03_Rooms.NewRoom;

/// <summary>
/// What a change of the members of a room pushes to open clients: whoever gets or loses the room, or its new-room mark
/// while the room stays in their list, is told under the id of their own account, also when a group brought them in.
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
    public async Task InvitedPersonallyAndThroughAGroup_InOneRequest_ReceivesCreateFolderOnce()
    {
        var room = await CreateCustomRoom("Autotest New Room Socket Twice");
        var member = await InviteMember(EmployeeType.User);
        var groupId = await CreateGroupOf(member);
        await using var socket = await ConnectAndWatch(member, room.ParentId);

        await _roomsApi.SetRoomSecurityAsync(
            room.Id,
            new RoomInvitationRequest
            {
                Invitations = [new RoomInvitation { Id = groupId, Access = FileShare.Read }, new RoomInvitation { Id = member.Id, Access = FileShare.Read }],
                Notify = false
            },
            TestContext.Current.CancellationToken);

        await WaitForModified(socket, "create", "folder", room.Id);
        await Task.Delay(_noDeliveryWindow, TestContext.Current.CancellationToken);
        socket.CountOf(ModifyFolder, Modified("create", "folder", room.Id)).Should().Be(1, "the room is new to the member once per request");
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
    public async Task RemovedGroup_ItsMemberReceivesDeleteFolder()
    {
        var room = await CreateCustomRoom("Autotest New Room Socket Group Lost");
        var member = await InviteMember(EmployeeType.User);
        var groupId = await CreateGroupOf(member);
        await SetGroupAccess(room.Id, groupId, FileShare.Read);
        await using var socket = await ConnectAndWatch(member, room.ParentId);

        await SetGroupAccess(room.Id, groupId, FileShare.None);

        await WaitForModified(socket, "delete", "folder", room.Id);
    }

    [Fact]
    public async Task RemovedGroup_ItsMemberInvitedPersonally_ReceivesUpdateFolderInstead()
    {
        var room = await CreateCustomRoom("Autotest New Room Socket Still Held");
        var member = await InviteMember(EmployeeType.User);
        var groupId = await CreateGroupOf(member);
        await InviteToRoom(room.Id, member, FileShare.Read);
        await SetGroupAccess(room.Id, groupId, FileShare.Read);
        await using var socket = await ConnectAndWatch(member, room.ParentId);

        await SetGroupAccess(room.Id, groupId, FileShare.None);

        await AssertStaysListedAsync(socket, room.Id);
    }

    [Fact]
    public async Task SwappedPersonalAccessForAGroup_InOneRequest_ReceivesUpdateFolderInsteadOfDelete()
    {
        var room = await CreateCustomRoom("Autotest New Room Socket Swapped");
        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);
        var groupId = await CreateGroupOf(member);
        await using var socket = await ConnectAndWatch(member, room.ParentId);

        await _roomsApi.SetRoomSecurityAsync(
            room.Id,
            new RoomInvitationRequest
            {
                Invitations = [new RoomInvitation { Id = member.Id, Access = FileShare.None }, new RoomInvitation { Id = groupId, Access = FileShare.Read }],
                Notify = false
            },
            TestContext.Current.CancellationToken);

        await AssertStaysListedAsync(socket, room.Id);
    }

    [Fact]
    public async Task ChangedRoleOfAGroup_ReachesItsMemberWithoutAPersonalRole()
    {
        var room = await CreateCustomRoom("Autotest New Room Socket Group Role");
        var member = await InviteMember(EmployeeType.User);
        var personal = await InviteMember(EmployeeType.User);
        var groupId = await CreateGroupOf(member, personal);
        await InviteToRoom(room.Id, personal, FileShare.Read);
        await SetGroupAccess(room.Id, groupId, FileShare.Read);
        await using var socket = await ConnectAndWatch(member, room.Id);
        await using var personalSocket = await ConnectAndWatch(personal, room.Id);

        await SetGroupAccess(room.Id, groupId, FileShare.Editing);

        (await RoleToldAsync(socket, member)).Should().Be((int)FileShare.Editing);
        (await personalSocket.ArrivesWithinAsync(ChangeAccessRights, _ => true, _noDeliveryWindow, TestContext.Current.CancellationToken))
            .Should().BeFalse("the personal role of the other member stands above the role of the group");
    }

    [Fact]
    public async Task ChangedRoleOfAGroup_BelowTheRoleOfAnotherGroup_TellsTheRoleThatApplies()
    {
        var room = await CreateCustomRoom("Autotest New Room Socket Two Groups");
        var member = await InviteMember(EmployeeType.User);
        var higher = await CreateGroupOf(member);
        var lower = await CreateGroupOf(member);
        await SetGroupAccess(room.Id, higher, FileShare.ContentCreator);
        await SetGroupAccess(room.Id, lower, FileShare.Read);
        await using var socket = await ConnectAndWatch(member, room.Id);

        await SetGroupAccess(room.Id, lower, FileShare.Comment);

        (await RoleToldAsync(socket, member)).Should().Be((int)FileShare.ContentCreator, "the higher role of the two groups applies");
    }

    [Fact]
    public async Task ChangedRolesOfTwoGroups_InOneRequest_TellTheirMemberOnce()
    {
        var room = await CreateCustomRoom("Autotest New Room Socket Both Groups");
        var member = await InviteMember(EmployeeType.User);
        var first = await CreateGroupOf(member);
        var second = await CreateGroupOf(member);
        await SetGroupAccess(room.Id, first, FileShare.Read);
        await SetGroupAccess(room.Id, second, FileShare.Read);
        await using var socket = await ConnectAndWatch(member, room.Id);

        await _roomsApi.SetRoomSecurityAsync(
            room.Id,
            new RoomInvitationRequest
            {
                Invitations = [new RoomInvitation { Id = first, Access = FileShare.Comment }, new RoomInvitation { Id = second, Access = FileShare.Editing }],
                Notify = false
            },
            TestContext.Current.CancellationToken);

        (await RoleToldAsync(socket, member)).Should().Be((int)FileShare.Editing, "the role is told after the last change of the request");
        await Task.Delay(_noDeliveryWindow, TestContext.Current.CancellationToken);
        socket.CountOf(ChangeAccessRights, _ => true).Should().Be(1, "the role of the member is told once per request");
    }

    [Fact]
    public async Task InvitedGroup_WithAHigherRole_TellsItToAMemberWhoHeldTheRoom()
    {
        var room = await CreateCustomRoom("Autotest New Room Socket Higher Group");
        var member = await InviteMember(EmployeeType.User);
        var first = await CreateGroupOf(member);
        var second = await CreateGroupOf(member);
        await SetGroupAccess(room.Id, first, FileShare.Read);
        await using var socket = await ConnectAndWatch(member, room.Id);

        await SetGroupAccess(room.Id, second, FileShare.ContentCreator);

        (await RoleToldAsync(socket, member)).Should().Be((int)FileShare.ContentCreator);
    }

    /// <summary>An entry with both the id of a group and an email does not cost the other entries their events.</summary>
    [Fact]
    public async Task InvitedGroup_NextToAnEntryWithAGroupIdAndAnEmail_StillTellsItsRole()
    {
        var room = await CreateCustomRoom("Autotest New Room Socket Id And Email");
        var member = await InviteMember(EmployeeType.User);
        var named = await InviteMember(EmployeeType.User);
        var first = await CreateGroupOf(member);
        var second = await CreateGroupOf(member);
        var other = await CreateGroupOf(named);
        await SetGroupAccess(room.Id, first, FileShare.Read);
        await InviteToRoom(room.Id, named, FileShare.Read);
        await using var socket = await ConnectAndWatch(member, room.Id);

        await _roomsApi.SetRoomSecurityAsync(
            room.Id,
            new RoomInvitationRequest
            {
                Invitations =
                [
                    new RoomInvitation { Id = second, Access = FileShare.ContentCreator },
                    new RoomInvitation { Id = other, Email = named.Email, Access = FileShare.Editing }
                ],
                Notify = false
            },
            TestContext.Current.CancellationToken);

        (await RoleToldAsync(socket, member)).Should().Be((int)FileShare.ContentCreator);
    }

    [Fact]
    public async Task InvitedGroup_WithALowerRole_TellsNothingToAMemberWhoHeldTheRoom()
    {
        var room = await CreateCustomRoom("Autotest New Room Socket Lower Group");
        var member = await InviteMember(EmployeeType.User);
        var first = await CreateGroupOf(member);
        var second = await CreateGroupOf(member);
        await SetGroupAccess(room.Id, first, FileShare.ContentCreator);
        await using var socket = await ConnectAndWatch(member, room.Id);

        await SetGroupAccess(room.Id, second, FileShare.Read);
        await SetGroupAccess(room.Id, first, FileShare.Editing);

        (await RoleToldAsync(socket, member)).Should().Be((int)FileShare.Editing, "only the later change of the first group changed the role");
        socket.CountOf(ChangeAccessRights, _ => true).Should().Be(1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InvitedWithTheSameRole_TellsNothingToAMemberWhoHeldTheRoom(bool throughAGroup)
    {
        var room = await CreateCustomRoom("Autotest New Room Socket Same Role");
        var member = await InviteMember(EmployeeType.User);
        // Records of one role are read by the name of the subject, so the second group would take the place of the first
        var first = await CreateNamedGroupOf("Z", member);
        var second = throughAGroup ? await CreateNamedGroupOf("A", member) : member.Id;
        await SetGroupAccess(room.Id, first, FileShare.Read);
        await using var socket = await ConnectAndWatch(member, room.Id);

        await SetGroupAccess(room.Id, second, FileShare.Read);
        await SetGroupAccess(room.Id, second, FileShare.Editing);

        (await RoleToldAsync(socket, member)).Should().Be((int)FileShare.Editing, "only the later change changed the role");
        socket.CountOf(ChangeAccessRights, _ => true).Should().Be(1);
    }

    [Fact]
    public async Task InvitedPersonally_AMemberWhoHeldTheRoomThroughAGroup_IsToldTheirOwnRole()
    {
        var room = await CreateCustomRoom("Autotest New Room Socket Own Role");
        var member = await InviteMember(EmployeeType.User);
        var groupId = await CreateGroupOf(member);
        await SetGroupAccess(room.Id, groupId, FileShare.ContentCreator);
        await using var socket = await ConnectAndWatch(member, room.Id);

        await InviteToRoom(room.Id, member, FileShare.Read);

        (await RoleToldAsync(socket, member)).Should().Be((int)FileShare.Read, "a personal role stands above the role of a group");
    }

    [Fact]
    public async Task InvitedTwice_InOneRequest_BackToTheRoleOfTheirGroup_IsToldNothing()
    {
        var room = await CreateCustomRoom("Autotest New Room Socket Role Back");
        var member = await InviteMember(EmployeeType.User);
        var groupId = await CreateGroupOf(member);
        await SetGroupAccess(room.Id, groupId, FileShare.Read);
        await using var socket = await ConnectAndWatch(member, room.Id);

        await _roomsApi.SetRoomSecurityAsync(
            room.Id,
            new RoomInvitationRequest
            {
                Invitations = [new RoomInvitation { Id = member.Id, Access = FileShare.Editing }, new RoomInvitation { Id = member.Id, Access = FileShare.Read }],
                Notify = false
            },
            TestContext.Current.CancellationToken);
        await InviteToRoom(room.Id, member, FileShare.ContentCreator);

        (await RoleToldAsync(socket, member)).Should().Be((int)FileShare.ContentCreator, "the first request ended with the role the member had");
        socket.CountOf(ChangeAccessRights, _ => true).Should().Be(1);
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

    /// <summary>The client is told to read the room again, and is not told to take it off the list.</summary>
    private static async Task AssertStaysListedAsync(PortalSocket socket, int roomId)
    {
        await WaitForModified(socket, "update", "folder", roomId);
        (await socket.ArrivesWithinAsync(ModifyFolder, Modified("delete", "folder", roomId), _noDeliveryWindow, TestContext.Current.CancellationToken))
            .Should().BeFalse("the member still holds the room");
    }

    private Task<Guid> CreateGroupOf(params User[] members)
    {
        return CreateNamedGroupOf("Autotest New Room Socket", members);
    }

    private async Task<Guid> CreateNamedGroupOf(string name, params User[] members)
    {
        return (await _groupApi.AddGroupAsync(
            new GroupRequestDto([.. members.Select(m => m.Id)], Owner.Id, $"{name} {Guid.NewGuid():N}"),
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
