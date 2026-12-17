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
/// The marks of the rooms a page of a GET /files/rooms listing shows (<c>count</c> and <c>startIndex</c>): the tags,
/// the pin and the favorite mark of each room of the page are those of that room, whichever page it is on; a pinned
/// room comes first before the page is cut; a pin and a favorite mark belong to the account that set them.
/// </summary>
[Trait("Category", "Rooms")]
public class RoomsFolderPageMarksTests(AspireAppFixture fixture) : RoomsFolderTestBase(fixture)
{
    private async Task<List<FolderDto>> PageAsync(int? count, int startIndex = 0, string sortBy = "AZ", SortOrder sortOrder = SortOrder.Ascending)
    {
        var content = (await _roomsApi.GetRoomsFolderAsync(
            count: count,
            startIndex: startIndex,
            sortBy: sortBy,
            sortOrder: sortOrder,
            cancellationToken: TestContext.Current.CancellationToken)).Response;

        return content.Folders.OfType<FolderDto>().ToList();
    }

    private async Task TagAsync(int roomId, params string[] names)
    {
        foreach (var name in names)
        {
            await _roomsApi.CreateRoomTagAsync(new CreateTagRequestDto(name), TestContext.Current.CancellationToken);
        }

        await _roomsApi.AddRoomTagsAsync(roomId, new BatchTagsRequestDto([.. names]), TestContext.Current.CancellationToken);
    }

    private async Task AddToFavoritesAsync(int roomId)
    {
        var request = new BaseBatchRequestDto { FolderIds = [new BaseBatchRequestDtoAllOfFolderIds(roomId)] };
        await _filesOperationsApi.AddFavoritesAsync(request, TestContext.Current.CancellationToken);
    }

    private async Task<(FolderDto A, FolderDto B, FolderDto C)> CreateThreeRoomsAsync()
    {
        await _filesClient.Authenticate(Owner);

        return (await CreateCustomRoom("Page Marks A"), await CreateCustomRoom("Page Marks B"), await CreateCustomRoom("Page Marks C"));
    }

    [Fact]
    public async Task GetRoomsFolder_EachPageOfOne_CarriesTheTagsAndTheFavoriteMarkOfItsOwnRoom()
    {
        var (a, b, c) = await CreateThreeRoomsAsync();
        await TagAsync(a.Id, "PageMarksTagOfA");
        await TagAsync(b.Id, "PageMarksTagOfB");
        await AddToFavoritesAsync(b.Id);

        var first = (await PageAsync(1)).Should().ContainSingle().Subject;
        var second = (await PageAsync(1, 1)).Should().ContainSingle().Subject;
        var third = (await PageAsync(1, 2)).Should().ContainSingle().Subject;

        first.Id.Should().Be(a.Id);
        first.Tags.Should().Equal("PageMarksTagOfA");
        first.IsFavorite.Should().BeNull();
        first.Pinned.Should().BeFalse();
        second.Id.Should().Be(b.Id);
        second.Tags.Should().Equal("PageMarksTagOfB");
        second.IsFavorite.Should().BeTrue();
        second.Pinned.Should().BeFalse();
        third.Id.Should().Be(c.Id);
        third.Tags.Should().BeNullOrEmpty();
        third.IsFavorite.Should().BeNull();
        third.Pinned.Should().BeFalse();
    }

    [Fact]
    public async Task GetRoomsFolder_PinnedRoom_ComesFirstOnAPageOfOneAndIsMarkedPinned()
    {
        var (a, _, c) = await CreateThreeRoomsAsync();
        await TagAsync(c.Id, "PageMarksTagOfPinned");
        await _roomsApi.PinRoomAsync(c.Id, TestContext.Current.CancellationToken);

        var first = (await PageAsync(1)).Should().ContainSingle().Subject;
        var second = (await PageAsync(1, 1)).Should().ContainSingle().Subject;

        first.Id.Should().Be(c.Id);
        first.Pinned.Should().BeTrue();
        first.Tags.Should().Equal("PageMarksTagOfPinned");
        second.Id.Should().Be(a.Id);
        second.Pinned.Should().BeFalse();
    }

