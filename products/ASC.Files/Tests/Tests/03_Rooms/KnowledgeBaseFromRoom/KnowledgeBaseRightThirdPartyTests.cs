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

namespace ASC.Files.Tests.Tests._03_Rooms.KnowledgeBaseFromRoom;

/// <summary>
/// <c>security.CreateKnowledgeBase</c> of a room on a connected storage. Skipped unless Nextcloud is configured in
/// the environment.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "KnowledgeBaseFromRoom")]
[Trait("Requires", "Nextcloud")]
[Collection("Nextcloud")]
public class KnowledgeBaseRightThirdPartyTests(AspireAppFixture fixture) : ThirdPartyTestBase(fixture)
{
    protected override bool PlantsAiProfile => true;

    [Fact]
    public async Task CreateKnowledgeBase_RoomOnAThirdPartyStorage_IsFalse()
    {
        RequireNextcloud();
        await Fixture.PlantVectorizationSettingsAsync(TenantId, TestContext.Current.CancellationToken);
        var files = new RawApiClient(_filesClient);
        var ownRoom = await CreateCustomRoom("Autotest KB right own storage");
        var (_, _, roomId) = await CreateNextcloudRoom(UniqueTitle("KB right"));

        using var ownResponse = await files.GetAsync($"api/2.0/files/rooms/{ownRoom.Id}", TestContext.Current.CancellationToken);
        using var response = await files.GetAsync($"api/2.0/files/rooms/{roomId}", TestContext.Current.CancellationToken);

        Flag(await files.ReadAsync<JsonElement>(ownResponse, TestContext.Current.CancellationToken)).Should().BeTrue("the portal is set up for a room on its own storage");
        Flag(await files.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken)).Should().BeFalse();
    }

    /// <summary>Read over raw HTTP: the security model of the pinned SDK has no <c>CreateKnowledgeBase</c> member.</summary>
    private static bool Flag(JsonElement room)
    {
        return room.GetProperty("security").GetProperty("CreateKnowledgeBase").GetBoolean();
    }
}
