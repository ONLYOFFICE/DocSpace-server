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
/// The filters of <c>getFolderByFolderId</c> (<c>GET files/{folderId}</c>) on the websites of a Knowledge room: a type
/// filter, an extension and a metadata filter leave them out, the search text matches their address and title, and the creator
/// filter, of an account or of a group, selects them as it selects files. The listing is read as raw JSON, since the pinned SDK model drops the field.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeRoomListingFilterTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    private const int DocumentsOnly = 3;

    private const int ByUser = 8;

    private static readonly string[] _twoWebsites = ["https://203.0.113.1/a", "https://203.0.113.1/b"];

    private static readonly string[] _threeFiles = ["a.docx", "b.docx", "c.docx"];

    [Fact]
    public async Task Listing_FilterTypeDocuments_NoWebsitesAndTheDocumentsAlone()
    {
        var roomId = await CreateKnowledgeRoomAsync(_twoWebsites, _threeFiles);

        var page = await GetListingAsync(roomId, $"?filterType={DocumentsOnly}");

        page.WebsiteUrls.Should().NotBeNull().And.BeEmpty();
        page.Files.Should().HaveCount(3);
        page.Total.Should().Be(3);
    }

    [Fact]
    public async Task Listing_Extension_NoWebsitesAndTheFilesOfThatExtension()
    {
        var roomId = await CreateKnowledgeRoomAsync(_twoWebsites, ["a.docx", "b.xlsx"]);

        var page = await WaitForListingAsync(roomId, "?extension=docx", p => p.Files.Count > 0);

        page.WebsiteUrls.Should().NotBeNull().And.BeEmpty();
        page.Files.Should().Equal("a.docx");
        page.Total.Should().Be(1);
    }

    [Fact]
    public async Task Listing_MetadataFilter_NoWebsites()
    {
        var roomId = await CreateKnowledgeRoomAsync(_twoWebsites, _threeFiles);
        var template = (await _metadataApi.CreateTemplateAsync(
            new CreateMetadataTemplateRequestDto($"Template {Guid.NewGuid():N}", true, [new MetadataFieldRequest("Client", MetadataFieldType.String)]),
            TestContext.Current.CancellationToken)).Response;

        var page = await GetListingAsync(roomId, $"?metadataTemplateId={template.Id}");

        page.WebsiteUrls.Should().NotBeNull().And.BeEmpty();
        page.Total.Should().Be(0);
    }

    [Fact]
    public async Task Listing_FilterValue_TheMatchingWebsiteAndFile()
    {
        var roomId = await CreateKnowledgeRoomAsync(["https://203.0.113.1/pricing", "https://203.0.113.1/help"], ["pricing.docx", "help.docx"]);

        var page = await WaitForListingAsync(roomId, "?filterValue=pricing", p => p.Files.Count > 0);

        page.WebsiteUrls.Should().Equal("https://203.0.113.1/pricing");
        page.Files.Should().Equal("pricing.docx");
        page.Total.Should().Be(2);
    }

    [Fact]
    public async Task Listing_FilterValueInOtherCase_MatchesTheAddress()
    {
        var roomId = await CreateKnowledgeRoomAsync(["https://203.0.113.1/pricing", "https://203.0.113.1/help"], []);

        var page = await GetListingAsync(roomId, "?filterValue=PRICING");

        page.WebsiteUrls.Should().Equal("https://203.0.113.1/pricing");
        page.Total.Should().Be(1);
    }

    [Fact]
    public async Task Listing_FilterValue_MatchesTheTitle()
    {
        var roomId = await CreateKnowledgeRoomAsync(["https://203.0.113.1/help"], []);
        await InsertWebsiteAsync(roomId, "https://203.0.113.1/a", Owner.Id, title: "Pricing - Example");

        var page = await GetListingAsync(roomId, "?filterValue=pricing");

        page.WebsiteUrls.Should().Equal("https://203.0.113.1/a");
        page.Total.Should().Be(1);
    }

    [Fact]
    public async Task Listing_CreatorFilter_TheWebsiteThatCreatorAdded()
    {
        var (roomId, creator) = await CreateRoomWithWebsitesOfTwoCreatorsAsync();

        var page = await GetListingAsync(roomId, $"?userIdOrGroupId={creator.Id}");

        page.WebsiteUrls.Should().Equal("https://203.0.113.1/creator");
        page.Files.Should().BeEmpty();
        page.Total.Should().Be(1);
    }

    [Fact]
    public async Task Listing_CreatorFilterExcluded_TheWebsitesAndFilesOfOthers()
    {
        var (roomId, creator) = await CreateRoomWithWebsitesOfTwoCreatorsAsync();

        var page = await GetListingAsync(roomId, $"?userIdOrGroupId={creator.Id}&excludeSubject=true");

        page.WebsiteUrls.Should().Equal("https://203.0.113.1/owner");
        page.Files.Should().Equal("owner.docx");
        page.Total.Should().Be(2);
    }

    [Fact]
    public async Task Listing_GroupFilter_TheWebsitesItsMembersAdded()
    {
        var roomId = await CreateKnowledgeRoomAsync(["https://203.0.113.1/owner"], []);
        var first = await InviteContact(EmployeeType.User);
        var second = await InviteContact(EmployeeType.User);
        var other = await InviteContact(EmployeeType.User);
        foreach (var (user, url) in new[] { (first, "https://203.0.113.1/first"), (second, "https://203.0.113.1/second"), (other, "https://203.0.113.1/other") })
        {
            await InviteToRoom(roomId, user, FileShare.ContentCreator);
            await _filesClient.Authenticate(user);
            await AddWebsiteAsync(roomId, url);
            await _filesClient.Authenticate(Owner);
        }

        var group = (await _groupApi.AddGroupAsync(
            new GroupRequestDto([first.Id, second.Id], first.Id, Guid.NewGuid().ToString("N")[..10]), TestContext.Current.CancellationToken)).Response;

        var page = await GetListingAsync(roomId, $"?filterType={ByUser}&userIdOrGroupId={group.Id}");

        page.WebsiteUrls.Should().BeEquivalentTo("https://203.0.113.1/first", "https://203.0.113.1/second");
        page.Total.Should().Be(2);
    }

    /// <summary>A Knowledge room with a website and a file of the owner and a website of a content creator.</summary>
    private async Task<(int RoomId, User Creator)> CreateRoomWithWebsitesOfTwoCreatorsAsync()
    {
        var roomId = await CreateKnowledgeRoomAsync(["https://203.0.113.1/owner"], ["owner.docx"]);
        var creator = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);

        await _filesClient.Authenticate(creator);
        await AddWebsiteAsync(roomId, "https://203.0.113.1/creator");
        await _filesClient.Authenticate(Owner);

        return (roomId, creator);
    }

    /// <summary>
    /// Polls the listing until <paramref name="until"/> holds or the deadline passes, and returns the last page: with a
    /// search text or an extension the files are found through the full-text index, which is written after the file is created.
    /// </summary>
    private async Task<Listing> WaitForListingAsync(int roomId, string query, Func<Listing, bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            var page = await GetListingAsync(roomId, query);

            if (until(page) || DateTime.UtcNow >= deadline)
            {
                return page;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }
}
