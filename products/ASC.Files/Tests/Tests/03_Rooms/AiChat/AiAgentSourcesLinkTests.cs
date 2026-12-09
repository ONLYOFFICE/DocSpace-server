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

[Trait("Category", "Rooms")]
[Trait("Feature", "AiChat")]
public class AiAgentSourcesLinkTests(AspireAppFixture fixture) : AiChatTestBase(fixture)
{
    [Fact]
    public async Task GetSources_NewAgent_ReturnsEmptyLists()
    {
        // Arrange
        var agentId = await CreateAgentAsync();

        // Act
        var sources = await GetSourcesAsync(agentId);

        // Assert
        sources.GetProperty("instructionsRooms").GetArrayLength().Should().Be(0);
        sources.GetProperty("knowledgeRooms").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task LinkSources_AsOwner_ReturnsRoomsSortedByTitle()
    {
        // Arrange
        var agentId = await CreateAgentAsync();
        var second = await CreateSkillSetAsync("Autotest B Instructions");
        var first = await CreateSkillSetAsync("Autotest A Instructions");

        // Act
        using var response = await LinkSourcesAsync(agentId, second, first);
        var sources = await GetSourcesAsync(agentId);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var instructions = sources.GetProperty("instructionsRooms").EnumerateArray().ToList();
        instructions.Select(r => r.GetProperty("id").GetInt32()).Should().Equal(first, second);
        instructions.Select(r => r.GetProperty("title").GetString()).Should().Equal("Autotest A Instructions", "Autotest B Instructions");
        instructions.Should().AllSatisfy(r => r.TryGetProperty("logo", out _).Should().BeTrue());
        sources.GetProperty("knowledgeRooms").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task LinkSources_AlreadyLinkedAndDuplicateIds_LinksEachRoomOnce()
    {
        // Arrange
        var agentId = await CreateAgentAsync();
        var linked = await CreateSkillSetAsync();
        var added = await CreateSkillSetAsync();
        using var first = await LinkSourcesAsync(agentId, linked);

        // Act
        using var response = await LinkSourcesAsync(agentId, linked, added, added);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await GetInstructionsSourceIdsAsync(agentId)).Should().BeEquivalentTo([linked, added]);
    }

    [Fact]
    public async Task LinkSources_RoomOfAnotherType_Returns400AndLinksNothing()
    {
        // Arrange
        var agentId = await CreateAgentAsync();
        var instructions = await CreateSkillSetAsync();
        var agent = (await CreateAiRoom("Autotest Agent")).Id;

        // Act
        using var response = await LinkSourcesAsync(agentId, instructions, agent);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain(agent.ToString());
        (await GetInstructionsSourceIdsAsync(agentId)).Should().BeEmpty();
    }

    [Fact]
    public async Task LinkSources_AnotherAgent_Returns400()
    {
        // Arrange
        var agentId = await CreateAgentAsync();
        var otherAgentId = await CreateAgentAsync();

        // Act
        using var response = await LinkSourcesAsync(agentId, otherAgentId);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task LinkSources_UnknownRoom_Returns400()
    {
        // Arrange
        var agentId = await CreateAgentAsync();

        // Act
        using var response = await LinkSourcesAsync(agentId, int.MaxValue);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task LinkSources_DeletedRoom_Returns400()
    {
        // Arrange
        var agentId = await CreateAgentAsync();
        var room = await CreateSkillSetAsync();
        await DeleteRoomAndWaitAsync(room);

        // Act
        using var response = await LinkSourcesAsync(agentId, room);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task LinkSources_EmptyRoomIds_Returns400()
    {
        // Arrange
        var agentId = await CreateAgentAsync();

        // Act
        using var response = await LinkSourcesAsync(agentId);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task LinkSources_MoreThanFortyIds_Returns400()
    {
        // Arrange
        var agentId = await CreateAgentAsync();

        // Act
        using var response = await LinkSourcesAsync(agentId, [.. Enumerable.Range(1, 41)]);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task LinkSources_RoomTheCallerCannotRead_Returns400()
    {
        // Arrange
        var room = await CreateSkillSetAsync();

        var roomAdmin = await InviteContact(EmployeeType.RoomAdmin);
        await _filesClient.Authenticate(roomAdmin);
        var agentId = await CreateAgentAsync();

        // Act
        using var response = await LinkSourcesAsync(agentId, room);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await GetInstructionsSourceIdsAsync(agentId)).Should().BeEmpty();
    }

    [Fact]
    public async Task LinkSources_RoomWhereAgentManagerIsOnlyViewer_LinksTheRoom()
    {
        // Arrange
        var room = await CreateSkillSetAsync();
        var roomAdmin = await InviteContact(EmployeeType.RoomAdmin);
        await ShareRoomAsync(room, roomAdmin.Id, FileShare.Read);

        await _filesClient.Authenticate(roomAdmin);
        var agentId = await CreateAgentAsync();

        // Act
        using var response = await LinkSourcesAsync(agentId, room);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await GetInstructionsSourceIdsAsync(agentId)).Should().Equal(room);
    }

    [Fact]
    public async Task LinkSources_RoomReadOnlyThroughAnotherAgent_Returns400()
    {
        // Arrange
        var room = await CreateSkillSetAsync();
        var otherAgentId = await CreateAgentAsync();
        await LinkAsync(otherAgentId, room);
        var roomAdmin = await InviteContact(EmployeeType.RoomAdmin);
        await ShareRoomAsync(otherAgentId, roomAdmin.Id, FileShare.ContentCreator);

        await _filesClient.Authenticate(roomAdmin);
        var agentId = await CreateAgentAsync();
        using var read = await GetRoomResponseAsync(room);

        // Act
        using var response = await LinkSourcesAsync(agentId, room);

        // Assert
        read.StatusCode.Should().Be(HttpStatusCode.OK);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain(room.ToString());
        (await GetInstructionsSourceIdsAsync(agentId)).Should().BeEmpty();
    }

    [Fact]
    public async Task LinkSources_SkillSetInsteadOfAgent_Returns404()
    {
        // Arrange
        var notAnAgent = await CreateSkillSetAsync();
        var room = await CreateSkillSetAsync();

        // Act
        using var response = await LinkSourcesAsync(notAnAgent, room);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task LinkSources_UserWithoutAccess_Returns403()
    {
        // Arrange
        var agentId = await CreateAgentAsync();
        var room = await CreateSkillSetAsync();

        var user = await InviteContact(EmployeeType.User);
        await _filesClient.Authenticate(user);

        // Act
        using var response = await LinkSourcesAsync(agentId, room);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetSources_UserWithoutAccess_Returns403()
    {
        // Arrange
        var agentId = await CreateAgentAsync();

        var user = await InviteContact(EmployeeType.User);
        await _filesClient.Authenticate(user);

        // Act
        using var response = await GetSourcesResponseAsync(agentId);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
