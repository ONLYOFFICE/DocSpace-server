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

namespace ASC.Files.Tests.Tests._03_Rooms.Sharing;

/// <summary>
/// Whose share counts for a member's own access: a room manager cannot lower their own role through <c>PUT /files/rooms/{id}/share</c>,
/// and a direct share outranks the share of a group the member belongs to.
/// </summary>
[Trait("Category", "Rooms")]
public class RoomShareOwnRoleTests(
    AspireAppFixture fixture)
    : RoomsPermissionsTestBase(fixture)
{
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "85805")]
    public async Task SetRoomSecurity_RoomManagerLoweringOwnRole_IsRefusedAndTheRoleStaysRoomManager()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Own Role Room");
        var manager = await InviteMember(EmployeeType.RoomAdmin);
        await InviteToRoom(room.Id, manager, FileShare.RoomManager);

        // Act
        await _filesClient.Authenticate(manager);
        var exception = await Record.ExceptionAsync(
            async () => await _roomsApi.SetRoomSecurityAsync(room.Id, BuildInvitation(manager, FileShare.Editing), TestContext.Current.CancellationToken));

        // Assert - side effect first: the role must stay Room manager
        await _filesClient.Authenticate(Owner);
        var info = (await _roomsApi.GetRoomSecurityInfoAsync(room.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;
        info.Single(m => m.SharedToUser?.Id == manager.Id).Access.Should().Be(FileShare.RoomManager);

        exception.Should().BeOfType<ApiException>().Which.ErrorCode.Should().Be(403);
    }

    [Fact]
    public async Task GetRoomInfo_MembersDirectReadOutranksTheirGroupsEditing()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var user = await InviteMember(EmployeeType.User);
        var group = (await _groupApi.AddGroupAsync(
            new GroupRequestDto(members: [user.Id], groupManager: user.Id, groupName: Guid.NewGuid().ToString("N")[..10]),
            TestContext.Current.CancellationToken)).Response;
        var room = await CreateCustomRoom($"Autotest access priority {Guid.NewGuid().ToString("N")[..6]}");

        // The group gets Editing; the member gets Read directly.
        await _roomsApi.SetRoomSecurityAsync(
            room.Id,
            new RoomInvitationRequest
            {
                Invitations = [new() { Id = group.Id, Access = FileShare.Editing }, new() { Id = user.Id, Access = FileShare.Read }],
                Notify = false
            },
            TestContext.Current.CancellationToken);

        // Act
        await _filesClient.Authenticate(user);
        var info = (await _roomsApi.GetRoomInfoAsync(room.Id, TestContext.Current.CancellationToken)).Response;

        // Assert - the effective access is the direct Read
        info.Access.Should().Be(FileShare.Read);
    }
}
