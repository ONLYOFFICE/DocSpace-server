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

[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeRoomSearchFolderTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    private const int DocumentsOnly = 3;

    private static readonly string[] _twoWebsites = ["https://203.0.113.1/a", "https://203.0.113.1/b"];

    private static readonly string[] _threeFiles = ["a.docx", "b.docx", "c.docx"];

    [Fact]
    public async Task SearchFolder_Count4StartIndex0_WebsitesThenTheFirstTwoFiles()
    {
        var roomId = await CreateKnowledgeRoomAsync(_twoWebsites, _threeFiles);

        var page = await SearchFolderAsync(roomId, new { count = 4, startIndex = 0, sortBy = "AZ" });

        page.WebsiteUrls.Should().Equal(_twoWebsites);
        page.Files.Should().Equal("a.docx", "b.docx");
        page.Count.Should().Be(4);
        page.Total.Should().Be(5);
    }

    [Fact]
    public async Task SearchFolder_Count2StartIndex1_StartsInsideTheWebsites()
    {
        var roomId = await CreateKnowledgeRoomAsync(_twoWebsites, _threeFiles);

        var page = await SearchFolderAsync(roomId, new { count = 2, startIndex = 1, sortBy = "AZ" });

        page.WebsiteUrls.Should().Equal("https://203.0.113.1/b");
        page.Files.Should().Equal("a.docx");
        page.Count.Should().Be(2);
        page.Total.Should().Be(5);
    }

    [Fact]
    public async Task SearchFolder_Count4StartIndex4_PastTheWebsitesTheThirdFileOnly()
    {
        var roomId = await CreateKnowledgeRoomAsync(_twoWebsites, _threeFiles);

        var page = await SearchFolderAsync(roomId, new { count = 4, startIndex = 4, sortBy = "AZ" });

        page.WebsiteUrls.Should().NotBeNull().And.BeEmpty();
        page.Files.Should().Equal("c.docx");
        page.Count.Should().Be(1);
        page.Total.Should().Be(5);
    }

    [Fact]
    public async Task SearchFolder_FilterValue_TheMatchingWebsiteAndFile()
    {
        var roomId = await CreateKnowledgeRoomAsync(["https://203.0.113.1/pricing", "https://203.0.113.1/help"], ["pricing.docx", "help.docx"]);

        var page = await WaitForFilesAsync(roomId, new { count = 100, filterValue = "pricing" });

        page.WebsiteUrls.Should().Equal("https://203.0.113.1/pricing");
        page.Files.Should().Equal("pricing.docx");
        page.Total.Should().Be(2);
    }

    [Fact]
    public async Task SearchFolder_FilterTypeDocuments_NoWebsitesAndTheDocumentsAlone()
    {
        var roomId = await CreateKnowledgeRoomAsync(_twoWebsites, _threeFiles);

        var page = await SearchFolderAsync(roomId, new { count = 100, filterType = DocumentsOnly });

        page.WebsiteUrls.Should().NotBeNull().And.BeEmpty();
        page.Files.Should().BeEquivalentTo(_threeFiles);
        page.Total.Should().Be(3);
    }

    [Fact]
    public async Task SearchFolder_CustomRoom_CarriesNoWebsites()
    {
        await SetUpWebsitesAsync();
        var roomId = (await CreateCustomRoom($"Autotest websites {Guid.NewGuid():N}")).Id;

        var page = await SearchFolderAsync(roomId, new { count = 100 });

        page.Websites.Should().BeNull();
    }

    private async Task<Listing> SearchFolderAsync(int folderId, object search)
    {
        using var response = await Files.PostAsync($"api/2.0/files/{folderId}/search", search, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        var content = await Files.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        var websites = content.TryGetProperty("websites", out var websitesElement)
            ? websitesElement.Deserialize<List<Website>>(JsonSerializerOptions.Web)
            : null;

        List<string> files = [.. content.GetProperty("files").EnumerateArray().Select(f => f.GetProperty("title").GetString()!)];

        return new Listing(websites, files, content.GetProperty("count").GetInt32(), content.GetProperty("total").GetInt32());
    }

    private async Task<Listing> WaitForFilesAsync(int roomId, object search)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            var page = await SearchFolderAsync(roomId, search);

            if (page.Files.Count > 0 || DateTime.UtcNow >= deadline)
            {
                return page;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }
}
