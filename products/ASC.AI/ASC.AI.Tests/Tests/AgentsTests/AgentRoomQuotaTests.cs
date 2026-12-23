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
/// <c>PUT files/rooms/roomquota</c> on an AI project: the route the web client sets the limit of an AI agent with. The
/// project follows the AI agent quota settings, not the room ones.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AI/Agents")]
public class AgentRoomQuotaTests(AspireAppFixture fixture) : AgentTestBase(fixture)
{
    /// <summary>
    /// The TypeScript test expected the route to refuse a project (deviation A39, 2026-11-28). The product decision of
    /// 2026-11-30 made the rooms of the AI rooms section the AI agents of the quotas: the route sets the limit of a
    /// project under the AI agent quota switch, and refuses it while only the room quota is on.
    /// </summary>
    [Fact]
    public async Task UpdateRoomsQuota_OnAProject_SetsItUnderTheAgentQuota()
    {
        // Arrange: the room quota on, the AI agent quota off
        const long quota = 100 * 1024 * 1024;
        await WebApiHttpClient.Authenticate(Owner);
        await SettingsQuotaApi.SaveRoomQuotaSettingsAsync(
            new QuotaSettingsRequestDto(true, new QuotaSettingsRequestDtoDefaultQuota(500 * 1024 * 1024)),
            TestContext.Current.CancellationToken);
        await SettingsQuotaApi.SaveAiAgentQuotaSettingsAsync(
            new QuotaSettingsRequestDto(false, new QuotaSettingsRequestDtoDefaultQuota(500 * 1024 * 1024)),
            TestContext.Current.CancellationToken);

        var projectId = await CreateProjectAsync();
        await ActAsync(Owner);

        // Act: refused while the AI agent quota is off, then set once it is on
        var refused = await Assert.ThrowsAsync<ApiException>(async () => await FilesQuotaApi.UpdateRoomsQuotaAsync(
            new UpdateRoomsQuotaRequestDto([new(projectId)], quota), TestContext.Current.CancellationToken));

        await WebApiHttpClient.Authenticate(Owner);
        await SettingsQuotaApi.SaveAiAgentQuotaSettingsAsync(
            new QuotaSettingsRequestDto(true, new QuotaSettingsRequestDtoDefaultQuota(500 * 1024 * 1024)),
            TestContext.Current.CancellationToken);
        await FilesQuotaApi.UpdateRoomsQuotaAsync(new UpdateRoomsQuotaRequestDto([new(projectId)], quota), TestContext.Current.CancellationToken);

        // Assert
        refused.ErrorCode.Should().Be(403, refused.ErrorContent!.ToString());
        (await RoomInfoAsOwnerAsync(projectId)).QuotaLimit.Should().Be(quota);
    }
}
