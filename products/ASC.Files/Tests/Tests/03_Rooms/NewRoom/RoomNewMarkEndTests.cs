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
/// How the new-room mark ends: opening the room ends it, so does its archiving; and which answers report the mark
/// without ending it. The accounts that lose the room are in <see cref="RoomNewMarkLossTests"/>.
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
    public async Task MarkAsRead_OfTwoRoomsByTheMember_EndsBothMarksAndNoOther()
    {
        // Arrange
        var member = await InviteMember(EmployeeType.User);
        var first = await CreateCustomRoom("Autotest New Room Read First");
        var second = await CreateCustomRoom("Autotest New Room Read Second");
        var other = await CreateCustomRoom("Autotest New Room Read Other");
        await InviteToRoom(first.Id, member, FileShare.Read);
        await InviteToRoom(second.Id, member, FileShare.Read);
        await InviteToRoom(other.Id, member, FileShare.Read);
        await _filesClient.Authenticate(member);

        // Act
        var operation = (await _filesOperationsApi.MarkAsReadAsync(
            new BaseBatchRequestDto(folderIds: [new BaseBatchRequestDtoAllOfFolderIds(first.Id), new BaseBatchRequestDtoAllOfFolderIds(second.Id)]) { ReturnSingleOperation = true },
            TestContext.Current.CancellationToken)).Response.Single();

        var statuses = await WaitLongOperation(operation.Id);
        statuses.Should().AllSatisfy(s => s.Finished.Should().BeTrue("the marks end when the operation does"));

        // Assert
        (await NewRoomInListAsync(first.Id)).Should().BeFalse();
        (await NewRoomInListAsync(second.Id)).Should().BeFalse();
        (await NewRoomInListAsync(other.Id)).Should().BeTrue("the operation did not name this room");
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
    public async Task GetRoomInfo_ByTheMember_AnswersWithoutTheMark()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Answer");
        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);
        await _filesClient.Authenticate(member);

        // Act
        var before = await NewRoomInFolderInfoAsync(room.Id);
        var opened = await NewRoomAtAsync($"api/2.0/files/rooms/{room.Id}");

        // Assert
        before.Should().BeTrue("the folder information reports the mark and does not end it");
        opened.Should().BeFalse("the mark is cleared before the room is answered");
    }

    [Fact]
    public async Task GetFolder_LaterPage_KeepsTheMark()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Later Page");
        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);
        await _filesClient.Authenticate(member);

        // Act
        await _foldersApi.GetFolderByFolderIdAsync(room.Id, startIndex: 1, count: 1, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        (await NewRoomInListAsync(room.Id)).Should().BeTrue();
    }

    [Fact]
    public async Task SearchFolder_OfTheRoomByTheMember_EndsTheMark()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Search");
        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);
        await _filesClient.Authenticate(member);

        // Act
        await _foldersApi.SearchFolderAsync(room.Id, new FolderMetadataSearch(), TestContext.Current.CancellationToken);

        // Assert
        (await NewRoomInListAsync(room.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task FavoritesAndAFolderOfTheRoom_DoNotReportTheMark()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest New Room Places");
        var folder = await CreateFolder("Autotest Folder", room.Id);
        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);
        await _filesClient.Authenticate(member);
        await _filesOperationsApi.AddFavoritesAsync(
            new BaseBatchRequestDto { FolderIds = [new BaseBatchRequestDtoAllOfFolderIds(room.Id)] }, TestContext.Current.CancellationToken);

        // Act
        var inFavorites = await NewRoomInListingAsync("api/2.0/files/@favorites", room.Id);
        var ofTheFolder = await NewRoomInFolderInfoAsync(folder.Id);

        // Assert
        inFavorites.Should().BeFalse();
        ofTheFolder.Should().BeFalse();
        (await NewRoomInListAsync(room.Id)).Should().BeTrue("neither read opens the room");
    }
}
