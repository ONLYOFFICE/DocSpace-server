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
/// The rooms of the AI rooms section (AI projects, Knowledge rooms, Instructions rooms) take the place of the old AI
/// agents in the quotas: their storage limit follows the AI agent quota settings, they are counted by the `aiagent`
/// count limit of the plan, and their space is reported as the AI agents section.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class AiHubQuotaTests(AspireAppFixture fixture) : AiHubTestBase(fixture)
{
    private const int AgentDefaultQuota = 300 * 1024 * 1024;
    private const int RoomDefaultQuota = 500 * 1024 * 1024;
    private const long CustomQuota = 100 * 1024 * 1024;
    private const string AiAgentFeature = "aiagent";

    [Fact]
    public async Task CreateProject_WithQuota_AppliesItUnderTheAgentQuota()
    {
        // Arrange: only the AI agent quota is on, so a check of the room one would refuse
        await SaveQuotaSettingsAsync(agentQuota: true, roomQuota: false);

        // Act
        var project = await CreateRoom(new CreateRoomRequestDto("Autotest Quota Project", roomType: RoomType.AiProjectRoom, quota: CustomQuota));

        // Assert
        var info = await GetRoomInfoAsync(project.Id);
        info.QuotaLimit.Should().Be(CustomQuota);
        info.IsCustomQuota.Should().BeTrue();
    }

    [Fact]
    public async Task CreateProject_WithQuota_AgentQuotaOff_Returns403()
    {
        // Arrange: the room quota is on, the AI agent one is not
        await SaveQuotaSettingsAsync(agentQuota: false, roomQuota: true);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await CreateRoom(new CreateRoomRequestDto("Autotest Quota Project", roomType: RoomType.AiProjectRoom, quota: CustomQuota)));

        // Assert
        exception.ErrorCode.Should().Be(403, exception.ErrorContent!.ToString());
        (await GetAiHubFoldersAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateProject_WithQuota_AppliesIt()
    {
        // Arrange
        await SaveQuotaSettingsAsync(agentQuota: true, roomQuota: false);
        var projectId = await CreateProjectAsync("Autotest Project");

        // Act
        using var response = await UpdateRoomResponseAsync(projectId, new { quota = CustomQuota });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await GetRoomInfoAsync(projectId)).QuotaLimit.Should().Be(CustomQuota);
    }

    [Fact]
    public async Task HubRooms_WithoutOwnQuota_FollowTheAgentDefault()
    {
        // Arrange
        await SaveQuotaSettingsAsync(agentQuota: true, roomQuota: true);

        // Act
        var projectId = await CreateProjectAsync();
        var instructionsId = await CreateInstructionsRoomAsync();
        var customRoom = await CreateSectionRoomAsync(RoomType.CustomRoom);

        // Assert
        (await GetRoomInfoAsync(projectId)).QuotaLimit.Should().Be(AgentDefaultQuota);
        (await GetRoomInfoAsync(instructionsId)).QuotaLimit.Should().Be(AgentDefaultQuota);
        (await GetRoomInfoAsync(customRoom.Id)).QuotaLimit.Should().Be(RoomDefaultQuota, "an ordinary room keeps the room default");
    }

    [Fact]
    public async Task UpdateRoomsQuota_OnAProject_SetsItUnderTheAgentQuota()
    {
        // Arrange: only the AI agent quota is on, so a check of the room one would refuse
        await SaveQuotaSettingsAsync(agentQuota: true, roomQuota: false);
        var projectId = await CreateProjectAsync();

        // Act
        var rooms = (await _quotaApi.UpdateRoomsQuotaAsync(
            new UpdateRoomsQuotaRequestDto([new(projectId)], CustomQuota), TestContext.Current.CancellationToken)).Response;

        // Assert
        rooms.Select(r => r.Id).Should().Equal(projectId);
        (await GetRoomInfoAsync(projectId)).QuotaLimit.Should().Be(CustomQuota);
    }

    [Fact]
    public async Task ResetRoomQuota_OnAnInstructionsRoom_RestoresTheAgentDefault()
    {
        // Arrange
        await SaveQuotaSettingsAsync(agentQuota: true, roomQuota: true);
        var roomId = await CreateInstructionsRoomAsync();
        await _quotaApi.UpdateRoomsQuotaAsync(new UpdateRoomsQuotaRequestDto([new(roomId)], CustomQuota), TestContext.Current.CancellationToken);
        (await GetRoomInfoAsync(roomId)).QuotaLimit.Should().Be(CustomQuota, "the premise: the room has a limit of its own");

        // Act
        await _quotaApi.ResetRoomQuotaAsync(new UpdateRoomsRoomIdsRequestDto([new(roomId)]), TestContext.Current.CancellationToken);

        // Assert
        var info = await GetRoomInfoAsync(roomId);
        info.QuotaLimit.Should().Be(AgentDefaultQuota);
        info.IsCustomQuota.Should().BeFalse();
    }

    [Fact]
    public async Task Upload_IntoAnInstructionsRoomOverTheAgentDefault_Returns402()
    {
        // Arrange: 1 byte is less than any skill, so the first upload is already over the limit; the room default is
        // large, so a check against it would let the file in
        await SaveQuotaSettingsAsync(agentQuota: true, roomQuota: true, agentDefault: 1);
        var roomId = await CreateInstructionsRoomAsync();

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(async () => await UploadSkillAsync(roomId, "quota-skill"));

        // Assert
        exception.ErrorCode.Should().Be(402);
        exception.ErrorContent!.ToString().Should().Contain("Room space quota exceeded");
    }

    [Fact]
    public async Task AiAgentCount_CountsEveryRoomOfTheAiRoomsSection()
    {
        // Arrange
        var before = await GetAiAgentCountAsync();

        // Act
        await CreateProjectAsync();
        await CreateInstructionsRoomAsync();
        await CreateSectionRoomAsync(RoomType.CustomRoom);

        // Assert
        (await GetAiAgentCountAsync()).Should().Be(before + 2, "a project and an Instructions room count, an ordinary room does not");
    }

    [Fact]
    public async Task AiAgentsUsedSpace_ReportsTheSpaceOfTheAiRoomsSection()
    {
        // Arrange
        var roomId = await CreateInstructionsRoomAsync();

        // Act
        await UploadSkillAsync(roomId, "used-space-skill");

        // Assert
        (await WaitForAiAgentsUsedSpaceAsync()).Should().BeGreaterThan(0);
    }

    private async Task SaveQuotaSettingsAsync(bool agentQuota, bool roomQuota, int agentDefault = AgentDefaultQuota)
    {
        await _webApiClient.Authenticate(Owner);
        await _settingsQuotaApi.SaveAiAgentQuotaSettingsAsync(
            new QuotaSettingsRequestDto(agentQuota, new QuotaSettingsRequestDtoDefaultQuota(agentDefault)), TestContext.Current.CancellationToken);
        await _settingsQuotaApi.SaveRoomQuotaSettingsAsync(
            new QuotaSettingsRequestDto(roomQuota, new QuotaSettingsRequestDtoDefaultQuota(RoomDefaultQuota)), TestContext.Current.CancellationToken);
    }

    private async Task<int> GetAiAgentCountAsync()
    {
        await _webApiClient.Authenticate(Owner);
        var quota = (await _paymentApi.GetQuotaPaymentInformationAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;
        var feature = quota.Features.FirstOrDefault(f => f.Id == AiAgentFeature);

        feature.Should().NotBeNull();

        return Convert.ToInt32(feature!.Used.Value);
    }

    private async Task<long> WaitForAiAgentsUsedSpaceAsync()
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);

        while (true)
        {
            var usedSpace = (await _foldersApi.GetFilesUsedSpaceAsync(TestContext.Current.CancellationToken)).Response.AiAgentsUsedSpace?.UsedSpace ?? 0;

            if (usedSpace > 0 || DateTime.UtcNow >= deadline)
            {
                return usedSpace;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }
}
