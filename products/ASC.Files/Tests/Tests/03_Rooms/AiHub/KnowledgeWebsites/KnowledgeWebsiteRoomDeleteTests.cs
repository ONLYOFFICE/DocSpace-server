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


namespace ASC.Files.Tests.Tests._03_Rooms.AiHub.KnowledgeWebsites;

/// <summary>
/// Websites go with their Knowledge room: deleting the room marks its rows in its transaction and the AI
/// worker removes them once their chunks are deleted, and a room created afterwards starts with none.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeWebsiteRoomDeleteTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    [Fact]
    public async Task DeleteRoom_WithWebsites_RemovesThemAndANewRoomHoldsNone()
    {
        await SetUpWebsitesAsync();
        var deletedRoomId = await CreateKnowledgeRoomAsync();
        await AddWebsiteAsync(deletedRoomId, "https://203.0.113.1/pricing");
        await AddWebsiteAsync(deletedRoomId, "https://203.0.113.1/help");
        (await StoredUrlsAsync(deletedRoomId)).Should().HaveCount(2);

        await DeleteRoomAndWaitAsync(deletedRoomId);
        var newRoomId = await CreateKnowledgeRoomAsync();

        using var response = await GetWebsitesResponseAsync(deletedRoomId);
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ErrorMessageAsync(response)).Should().Be(NoRoomMessage);
        (await PollStoredUrlsAsync(deletedRoomId, stored => stored.Count == 0)).Should().BeEmpty();

        var page = await GetWebsitesAsync(newRoomId);
        page.Response.Should().BeEmpty();
        page.Total.Should().Be(0);
    }
}
