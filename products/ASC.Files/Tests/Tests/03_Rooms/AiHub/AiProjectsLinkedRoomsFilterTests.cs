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


namespace ASC.Files.Tests.Tests._03_Rooms.AiHub;

/// <summary>
/// The <c>linkedRoomIds</c> filter of <c>GET api/2.0/files/rooms</c> in the AI section. Before bug 85614 the listing
/// had no way to keep the AI projects by the rooms they use; the parameter was added to filter them. The pinned SDK
/// does not know the parameter yet, so the filtered section is read over raw HTTP; the rooms are created and linked
/// through the SDK. A Knowledge room needs vectorization, which the test environment does not have, so the linked
/// rooms here are Instructions rooms.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
[Trait("Bug", "85614")]
public class AiProjectsLinkedRoomsFilterTests(AspireAppFixture fixture) : AiHubTestBase(fixture)
{
    private const int MaxLinkedRoomIds = 40;

    [Fact]
    public async Task GetRoomsFolder_LinkedToOneRoom_ListsOnlyTheProjectsLinkedToIt()
    {
        // Arrange
        var first = await CreateSkillSetAsync();
        var second = await CreateSkillSetAsync();
        var linkedToFirst = await CreateAgentAsync();
        var linkedToSecond = await CreateAgentAsync();
        var notLinked = await CreateAgentAsync();
        await LinkAsync(linkedToFirst, first);
        await LinkAsync(linkedToSecond, second);

        // Act
        var all = await GetAiHubFoldersAsync();
        var filtered = await GetAiHubSectionAsync(LinkedRoomsQuery(first));

        // Assert
        all.Select(f => f.Id).Should().Contain([first, second, linkedToFirst, linkedToSecond, notLinked]);
        IdsOf(filtered).Should().Equal(linkedToFirst);
        filtered.GetProperty("total").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task GetRoomsFolder_LinkedToTwoRooms_ListsOnlyTheProjectsLinkedToBoth()
    {
        // Arrange
        var first = await CreateSkillSetAsync();
        var second = await CreateSkillSetAsync();
        var linkedToBoth = await CreateAgentAsync();
        var linkedToFirst = await CreateAgentAsync();
        var linkedToSecond = await CreateAgentAsync();
        await LinkAsync(linkedToBoth, first, second);
        await LinkAsync(linkedToFirst, first);
        await LinkAsync(linkedToSecond, second);

        // Act
        var byFirst = await GetAiHubSectionAsync(LinkedRoomsQuery(first));
        var byBoth = await GetAiHubSectionAsync(LinkedRoomsQuery(first, second));

        // Assert
        IdsOf(byFirst).Should().BeEquivalentTo([linkedToBoth, linkedToFirst]);
        IdsOf(byBoth).Should().Equal(linkedToBoth);
        byBoth.GetProperty("total").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task GetRoomsFolder_SameRoomTwice_CountsItOnce()
    {
        // Arrange
        var room = await CreateSkillSetAsync();
        var projectId = await CreateAgentAsync();
        await LinkAsync(projectId, room);

        // Act
        var filtered = await GetAiHubSectionAsync(LinkedRoomsQuery(room, room));

        // Assert
        IdsOf(filtered).Should().Equal(projectId);
    }

    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task GetRoomsFolder_IdThatIsNoRoom_ListsNothing(int id)
    {
        // Arrange
        var room = await CreateSkillSetAsync();
        var projectId = await CreateAgentAsync();
        await LinkAsync(projectId, room);

        // Act
        var byRoom = await GetAiHubSectionAsync(LinkedRoomsQuery(room));
        var byId = await GetAiHubSectionAsync(LinkedRoomsQuery(id));

        // Assert
        IdsOf(byRoom).Should().Equal(projectId);
        IdsOf(byId).Should().BeEmpty();
        byId.GetProperty("total").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task GetRoomsFolder_IdOfAProjectOrACustomRoom_ListsNothing()
    {
        // Arrange
        var room = await CreateSkillSetAsync();
        var projectId = await CreateAgentAsync();
        await LinkAsync(projectId, room);
        var customRoom = (await CreateSectionRoomAsync(RoomType.CustomRoom)).Id;

        // Act
        var byProject = await GetAiHubSectionAsync(LinkedRoomsQuery(projectId));
        var byCustomRoom = await GetAiHubSectionAsync(LinkedRoomsQuery(customRoom));

        // Assert
        IdsOf(byProject).Should().BeEmpty();
        byProject.GetProperty("total").GetInt32().Should().Be(0);
        IdsOf(byCustomRoom).Should().BeEmpty();
        byCustomRoom.GetProperty("total").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task GetRoomsFolder_UnlinkedRoomNextToALinkedOne_ListsNothing()
    {
        // Arrange
        var linked = await CreateSkillSetAsync();
        var unlinked = await CreateSkillSetAsync();
        var projectId = await CreateAgentAsync();
        await LinkAsync(projectId, linked);

        // Act
        var byLinked = await GetAiHubSectionAsync(LinkedRoomsQuery(linked));
        var byBoth = await GetAiHubSectionAsync(LinkedRoomsQuery(linked, unlinked));

        // Assert
        IdsOf(byLinked).Should().Equal(projectId);
        IdsOf(byBoth).Should().BeEmpty();
        byBoth.GetProperty("total").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task GetRoomsFolder_UserInOneOfTwoLinkedProjects_ListsOnlyThatProject()
    {
        // Arrange
        var room = await CreateSkillSetAsync();
        var ownProject = await CreateAgentAsync();
        var otherProject = await CreateAgentAsync();
        await LinkAsync(ownProject, room);
        await LinkAsync(otherProject, room);
        var user = await InviteContact(EmployeeType.User);
        await ShareRoomAsync(ownProject, user.Id, FileShare.ContentCreator);

        var byOwner = await GetAiHubSectionAsync(LinkedRoomsQuery(room));
        await _filesClient.Authenticate(user);

        // Act
        var byUser = await GetAiHubSectionAsync(LinkedRoomsQuery(room));

        // Assert
        IdsOf(byOwner).Should().BeEquivalentTo([ownProject, otherProject]);
        IdsOf(byUser).Should().Equal(ownProject);
        byUser.GetProperty("total").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task GetRoomsFolder_RoomUnlinked_ProjectLeavesTheFilter()
    {
        // Arrange
        var room = await CreateSkillSetAsync();
        var projectId = await CreateAgentAsync();
        await LinkAsync(projectId, room);
        var beforeUnlink = await GetAiHubSectionAsync(LinkedRoomsQuery(room));

        // Act
        await UnlinkAsync(projectId, room);
        var afterUnlink = await GetAiHubSectionAsync(LinkedRoomsQuery(room));

        // Assert
        IdsOf(beforeUnlink).Should().Equal(projectId);
        IdsOf(afterUnlink).Should().BeEmpty();
    }

    [Fact]
    public async Task GetRoomsFolder_MostIdsAllowed_Returns200()
    {
        // Arrange
        var ids = Enumerable.Range(int.MaxValue - MaxLinkedRoomIds + 1, MaxLinkedRoomIds).ToArray();

        // Act
        using var response = await GetRoomsResponseAsync("searchArea=AiHub" + LinkedRoomsQuery(ids));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GetRoomsFolder_OneIdOverTheLimit_Returns400()
    {
        // Arrange
        var ids = Enumerable.Range(int.MaxValue - MaxLinkedRoomIds, MaxLinkedRoomIds + 1).ToArray();

        // Act
        using var response = await GetRoomsResponseAsync("searchArea=AiHub" + LinkedRoomsQuery(ids));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetRoomsFolder_EmptyId_Returns400()
    {
        // Act
        using var response = await GetRoomsResponseAsync("searchArea=AiHub&linkedRoomIds=");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("")]
    [InlineData("searchArea=Active")]
    [InlineData("searchArea=Archive")]
    [InlineData("searchArea=Any")]
    public async Task GetRoomsFolder_OutsideTheAiSection_Returns400(string searchArea)
    {
        // Arrange
        var room = await CreateSkillSetAsync();
        var projectId = await CreateAgentAsync();
        await LinkAsync(projectId, room);

        // Act
        using var response = await GetRoomsResponseAsync(searchArea + LinkedRoomsQuery(room));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private async Task<int> CreateSkillSetAsync()
    {
        return (await CreateSectionRoomAsync(RoomType.InstructionsRoom)).Id;
    }

    private async Task<int> CreateAgentAsync()
    {
        return (await CreateSectionRoomAsync(RoomType.AiProjectRoom)).Id;
    }

    private Task<HttpResponseMessage> GetRoomsResponseAsync(string query)
    {
        return Files.GetAsync($"api/2.0/files/rooms?{query}", TestContext.Current.CancellationToken);
    }

    private static string LinkedRoomsQuery(params int[] roomIds)
    {
        return string.Concat(roomIds.Select(id => $"&linkedRoomIds={id}"));
    }
}
