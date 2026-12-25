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
/// The new-room mark, as an invitation (<c>setRoomSecurity</c>) sets it: a member added to a room finds it marked in
/// the room list until they open it. Requested in bug 76802, where a room one was added to could only be told apart
/// from the others by the invitation letter. How the mark ends is in <see cref="RoomNewMarkEndTests"/>.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Bug", "76802")]
public class RoomNewMarkTests(
    AspireAppFixture fixture)
    : RoomNewMarkTestBase(fixture)
{
    [Fact]
    public async Task InvitedMember_FindsTheRoomMarkedAsNew()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Invited");
        var member = await InviteMember(EmployeeType.User);

        // Act
        await InviteToRoom(room.Id, member, FileShare.Read);

        // Assert
        await _filesClient.Authenticate(member);
        (await NewRoomInListAsync(room.Id)).Should().BeTrue();
    }

    [Fact]
    public async Task InvitedMember_InARequestThatFailsLater_FindsTheRoomMarkedAsNew()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Invited Partial");
        var member = await InviteMember(EmployeeType.User);
        var refused = await InviteMember(EmployeeType.User);

        // Act: a User cannot manage a room, so the second entry refuses the request after the first one is done
        var exception = await Assert.ThrowsAsync<ApiException>(async () => await _roomsApi.SetRoomSecurityAsync(
            room.Id,
            new RoomInvitationRequest
            {
                Invitations =
                [
                    new RoomInvitation { Id = member.Id, Access = FileShare.Read },
                    new RoomInvitation { Id = refused.Id, Access = FileShare.RoomManager }
                ],
                Notify = false
            },
            TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(403);
        await _filesClient.Authenticate(member);
        (await NewRoomInListAsync(room.Id)).Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MemberAddedByAnotherSharingOperation_FindsTheRoomMarkedAsNew(bool inABatch)
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Shared");
        var member = await InviteMember(EmployeeType.User);
        List<FileShareParams> share = [new() { ShareTo = member.Id, Access = FileShare.Read }];

        // Act
        if (inABatch)
        {
            await _sharingApi.SetSecurityInfoAsync(new SecurityInfoRequestDto { FolderIds = [new(room.Id)], Share = share }, TestContext.Current.CancellationToken);
        }
        else
        {
            await _sharingApi.SetFolderSecurityInfoAsync(room.Id, new SecurityInfoSimpleRequestDto { Share = share }, TestContext.Current.CancellationToken);
        }

        // Assert
        await _filesClient.Authenticate(member);
        (await NewRoomInListAsync(room.Id)).Should().BeTrue();
    }

    [Fact]
    public async Task Owner_InAGroupARoomAdminInvites_DoesNotFindTheirOwnRoomMarked()
    {
        // Arrange: the inviter is not the owner, so only the owner rule keeps the owner unmarked
        var room = await CreateCustomRoom("Autotest New Room Owner");
        var roomAdmin = await InviteMember(EmployeeType.RoomAdmin);
        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, roomAdmin, FileShare.RoomManager);
        var groupId = await CreateGroupOf(Owner, member);

        // Act
        await _filesClient.Authenticate(roomAdmin);
        await InviteGroupToRoom(room.Id, groupId, FileShare.Read);

        // Assert
        await _filesClient.Authenticate(member);
        (await NewRoomInListAsync(room.Id)).Should().BeTrue("the other member of the group is marked");
        await _filesClient.Authenticate(Owner);
        (await NewRoomInListAsync(room.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task DocSpaceAdmin_WhoSawTheRoom_FindsItMarkedOnceInvited()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Admin");
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);

        await _filesClient.Authenticate(admin);
        (await NewRoomInListAsync(room.Id)).Should().BeFalse("an admin lists every room, unmarked until invited");

        // Act
        await _filesClient.Authenticate(Owner);
        await InviteToRoom(room.Id, admin, FileShare.Read);

        // Assert
        await _filesClient.Authenticate(admin);
        (await NewRoomInListAsync(room.Id)).Should().BeTrue();
    }

    [Fact]
    public async Task ChangeOfRole_DoesNotMarkTheRoomAgain()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Role");
        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        await _filesClient.Authenticate(member);
        await _roomsApi.GetRoomInfoAsync(room.Id, TestContext.Current.CancellationToken);

        // Act
        await _filesClient.Authenticate(Owner);
        await InviteToRoom(room.Id, member, FileShare.Editing);

        // Assert
        await _filesClient.Authenticate(member);
        (await NewRoomInListAsync(room.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task GroupInvitation_MarksTheRoomForTheMembersOfTheGroup()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Group");
        var member = await InviteMember(EmployeeType.User);
        var groupId = await CreateGroupOf(member);

        // Act
        await InviteGroupToRoom(room.Id, groupId, FileShare.Read);

        // Assert
        await _filesClient.Authenticate(member);
        (await NewRoomInListAsync(room.Id)).Should().BeTrue();
    }

    [Fact]
    public async Task GroupInvitation_MarksTheRoomForAMemberWithAnotherNewRoomAndForOneWithout()
    {
        // Arrange
        var first = await CreateCustomRoom("Autotest New Room Group First");
        var second = await CreateCustomRoom("Autotest New Room Group Second");
        var marked = await InviteMember(EmployeeType.User);
        var unmarked = await InviteMember(EmployeeType.User);
        await InviteToRoom(first.Id, marked, FileShare.Read);
        var groupId = await CreateGroupOf(marked, unmarked);

        // Act
        await InviteGroupToRoom(second.Id, groupId, FileShare.Read);

        // Assert
        await _filesClient.Authenticate(marked);
        (await NewRoomInListAsync(first.Id)).Should().BeTrue();
        (await NewRoomInListAsync(second.Id)).Should().BeTrue();
        await _filesClient.Authenticate(unmarked);
        (await NewRoomInListAsync(second.Id)).Should().BeTrue();
    }

    [Fact]
    public async Task GroupInvitation_DoesNotMarkTheRoomForAMemberWhoAlreadyHeldIt()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Group Held");
        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        await _filesClient.Authenticate(member);
        await _roomsApi.GetRoomInfoAsync(room.Id, TestContext.Current.CancellationToken);

        await _filesClient.Authenticate(Owner);
        var groupId = await CreateGroupOf(member);

        // Act
        await InviteGroupToRoom(room.Id, groupId, FileShare.Read);

        // Assert
        await _filesClient.Authenticate(member);
        (await NewRoomInListAsync(room.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task JoiningThroughAnExternalLink_DoesNotMarkTheRoom()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreatePublicRoom("Autotest New Room Joined By Link");
        var link = (await _roomsApi.GetRoomsPrimaryExternalLinkAsync(room.Id, TestContext.Current.CancellationToken)).Response;
        var member = await InviteMember(EmployeeType.User);

        // Act
        await _filesClient.Authenticate(member);
        await _sharingApi.GetExternalShareDataAsync(
            link.SharedLink.RequestToken, folderId: room.Id.ToString(), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        (await NewRoomInListAsync(room.Id)).Should().BeFalse("the room is listed, without the mark");
        (await MarkIsStoredAsync(member, room.Id)).Should().BeFalse("no mark is stored either");
    }

    [Fact]
    public async Task JoiningAPortalGroupOfTheRoom_DoesNotMarkTheRoom()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Joined By Group");
        var first = await InviteMember(EmployeeType.User);
        var later = await InviteMember(EmployeeType.User);
        var groupId = await CreateGroupOf(first);
        await InviteGroupToRoom(room.Id, groupId, FileShare.Read);

        // Act
        await _groupApi.AddMembersToAsync(groupId, new MembersRequest([later.Id]), TestContext.Current.CancellationToken);

        // Assert
        await _filesClient.Authenticate(later);
        (await NewRoomInListAsync(room.Id)).Should().BeFalse("the room is listed, without the mark");
    }

    [Fact]
    public async Task FormRoom_InvitedMember_FindsItMarkedInTheFormsSection()
    {
        // Arrange
        var room = await CreateFillingFormsRoom("Autotest New Room Forms");
        var member = await InviteMember(EmployeeType.User);

        // Act
        await InviteToRoom(room.Id, member, FileShare.FillForms);

        // Assert
        await _filesClient.Authenticate(member);
        (await NewRoomInListAsync(room.Id, "Forms")).Should().BeTrue();
    }

    [Fact]
    public async Task BadgesTurnedOff_HideTheMark()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Badges");
        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        await _filesClient.Authenticate(member);
        await _webApiClient.Authenticate(member);
        (await NewRoomInListAsync(room.Id)).Should().BeTrue("the badges are on by default");

        // Act
        await _notificationsApi.SetNotificationSettingsAsync(
            new NotificationSettingsRequestDto(NotificationType.Badges, false), TestContext.Current.CancellationToken);

        // Assert
        (await NewRoomInListAsync(room.Id)).Should().BeFalse();
    }
}
