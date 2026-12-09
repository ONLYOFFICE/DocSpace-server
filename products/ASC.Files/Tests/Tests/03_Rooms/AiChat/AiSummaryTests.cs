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


namespace ASC.Files.Tests.Tests._03_Rooms.AiChat;

/// <summary>
/// The `aiSummary` of an AI agent in the rooms list of the AI Chat section, in the section of `GET api/2.0/files/@root`
/// and in `GET api/2.0/files/rooms/{id}`: its own chat model and its linked skill sets and knowledge bases. The
/// suite has no AI gateway: the model comes from the profile planted in the database. A knowledge base cannot be
/// created on this stack, which has no vectorization, so the linked rooms are skill sets and the knowledge
/// list is checked to stay empty.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiChat")]
public class AiSummaryTests(AspireAppFixture fixture) : AiChatTestBase(fixture)
{
    [Fact]
    public async Task RoomsList_Agent_CarriesModelAndLinkedRoomsSortedByTitle()
    {
        // Arrange
        var agentId = (await CreateSectionRoomAsync(RoomType.AiAgent)).Id;
        var beta = (await CreateSectionRoomAsync(RoomType.SkillSet, "Beta skills")).Id;
        var alpha = (await CreateSectionRoomAsync(RoomType.SkillSet, "alpha skills")).Id;
        await LinkAsync(agentId, beta, alpha);
        await SetModelAsync(agentId);

        // Act
        var summary = SummaryOf(await GetAiChatFoldersAsync(), agentId);

        // Assert
        summary.Model.ProfileId.Should().Be(PlantedAiProfileId);
        summary.Model.Name.Should().Be("test");
        RoomsOf(summary.SkillSets).Should().Equal((alpha, "alpha skills"), (beta, "Beta skills"));
        summary.KnowledgeBases.Should().BeEmpty();
    }

