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
/// <c>PUT files/rooms/roomquota</c> on an AI project. Create and update refuse a quota with 400; this route is the
/// third way to put one on the room.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AI/Agents")]
public class AgentRoomQuotaTests(AspireAppFixture fixture) : AgentTestBase(fixture)
{
    /// <summary>
    /// The TypeScript test is skipped with "this route sets a quota on an agent (2026-11-26), no bug filed yet".
    /// <c>FolderQuotaChangeAsync</c> picks the quota switch of an AI agent room (<c>AiRoom</c>) or of a room, and
    /// applies it to an <c>AiProjectRoom</c> as to any room. No bug number yet: the test is red with the category
    /// <c>Bug</c> until it has one.
    /// </summary>
    [Fact]
    [Trait("Category", "Bug")]
    public async Task UpdateRoomsQuota_OnAProject_DoesNotSetAQuota()
    {
        // Arrange: the room quota switched on, and an ordinary room as the positive control for the route.
        const long quota = 100 * 1024 * 1024;
        await WebApiHttpClient.Authenticate(Owner);
        await SettingsQuotaApi.SaveRoomQuotaSettingsAsync(
            new QuotaSettingsRequestDto(true, new QuotaSettingsRequestDtoDefaultQuota(500 * 1024 * 1024)),
            TestContext.Current.CancellationToken);

        var projectId = await CreateProjectAsync();
        await ActAsync(Owner);
        var roomId = (await RoomsApi.CreateRoomAsync(
            new CreateRoomRequestDto("Autotest Quota Room", roomType: RoomType.CustomRoom), TestContext.Current.CancellationToken)).Response.Id;

        await FilesQuotaApi.UpdateRoomsQuotaAsync(new UpdateRoomsQuotaRequestDto([new(roomId)], quota), TestContext.Current.CancellationToken);
        (await RoomInfoAsOwnerAsync(roomId)).QuotaLimit.Should().Be(quota, "the premise: the same call sets a quota on an ordinary room");

        // Act: refused or ignored are both fine, a quota on the project is not.
        await StatusOfAsync(async () => await FilesQuotaApi.UpdateRoomsQuotaAsync(
            new UpdateRoomsQuotaRequestDto([new(projectId)], quota), TestContext.Current.CancellationToken));

        // Assert
        (await RoomInfoAsOwnerAsync(projectId)).QuotaLimit.Should().NotBe(quota);
    }
}
