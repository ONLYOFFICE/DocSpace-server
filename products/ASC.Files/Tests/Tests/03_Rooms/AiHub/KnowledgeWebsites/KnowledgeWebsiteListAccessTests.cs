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
/// Who may call <c>getKnowledgeWebsites</c>, which needs read access to the Knowledge room, and the order by the
/// account that added each website, which needs a second account.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeWebsiteListAccessTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    [Fact]
    public async Task List_ByAViewer_GetsThePage()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        await AddWebsiteAsync(roomId, "https://example.com/pricing");
        var viewer = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, viewer, FileShare.Read);

        await _filesClient.Authenticate(viewer);
        var page = await GetWebsitesAsync(roomId);

        UrlsOf(page).Should().Equal("https://example.com/pricing");
        page.Total.Should().Be(1);
    }

    [Fact]
    public async Task List_ByAUserWithNoRoleInTheRoom_Returns403()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        await AddWebsiteAsync(roomId, "https://example.com/pricing");
        var outsider = await InviteContact(EmployeeType.User);

        var ownersPage = await GetWebsitesAsync(roomId);
        await _filesClient.Authenticate(outsider);
        using var response = await GetWebsitesResponseAsync(roomId);

        UrlsOf(ownersPage).Should().Equal("https://example.com/pricing");
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorMessageAsync(response)).Should().Be(NoRightMessage);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task List_SortedByAuthor_GroupsByCreatorThenById(int sortOrder)
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var member = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, member, FileShare.ContentCreator);
        await AddWebsiteAsync(roomId, "https://owner-1.example.com");
        await _filesClient.Authenticate(member);
        await AddWebsiteAsync(roomId, "https://member.example.com");
        await _filesClient.Authenticate(Owner);
        await AddWebsiteAsync(roomId, "https://owner-2.example.com");

        var page = await GetWebsitesAsync(roomId, $"?sortBy=Author&sortOrder={sortOrder}");

        List<(Guid Creator, string Url)> added =
        [
            (Owner.Id, "https://owner-1.example.com"),
            (member.Id, "https://member.example.com"),
            (Owner.Id, "https://owner-2.example.com")
        ];
        var expected = sortOrder == 0
            ? added.Select((w, i) => (w.Creator, w.Url, i)).OrderBy(w => w.Creator.ToString(), StringComparer.Ordinal).ThenBy(w => w.i)
            : added.Select((w, i) => (w.Creator, w.Url, i)).OrderByDescending(w => w.Creator.ToString(), StringComparer.Ordinal).ThenByDescending(w => w.i);
        UrlsOf(page).Should().Equal(expected.Select(w => w.Url));
    }
}
