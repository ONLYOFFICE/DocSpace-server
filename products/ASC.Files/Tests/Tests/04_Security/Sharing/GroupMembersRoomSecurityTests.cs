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
// design elements, icons, logos, and text, are the property of
// Ascensio System SIA and are protected by copyright and trademark laws.
// These elements may not be used in derivative works or modified in any way
// without prior written permission from Ascensio System SIA.
//
// Pursuant to Section 7 § 3(b) of the License you must retain the original
// Product logo when distributing the program. Pursuant to Section 7 § 3(e) we
// decline to grant you any rights under trademark law for use of our trademarks.
//
// SPDX-License-Identifier: AGPL-3.0-only

namespace ASC.Files.Tests.Tests._04_Security.Sharing;

/// <summary>
/// <c>GET /files/folder/{folderId}/group/{groupId}/share</c> on a room: the order of the members, the filter, and which
/// level a member holds when one was set on that person alone. The record fields and the empty answers live in
/// <see cref="GroupMembersFolderSecurityTests"/>.
/// </summary>
[Trait("Category", "Security")]
[Trait("Feature", "Sharing")]
public class GroupMembersRoomSecurityTests(
    AspireAppFixture fixture)
    : SharingTestBase(fixture)
{
    [Fact]
    public async Task GetGroupsMembersWithFolderSecurity_Room_ReturnsTheMembersOrderedByFirstName()
    {
        var (room, group, aaron, zoe) = await RoomSharedWithGroup();

        var members = (await _sharingApi.GetGroupsMembersWithFolderSecurityAsync(room.Id, group, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Zoe was added to the group first: the order is the documented sort by first name, not the order of membership
        members.Select(m => m.User.Id).Should().Equal(aaron.Id, zoe.Id);
        members[0].GroupAccess.Should().Be(FileShare.Read);
        members[0].Overridden.Should().BeFalse("nothing was set on this person alone");
        members[0].Owner.Should().BeFalse();
    }

    [Fact]
    public async Task GetGroupsMembersWithFolderSecurity_LevelSetOnOneMemberAlone_OverridesTheGroup()
    {
        var (room, group, aaron, zoe) = await RoomSharedWithGroup();
        await InviteToRoom(room.Id, aaron, FileShare.Editing);

        var members = (await _sharingApi.GetGroupsMembersWithFolderSecurityAsync(room.Id, group, cancellationToken: TestContext.Current.CancellationToken)).Response;

        var overridden = members.Single(m => m.User.Id == aaron.Id);
        overridden.Overridden.Should().BeTrue();
        overridden.UserAccess.Should().Be(FileShare.Editing);
        overridden.GroupAccess.Should().Be(FileShare.Read, "the group level is reported next to the personal one, only outranked");

        var untouched = members.Single(m => m.User.Id == zoe.Id);
        untouched.Overridden.Should().BeFalse();
        untouched.GroupAccess.Should().Be(FileShare.Read);
    }

    [Theory]
    [InlineData("aaron")]
    [InlineData("Aaron")]
    public async Task GetGroupsMembersWithFolderSecurity_FilterValue_NarrowsTheListAndIgnoresCase(string filter)
    {
        var (room, group, aaron, _) = await RoomSharedWithGroup();

        var members = (await _sharingApi.GetGroupsMembersWithFolderSecurityAsync(
            room.Id, group, filterValue: filter, cancellationToken: TestContext.Current.CancellationToken)).Response;

        members.Select(m => m.User.Id).Should().Equal(aaron.Id);
    }

    [Fact]
    public async Task GetGroupsMembersWithFolderSecurity_FilterValueNobodyCarries_FindsNobody()
    {
        var (room, group, _, _) = await RoomSharedWithGroup();

        var members = (await _sharingApi.GetGroupsMembersWithFolderSecurityAsync(
            room.Id, group, filterValue: "nobodyhasthisname", cancellationToken: TestContext.Current.CancellationToken)).Response;

        members.Should().BeEmpty();
    }

    private async Task<(FolderDto Room, Guid Group, User Aaron, User Zoe)> RoomSharedWithGroup()
    {
        var zoe = await InviteContact(EmployeeType.User);
        var aaron = await InviteContact(EmployeeType.User);

        // Only the account itself may change its name (UserController.UpdateMember applies the name for self only).
        await _peopleClient.Authenticate(zoe);
        await _profilesApi.UpdateMemberAsync(zoe.Id.ToString(), new UpdateMemberRequestDto { FirstName = "Zoe", LastName = "Member" }, TestContext.Current.CancellationToken);
        await _peopleClient.Authenticate(aaron);
        await _profilesApi.UpdateMemberAsync(aaron.Id.ToString(), new UpdateMemberRequestDto { FirstName = "Aaron", LastName = "Member" }, TestContext.Current.CancellationToken);

        await _peopleClient.Authenticate(Owner);

        var group = (await _groupApi.AddGroupAsync(
            new GroupRequestDto([zoe.Id, aaron.Id], aaron.Id, "Autotest Room Group " + Guid.NewGuid().ToString()[..8]),
            TestContext.Current.CancellationToken)).Response;

        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Group Member Security Room");
        await _roomsApi.SetRoomSecurityAsync(
            room.Id,
            new RoomInvitationRequest { Invitations = [new RoomInvitation { Id = group.Id, Access = FileShare.Read }], Notify = false },
            cancellationToken: TestContext.Current.CancellationToken);

        return (room, group.Id, aaron, zoe);
    }
}
