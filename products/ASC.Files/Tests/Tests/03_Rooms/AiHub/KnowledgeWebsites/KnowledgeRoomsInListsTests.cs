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

namespace ASC.Files.Tests.Tests._03_Rooms.AiHub.KnowledgeWebsites;

/// <summary>
/// The fields only the rooms of the AI rooms section carry (<c>websitesCount</c>, <c>vectorizationStatus</c>,
/// <c>linkedProjectsCount</c>, <c>aiSummary</c>) in the lists of rooms other than the section itself: a room group, the
/// answers of the two quota calls and the subfolders of Favorites. Each room of a list carries its own values, which the
/// server reads for the whole list at once. The rooms are read from the raw answer: the pinned SDK predates
/// <c>websitesCount</c>.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeRoomsInListsTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    private const int Completed = 1;
    private const int Failed = 2;
    private const long CustomQuota = 100 * 1024 * 1024;

    [Theory]
    [InlineData("")]
    [InlineData("/{id}")]
    public async Task RoomGroup_KnowledgeRooms_EachCarriesItsOwnValues(string path)
    {
        var (one, two) = await CreateRoomsAsync();
        var groupId = await CreateGroupAsync(one.Id, two.Id);

        using var response = await Files.GetAsync($"api/2.0/files/group{path.Replace("{id}", groupId.ToString())}", TestContext.Current.CancellationToken);
        var answer = await Files.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);
        var group = answer.ValueKind == JsonValueKind.Array ? answer.EnumerateArray().Single() : answer;

        ValuesOf(group.GetProperty("rooms")).Should().BeEquivalentTo([one, two]);
    }

    [Fact]
    public async Task RoomGroup_Projects_EachCarriesItsOwnKnowledgeBase()
    {
        await SetUpWebsitesAsync();
        var oneRoomId = await CreateKnowledgeRoomAsync();
        var twoRoomId = await CreateKnowledgeRoomAsync();
        var oneId = await CreateProjectAsync();
        var twoId = await CreateProjectAsync();
        await LinkAsync(oneId, oneRoomId);
        await LinkAsync(twoId, twoRoomId);
        var groupId = await CreateGroupAsync(oneId, twoId);

        using var response = await Files.GetAsync($"api/2.0/files/group/{groupId}", TestContext.Current.CancellationToken);
        var group = await Files.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        group.GetProperty("rooms").EnumerateArray()
            .Select(r => (r.GetProperty("id").GetInt32(), r.GetProperty("aiSummary").GetProperty("knowledgeBases").EnumerateArray().Single().GetProperty("id").GetInt32()))
            .Should().BeEquivalentTo([(oneId, oneRoomId), (twoId, twoRoomId)]);
    }

    [Theory]
    [InlineData("roomquota")]
    [InlineData("resetquota")]
    public async Task RoomsQuota_KnowledgeRooms_AnsweredInTheOrderOfTheRequestWithTheirOwnValues(string route)
    {
        var (one, two) = await CreateRoomsAsync();
        await TurnAgentQuotaOnAsync();

        using var response = await Files.PutAsync($"api/2.0/files/rooms/{route}", new { roomIds = new[] { two.Id, one.Id }, quota = CustomQuota }, TestContext.Current.CancellationToken);
        var rooms = await Files.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        ValuesOf(rooms).Should().Equal(two, one);
        rooms.EnumerateArray().Select(r => r.GetProperty("isCustomQuota").GetBoolean()).Should().AllBeEquivalentTo(route == "roomquota");
    }

    [Fact]
    public async Task SubfoldersOfFavorites_KnowledgeRooms_EachCarriesItsOwnValues()
    {
        var (one, two) = await CreateRoomsAsync();
        await _filesOperationsApi.AddFavoritesAsync(
            new BaseBatchRequestDto { FolderIds = [new(one.Id), new(two.Id)] }, TestContext.Current.CancellationToken);
        var favoritesId = (await _foldersApi.GetFavoritesFolderAsync(cancellationToken: TestContext.Current.CancellationToken)).Response.Current.Id;

        var rooms = await PollSubfoldersAsync(favoritesId, subfolders => subfolders.Count == 2);

        rooms.Should().BeEquivalentTo([one, two]);
    }

    /// <summary>Two Knowledge rooms that differ in every value a list reads for them.</summary>
    private async Task<(RoomValues One, RoomValues Two)> CreateRoomsAsync()
    {
        await SetUpWebsitesAsync();
        var oneId = await CreateKnowledgeRoomAsync();
        var twoId = await CreateKnowledgeRoomAsync();

        await InsertWebsiteAsync(oneId, "https://203.0.113.1/a", Owner.Id, Completed);
        await InsertWebsiteAsync(twoId, "https://203.0.113.1/a", Owner.Id, Completed);
        await InsertWebsiteAsync(twoId, "https://203.0.113.1/b", Owner.Id, Failed);
        await LinkAsync(await CreateProjectAsync(), oneId);

        return (new RoomValues(oneId, 1, Completed, 1), new RoomValues(twoId, 2, Failed, 0));
    }

    private async Task<int> CreateGroupAsync(params int[] roomIds)
    {
        var group = await _roomGroupsApi.AddRoomGroupAsync(
            new RoomGroupRequestDto("Autotest AI rooms", "star", [.. roomIds.Select(id => new DuplicateRequestDtoAllOfFileIds(id))]),
            cancellationToken: TestContext.Current.CancellationToken);

        return group.Response.Id;
    }

    private async Task TurnAgentQuotaOnAsync()
    {
        await _webApiClient.Authenticate(Owner);
        await _settingsQuotaApi.SaveAiAgentQuotaSettingsAsync(
            new QuotaSettingsRequestDto(true, new QuotaSettingsRequestDtoDefaultQuota(300 * 1024 * 1024)), TestContext.Current.CancellationToken);
    }

    private async Task<List<RoomValues>> PollSubfoldersAsync(int folderId, Func<List<RoomValues>, bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);

        while (true)
        {
            using var response = await Files.GetAsync($"api/2.0/files/{folderId}/subfolders", TestContext.Current.CancellationToken);
            var subfolders = ValuesOf(await Files.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken));

            if (until(subfolders) || DateTime.UtcNow >= deadline)
            {
                return subfolders;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }

    private static List<RoomValues> ValuesOf(JsonElement rooms)
    {
        return
        [
            .. rooms.EnumerateArray().Select(r => new RoomValues(
                r.GetProperty("id").GetInt32(),
                r.GetProperty("websitesCount").GetInt32(),
                r.GetProperty("vectorizationStatus").GetInt32(),
                r.GetProperty("linkedProjectsCount").GetInt32()))
        ];
    }

    private sealed record RoomValues(int Id, int WebsitesCount, int VectorizationStatus, int LinkedProjectsCount);
}
