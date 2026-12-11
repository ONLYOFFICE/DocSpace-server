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


namespace ASC.Files.Tests.Tests._03_Rooms.Listing;

/// <summary>
/// GET /files/rooms - the <c>inRoom</c> flag of a listed room for a member who did not create it: true where the
/// member's access is an invitation of their own, false where a group they belong to is invited. The server decides
/// it on the access records of the member's own subjects, which the listing has read for its filter.
/// </summary>
[Trait("Category", "Rooms")]
public class RoomsFolderInRoomTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task GetRoomsFolder_UserInvitedPersonallyAndThroughAGroup_IsInRoomOnlyByAnInvitationOfTheirOwn()
    {
        // Arrange
        var user = await InviteContact(EmployeeType.User);
        await _peopleClient.Authenticate(Owner);
        var group = (await _groupApi.AddGroupAsync(
            new GroupRequestDto(members: [user.Id], groupManager: Owner.Id, groupName: Guid.NewGuid().ToString("N")[..10]),
            TestContext.Current.CancellationToken)).Response;

        var own = await CreateCustomRoom("Autotest InRoom Own Invitation");
        var throughGroup = await CreateCustomRoom("Autotest InRoom Group Invitation");
        var both = await CreateCustomRoom("Autotest InRoom Own And Group Invitation");

        await InviteToRoom(own.Id, user, FileShare.Read);
        await InviteToRoom(throughGroup.Id, group.Id, FileShare.Read);
        await InviteToRoom(both.Id, user, FileShare.Read);
        await InviteToRoom(both.Id, group.Id, FileShare.Read);

        // Act
        await _filesClient.Authenticate(user);
        var rooms = (await _roomsApi.GetRoomsFolderAsync(cancellationToken: TestContext.Current.CancellationToken)).Response
            .Folders.OfType<FolderDto>().ToList();

        // Assert
        rooms.Should().ContainSingle(r => r.Id == own.Id).Which.InRoom.Should().BeTrue();
        rooms.Should().ContainSingle(r => r.Id == throughGroup.Id).Which.InRoom.Should().BeFalse();
        rooms.Should().ContainSingle(r => r.Id == both.Id).Which.InRoom.Should().BeFalse();
    }

    /// <summary>Invites a subject by its id - a portal member or a People group - into a room.</summary>
    private async Task InviteToRoom(int roomId, Guid subjectId, FileShare access)
    {
        await _roomsApi.SetRoomSecurityAsync(
            roomId,
            new RoomInvitationRequest
            {
                Invitations = [new RoomInvitation { Id = subjectId, Access = access }],
                Notify = false
            },
            cancellationToken: TestContext.Current.CancellationToken);
    }
}
