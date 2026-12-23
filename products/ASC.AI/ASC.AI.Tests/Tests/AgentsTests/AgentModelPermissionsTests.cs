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
/// Who reads and who changes the model of an AI project: a caller outside the project reads it neither by id nor from
/// the section listing, a DocSpace admin outside the project included (it does not see it). The member reading and the
/// member writing are in the Files suite (<c>AiProjectModelTests</c>, <c>AiRoomOutsiderAccessTests</c>).
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "AI/Agents")]
public class AgentModelPermissionsTests(AspireAppFixture fixture) : AgentTestBase(fixture)
{
    [Theory]
    [InlineData(EmployeeType.DocSpaceAdmin)]
    [InlineData(EmployeeType.RoomAdmin)]
    [InlineData(EmployeeType.User)]
    [InlineData(EmployeeType.Guest)]
    public async Task GetModel_CallerOutsideTheProject_Returns403AndTheProjectIsNotListed(EmployeeType type)
    {
        // Arrange
        var (_, chat) = await NewChatModelAsync();
        var projectId = await CreateProjectOnAsync(chat);
        await ActAsync(await NewMemberAsync(type));

        // Act
        var status = await ModelReadStatusAsync(projectId);

        // Assert
        status.Should().Be(403);

        // A Guest has no AI rooms section to list, so only the model is checked for it.
        if (type != EmployeeType.Guest)
        {
            (await ListedAgentIdsAsync()).Should().NotContain(projectId);
        }
    }

    [Fact]
    public async Task SetModel_RoomAdminOutsideTheProject_Returns403AndTheModelStays()
    {
        // Arrange
        var (_, first) = await NewChatModelAsync();
        var (_, other) = await NewChatModelAsync();
        var projectId = await CreateProjectOnAsync(first);
        await ActAsync(await NewMemberAsync(EmployeeType.RoomAdmin));

        // Act
        var status = await ModelWriteStatusAsync(projectId, other);

        // Assert
        status.Should().Be(403);
        (await ProjectModelAsync(projectId)).Should().Be(first.Id);
    }

    [Fact]
    public async Task Share_UserAtRoomManager_Returns403AndTheUserIsNotAMember()
    {
        // Arrange: RoomManager can only be granted to a Room admin, and an AI project offers no such role at all.
        var projectId = await CreateProjectAsync();
        var user = await InviteContact(EmployeeType.User, TestContext.Current.CancellationToken);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(async () => await ShareRoomAsync(projectId, user, FileShare.RoomManager));

        // Assert
        exception.ErrorCode.Should().Be(403);
        var shares = (await RoomsApi.GetRoomSecurityInfoAsync(projectId, cancellationToken: TestContext.Current.CancellationToken)).Response;
        shares.Should().NotContain(share => JsonSerializer.Serialize(share.SharedTo).Contains(user.Id.ToString(), StringComparison.OrdinalIgnoreCase));
    }
}
