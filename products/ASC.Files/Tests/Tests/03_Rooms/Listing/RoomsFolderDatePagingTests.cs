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
/// A GET /files/rooms listing sorted by date and read page by page (<c>count</c> and <c>startIndex</c>) by an
/// administrator: the pages are the slices of the list read whole, pinned rooms first, whatever the page size and the
/// direction; the total and the counters of the section are those of the whole list on every page.
/// </summary>
[Trait("Category", "Rooms")]
public class RoomsFolderDatePagingTests(AspireAppFixture fixture) : RoomsFolderTestBase(fixture)
{
    private async Task<FolderContentDto> ReadAsync(string sortBy, SortOrder sortOrder, int? count = null, int startIndex = 0, List<RoomType>? type = null, string? tags = null)
    {
        return (await _roomsApi.GetRoomsFolderAsync(
            type: type!,
            tags: tags!,
            count: count,
            startIndex: startIndex,
            sortBy: sortBy,
            sortOrder: sortOrder,
            cancellationToken: TestContext.Current.CancellationToken)).Response;
    }

    private static List<int> Ids(FolderContentDto content)
    {
        return content.Folders.OfType<FolderDto>().Select(f => f.Id).ToList();
    }

    /// <summary>
    /// Seven rooms of the Rooms section and one form filling room, which the section leaves out; the rooms are created
    /// one after another, so several of them share a second of their dates. One room holds a file and a folder, two
    /// are pinned.
    /// </summary>
    private async Task<List<FolderDto>> CreateRoomsAsync()
    {
        await _filesClient.Authenticate(Owner);

        var rooms = new List<FolderDto>
        {
            await CreateCustomRoom("Date Paging 10"),
            await CreateCollaborationRoom("Date Paging 9"),
            await CreateCustomRoom("Date Paging 2"),
            await CreatePublicRoom("Date Paging 1"),
            await CreateVDRRoom("Date Paging 3"),
            await CreateCustomRoom("date paging 2"),
            await CreateCustomRoom("Date Paging 11")
        };

        await CreateFillingFormsRoom("Date Paging Form");

        await CreateFile("in a room.docx", rooms[2].Id);
        await CreateFolder("in a room", rooms[2].Id);

        await _roomsApi.PinRoomAsync(rooms[4].Id, TestContext.Current.CancellationToken);
        await _roomsApi.PinRoomAsync(rooms[1].Id, TestContext.Current.CancellationToken);

        return rooms;
    }

    [Theory]
    [InlineData("DateAndTime", SortOrder.Descending)]
    [InlineData("DateAndTime", SortOrder.Ascending)]
    [InlineData("DateAndTimeCreation", SortOrder.Descending)]
    [InlineData("DateAndTimeCreation", SortOrder.Ascending)]
    public async Task GetRoomsFolder_ByDate_PagesOfAnySizeAreTheSlicesOfTheWholeList(string sortBy, SortOrder sortOrder)
    {
        var rooms = await CreateRoomsAsync();

        var whole = await ReadAsync(sortBy, sortOrder);
        var wholeIds = Ids(whole);

        wholeIds.Should().BeEquivalentTo(rooms.Select(r => r.Id), "the Rooms section lists its seven rooms and not the form filling one");
        wholeIds.Take(2).Should().BeEquivalentTo([rooms[4].Id, rooms[1].Id], "the pinned rooms come first");

        foreach (var size in (int[])[1, 2, 3, 5, 7, 20])
        {
            var paged = new List<int>();

            for (var start = 0; start < wholeIds.Count; start += size)
            {
                var page = await ReadAsync(sortBy, sortOrder, size, start);

                page.Total.Should().Be(whole.Total, $"page {start}/{size} reports the total of the whole list");
                page.Current.FilesCount.Should().Be(whole.Current.FilesCount, $"page {start}/{size} reports the files of the whole section");
                page.Current.FoldersCount.Should().Be(whole.Current.FoldersCount, $"page {start}/{size} reports the folders of the whole section");
                paged.AddRange(Ids(page));
            }

            paged.Should().Equal(wholeIds, $"the pages of {size} put together are the list read whole");
        }

        Ids(await ReadAsync(sortBy, sortOrder, 3, wholeIds.Count)).Should().BeEmpty("a page past the end is empty");
    }