    [Fact]
    public async Task RoomInfo_Agent_CarriesTheSameSummaryAsTheList()
    {
        // Arrange
        var agentId = (await CreateSectionRoomAsync(RoomType.AiAgent)).Id;
        var skills = (await CreateSectionRoomAsync(RoomType.SkillSet, "Skills")).Id;
        await LinkAsync(agentId, skills);
        await SetModelAsync(agentId);

        // Act
        var summary = (await GetRoomInfoAsync(agentId)).AiSummary;

        // Assert
        summary.Model.ProfileId.Should().Be(PlantedAiProfileId);
        RoomsOf(summary.SkillSets).Should().Equal((skills, "Skills"));
        summary.KnowledgeBases.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateRoom_Agent_CarriesAnEmptySummary()
    {
        // Act
        var agent = await CreateSectionRoomAsync(RoomType.AiAgent);

        // Assert
        agent.AiSummary.Should().NotBeNull();
        agent.AiSummary.Model.Should().BeNull();
        agent.AiSummary.SkillSets.Should().BeEmpty();
        agent.AiSummary.KnowledgeBases.Should().BeEmpty();
    }

    [Fact]
    public async Task FolderContent_Agent_CurrentCarriesSummary()
    {
        // Arrange
        var agentId = (await CreateSectionRoomAsync(RoomType.AiAgent)).Id;
        var skills = (await CreateSectionRoomAsync(RoomType.SkillSet, "Skills")).Id;
        await LinkAsync(agentId, skills);

        // Act
        var content = (await _foldersApi.GetFolderByFolderIdAsync(agentId, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        RoomsOf(content.Current.AiSummary.SkillSets).Should().Equal((skills, "Skills"));
    }

    [Fact]
    public async Task RoomsList_LinkedRoomsWithTheSameTitle_SortedById()
    {
        // Arrange
        var agentId = (await CreateSectionRoomAsync(RoomType.AiAgent)).Id;
        var first = (await CreateSectionRoomAsync(RoomType.SkillSet, "Skills")).Id;
        var second = (await CreateSectionRoomAsync(RoomType.SkillSet, "Skills")).Id;
        await LinkAsync(agentId, second, first);

        // Act
        var summary = SummaryOf(await GetAiChatFoldersAsync(), agentId);

        // Assert
        summary.SkillSets.Select(r => r.Id).Should().Equal(Math.Min(first, second), Math.Max(first, second));
    }

    [Fact]
    public async Task RoomsList_AgentWithoutOwnModelOrLinks_HasNullModelAndEmptyLists()
    {
        // Arrange
        var agentId = (await CreateSectionRoomAsync(RoomType.AiAgent)).Id;

        // Act
        var summary = SummaryOf(await GetAiChatFoldersAsync(), agentId);

        // Assert
        summary.Model.Should().BeNull();
        summary.SkillSets.Should().BeEmpty();
        summary.KnowledgeBases.Should().BeEmpty();
    }

    [Fact]
    public async Task RoomsList_TwoAgents_EachCarriesItsOwnSummary()
    {
        // Arrange
        var withModel = (await CreateSectionRoomAsync(RoomType.AiAgent)).Id;
        var withRoom = (await CreateSectionRoomAsync(RoomType.AiAgent)).Id;
        var skills = (await CreateSectionRoomAsync(RoomType.SkillSet, "Skills")).Id;
        await LinkAsync(withRoom, skills);
        await SetModelAsync(withModel);

        // Act
        var folders = await GetAiChatFoldersAsync();

        // Assert
        var first = SummaryOf(folders, withModel);
        first.Model.ProfileId.Should().Be(PlantedAiProfileId);
        first.SkillSets.Should().BeEmpty();

        var second = SummaryOf(folders, withRoom);
        second.Model.Should().BeNull();
        RoomsOf(second.SkillSets).Should().Equal((skills, "Skills"));
    }

    [Fact]
    public async Task RoomsList_AgentMember_SeesTheLinkedRooms()
    {
        // Arrange
        var agentId = (await CreateSectionRoomAsync(RoomType.AiAgent)).Id;
        var skills = (await CreateSectionRoomAsync(RoomType.SkillSet, "Skills")).Id;
        await LinkAsync(agentId, skills);
        var member = await InviteContact(EmployeeType.User);
        await ShareRoomAsync(agentId, member.Id, FileShare.ContentCreator);

        await _filesClient.Authenticate(member);

        // Act
        var summary = SummaryOf(await GetAiChatFoldersAsync(), agentId);

        // Assert
        RoomsOf(summary.SkillSets).Should().Equal((skills, "Skills"));
    }

    [Fact]
    public async Task RootFolders_AiChatSection_AgentCarriesSummary()
    {
        // Arrange
        var agentId = (await CreateSectionRoomAsync(RoomType.AiAgent)).Id;
        var skills = (await CreateSectionRoomAsync(RoomType.SkillSet, "Skills")).Id;
        await LinkAsync(agentId, skills);

        // Act
        var section = await GetRootAiChatSectionAsync();

        // Assert
        var summary = SummaryOf([.. section.Folders.OfType<FolderDto>()], agentId);
        RoomsOf(summary.SkillSets).Should().Equal((skills, "Skills"));
    }

    [Fact]
    public async Task RoomsList_SkillSet_HasNoSummary()
    {
        // Arrange
        var roomId = (await CreateSectionRoomAsync(RoomType.SkillSet)).Id;

        // Act
        var folders = await GetAiChatFoldersAsync();

        // Assert
        folders.Single(f => f.Id == roomId).AiSummary.Should().BeNull();
    }

    private Task SetModelAsync(int agentId)
    {
        return _roomsAiApi.SetAgentModelAsync(agentId, new UpdateAiAgentModelRequest(PlantedAiProfileId), TestContext.Current.CancellationToken);
    }

    private static AiSummaryDto SummaryOf(List<FolderDto> folders, int agentId)
    {
        var summary = folders.Single(f => f.Id == agentId).AiSummary;
        summary.Should().NotBeNull();

        return summary;
    }

    private static List<(int Id, string Title)> RoomsOf(List<AiSummaryRoomDto> rooms)
    {
        return [.. rooms.Select(r => (r.Id, r.Title))];
    }
}
