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
/// An AI agent is a room of the AI Chat section: it is created, read, changed and deleted through the room routes,
/// is listed in the section next to the skill sets and knowledge bases and, like them, is never archived and has no
/// templates.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiChat")]
public class AiAgentTests(AspireAppFixture fixture) : AiChatTestBase(fixture)
{
    [Fact]
    public async Task CreateAgent_AsOwner_LandsInAiChatRoot()
    {
        // Act
        using var response = await CreateHubRoomResponseAsync(new { title = "Autotest Agent", roomType = AiAgentType, color = "FF6600", tags = new[] { "autotest" } });
        var agent = await Files.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);
        var section = await GetAiChatSectionAsync();

        // Assert
        agent.GetProperty("title").GetString().Should().Be("Autotest Agent");
        agent.GetProperty("roomType").GetInt32().Should().Be(AiAgentType);
        agent.GetProperty("rootFolderType").GetInt32().Should().Be(AiChatFolderType);
        agent.GetProperty("parentId").GetInt32().Should().Be(section.GetProperty("current").GetProperty("id").GetInt32());
        agent.GetProperty("logo").GetProperty("color").GetString().Should().Be("FF6600");
        agent.GetProperty("tags").EnumerateArray().Select(t => t.GetString()).Should().Equal("autotest");
    }

    [Fact]
    public async Task CreateAgent_AsUser_Returns403()
    {
        // Arrange
        var user = await InviteContact(EmployeeType.User);
        await _filesClient.Authenticate(user);

        // Act
        using var response = await CreateHubRoomResponseAsync(new { title = "Autotest Forbidden Agent", roomType = AiAgentType });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CreateAgent_WithoutTitle_Returns400()
    {
        // Act
        using var response = await CreateHubRoomResponseAsync(new { roomType = AiAgentType, color = "FF6600" });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetAiChatSection_AgentAndSkillSet_ListsBoth()
    {
        // Arrange
        var agentId = await CreateAgentAsync("Autotest Hub Agent");
        var roomId = await CreateSkillSetAsync("Autotest Hub Instructions");

        // Act
        var ids = IdsOf(await GetAiChatSectionAsync());

        // Assert
        ids.Should().Contain([agentId, roomId]);
    }

    [Fact]
    public async Task GetAiChatSection_FilteredByAgentType_ListsOnlyAgents()
    {
        // Arrange
        var agentId = await CreateAgentAsync("Autotest Filtered Agent");
        var roomId = await CreateSkillSetAsync("Autotest Filtered Instructions");

        // Act
        var ids = IdsOf(await GetAiChatSectionAsync($"&type={AiAgentType}"));

        // Assert
        ids.Should().Contain(agentId);
        ids.Should().NotContain(roomId);
    }

    [Fact]
    public async Task GetAgent_UserWithoutAccess_Returns403()
    {
        // Arrange
        var agentId = await CreateAgentAsync("Autotest Hidden Agent");

        var user = await InviteContact(EmployeeType.User);
        await _filesClient.Authenticate(user);

        // Act
        using var response = await GetRoomResponseAsync(agentId);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task UpdateAgent_AsOwner_AppliesChanges()
    {
        // Arrange
        var agentId = await CreateAgentAsync("Autotest Agent");

        // Act
        using var response = await UpdateRoomResponseAsync(agentId, new { title = "Autotest Renamed Agent", color = "AB12CD", tags = new[] { "autotest" } });
        var agent = await Files.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        // Assert
        agent.GetProperty("title").GetString().Should().Be("Autotest Renamed Agent");
        agent.GetProperty("logo").GetProperty("color").GetString().Should().Be("AB12CD");
        agent.GetProperty("tags").EnumerateArray().Select(t => t.GetString()).Should().Equal("autotest");
    }

    [Fact]
    public async Task UpdateAgent_UserWithoutAccess_Returns403()
    {
        // Arrange
        var agentId = await CreateAgentAsync("Autotest Hidden Agent");

        var user = await InviteContact(EmployeeType.User);
        await _filesClient.Authenticate(user);

        // Act
        using var response = await UpdateRoomResponseAsync(agentId, new { title = "Autotest Renamed Agent" });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task DeleteAgent_AsOwner_AgentDisappears()
    {
        // Arrange
        var agentId = await CreateAgentAsync("Autotest Deleted Agent");

        // Act
        await DeleteRoomAndWaitAsync(agentId);

        // Assert
        using var response = await GetRoomResponseAsync(agentId);
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        IdsOf(await GetAiChatSectionAsync()).Should().NotContain(agentId);
    }

    [Fact]
    public async Task DeleteAgent_UserWithoutAccess_Returns403()
    {
        // Arrange
        var agentId = await CreateAgentAsync("Autotest Hidden Agent");

        var user = await InviteContact(EmployeeType.User);
        await _filesClient.Authenticate(user);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _roomsApi.DeleteRoomAsync(agentId, new DeleteRoomRequest(false), TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(403);
    }

    [Fact]
    public async Task ArchiveAgent_Returns403()
    {
        // Arrange
        var agentId = await CreateAgentAsync("Autotest Archived Agent");

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _roomsApi.ArchiveRoomAsync(agentId, new ArchiveRoomRequest(false), TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(403);
    }

    [Fact]
    public async Task CreateRoomTemplate_FromAgent_Returns403()
    {
        // Arrange
        var agentId = await CreateAgentAsync("Autotest Agent Template");

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _roomsApi.CreateRoomTemplateAsync(new RoomTemplateDto(agentId, "Autotest Agent Template"), TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(403);
    }
}
