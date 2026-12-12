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
/// <c>POST files/rooms</c> with an AI project's room type (the TypeScript "agent"): who creates one, where it lands, and
/// the settings it refuses. Quota and denyDownload on create, a User and the AI switch are in the Files suite
/// (<c>AiHubRoomSettingsTests</c>, <c>AiProjectRoomTests</c>, <c>AiHubAiAccessTests</c>).
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AI/Agents")]
public class AgentCreateTests(AspireAppFixture fixture) : AgentTestBase(fixture)
{
    [Theory]
    [InlineData(null)]
    [InlineData(EmployeeType.DocSpaceAdmin)]
    [InlineData(EmployeeType.RoomAdmin)]
    public async Task Create_ByEveryRoleThatMay_LandsInTheAiRoomsSectionAndNotInRooms(EmployeeType? type)
    {
        // Arrange: a project needs a model profile on the portal; the Owner's helper plants one.
        await CreateProjectAsync();
        var creator = type is { } employeeType ? await NewMemberAsync(employeeType) : Owner;
        await ActAsync(creator);

        // Act
        var created = (await RoomsApi.CreateRoomAsync(
            new CreateRoomRequestDto("Autotest Agent", roomType: RoomType.AiProjectRoom, tags: ["autotest"]),
            TestContext.Current.CancellationToken)).Response;

        // Assert
        created.Title.Should().Be("Autotest Agent");
        created.RoomType.Should().Be(RoomType.AiProjectRoom);
        created.Tags.Should().Contain("autotest");
        (await ListedAgentIdsAsync()).Should().Contain(created.Id);
        (await ListedRoomIdsAsync()).Should().NotContain(created.Id);
    }

    [Theory]
    [InlineData("a prompt in chatSettings")]
    [InlineData("indexing")]
    public async Task Create_WithASettingAProjectDoesNotTake_Returns400AndNothingIsCreated(string setting)
    {
        // Arrange
        await CreateProjectAsync();
        var title = $"Autotest Refused {Guid.NewGuid():N}";
        var request = setting == "indexing"
            ? new CreateRoomRequestDto(title, roomType: RoomType.AiProjectRoom, indexing: true)
            : new CreateRoomRequestDto(title, roomType: RoomType.AiProjectRoom, chatSettings: new ChatSettings(prompt: "Answer in English only"));

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await RoomsApi.CreateRoomAsync(request, TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(400);
        (await RoomsApi.GetRoomsFolderAsync(
            type: [RoomType.AiProjectRoom], searchArea: SearchArea.AiHub, count: 100, cancellationToken: TestContext.Current.CancellationToken))
            .Response.Folders.OfType<FolderDto>().Select(folder => folder.Title).Should().NotContain(title);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Create_ByAGuestOrAnAnonymousCaller_IsRefused(bool anonymous)
    {
        // Arrange
        await CreateProjectAsync();
        await ActAsync(anonymous ? null : await NewMemberAsync(EmployeeType.Guest));
        var title = $"Autotest Agent {Guid.NewGuid():N}";

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await RoomsApi.CreateRoomAsync(new CreateRoomRequestDto(title, roomType: RoomType.AiProjectRoom), TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(anonymous ? 401 : 403);
    }
}
