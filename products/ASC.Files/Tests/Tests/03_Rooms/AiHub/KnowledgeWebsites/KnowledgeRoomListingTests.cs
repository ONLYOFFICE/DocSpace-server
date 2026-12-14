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
/// <c>getFolderByFolderId</c> (<c>GET files/{folderId}</c>) of a Knowledge room: its websites come first in the paged
/// list, then its files, and <c>count</c> and <c>total</c> include them. Every other folder answers no <c>websites</c>.
/// The listing is read as raw JSON, since the pinned SDK model drops the field.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeRoomListingTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    private const string ByAddressAscending = "&sortBy=AZ&sortOrder=0";

    private static readonly string[] _twoWebsites = ["https://a.example.com", "https://b.example.com"];

    private static readonly string[] _threeFiles = ["a.docx", "b.docx", "c.docx"];

    [Fact]
    public async Task Listing_Count4StartIndex0_WebsitesThenTheFirstTwoFiles()
    {
        var roomId = await CreateKnowledgeRoomAsync(_twoWebsites, _threeFiles);

        var page = await GetListingAsync(roomId, "?count=4&startIndex=0" + ByAddressAscending);

        page.WebsiteUrls.Should().Equal(_twoWebsites);
        page.Files.Should().Equal("a.docx", "b.docx");
        page.Count.Should().Be(4);
        page.Total.Should().Be(5);
    }

    [Fact]
    public async Task Listing_Website_CarriesItsIdCreatorAndAddress()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var added = await AddWebsiteAsync(roomId, "https://partner-portal.example.com/help");

        var page = await GetListingAsync(roomId);

        var website = page.Websites.Should().ContainSingle().Subject;
        website.Id.Should().Be(added.Id);
        website.Url.Should().Be("https://partner-portal.example.com/help");
        website.CreatedBy.Id.Should().Be(Owner.Id);
        website.Created.Should().BeCloseTo(added.Created, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Listing_Count2StartIndex0_PageFilledByTheWebsitesWithTheFullTotal()
    {
        var roomId = await CreateKnowledgeRoomAsync(_twoWebsites, _threeFiles);

        var page = await GetListingAsync(roomId, "?count=2&startIndex=0" + ByAddressAscending);

        page.WebsiteUrls.Should().Equal(_twoWebsites);
        page.Files.Should().BeEmpty();
        page.Count.Should().Be(2);
        page.Total.Should().Be(5);
    }

    [Fact]
    public async Task Listing_Count2StartIndex1_StartsInsideTheWebsites()
    {
        var roomId = await CreateKnowledgeRoomAsync(_twoWebsites, _threeFiles);

        var page = await GetListingAsync(roomId, "?count=2&startIndex=1" + ByAddressAscending);

        page.WebsiteUrls.Should().Equal("https://b.example.com");
        page.Files.Should().Equal("a.docx");
        page.Total.Should().Be(5);
    }

    [Fact]
    public async Task Listing_Count2StartIndex2_FirstFilesRightAfterTheWebsites()
    {
        var roomId = await CreateKnowledgeRoomAsync(_twoWebsites, _threeFiles);

        var page = await GetListingAsync(roomId, "?count=2&startIndex=2" + ByAddressAscending);

        page.WebsiteUrls.Should().BeEmpty();
        page.Files.Should().Equal("a.docx", "b.docx");
        page.Total.Should().Be(5);
    }

    [Fact]
    public async Task Listing_Count2StartIndex3_FilesOffsetByTheWebsites()
    {
        var roomId = await CreateKnowledgeRoomAsync(_twoWebsites, _threeFiles);

        var page = await GetListingAsync(roomId, "?count=2&startIndex=3" + ByAddressAscending);

        page.WebsiteUrls.Should().BeEmpty();
        page.Files.Should().Equal("b.docx", "c.docx");
        page.Total.Should().Be(5);
    }

    [Fact]
    public async Task Listing_Count4StartIndex4_PastTheWebsitesTheThirdFileOnly()
    {
        var roomId = await CreateKnowledgeRoomAsync(_twoWebsites, _threeFiles);

        var page = await GetListingAsync(roomId, "?count=4&startIndex=4" + ByAddressAscending);

        page.WebsiteUrls.Should().BeEmpty();
        page.Files.Should().Equal("c.docx");
        page.Count.Should().Be(1);
        page.Total.Should().Be(5);
    }

    [Fact]
    public async Task Listing_SortedByAddressDescending_WebsitesAndFilesEachInTheirOwnOrder()
    {
        var roomId = await CreateKnowledgeRoomAsync(_twoWebsites, _threeFiles);

        var page = await GetListingAsync(roomId, "?sortBy=AZ&sortOrder=1");

        page.WebsiteUrls.Should().Equal("https://b.example.com", "https://a.example.com");
        page.Files.Should().Equal("c.docx", "b.docx", "a.docx");
    }

    [Fact]
    public async Task Listing_SortedByCreationTime_WebsitesNewestFirst()
    {
        var roomId = await CreateKnowledgeRoomAsync(["https://a.example.com", "https://b.example.com", "https://c.example.com"], []);

        var page = await GetListingAsync(roomId, "?sortBy=DateAndTimeCreation&sortOrder=1");

        page.WebsiteUrls.Should().Equal("https://c.example.com", "https://b.example.com", "https://a.example.com");
    }

    [Fact]
    public async Task Listing_RoomWithoutWebsites_EmptyWebsitesAndTheFilesAlone()
    {
        var roomId = await CreateKnowledgeRoomAsync([], _threeFiles);

        var page = await GetListingAsync(roomId, "?count=2&startIndex=1" + ByAddressAscending);

        page.WebsiteUrls.Should().NotBeNull().And.BeEmpty();
        page.Files.Should().Equal("b.docx", "c.docx");
        page.Count.Should().Be(2);
        page.Total.Should().Be(3);
    }

    public static TheoryData<string> OtherFolders => ["Custom", "Instructions", "MyDocuments"];

    [Theory]
    [MemberData(nameof(OtherFolders))]
    public async Task Listing_OtherFolder_CarriesNoWebsites(string kind)
    {
        await SetUpVectorizationAsync();
        var folderId = kind switch
        {
            "Custom" => (await CreateCustomRoom($"Autotest websites {Guid.NewGuid():N}")).Id,
            "Instructions" => await CreateInstructionsRoomAsync(),
            _ => await GetUserFolderIdAsync(Owner)
        };

        var page = await GetListingAsync(folderId);

        page.Websites.Should().BeNull();
    }
}
