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
/// GET /files/rooms with <c>matchAllTags</c> in the sections other than the active rooms, and with a text filter. Any, Archive and Forms are read by the DocSpace owner and by a member of the rooms: the two come through different queries. The active rooms are in <see cref="RoomsFolderFilterTests"/>. The length limit of <c>tags</c> and its empty array are here too.
/// </summary>
/// <remarks>
/// The parameter is not in the SDK until the SDKs are regenerated, so the listings that send it are read through <see cref="RawApiClient"/>.
/// </remarks>
[Trait("Category", "Rooms")]
public class RoomsFolderMatchAllTagsTests(
    AspireAppFixture fixture)
    : RoomsFolderTestBase(fixture)
{
    /// <summary>The AI rooms section needs an AI profile on the portal.</summary>
    protected override bool PlantsAiProfile => true;

    [Theory]
    [InlineData(SearchArea.Any, RoomType.CustomRoom, false)]
    [InlineData(SearchArea.Any, RoomType.CustomRoom, true)]
    [InlineData(SearchArea.AiHub, RoomType.InstructionsRoom, false)]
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
    public async Task GetRoomsFolder_MatchAllTagsInPrivateRooms_ReturnsOnlyRoomsCarryingEveryTag()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        await _privacyRoomApi.SetKeysAsync(
            new EncryptionKeyRequestDto(Guid.Empty, $"pk-{Guid.NewGuid():N}", $"prv-{Guid.NewGuid():N}"), TestContext.Current.CancellationToken);
        var (tagA, tagB) = NewTags();
        var withA = await CreateRoom(new CreateRoomRequestDto("Autotest Private A only", roomType: RoomType.CustomRoom, @private: true, tags: [tagA]));
        var withBoth = await CreateRoom(new CreateRoomRequestDto("Autotest Private A and B", roomType: RoomType.CustomRoom, @private: true, tags: [tagA, tagB]));

        // Act
        var any = await ListRoomIdsAsync(SearchArea.PrivateRooms, [tagA, tagB], matchAllTags: false);
        var all = await ListRoomIdsAsync(SearchArea.PrivateRooms, [tagA, tagB], matchAllTags: true);

        // Assert
        any.Should().BeEquivalentTo([withA.Id, withBoth.Id]);
        all.Should().BeEquivalentTo([withBoth.Id]);
    }

    [Fact]
    public async Task GetRoomsFolder_MatchAllTagsWithText_ReturnsOnlyRoomsMatchingBoth()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var (tagA, tagB) = NewTags();
        var word = "Autotest" + Guid.NewGuid().ToString("N")[..10];
        var withA = await CreateRoom(new CreateRoomRequestDto($"{word} A only", roomType: RoomType.CustomRoom, tags: [tagA]));
        var withBoth = await CreateRoom(new CreateRoomRequestDto($"{word} A and B", roomType: RoomType.CustomRoom, tags: [tagA, tagB]));
        await CreateRoom(new CreateRoomRequestDto("Autotest Another title", roomType: RoomType.CustomRoom, tags: [tagA, tagB]));

        // Act: the index is written after the rooms are created, so the any-match listing is read until it has both
        var any = await PollAsync(() => ListRoomIdsAsync(SearchArea.Active, [tagA, tagB], matchAllTags: false, text: word), ids => ids.Count == 2);
        var all = await ListRoomIdsAsync(SearchArea.Active, [tagA, tagB], matchAllTags: true, text: word);

        // Assert
        any.Should().BeEquivalentTo([withA.Id, withBoth.Id]);
        all.Should().BeEquivalentTo([withBoth.Id]);
    }

    [Theory]
    [InlineData(SearchArea.Templates, RoomType.CustomRoom)]
    [InlineData(SearchArea.FormTemplates, RoomType.FillingFormsRoom)]
    public async Task GetRoomsFolder_MatchAllTagsInTemplates_ReturnsOnlyTemplatesCarryingEveryTag(SearchArea searchArea, RoomType roomType)
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var (tagA, tagB) = NewTags();
        var room = await CreateRoom(new CreateRoomRequestDto("Autotest Template Source", roomType: roomType));
        var withA = await CreateTemplateAsync(room.Id, "Autotest Template A", [tagA]);
        var withBoth = await CreateTemplateAsync(room.Id, "Autotest Template A and B", [tagA, tagB]);

        // Act
        var any = await ListRoomIdsAsync(searchArea, [tagA, tagB], matchAllTags: false);
        var all = await ListRoomIdsAsync(searchArea, [tagA, tagB], matchAllTags: true);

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

    [Theory]
    [InlineData(100, true, false)]
    [InlineData(101, true, false)]
    [InlineData(100, false, true)]
    [InlineData(101, false, true)]
    public async Task GetRoomsFolder_TagsFilterLength_CountsRepeatedNamesAndAppliesWithWithoutTags(int count, bool repeatedName, bool withoutTags)
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var tags = JsonSerializer.Serialize(Enumerable.Range(0, count).Select(i => repeatedName ? "AutotestTag" : $"AutotestTag{i}"));

        // Act
        var list = () => _roomsApi.GetRoomsFolderAsync(tags: tags, withoutTags: withoutTags, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        if (count > 100)
        {
            (await list.Should().ThrowAsync<ApiException>()).Which.ErrorCode.Should().Be(400);
        }
        else
        {
            await list.Should().NotThrowAsync();
        }
    }

    /// <remarks>The longest filter the call accepts, with names the portal has: the database is asked for each of them.</remarks>
    [Fact]
    public async Task GetRoomsFolder_MatchAllTagsOf100Names_ReturnsOnlyTheRoomCarryingAll()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var prefix = "Autotest" + Guid.NewGuid().ToString()[..8];
        var names = Enumerable.Range(0, 100).Select(i => $"{prefix}-{i}").ToArray();
        var withAll = await CreateRoom(new CreateRoomRequestDto("Autotest 100 tags", roomType: RoomType.CustomRoom, tags: [.. names]));
        var withoutTheLast = await CreateRoom(new CreateRoomRequestDto("Autotest 99 tags", roomType: RoomType.CustomRoom, tags: [.. names.SkipLast(1)]));

        // Act
        var any = await ListRoomIdsAsync(SearchArea.Active, names, matchAllTags: false);
        var all = await ListRoomIdsAsync(SearchArea.Active, names, matchAllTags: true);

        // Assert
        any.Should().BeEquivalentTo([withAll.Id, withoutTheLast.Id]);
        all.Should().BeEquivalentTo([withAll.Id]);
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
        var anyMatch = (await _roomsApi.GetRoomsFolderAsync(tags: "[]", cancellationToken: TestContext.Current.CancellationToken)).Response;
        var allMatch = await ListRoomIdsAsync(SearchArea.Active, [], matchAllTags: true);

        // Assert
        anyMatch.Folders.OfType<FolderDto>().Select(f => f.Id).Should().Contain([tagged.Id, untagged.Id]);
        allMatch.Should().Contain([tagged.Id, untagged.Id]);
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

    private async Task<List<int>> ListRoomIdsAsync(SearchArea searchArea, string[] tags, bool matchAllTags, string text = "")
    {
        var raw = new RawApiClient(_filesClient);
        var route = $"api/2.0/files/rooms?searchArea={searchArea}&tags={Uri.EscapeDataString(JsonSerializer.Serialize(tags))}&matchAllTags={(matchAllTags ? "true" : "false")}&count=100&filterValue={Uri.EscapeDataString(text)}";
        using var response = await raw.GetAsync(route, TestContext.Current.CancellationToken);

        var content = await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        return content.GetProperty("folders").EnumerateArray().Select(f => f.GetProperty("id").GetInt32()).ToList();
    }
}
