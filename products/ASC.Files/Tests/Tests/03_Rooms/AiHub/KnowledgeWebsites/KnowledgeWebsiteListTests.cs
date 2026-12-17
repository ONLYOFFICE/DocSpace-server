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
/// <c>getKnowledgeWebsites</c> (<c>GET files/rooms/{id}/websites</c>) called by the owner: the order, the filter by
/// address, the page with its total, and the values and ids it refuses. The call is made over raw HTTP, since the
/// pinned SDK predates it.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeWebsiteListTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    [Fact]
    public async Task List_NoSort_NewestFirstWithTotal()
    {
        var roomId = await CreateRoomWithThreeWebsitesAsync();

        var page = await GetWebsitesAsync(roomId);

        UrlsOf(page).Should().Equal("https://c.example.com", "https://b.example.com", "https://a.example.com");
        page.Total.Should().Be(3);
    }

    [Fact]
    public async Task List_NoSort_OrdersByCreationTimeNotById()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var a = await AddWebsiteAsync(roomId, "https://a.example.com");
        await AddWebsiteAsync(roomId, "https://b.example.com");
        await SetCreatedAsync(a.Id, DateTime.UtcNow.AddDays(1));

        var page = await GetWebsitesAsync(roomId);

        UrlsOf(page).Should().Equal("https://a.example.com", "https://b.example.com");
    }

    [Fact]
    public async Task List_SortedByCreationTimeAscending_OldestFirst()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var a = await AddWebsiteAsync(roomId, "https://a.example.com");
        await AddWebsiteAsync(roomId, "https://b.example.com");
        await AddWebsiteAsync(roomId, "https://c.example.com");
        await SetCreatedAsync(a.Id, DateTime.UtcNow.AddDays(1));

        var page = await GetWebsitesAsync(roomId, "?sortBy=DateAndTime&sortOrder=0");

        UrlsOf(page).Should().Equal("https://b.example.com", "https://c.example.com", "https://a.example.com");
    }

    [Fact]
    public async Task List_SortedByAddressAscending_AToC()
    {
        var roomId = await CreateRoomWithThreeWebsitesAsync("https://b.example.com", "https://c.example.com", "https://a.example.com");

        var page = await GetWebsitesAsync(roomId, "?sortBy=AZ&sortOrder=0");

        UrlsOf(page).Should().Equal("https://a.example.com", "https://b.example.com", "https://c.example.com");
    }

    [Fact]
    public async Task List_SortedByAddressDescending_CToA()
    {
        var roomId = await CreateRoomWithThreeWebsitesAsync("https://b.example.com", "https://c.example.com", "https://a.example.com");

        var page = await GetWebsitesAsync(roomId, "?sortBy=AZ&sortOrder=1");

        UrlsOf(page).Should().Equal("https://c.example.com", "https://b.example.com", "https://a.example.com");
    }

    [Fact]
    public async Task List_SortByWithoutSortOrder_Ascending()
    {
        var roomId = await CreateRoomWithThreeWebsitesAsync("https://b.example.com", "https://c.example.com", "https://a.example.com");

        var page = await GetWebsitesAsync(roomId, "?sortBy=AZ");

        UrlsOf(page).Should().Equal("https://a.example.com", "https://b.example.com", "https://c.example.com");
    }

    [Fact]
    public async Task List_SortThatDoesNotApply_SortsByCreationTime()
    {
        var roomId = await CreateRoomWithThreeWebsitesAsync();

        var page = await GetWebsitesAsync(roomId, "?sortBy=Size&sortOrder=1");

        UrlsOf(page).Should().Equal("https://c.example.com", "https://b.example.com", "https://a.example.com");
    }

    [Theory]
    [InlineData("?sortBy=typo")]
    [InlineData("?sortBy=typo&sortOrder=1")]
    [InlineData("?sortBy=999")]
    public async Task List_SortByThatIsNoSortField_Returns400(string query)
    {
        var roomId = await CreateRoomWithThreeWebsitesAsync();

        var valid = await GetWebsitesAsync(roomId, "?sortBy=size");
        using var response = await GetWebsitesResponseAsync(roomId, query);

        UrlsOf(valid).Should().HaveCount(3);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task List_FilteredByAddress_MatchesCaseInsensitively()
    {
        var roomId = await CreateRoomWithThreeWebsitesAsync();

        var page = await GetWebsitesAsync(roomId, "?filterValue=B.EXAMPLE");

        UrlsOf(page).Should().Equal("https://b.example.com");
        page.Total.Should().Be(1);
    }

    [Fact]
    public async Task List_RoomWithoutWebsites_EmptyPageAndTotal0()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();

        var page = await GetWebsitesAsync(roomId);

        page.Response.Should().BeEmpty();
        page.Total.Should().Be(0);
    }

    [Fact]
    public async Task List_Count1StartIndex1_SecondWebsiteAndTotal3()
    {
        var roomId = await CreateRoomWithThreeWebsitesAsync();

        var page = await GetWebsitesAsync(roomId, "?count=1&startIndex=1");

        UrlsOf(page).Should().Equal("https://b.example.com");
        page.Total.Should().Be(3);
    }

    [Fact]
    public async Task List_StartIndexPastTheEnd_EmptyPageAndTotal3()
    {
        var roomId = await CreateRoomWithThreeWebsitesAsync();

        var page = await GetWebsitesAsync(roomId, "?startIndex=3");

        page.Response.Should().BeEmpty();
        page.Total.Should().Be(3);
    }

    [Fact]
    public async Task List_Count100StartIndex0_ReturnsTheThreeWebsites()
    {
        var roomId = await CreateRoomWithThreeWebsitesAsync();

        var page = await GetWebsitesAsync(roomId, "?count=100&startIndex=0");

        UrlsOf(page).Should().Equal("https://c.example.com", "https://b.example.com", "https://a.example.com");
    }

    [Theory]
    [InlineData("?count=0")]
    [InlineData("?count=-1")]
    [InlineData("?count=101")]
    [InlineData("?count=")]
    [InlineData("?startIndex=-1")]
    public async Task List_CountOrStartIndexOutOfRange_Returns400(string query)
    {
        var roomId = await CreateRoomWithThreeWebsitesAsync();

        var valid = await GetWebsitesAsync(roomId);
        using var response = await GetWebsitesResponseAsync(roomId, query);

        UrlsOf(valid).Should().HaveCount(3);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    public static TheoryData<string> OtherIds => ["Instructions", "Custom", "Unknown"];

    [Theory]
    [MemberData(nameof(OtherIds))]
    public async Task List_IdThatIsNoKnowledgeRoom_Returns404(string kind)
    {
        await SetUpVectorizationAsync();
        var id = kind switch
        {
            "Instructions" => await CreateInstructionsRoomAsync(),
            "Custom" => (await CreateCustomRoom($"Autotest websites {Guid.NewGuid():N}")).Id,
            _ => int.MaxValue
        };

        using var response = await GetWebsitesResponseAsync(id);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ErrorMessageAsync(response)).Should().Be(NoRoomMessage);
    }

    private async Task<int> CreateRoomWithThreeWebsitesAsync(params string[] urls)
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();

        foreach (var url in urls.Length > 0 ? urls : ["https://a.example.com", "https://b.example.com", "https://c.example.com"])
        {
            await AddWebsiteAsync(roomId, url);
        }

        return roomId;
    }
}
