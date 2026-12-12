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
/// <c>PUT files/rooms/{id}</c> on an AI project: what the owner may change, what the project refuses, and who may not
/// touch it. A quota on update and a User outside the project are in the Files suite (<c>AiHubRoomSettingsTests</c>,
/// <c>AiProjectRoomTests</c>).
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AI/Agents")]
public class AgentUpdateTests(AspireAppFixture fixture) : AgentTestBase(fixture)
{
    [Fact]
    public async Task Update_OwnerRenamesAndRetagsTheProject_TheModelStays()
    {
        // Arrange
        var (_, model) = await NewChatModelAsync();
        var projectId = await CreateProjectOnAsync(model);

        // Act
        var updated = (await RoomsApi.UpdateRoomAsync(
            projectId,
            new UpdateRoomRequest("Renamed Agent", tags: ["new"]),
            TestContext.Current.CancellationToken)).Response;

        // Assert
        updated.Title.Should().Be("Renamed Agent");
        updated.Tags.Should().Equal("new");
        (await ProjectModelAsync(projectId)).Should().Be(model.Id, "changing the name and tags leaves the model as it was");
    }

    [Theory]
    [InlineData("a prompt in chatSettings")]
    [InlineData("indexing")]
    public async Task Update_WithASettingAProjectDoesNotTake_Returns400AndTheProjectIsUnchanged(string setting)
    {
        // Arrange
        var projectId = await CreateTitledProjectAsync("Original Agent");
        var request = setting == "indexing"
            ? new UpdateRoomRequest("Changed Agent", indexing: true)
            : new UpdateRoomRequest("Changed Agent", chatSettings: new ChatSettings(prompt: "Answer in English only"));

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await RoomsApi.UpdateRoomAsync(projectId, request, TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(400);
        (await RoomInfoAsOwnerAsync(projectId)).Title.Should().Be("Original Agent");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Update_ByAMemberOrARoomAdminOutsideTheProject_Returns403AndTheNameStays(bool member)
    {
        // Arrange
        var projectId = await CreateTitledProjectAsync("Original Agent");
        var caller = member
            ? await InviteToProjectAsync(projectId, EmployeeType.User)
            : await NewMemberAsync(EmployeeType.RoomAdmin);
        await ActAsync(caller);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await RoomsApi.UpdateRoomAsync(projectId, new UpdateRoomRequest("Hacked Agent"), TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(403);
        (await RoomInfoAsOwnerAsync(projectId)).Title.Should().Be("Original Agent");
    }
}