    [Fact]
    public async Task GetRoomsFolder_RoomsCreatedInOneSecond_StandOnThePagesInTheOrderOfTheirTitles()
    {
        await _filesClient.Authenticate(Owner);

        // The listing orders the rooms of one second by title. The case needs a second that holds three rooms of
        // which the first by title is not among the two created first: rooms are created together until there is one.
        // The first room of a portal creates the rooms root, so it is not created next to others.
        await CreateCustomRoom("One Second first");

        List<FolderDto> whole = [];
        var found = false;

        for (var batch = 0; batch < 5 && !found; batch++)
        {
            await Task.WhenAll(Enumerable.Range(1, 6).Select(n => CreateCustomRoom($"One Second {batch} {7 - n}")));

            whole = (await ReadAsync("DateAndTimeCreation", SortOrder.Ascending)).Folders.OfType<FolderDto>().ToList();
            found = whole.GroupBy(f => f.Created.UtcTime).Any(g => g.Count() >= 3 && !g.OrderBy(f => f.Id).Take(2).Contains(g.First()));
        }

        found.Should().BeTrue("five batches of six rooms created together give a second with three rooms out of title order");

        var wholeIds = whole.Select(f => f.Id).ToList();
        var paged = new List<int>();

        for (var start = 0; start < wholeIds.Count; start++)
        {
            paged.AddRange(Ids(await ReadAsync("DateAndTimeCreation", SortOrder.Ascending, 1, start)));
        }

        paged.Should().Equal(wholeIds);
    }

    [Fact]
    public async Task GetRoomsFolder_ByDateWithATypeFilter_PagesAreTheSlicesOfTheFilteredList()
    {
        await CreateRoomsAsync();

        var whole = await ReadAsync("DateAndTime", SortOrder.Descending, type: [RoomType.CustomRoom]);
        var wholeIds = Ids(whole);

        wholeIds.Should().HaveCount(4);

        var paged = new List<int>();

        for (var start = 0; start < wholeIds.Count; start += 3)
        {
            var page = await ReadAsync("DateAndTime", SortOrder.Descending, 3, start, [RoomType.CustomRoom]);

            page.Total.Should().Be(4);
            page.Current.FilesCount.Should().Be(whole.Current.FilesCount);
            page.Current.FoldersCount.Should().Be(whole.Current.FoldersCount);
            paged.AddRange(Ids(page));
        }

        paged.Should().Equal(wholeIds);
    }

    [Fact]
    public async Task GetRoomsFolder_ByDateWithATagFilter_PagesAreTheSlicesOfTheFilteredList()
    {
        var rooms = await CreateRoomsAsync();

        await _roomsApi.CreateRoomTagAsync(new CreateTagRequestDto("date paging filter"), TestContext.Current.CancellationToken);

        foreach (var room in (FolderDto[])[rooms[0], rooms[1], rooms[5]])
        {
            await _roomsApi.AddRoomTagsAsync(room.Id, new BatchTagsRequestDto(["date paging filter"]), TestContext.Current.CancellationToken);
        }

        const string tagFilter = "[\"date paging filter\"]";

        var whole = await ReadAsync("DateAndTimeCreation", SortOrder.Ascending, tags: tagFilter);
        var wholeIds = Ids(whole);

        wholeIds.Should().BeEquivalentTo([rooms[0].Id, rooms[1].Id, rooms[5].Id]);
        wholeIds[0].Should().Be(rooms[1].Id, "the pinned room comes first");

        var paged = new List<int>();

        for (var start = 0; start < wholeIds.Count; start += 2)
        {
            var page = await ReadAsync("DateAndTimeCreation", SortOrder.Ascending, 2, start, tags: tagFilter);

            page.Total.Should().Be(3);
            page.Current.FilesCount.Should().Be(whole.Current.FilesCount);
            page.Current.FoldersCount.Should().Be(whole.Current.FoldersCount);
            paged.AddRange(Ids(page));
        }

        paged.Should().Equal(wholeIds);
    }

    [Fact]
    public async Task GetRoomsFolder_ByDate_APageKeepsThePinAndTheTagsOfItsRooms()
    {
        var rooms = await CreateRoomsAsync();

        await _roomsApi.CreateRoomTagAsync(new CreateTagRequestDto("date paging tag"), TestContext.Current.CancellationToken);
        await _roomsApi.AddRoomTagsAsync(rooms[0].Id, new BatchTagsRequestDto(["date paging tag"]), TestContext.Current.CancellationToken);

        var page = (await ReadAsync("DateAndTime", SortOrder.Descending, 20)).Folders.OfType<FolderDto>().ToList();

        page.Where(f => f.Pinned == true).Select(f => f.Id).Should().BeEquivalentTo([rooms[4].Id, rooms[1].Id]);
        page.Single(f => f.Id == rooms[0].Id).Tags.Should().Equal("date paging tag");
        page.Where(f => f.Id != rooms[0].Id).Should().OnlyContain(f => f.Tags == null || f.Tags.Count == 0);
    }
}