    [Fact]
    public async Task GetRoomsFolder_PinOfAnotherAccount_NeitherMovesNorMarksTheRoomOnAPage()
    {
        var (a, b, c) = await CreateThreeRoomsAsync();
        var member = await InviteMember(EmployeeType.User);

        foreach (var room in new[] { a, b, c })
        {
            await InviteToRoom(room.Id, member, FileShare.Read);
        }

        // the owner pins C, the member pins B
        await _roomsApi.PinRoomAsync(c.Id, TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(member);
        await _roomsApi.PinRoomAsync(b.Id, TestContext.Current.CancellationToken);

        var seenByMember = await PageAsync(2);

        await _filesClient.Authenticate(Owner);
        var seenByOwner = await PageAsync(2);

        seenByMember.Select(r => (r.Id, r.Pinned)).Should().Equal((b.Id, true), (a.Id, false));
        seenByOwner.Select(r => (r.Id, r.Pinned)).Should().Equal((c.Id, true), (a.Id, false));
    }

    [Fact]
    public async Task GetRoomsFolder_FavoriteOfAnotherAccount_IsNotMarkedOnAPage()
    {
        var (a, b, _) = await CreateThreeRoomsAsync();
        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(a.Id, member, FileShare.Read);
        await InviteToRoom(b.Id, member, FileShare.Read);
        await AddToFavoritesAsync(a.Id);

        await _filesClient.Authenticate(member);
        await AddToFavoritesAsync(b.Id);
        var seenByMember = await PageAsync(2);

        await _filesClient.Authenticate(Owner);
        var seenByOwner = await PageAsync(2);

        seenByMember.Select(r => (r.Id, r.IsFavorite)).Should().Equal((a.Id, null), (b.Id, true));
        seenByOwner.Select(r => (r.Id, r.IsFavorite)).Should().Equal((a.Id, true), (b.Id, null));
    }

    [Fact]
    public async Task GetRoomsFolder_SortedByTagsWithAPage_OrdersByTheNumberOfTagsAndCarriesThem()
    {
        var (a, b, c) = await CreateThreeRoomsAsync();
        await TagAsync(b.Id, "PageMarksSortOne", "PageMarksSortTwo");
        await TagAsync(c.Id, "PageMarksSortThree");

        var first = (await PageAsync(1, 0, "Tags", SortOrder.Descending)).Should().ContainSingle().Subject;
        var second = (await PageAsync(1, 1, "Tags", SortOrder.Descending)).Should().ContainSingle().Subject;
        var third = (await PageAsync(1, 2, "Tags", SortOrder.Descending)).Should().ContainSingle().Subject;

        first.Id.Should().Be(b.Id);
        first.Tags.Should().BeEquivalentTo("PageMarksSortOne", "PageMarksSortTwo");
        second.Id.Should().Be(c.Id);
        second.Tags.Should().Equal("PageMarksSortThree");
        third.Id.Should().Be(a.Id);
        third.Tags.Should().BeNullOrEmpty();
    }

    /// <summary>A request that names no <c>count</c> gets the default page of the API, so it is a page as well.</summary>
    [Fact]
    public async Task GetRoomsFolder_WithoutCount_CarriesTheMarksOfEveryRoomOfTheDefaultPage()
    {
        var (a, b, c) = await CreateThreeRoomsAsync();
        await TagAsync(a.Id, "PageMarksWholeList");
        await AddToFavoritesAsync(b.Id);
        await _roomsApi.PinRoomAsync(c.Id, TestContext.Current.CancellationToken);

        var rooms = await PageAsync(null);

        rooms.Select(r => r.Id).Should().Equal(c.Id, a.Id, b.Id);
        rooms[0].Pinned.Should().BeTrue();
        rooms[0].IsFavorite.Should().BeNull();
        rooms[1].Tags.Should().Equal("PageMarksWholeList");
        rooms[1].Pinned.Should().BeFalse();
        rooms[2].IsFavorite.Should().BeTrue();
        rooms[2].Tags.Should().BeNullOrEmpty();
    }
}
