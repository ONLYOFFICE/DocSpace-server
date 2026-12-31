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

namespace ASC.Files.Tests.Tests._03_Rooms.Read;

/// <summary>
/// Files and folders are numbered separately, so a file can have the id of a room. A right a group of the account has on
/// such a file is not a right of the group on the room: the member invited personally still holds the room through an
/// invitation of their own.
/// </summary>
[Trait("Category", "Rooms")]
public class RoomInfoInRoomSameIdTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task GetRoomInfo_GroupOfTheMemberHoldsAFileWithTheIdOfTheRoom_TheMemberIsStillInTheRoom()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest In Room Same Id");
        var member = await InviteContact(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        await _peopleClient.Authenticate(Owner);
        var group = (await _groupApi.AddGroupAsync(
            new GroupRequestDto(groupManager: Owner.Id, groupName: Guid.NewGuid().ToString("N")[..10], members: [member.Id]),
            TestContext.Current.CancellationToken)).Response;

        await GiveTheGroupAFileWithTheIdOfTheRoomAsync(group.Id, room.Id);

        // Act
        await _filesClient.Authenticate(member);
        var info = (await _roomsApi.GetRoomInfoAsync(room.Id, TestContext.Current.CancellationToken)).Response;

        // Assert
        info.InRoom.Should().BeTrue();
    }

    /// <summary>
    /// Writes the row of a right of the group on the file whose id is the id of the room. The API cannot choose the id of
    /// a file, so the row is written directly; it lies in the portal of the test, and no file is created or renumbered.
    /// </summary>
    private async Task GiveTheGroupAFileWithTheIdOfTheRoomAsync(Guid groupId, int roomId)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        // entry_type 2 is a file, subject_type 2 a group, security 2 the right to read
        command.CommandText =
            "INSERT INTO files_security (tenant_id, entry_id, internal_entry_id, entry_type, subject, subject_type, owner, security, timestamp) " +
            "VALUES (@tenant, @entry, @internal, 2, @group, 2, @owner, 2, UTC_TIMESTAMP());";
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@entry", roomId.ToString(CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("@internal", roomId);
        command.Parameters.AddWithValue("@group", groupId.ToString());
        command.Parameters.AddWithValue("@owner", Owner.Id.ToString());

        (await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).Should().Be(1, "setup: the row of the right is written");
    }
}
