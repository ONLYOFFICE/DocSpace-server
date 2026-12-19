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
/// <c>addKnowledgeWebsite</c> (<c>POST files/rooms/{id}/websites</c>): the host of a well-formed address is checked
/// against the blacklist of user-supplied addresses before it is stored. Only IP literals are used, so no test resolves
/// a name; <c>127.0.0.1</c> is blocked by the default list and by the shorter one the test profiles give some services.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeWebsiteAddHostTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    [Theory]
    [InlineData("http://127.0.0.1/")]
    [InlineData("http://10.0.0.1/")]
    [InlineData("http://[::1]/")]
    public async Task Add_BlockedAddress_Returns400AndAddsNothing(string url)
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        await AddWebsiteAsync(roomId, "https://203.0.113.1/pricing");

        using var response = await AddWebsiteResponseAsync(roomId, url);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ErrorMessageAsync(response)).Should().Be(HostNotAllowedMessage);
        (await StoredUrlsAsync(roomId)).Should().Equal("https://203.0.113.1/pricing");
    }
}
