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
/// SEC-005: what a member sees in the rooms listing follows membership. One member is followed through invitation, the filtered
/// views and removal, with concrete room ids, a paginated listing and the member's own client. What an administrator sees of rooms
/// they are not a member of is a separate contract and is not asserted here.
/// </summary>
[Trait("Category", "Rooms")]
public class RoomsFolderMembershipTests(
    AspireAppFixture fixture)
    : RoomsFolderTestBase(fixture)
{
    private const int Page = 5;

    [Theory]
    [InlineData(EmployeeType.RoomAdmin)]
    [InlineData(EmployeeType.User)]
    public async Task GetRoomsFolder_MemberSeesARoomAfterTheInvitationNotBeforeNeverAnUninvitedOneAndLosesItOnRemoval(EmployeeType memberType)
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var stamp = Guid.NewGuid().ToString("N")[..6];
        var kept = (await CreateCustomRoom($"Autotest Vis Kept {stamp}")).Id;
        var removed = (await CreateCustomRoom($"Autotest Vis Removed {stamp}")).Id;
        var never = (await CreateCustomRoom($"Autotest Vis Never {stamp}")).Id;

        var member = await InviteMember(memberType);
        var session = CreateFilesSession();
        await session.Client.Authenticate(member);

        // Every page of the member's listing, with optional filters.
        async Task<List<int>> Seen(List<RoomType>? type = null, string? filterValue = null)
        {
            var ids = new List<int>();

            for (var startIndex = 0; ; startIndex += Page)
            {
                var content = (await session.Rooms.GetRoomsFolderAsync(
                    type: type, filterValue: filterValue, count: Page, startIndex: startIndex, cancellationToken: TestContext.Current.CancellationToken)).Response;
                var folders = (content.Folders ?? []).OfType<FolderDto>().ToList();
                ids.AddRange(folders.Select(f => f.Id));

                if (folders.Count == 0 || startIndex + Page >= content.Total)
                {
                    return ids;
                }
            }
        }

        // Before any invitation none of the three is listed.
        (await Seen()).Should().NotContain([kept, removed, never]);

        // After the invitations exactly the invited rooms appear (positive control).
        await InviteToRoom(kept, member, FileShare.Read);
        await InviteToRoom(removed, member, FileShare.Read);
        var all = await Seen();
        all.Should().Contain([kept, removed]);
        all.Should().NotContain(never, "an uninvited room stays hidden");

        // Filters narrow the view and never widen it.
        var byType = await Seen(type: [RoomType.CustomRoom]);
        byType.Should().Contain(kept);
        byType.Should().NotContain(never);
        byType.Should().BeSubsetOf(all);

        // filterValue is answered from a search index: the positive control is awaited, and every answer seen on the way is kept
        // and checked, so a room that leaked and then disappeared still fails the test.
        var titleAnswers = new List<List<int>>();
        await PollAsync(
            async () =>
            {
                var ids = await Seen(filterValue: "Autotest Vis");
                titleAnswers.Add(ids);

                return ids;
            },
            ids => ids.Contains(kept));

        foreach (var ids in titleAnswers)
        {
            ids.Should().NotContain(never, "no answer ever shows the uninvited room");
            ids.Should().BeSubsetOf(all);
        }

        // The absence check is only meaningful once the index holds that very room under that very string: the owner must find it first.
        var neverTitle = $"Autotest Vis Never {stamp}";
        var found = await PollAsync(() => ListRoomsAsync(filterValue: neverTitle), rooms => rooms.Folders.Any(f => f.Id == never));
        found.Folders.Should().Contain(f => f.Id == never, "control: the owner finds the uninvited room by its title");
        (await Seen(filterValue: neverTitle)).Should().NotContain(never, "the title of a hidden room finds nothing");

        // Removal from one room hides only that room.
        await InviteToRoom(removed, member, FileShare.None);
        var info = (await _roomsApi.GetRoomSecurityInfoAsync(removed, cancellationToken: TestContext.Current.CancellationToken)).Response;
        info.Select(m => m.SharedToUser?.Id).Should().NotContain(member.Id, "the member is no longer in the removed room");
        var afterRemoval = await Seen();
        afterRemoval.Should().NotContain(removed, "the removed room is gone");
        afterRemoval.Should().Contain(kept, "the independent room is unaffected");
        afterRemoval.Should().NotContain(never);
    }
}
