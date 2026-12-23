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
/// GET /files/rooms with <c>matchAllTags</c> in the sections other than the active rooms, each read by the DocSpace owner and by a member of the rooms: the two come through different queries. The active rooms are in <see cref="RoomsFolderFilterTests"/>. The length limit of <c>tags</c> and its empty array are here too.
/// </summary>
/// <remarks>
/// The parameter is not in the SDK until the SDKs are regenerated, so the listing is read through <see cref="RawApiClient"/>.
/// </remarks>
[Trait("Category", "Rooms")]
public class RoomsFolderMatchAllTagsTests(
    AspireAppFixture fixture)
    : RoomsFolderTestBase(fixture)
{
    [Theory]
    [InlineData(SearchArea.Archive, RoomType.CustomRoom, false)]
    [InlineData(SearchArea.Archive, RoomType.CustomRoom, true)]
    [InlineData(SearchArea.Forms, RoomType.FillingFormsRoom, false)]
    [InlineData(SearchArea.Forms, RoomType.FillingFormsRoom, true)]
    public async Task GetRoomsFolder_MatchAllTagsInSection_ReturnsOnlyRoomsCarryingEveryTag(SearchArea searchArea, RoomType roomType, bool asMember)
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var (tagA, tagB) = NewTags();
        var withA = await CreateRoom(new CreateRoomRequestDto("Autotest A only", roomType: roomType, tags: [tagA]));
        var withBoth = await CreateRoom(new CreateRoomRequestDto("Autotest A and B", roomType: roomType, tags: [tagA, tagB]));

        var reader = Owner;
        if (asMember)
        {
            reader = await InviteContact(EmployeeType.User);
            var access = roomType == RoomType.FillingFormsRoom ? FileShare.FillForms : FileShare.Read;
            await InviteToRoom(withA.Id, reader, access);
            await InviteToRoom(withBoth.Id, reader, access);
        }

        if (searchArea == SearchArea.Archive)
        {
            await ArchiveRoom(withA.Id);
            await ArchiveRoom(withBoth.Id);
        }

        await _filesClient.Authenticate(reader);

        // Act
        var any = await ListRoomIdsAsync(searchArea, [tagA, tagB], matchAllTags: false);
        var all = await ListRoomIdsAsync(searchArea, [tagA, tagB], matchAllTags: true);

        // Assert
        any.Should().BeEquivalentTo([withA.Id, withBoth.Id]);
        all.Should().BeEquivalentTo([withBoth.Id]);
    }

    [Fact]
    public async Task GetRoomsFolder_MatchAllTagsInTemplates_ReturnsOnlyTemplatesCarryingEveryTag()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var (tagA, tagB) = NewTags();
        var room = await CreateCustomRoom("Autotest Template Source");
        var withA = await CreateTemplateAsync(room.Id, "Autotest Template A", [tagA]);
        var withBoth = await CreateTemplateAsync(room.Id, "Autotest Template A and B", [tagA, tagB]);

        // Act
        var any = await ListRoomIdsAsync(SearchArea.Templates, [tagA, tagB], matchAllTags: false);
        var all = await ListRoomIdsAsync(SearchArea.Templates, [tagA, tagB], matchAllTags: true);

        // Assert
        any.Should().BeEquivalentTo([withA, withBoth]);
        all.Should().BeEquivalentTo([withBoth]);
    }

    [Theory]
    [InlineData(100, false)]
    [InlineData(100, true)]
    [InlineData(101, false)]
    [InlineData(101, true)]
    public async Task GetRoomsFolder_TagsFilterLength_IsLimitedTo100Names(int count, bool matchAllTags)
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var tags = JsonSerializer.Serialize(Enumerable.Range(0, count).Select(i => $"AutotestTag{i}"));
        var raw = new RawApiClient(_filesClient);

        // Act
        using var response = await raw.GetAsync(
            $"api/2.0/files/rooms?tags={Uri.EscapeDataString(tags)}&matchAllTags={(matchAllTags ? "true" : "false")}", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(count > 100 ? HttpStatusCode.BadRequest : HttpStatusCode.OK);
    }

    [Fact]
    public async Task GetRoomsFolder_EmptyTagsArray_FiltersNothing()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var (tagA, _) = NewTags();
        var tagged = await CreateRoom(new CreateRoomRequestDto("Autotest Tagged", roomType: RoomType.CustomRoom, tags: [tagA]));
        var untagged = await CreateCustomRoom("Autotest Untagged");

        // Act
        var ids = await ListRoomIdsAsync(SearchArea.Active, [], matchAllTags: true);

        // Assert
        ids.Should().Contain([tagged.Id, untagged.Id]);
    }

    private static (string TagA, string TagB) NewTags()
    {
        return ("AutotestAllA" + Guid.NewGuid().ToString()[..8], "AutotestAllB" + Guid.NewGuid().ToString()[..8]);
    }

    private async Task<int> CreateTemplateAsync(int roomId, string title, List<string> tags)
    {
        await _roomsApi.CreateRoomTemplateAsync(new RoomTemplateDto(roomId, title, tags: tags), TestContext.Current.CancellationToken);

        return await WaitForRoomTemplate();
    }

    private async Task<List<int>> ListRoomIdsAsync(SearchArea searchArea, string[] tags, bool matchAllTags)
    {
        var raw = new RawApiClient(_filesClient);
        var route = $"api/2.0/files/rooms?searchArea={searchArea}&tags={Uri.EscapeDataString(JsonSerializer.Serialize(tags))}&matchAllTags={(matchAllTags ? "true" : "false")}&count=100";
        using var response = await raw.GetAsync(route, TestContext.Current.CancellationToken);

        var content = await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        return content.GetProperty("folders").EnumerateArray().Select(f => f.GetProperty("id").GetInt32()).ToList();
    }
}
