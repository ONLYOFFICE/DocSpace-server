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
/// The new-room mark: a member added to a room finds it marked in the room list until they open it. Requested in bug
/// 76802, where a room one was added to could only be told apart from the others by the invitation letter.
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
    public async Task Owner_DoesNotFindTheirOwnRoomMarkedAsNew()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Owner");
        var member = await InviteMember(EmployeeType.User);

        // Act
        await InviteToRoom(room.Id, member, FileShare.Read);

        // Assert
        (await NewRoomInListAsync(room.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task GetRoomInfo_ByTheMember_EndsTheMark()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Info");
        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        await _filesClient.Authenticate(member);
        (await NewRoomInListAsync(room.Id)).Should().BeTrue("the member has not opened the room yet");

        // Act
        await _roomsApi.GetRoomInfoAsync(room.Id, TestContext.Current.CancellationToken);

        // Assert
        (await NewRoomInListAsync(room.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task GetFolder_OfTheRoomByTheMember_EndsTheMark()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Contents");
        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        await _filesClient.Authenticate(member);
        (await NewRoomInListAsync(room.Id)).Should().BeTrue("the member has not opened the room yet");

        // Act
        await _foldersApi.GetFolderByFolderIdAsync(room.Id, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        (await NewRoomInListAsync(room.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task MarkAsRead_OfTheRoomByTheMember_EndsTheMark()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Read");
        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        await _filesClient.Authenticate(member);
        (await NewRoomInListAsync(room.Id)).Should().BeTrue("the member has not opened the room yet");

        // Act
        var operation = (await _filesOperationsApi.MarkAsReadAsync(
            new BaseBatchRequestDto(folderIds: [new BaseBatchRequestDtoAllOfFolderIds(room.Id)]) { ReturnSingleOperation = true },
            TestContext.Current.CancellationToken)).Response.Single();

        var statuses = await WaitLongOperation(operation.Id);
        statuses.Should().AllSatisfy(s => s.Finished.Should().BeTrue("the mark ends when the operation does"));

        // Assert
        (await NewRoomInListAsync(room.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task OpeningTheRoom_ByOneMember_KeepsTheMarkOfAnother()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Two Members");
        var first = await InviteMember(EmployeeType.User);
        var second = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, first, FileShare.Read);
        await InviteToRoom(room.Id, second, FileShare.Read);

        // Act
        await _filesClient.Authenticate(first);
        await _roomsApi.GetRoomInfoAsync(room.Id, TestContext.Current.CancellationToken);

        // Assert
        await _filesClient.Authenticate(second);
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
    public async Task ArchivedRoom_IsNotMarkedAsNew()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Archive");
        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        // Act
        await ArchiveRoom(room.Id);

        // Assert
        await _filesClient.Authenticate(member);
        (await NewRoomInListAsync(room.Id, "Archive")).Should().BeFalse();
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
