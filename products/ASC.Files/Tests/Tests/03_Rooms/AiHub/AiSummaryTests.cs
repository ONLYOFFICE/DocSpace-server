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
/// The `aiSummary` of an AI project in the rooms list of the AI rooms section, in the section of `GET api/2.0/files/@root`
/// and in `GET api/2.0/files/rooms/{id}`: its own chat model and its linked Instructions and Knowledge rooms. The
/// suite has no AI gateway: the model comes from the profile planted in the database. A Knowledge room cannot be
/// created on this stack, which has no vectorization, so the linked rooms are Instructions rooms and the Knowledge
/// list is checked to stay empty.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class AiSummaryTests(AspireAppFixture fixture) : AiHubTestBase(fixture)
{
    [Fact]
    public async Task RoomsList_Project_CarriesModelAndLinkedRoomsSortedByTitle()
    {
        // Arrange
        var projectId = (await CreateSectionRoomAsync(RoomType.AiProjectRoom)).Id;
        var beta = (await CreateSectionRoomAsync(RoomType.InstructionsRoom, "Beta skills")).Id;
        var alpha = (await CreateSectionRoomAsync(RoomType.InstructionsRoom, "alpha skills")).Id;
        await LinkAsync(projectId, beta, alpha);
        await SetModelAsync(projectId);

        // Act
        var summary = SummaryOf(await GetAiHubFoldersAsync(), projectId);

        // Assert
        summary.Model.ProfileId.Should().Be(PlantedAiProfileId);
        summary.Model.Name.Should().Be("test");
        RoomsOf(summary.SkillSets).Should().Equal((alpha, "alpha skills"), (beta, "Beta skills"));
        summary.KnowledgeBases.Should().BeEmpty();
    }

    [Fact]
    public async Task RoomInfo_Project_CarriesTheSameSummaryAsTheList()
    {
        // Arrange
        var projectId = (await CreateSectionRoomAsync(RoomType.AiProjectRoom)).Id;
        var skills = (await CreateSectionRoomAsync(RoomType.InstructionsRoom, "Skills")).Id;
        await LinkAsync(projectId, skills);
        await SetModelAsync(projectId);

        // Act
        var summary = (await GetRoomInfoAsync(projectId)).AiSummary;

        // Assert
        summary.Model.ProfileId.Should().Be(PlantedAiProfileId);
        RoomsOf(summary.SkillSets).Should().Equal((skills, "Skills"));
        summary.KnowledgeBases.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateRoom_Project_CarriesAnEmptySummary()
    {
        // Act
        var project = await CreateSectionRoomAsync(RoomType.AiProjectRoom);

        // Assert
        project.AiSummary.Should().NotBeNull();
        project.AiSummary.Model.Should().BeNull();
        project.AiSummary.SkillSets.Should().BeEmpty();
        project.AiSummary.KnowledgeBases.Should().BeEmpty();
    }

    [Fact]
    public async Task FolderContent_Project_CurrentCarriesSummary()
    {
        // Arrange
        var projectId = (await CreateSectionRoomAsync(RoomType.AiProjectRoom)).Id;
        var skills = (await CreateSectionRoomAsync(RoomType.InstructionsRoom, "Skills")).Id;
        await LinkAsync(projectId, skills);

        // Act
        var content = (await _foldersApi.GetFolderByFolderIdAsync(projectId, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        RoomsOf(content.Current.AiSummary.SkillSets).Should().Equal((skills, "Skills"));
    }

    [Fact]
    public async Task RoomsList_LinkedRoomsWithTheSameTitle_SortedById()
    {
        // Arrange
        var projectId = (await CreateSectionRoomAsync(RoomType.AiProjectRoom)).Id;
        var first = (await CreateSectionRoomAsync(RoomType.InstructionsRoom, "Skills")).Id;
        var second = (await CreateSectionRoomAsync(RoomType.InstructionsRoom, "Skills")).Id;
        await LinkAsync(projectId, second, first);

        // Act
        var summary = SummaryOf(await GetAiHubFoldersAsync(), projectId);

        // Assert
        summary.SkillSets.Select(r => r.Id).Should().Equal(Math.Min(first, second), Math.Max(first, second));
    }

    [Fact]
    public async Task RoomsList_ProjectWithoutOwnModelOrLinks_HasNullModelAndEmptyLists()
    {
        // Arrange
        var projectId = (await CreateSectionRoomAsync(RoomType.AiProjectRoom)).Id;

        // Act
        var summary = SummaryOf(await GetAiHubFoldersAsync(), projectId);

        // Assert
        summary.Model.Should().BeNull();
        summary.SkillSets.Should().BeEmpty();
        summary.KnowledgeBases.Should().BeEmpty();
    }

    [Fact]
    public async Task RoomsList_TwoProjects_EachCarriesItsOwnSummary()
    {
        // Arrange
        var withModel = (await CreateSectionRoomAsync(RoomType.AiProjectRoom)).Id;
        var withRoom = (await CreateSectionRoomAsync(RoomType.AiProjectRoom)).Id;
        var skills = (await CreateSectionRoomAsync(RoomType.InstructionsRoom, "Skills")).Id;
        await LinkAsync(withRoom, skills);
        await SetModelAsync(withModel);

        // Act
        var folders = await GetAiHubFoldersAsync();

        // Assert
        var first = SummaryOf(folders, withModel);
        first.Model.ProfileId.Should().Be(PlantedAiProfileId);
        first.SkillSets.Should().BeEmpty();

        var second = SummaryOf(folders, withRoom);
        second.Model.Should().BeNull();
        RoomsOf(second.SkillSets).Should().Equal((skills, "Skills"));
    }

    [Fact]
    public async Task RoomsList_ProjectMember_SeesTheLinkedRooms()
    {
        // Arrange
        var projectId = (await CreateSectionRoomAsync(RoomType.AiProjectRoom)).Id;
        var skills = (await CreateSectionRoomAsync(RoomType.InstructionsRoom, "Skills")).Id;
        await LinkAsync(projectId, skills);
        var member = await InviteContact(EmployeeType.User);
        await ShareRoomAsync(projectId, member.Id, FileShare.ContentCreator);

        await _filesClient.Authenticate(member);

        // Act
        var summary = SummaryOf(await GetAiHubFoldersAsync(), projectId);

        // Assert
        RoomsOf(summary.SkillSets).Should().Equal((skills, "Skills"));
    }

    [Fact]
    public async Task RootFolders_AiHubSection_ProjectCarriesSummary()
    {
        // Arrange
        var projectId = (await CreateSectionRoomAsync(RoomType.AiProjectRoom)).Id;
        var skills = (await CreateSectionRoomAsync(RoomType.InstructionsRoom, "Skills")).Id;
        await LinkAsync(projectId, skills);

        // Act
        var section = await GetRootAiHubSectionAsync();

        // Assert
        var summary = SummaryOf([.. section.Folders.OfType<FolderDto>()], projectId);
        RoomsOf(summary.SkillSets).Should().Equal((skills, "Skills"));
    }

    [Fact]
    public async Task RoomsList_InstructionsRoom_HasNoSummary()
    {
        // Arrange
        var roomId = (await CreateSectionRoomAsync(RoomType.InstructionsRoom)).Id;

        // Act
        var folders = await GetAiHubFoldersAsync();

        // Assert
        folders.Single(f => f.Id == roomId).AiSummary.Should().BeNull();
    }

    private Task SetModelAsync(int projectId)
    {
        return _roomsAiApi.SetProjectModelAsync(projectId, new UpdateAiProjectModelRequest(PlantedAiProfileId), TestContext.Current.CancellationToken);
    }

    private static AiSummaryDto SummaryOf(List<FolderDto> folders, int projectId)
    {
        var summary = folders.Single(f => f.Id == projectId).AiSummary;
        summary.Should().NotBeNull();

        return summary;
    }

    private static List<(int Id, string Title)> RoomsOf(List<AiSummaryRoomDto> rooms)
    {
        return [.. rooms.Select(r => (r.Id, r.Title))];
    }
}
