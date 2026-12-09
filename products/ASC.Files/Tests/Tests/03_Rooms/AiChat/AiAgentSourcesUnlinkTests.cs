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
public class AiAgentSourcesUnlinkTests(AspireAppFixture fixture) : AiChatTestBase(fixture)
{
    [Fact]
    public async Task UnlinkSources_AsOwner_RemovesOnlyListedRooms()
    {
        // Arrange
        var agentId = await CreateAgentAsync();
        var removed = await CreateSkillSetAsync();
        var kept = await CreateSkillSetAsync();
        var notLinked = await CreateSkillSetAsync();
        using var linked = await LinkSourcesAsync(agentId, removed, kept);

        // Act
        using var response = await UnlinkSourcesAsync(agentId, removed, notLinked, int.MaxValue);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await GetInstructionsSourceIdsAsync(agentId)).Should().Equal(kept);
    }

    [Fact]
    public async Task UnlinkSources_EmptyRoomIds_Returns400()
    {
        // Arrange
        var agentId = await CreateAgentAsync();

        // Act
        using var response = await UnlinkSourcesAsync(agentId);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task UnlinkSources_UserWithoutAccess_Returns403()
    {
        // Arrange
        var agentId = await CreateAgentAsync();
        var room = await CreateSkillSetAsync();
        using var linked = await LinkSourcesAsync(agentId, room);

        var user = await InviteContact(EmployeeType.User);
        await _filesClient.Authenticate(user);

        // Act
        using var response = await UnlinkSourcesAsync(agentId, room);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task UnlinkSources_RoomManagerWhoIsOnlyAgentMember_Returns403AndKeepsLink()
    {
        // Arrange
        var agentId = await CreateAgentAsync();
        var room = await CreateSkillSetAsync();
        using var linked = await LinkSourcesAsync(agentId, room);

        var roomAdmin = await InviteContact(EmployeeType.RoomAdmin);
        await ShareRoomAsync(agentId, roomAdmin.Id, FileShare.ContentCreator);
        await ShareRoomAsync(room, roomAdmin.Id, FileShare.RoomManager);

        await _filesClient.Authenticate(roomAdmin);

        // Act
        using var response = await UnlinkSourcesAsync(agentId, room);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await GetInstructionsSourceIdsAsync(agentId)).Should().Equal(room);
    }

    [Fact]
    public async Task DeletedRoom_LosesLink()
    {
        // Arrange
        var agentId = await CreateAgentAsync();
        var deleted = await CreateSkillSetAsync();
        var kept = await CreateSkillSetAsync();
        using var linked = await LinkSourcesAsync(agentId, deleted, kept);

        // Act
        await DeleteRoomAndWaitAsync(deleted);

        // Assert
        (await GetInstructionsSourceIdsAsync(agentId)).Should().Equal(kept);
    }

    [Fact]
    public async Task LinkSources_OverLimit_Returns400AndKeepsExistingLinks()
    {
        // Arrange
        var agentId = await CreateAgentAsync();
        var rooms = new List<int>();
        for (var i = 0; i <= 20; i++)
        {
            rooms.Add(await CreateSkillSetAsync($"Autotest Instructions {i:D3}"));
        }

        using var filled = await LinkSourcesAsync(agentId, [.. rooms.Take(20)]);

        // Act
        using var response = await LinkSourcesAsync(agentId, rooms[20]);

        // Assert
        filled.StatusCode.Should().Be(HttpStatusCode.NoContent);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await GetInstructionsSourceIdsAsync(agentId)).Should().HaveCount(20).And.NotContain(rooms[20]);
    }
}
