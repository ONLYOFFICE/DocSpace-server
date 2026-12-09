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

namespace ASC.AI.Tests.Tests.AgentsTests;

/// <summary>
/// <c>DELETE files/rooms/{id}</c> on an AI agent: an agent is deleted outright (never archived), by its owner, and
/// by nobody else. The owner deleting and a User outside the agent are in the Files suite (<c>AiAgentTests</c>).
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AI/Agents")]
public class AgentDeleteTests(AspireAppFixture fixture) : AgentTestBase(fixture)
{
    [Fact]
    public async Task Delete_RoomAdminDeletesTheirOwnAgent_ItIsGoneOutright()
    {
        // Arrange
        await CreateAgentAsync();
        var admin = await NewMemberAsync(EmployeeType.RoomAdmin);
        await ActAsync(admin);
        var agentId = await AgentsTests.AiAgents.CreateAsync(RoomsApi);

        // Act
        var deletion = (await RoomsApi.DeleteRoomAsync(agentId, new DeleteRoomRequest(deleteAfter: false), TestContext.Current.CancellationToken)).Response;
        var statuses = await WaitForOperationAsync(deletion.Id);

        // Assert
        statuses.Should().OnlyContain(status => status.Finished && string.IsNullOrEmpty(status.Error));
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await RoomsApi.GetRoomInfoAsync(agentId, TestContext.Current.CancellationToken));
        exception.ErrorCode.Should().Be(404);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Delete_ByAMemberOrARoomAdminOutsideTheAgent_Returns403AndTheAgentStays(bool member)
    {
        // Arrange
        var agentId = await CreateAgentAsync();
        var caller = member
            ? await InviteToAgentAsync(agentId, EmployeeType.User)
            : await NewMemberAsync(EmployeeType.RoomAdmin);
        await ActAsync(caller);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await RoomsApi.DeleteRoomAsync(agentId, new DeleteRoomRequest(deleteAfter: false), TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(403);
        await ActAsync(Owner);
        (await ListedAgentIdsAsync()).Should().Contain(agentId);
    }
}
