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
/// How the new-room mark ends: opening the room ends it, so does losing the room or its archiving. A member who lost
/// the room no longer lists it, so the losses are read through a DocSpace admin, who still lists every room.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Bug", "76802")]
public class RoomNewMarkEndTests(
    AspireAppFixture fixture)
    : RoomNewMarkTestBase(fixture)
{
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
    public async Task Archiving_EndsTheMark_AlsoOnceRestored()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Archive");
        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        await _filesClient.Authenticate(member);
        (await NewRoomInListAsync(room.Id)).Should().BeTrue("the member has not opened the room yet");

        // Act
        await _filesClient.Authenticate(Owner);
        await ArchiveRoom(room.Id);

        await _filesClient.Authenticate(member);
        var inTheArchive = await NewRoomInListAsync(room.Id, "Archive");

        await _filesClient.Authenticate(Owner);
        await _roomsApi.UnarchiveRoomAsync(room.Id, new ArchiveRoomRequest(false), TestContext.Current.CancellationToken);
        await WaitLongOperation();

        // Assert
        inTheArchive.Should().BeFalse();
        await _filesClient.Authenticate(member);
        (await NewRoomInListAsync(room.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task RemovingTheMember_EndsTheMark()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Removed");
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await InviteToRoom(room.Id, admin, FileShare.Read);

        await _filesClient.Authenticate(admin);
        (await NewRoomInListAsync(room.Id)).Should().BeTrue("the admin was invited and has not opened the room");

        // Act
        await _filesClient.Authenticate(Owner);
        await InviteToRoom(room.Id, admin, FileShare.None);

        // Assert
        await _filesClient.Authenticate(admin);
        (await NewRoomInListAsync(room.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task RemovingTheGroup_EndsTheMarkOfItsMembers()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Group Removed");
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(Owner);
        var groupId = await CreateGroupOf(admin);
        await InviteGroupToRoom(room.Id, groupId, FileShare.Read);

        await _filesClient.Authenticate(admin);
        (await NewRoomInListAsync(room.Id)).Should().BeTrue("the group brought the admin in");

        // Act
        await _filesClient.Authenticate(Owner);
        await InviteGroupToRoom(room.Id, groupId, FileShare.None);

        // Assert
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
}
