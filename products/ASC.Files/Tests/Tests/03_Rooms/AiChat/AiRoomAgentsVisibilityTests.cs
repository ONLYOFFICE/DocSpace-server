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
/// Who is listed by <c>GET api/2.0/files/rooms/{id}/projects</c>: an agent only to a caller who may read it, the
/// creator of the agent or a member with a role of their own in it, a DocSpace admin included, while
/// <c>linkedProjectsCount</c> of the room counts every agent. A DocSpace admin who neither created the room nor
/// holds a role in it is refused the call (403). A knowledge base needs vectorization, which the test environment does
/// not have, so the room here is a skill set.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "AiChat")]
public class AiRoomAgentsVisibilityTests(AspireAppFixture fixture) : AiChatTestBase(fixture)
{
    [Fact]
    public async Task GetRoomAgents_ViewerOfTheRoomAndMemberOfOneAgent_ListsThatAgentOnly()
    {
        var (roomId, agentIds) = await CreateRoomWithAgentsAsync("Autotest Agent One", "Autotest Agent Two");
        var member = await InviteContact(EmployeeType.User);
        await ShareRoomAsync(roomId, member.Id, FileShare.Read);
        await ShareRoomAsync(agentIds[0], member.Id, FileShare.ContentCreator);
        var all = await GetRoomAgentsAsync(roomId);
        await _filesClient.Authenticate(member);

        var page = await GetRoomAgentsAsync(roomId);
        var room = await GetRoomInfoAsync(roomId);

        IdsOf(all).Should().Equal(agentIds);
        IdsOf(page).Should().Equal(agentIds[0]);
        page.Total.Should().Be(1);
        room.LinkedProjectsCount.Should().Be(2);
    }

    [Fact]
    public async Task GetRoomAgents_ViewerOfTheRoomOutsideTheAgents_EmptyPageAndTotal0()
    {
        var (roomId, agentIds) = await CreateRoomWithAgentsAsync("Autotest Agent One", "Autotest Agent Two");
        var viewer = await InviteContact(EmployeeType.User);
        await ShareRoomAsync(roomId, viewer.Id, FileShare.Read);
        var all = await GetRoomAgentsAsync(roomId);
        await _filesClient.Authenticate(viewer);

        var page = await GetRoomAgentsAsync(roomId);

        IdsOf(all).Should().Equal(agentIds);
        all.Total.Should().Be(2);
        page.Response.Should().BeEmpty();
        page.Total.Should().Be(0);
    }

    [Fact]
    public async Task GetRoomAgents_AgentMemberWithNoRoleInTheRoom_Returns200WithOwnAgentOnly()
    {
        var (roomId, agentIds) = await CreateRoomWithAgentsAsync("Autotest Agent One", "Autotest Agent Two");
        var member = await InviteContact(EmployeeType.User);
        await ShareRoomAsync(agentIds[1], member.Id, FileShare.ContentCreator);
        var all = await GetRoomAgentsAsync(roomId);
        await _filesClient.Authenticate(member);

        var page = await GetRoomAgentsAsync(roomId);

        IdsOf(all).Should().Equal(agentIds);
        IdsOf(page).Should().Equal(agentIds[1]);
    }

    [Fact]
    public async Task GetRoomAgents_DocSpaceAdminOutsideTheRoomAndTheAgents_Returns403()
    {
        var (roomId, agentIds) = await CreateRoomWithAgentsAsync("Autotest Agent One", "Autotest Agent Two");
        var all = await GetRoomAgentsAsync(roomId);
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(admin);

        var exception = await Assert.ThrowsAsync<ApiException>(async () => await GetRoomAgentsAsync(roomId));

        IdsOf(all).Should().Equal(agentIds);
        exception.ErrorCode.Should().Be(403, exception.ErrorContent!.ToString());
    }

    [Fact]
    public async Task GetRoomAgents_DocSpaceAdminReaderOfTheRoomOutsideTheAgents_EmptyPageAndTotal0()
    {
        var (roomId, _) = await CreateRoomWithAgentsAsync("Autotest Agent One", "Autotest Agent Two");
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await ShareRoomAsync(roomId, admin.Id, FileShare.Read);
        await _filesClient.Authenticate(admin);

        var page = await GetRoomAgentsAsync(roomId);

        page.Response.Should().BeEmpty();
        page.Total.Should().Be(0);
    }

    [Fact]
    public async Task GetRoomAgents_RoomAdminWhoCreatedTheAgent_ListsItAndNotTheAgentOfAnother()
    {
        var roomAdmin = await InviteContact(EmployeeType.RoomAdmin);
        var anotherRoomAdmin = await InviteContact(EmployeeType.RoomAdmin);
        await _filesClient.Authenticate(roomAdmin);
        var ownAgent = (await CreateSectionRoomAsync(RoomType.AiAgent, "Autotest Own Agent")).Id;
        var roomId = (await CreateSectionRoomAsync(RoomType.SkillSet)).Id;
        await LinkAsync(ownAgent, roomId);
        await ShareRoomAsync(roomId, anotherRoomAdmin.Id, FileShare.RoomManager);
        await _filesClient.Authenticate(anotherRoomAdmin);
        var otherAgent = (await CreateSectionRoomAsync(RoomType.AiAgent, "Autotest Other Agent")).Id;
        await LinkAsync(otherAgent, roomId);
        await _filesClient.Authenticate(roomAdmin);

        var page = await GetRoomAgentsAsync(roomId);
        var room = await GetRoomInfoAsync(roomId);

        room.LinkedProjectsCount.Should().Be(2);
        IdsOf(page).Should().Equal(ownAgent);
        page.Total.Should().Be(1);
    }
}
