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
/// The new-room mark of an account that no longer holds the room as a member, or owns it now. The room list hides the mark
/// of such an account, so a test that a mark is gone reads it once the account holds the room again.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Bug", "76802")]
public class RoomNewMarkLossTests(
    AspireAppFixture fixture)
    : RoomNewMarkTestBase(fixture)
{
    [Fact]
    public async Task RemovingTheMember_EndsTheMark()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Removed");
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await InviteToRoom(room.Id, admin, FileShare.Read);
        await AssertMarkedAsync(admin, room.Id);

        // Act
        await _filesClient.Authenticate(Owner);
        await InviteToRoom(room.Id, admin, FileShare.None);

        // Assert
        await _filesClient.Authenticate(admin);
        (await NewRoomInListAsync(room.Id)).Should().BeFalse("the admin lists the room without holding it");
        (await MarkIsStoredAsync(admin, room.Id)).Should().BeFalse("the mark is gone, not only hidden");
    }

    [Fact]
    public async Task RemovingTheMember_InARequestThatFailsLater_EndsTheMark()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Partial");
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        var user = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, admin, FileShare.Read);
        await AssertMarkedAsync(admin, room.Id);
        await _filesClient.Authenticate(Owner);
        var groupId = await CreateGroupOf(user);
        await InviteGroupToRoom(room.Id, groupId, FileShare.Read);

        // Act: a User cannot manage a room, so the second entry refuses the request after the first one is done
        var exception = await Assert.ThrowsAsync<ApiException>(async () => await _roomsApi.SetRoomSecurityAsync(
            room.Id,
            new RoomInvitationRequest
            {
                Invitations =
                [
                    new RoomInvitation { Id = admin.Id, Access = FileShare.None },
                    new RoomInvitation { Id = user.Id, Access = FileShare.RoomManager }
                ],
                Notify = false
            },
            TestContext.Current.CancellationToken));

        // Assert: back through the group, which marks nobody, the admin would find a mark left behind
        exception.ErrorCode.Should().Be(403);
        (await MemberOfRoomAsync(room.Id, admin.Id)).Should().BeNull("the first entry of the request took effect");
        await _groupApi.AddMembersToAsync(groupId, new MembersRequest([admin.Id]), TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(admin);
        (await NewRoomInListAsync(room.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task RemovingTheMember_WhoStillHoldsTheRoomThroughAGroup_KeepsTheMark()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Still Held");
        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);
        var groupId = await CreateGroupOf(member);
        await InviteGroupToRoom(room.Id, groupId, FileShare.Read);

        // Act
        await InviteToRoom(room.Id, member, FileShare.None);

        // Assert
        await _filesClient.Authenticate(member);
        (await NewRoomInListAsync(room.Id)).Should().BeTrue();
    }

    [Fact]
    public async Task RemovedMember_InvitedAgain_FindsTheRoomMarkedAgain()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Again");
        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);
        await _filesClient.Authenticate(member);
        await _roomsApi.GetRoomInfoAsync(room.Id, TestContext.Current.CancellationToken);
        (await NewRoomInListAsync(room.Id)).Should().BeFalse("the member opened the room");

        // Act
        await _filesClient.Authenticate(Owner);
        await InviteToRoom(room.Id, member, FileShare.None);
        await InviteToRoom(room.Id, member, FileShare.Read);

        // Assert
        await _filesClient.Authenticate(member);
        (await NewRoomInListAsync(room.Id)).Should().BeTrue();
    }

    [Fact]
    public async Task LeavingTheRoom_EndsTheMark()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Left");
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await InviteToRoom(room.Id, admin, FileShare.Read);
        await AssertMarkedAsync(admin, room.Id);

        // Act
        await InviteToRoom(room.Id, admin, FileShare.None);

        // Assert
        (await MemberOfRoomAsync(room.Id, admin.Id)).Should().BeNull();
        (await MarkIsStoredAsync(admin, room.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task RemoveSecurityInfo_ByTheOwner_EndsTheMarkOfEveryMember()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Security Info");
        var user = await InviteMember(EmployeeType.User);
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await InviteToRoom(room.Id, user, FileShare.Read);
        await InviteToRoom(room.Id, admin, FileShare.Read);
        await AssertMarkedAsync(user, room.Id);
        await AssertMarkedAsync(admin, room.Id);

        // Act
        await _filesClient.Authenticate(Owner);
        await _sharingApi.RemoveSecurityInfoAsync(new BaseBatchRequestDto { FolderIds = [new(room.Id)] }, TestContext.Current.CancellationToken);

        // Assert
        (await MarkIsStoredAsync(user, room.Id)).Should().BeFalse("the user");
        (await MarkIsStoredAsync(admin, room.Id)).Should().BeFalse("the admin");
    }

    [Fact]
    public async Task RemoveSecurityInfo_ByAMember_EndsTheirMark()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Security Info Left");
        var user = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, user, FileShare.Read);
        await AssertMarkedAsync(user, room.Id);

        // Act
        await _sharingApi.RemoveSecurityInfoAsync(new BaseBatchRequestDto { FolderIds = [new(room.Id)] }, TestContext.Current.CancellationToken);

        // Assert
        (await NewRoomInListAsync(room.Id)).Should().BeNull("the user left the room");
        (await MarkIsStoredAsync(user, room.Id)).Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SwappingThePersonalAccessForAGroup_InOneRequest_KeepsTheMark(bool removalFirst)
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Swapped");
        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);
        var groupId = await CreateGroupOf(member);
        var removal = new RoomInvitation { Id = member.Id, Access = FileShare.None };
        var invitation = new RoomInvitation { Id = groupId, Access = FileShare.Read };

        // Act
        await _roomsApi.SetRoomSecurityAsync(
            room.Id,
            new RoomInvitationRequest { Invitations = removalFirst ? [removal, invitation] : [invitation, removal], Notify = false },
            TestContext.Current.CancellationToken);

        // Assert
        (await MemberOfRoomAsync(room.Id, member.Id)).Should().BeNull("the personal access is gone");
        await _filesClient.Authenticate(member);
        (await NewRoomInListAsync(room.Id)).Should().BeTrue();
    }

    [Fact]
    public async Task RemovingTheGroup_EndsTheMarkOfItsMembers()
    {
        // Arrange
        var (room, groupId, admin) = await CreateRoomOfAGroupWithAnAdmin("Autotest New Room Group Removed");

        // Act
        await _filesClient.Authenticate(Owner);
        await InviteGroupToRoom(room.Id, groupId, FileShare.None);

        // Assert
        (await MarkIsStoredAsync(admin, room.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task DeletingThePortalGroup_HidesTheMarkOfItsMembers()
    {
        // Arrange
        var (room, groupId, admin) = await CreateRoomOfAGroupWithAnAdmin("Autotest New Room Group Deleted");

        // Act
        await _groupApi.DeleteGroupAsync(groupId, TestContext.Current.CancellationToken);

        // Assert
        await _filesClient.Authenticate(admin);
        (await NewRoomInListAsync(room.Id)).Should().BeFalse("the list");
        (await NewRoomInFolderInfoAsync(room.Id)).Should().BeFalse("the room read on its own");
    }

    [Fact]
    public async Task LeavingThePortalGroup_HidesTheMark_UntilTheMemberIsBack()
    {
        // Arrange
        var (room, groupId, admin) = await CreateRoomOfAGroupWithAnAdmin("Autotest New Room Group Left");

        // Act
        await _groupApi.RemoveMembersFromAsync(groupId, new MembersRequest([admin.Id]), TestContext.Current.CancellationToken);

        // Assert
        await _filesClient.Authenticate(admin);
        (await NewRoomInListAsync(room.Id)).Should().BeFalse("the list");
        (await NewRoomInFolderInfoAsync(room.Id)).Should().BeFalse("the room read on its own");

        // Act: back in the group, the admin holds a room they were invited to and have not opened
        await _groupApi.AddMembersToAsync(groupId, new MembersRequest([admin.Id]), TestContext.Current.CancellationToken);

        // Assert
        (await NewRoomInListAsync(room.Id)).Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NewOwner_WhoHeldTheRoomThroughAGroup_DoesNotFindTheirRoomMarked(bool alsoInvitedPersonally)
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room New Owner");
        var newOwner = await InviteMember(EmployeeType.RoomAdmin);
        var groupId = await CreateGroupOf(newOwner);
        await InviteGroupToRoom(room.Id, groupId, FileShare.Read);

        if (alsoInvitedPersonally)
        {
            await InviteToRoom(room.Id, newOwner, FileShare.Read);
        }

        await AssertMarkedAsync(newOwner, room.Id);

        // Act
        await _filesClient.Authenticate(Owner);
        await _sharingApi.ChangeFileOwnerAsync(
            new ChangeOwnerRequestDto(folderIds: [new BatchRequestDtoAllOfFileIds(room.Id)], userId: newOwner.Id),
            TestContext.Current.CancellationToken);

        // Assert
        await _filesClient.Authenticate(newOwner);
        (await NewRoomInListAsync(room.Id)).Should().BeFalse("the list");
        (await NewRoomInFolderInfoAsync(room.Id)).Should().BeFalse("the room read on its own");

        // A former owner stays in the room as a member, so a mark left behind would show once the room is handed on
        await _filesClient.Authenticate(Owner);
        await _sharingApi.ChangeFileOwnerAsync(
            new ChangeOwnerRequestDto(folderIds: [new BatchRequestDtoAllOfFileIds(room.Id)], userId: Owner.Id),
            TestContext.Current.CancellationToken);
        (await MemberOfRoomAsync(room.Id, newOwner.Id)).Should().NotBeNull("the former owner is a member");
        await _filesClient.Authenticate(newOwner);
        (await NewRoomInListAsync(room.Id)).Should().BeFalse("the mark is gone, not only hidden");
    }

    private async Task<(FolderDto Room, Guid GroupId, User Admin)> CreateRoomOfAGroupWithAnAdmin(string title)
    {
        var room = await CreateCustomRoom(title);
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        var groupId = await CreateGroupOf(admin);
        await InviteGroupToRoom(room.Id, groupId, FileShare.Read);
        await AssertMarkedAsync(admin, room.Id);

        return (room, groupId, admin);
    }

    /// <summary>Authenticates the account and checks that it finds the room marked before the act.</summary>
    private async Task AssertMarkedAsync(User account, int roomId)
    {
        await _filesClient.Authenticate(account);
        (await NewRoomInListAsync(roomId)).Should().BeTrue("the account was invited and has not opened the room");
    }
}
