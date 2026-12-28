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
/// <c>deleteKnowledgeWebsite</c>: the owner of the Knowledge room and its room managers may delete any website, the
/// account that added one only while it may create content there; another member gets 403; a website the room does not hold and an id that is no Knowledge
/// room get 404.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeWebsiteDeleteTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    [Fact]
    public async Task Delete_ByTheContentCreatorWhoAddedIt_IsNoLongerListed()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var creator = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        await _filesClient.Authenticate(creator);
        var website = await AddWebsiteAsync(roomId, "https://203.0.113.1/pricing");
        var kept = await AddWebsiteAsync(roomId, "https://203.0.113.1/kept");

        await DeleteWebsiteAsync(roomId, website.Id);

        var page = await GetWebsitesAsync(roomId);
        UrlsOf(page).Should().Equal("https://203.0.113.1/kept");
        page.Response!.Single().Id.Should().Be(kept.Id);
    }

    [Fact]
    public async Task Delete_ByARoomManager_AWebsiteAContentCreatorAdded_IsDeleted()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var creator = await InviteContact(EmployeeType.User);
        var manager = await InviteContact(EmployeeType.RoomAdmin);
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        await InviteToRoom(roomId, manager, FileShare.RoomManager);
        await _filesClient.Authenticate(creator);
        var website = await AddWebsiteAsync(roomId, "https://203.0.113.1/pricing");

        await _filesClient.Authenticate(manager);
        await DeleteWebsiteAsync(roomId, website.Id);

        (await PollStoredUrlsAsync(roomId, stored => stored.Count == 0)).Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_ByTheRoomOwner_AWebsiteAContentCreatorAdded_IsDeleted()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var creator = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        await _filesClient.Authenticate(creator);
        var website = await AddWebsiteAsync(roomId, "https://203.0.113.1/pricing");

        await _filesClient.Authenticate(Owner);
        await DeleteWebsiteAsync(roomId, website.Id);

        (await PollStoredUrlsAsync(roomId, stored => stored.Count == 0)).Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_ByAnotherContentCreator_Returns403AndTheWebsiteStays()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var creator = await InviteContact(EmployeeType.User);
        var another = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        await InviteToRoom(roomId, another, FileShare.ContentCreator);
        await _filesClient.Authenticate(creator);
        var website = await AddWebsiteAsync(roomId, "https://203.0.113.1/pricing");

        await _filesClient.Authenticate(another);
        using var response = await DeleteWebsiteResponseAsync(roomId, website.Id);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorMessageAsync(response)).Should().Be(NoRightMessage);
        (await StoredUrlsAsync(roomId)).Should().Equal("https://203.0.113.1/pricing");
    }

    [Fact]
    public async Task Delete_ByAViewer_Returns403AndTheWebsiteStays()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var website = await AddWebsiteAsync(roomId, "https://203.0.113.1/pricing");
        var viewer = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, viewer, FileShare.Read);

        await _filesClient.Authenticate(viewer);
        using var response = await DeleteWebsiteResponseAsync(roomId, website.Id);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorMessageAsync(response)).Should().Be(NoRightMessage);
        (await StoredUrlsAsync(roomId)).Should().Equal("https://203.0.113.1/pricing");
    }

    [Fact]
    public async Task Delete_ByTheCreatorMadeAViewer_Returns403AndTheWebsiteStays()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var creator = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        await _filesClient.Authenticate(creator);
        var website = await AddWebsiteAsync(roomId, "https://203.0.113.1/pricing");
        await _filesClient.Authenticate(Owner);
        await InviteToRoom(roomId, creator, FileShare.Read);

        await _filesClient.Authenticate(creator);
        using var response = await DeleteWebsiteResponseAsync(roomId, website.Id);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorMessageAsync(response)).Should().Be(NoRightMessage);
        (await StoredUrlsAsync(roomId)).Should().Equal("https://203.0.113.1/pricing");
    }

    [Fact]
    public async Task Delete_VectorizationOff_ByTheOwnerWhoAddedIt_IsDeleted()
    {
        var roomId = await CreateInstructionsRoomAsync();
        await MakeKnowledgeRoomAsync(roomId);
        var websiteId = await InsertWebsiteAsync(roomId, "https://203.0.113.1/pricing", Owner.Id);

        await DeleteWebsiteAsync(roomId, websiteId);

        (await PollStoredUrlsAsync(roomId, stored => stored.Count == 0)).Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_ByAUserWithNoRoleInTheRoom_Returns403AndTheWebsiteStays()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var website = await AddWebsiteAsync(roomId, "https://203.0.113.1/pricing");
        var outsider = await InviteContact(EmployeeType.RoomAdmin);

        await _filesClient.Authenticate(outsider);
        using var response = await DeleteWebsiteResponseAsync(roomId, website.Id);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorMessageAsync(response)).Should().Be(NoRightMessage);
        (await StoredUrlsAsync(roomId)).Should().Equal("https://203.0.113.1/pricing");
    }

    [Fact]
    public async Task Delete_ThroughAnotherKnowledgeRoom_Returns404AndTheWebsiteStays()
    {
        await SetUpWebsitesAsync();
        var roomA = await CreateKnowledgeRoomAsync();
        var roomB = await CreateKnowledgeRoomAsync();
        var website = await AddWebsiteAsync(roomB, "https://203.0.113.1/pricing");

        using var response = await DeleteWebsiteResponseAsync(roomA, website.Id);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ErrorMessageAsync(response)).Should().Be(NoWebsiteMessage);
        (await StoredUrlsAsync(roomB)).Should().Equal("https://203.0.113.1/pricing");
    }

    [Fact]
    public async Task Delete_Twice_SecondReturns404()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var website = await AddWebsiteAsync(roomId, "https://203.0.113.1/pricing");
        await DeleteWebsiteAsync(roomId, website.Id);

        using var response = await DeleteWebsiteResponseAsync(roomId, website.Id);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ErrorMessageAsync(response)).Should().Be(NoWebsiteMessage);
    }

    [Theory]
    [InlineData("Instructions")]
    [InlineData("Custom")]
    [InlineData("Missing")]
    public async Task Delete_IdThatIsNoKnowledgeRoom_Returns404(string kind)
    {
        await SetUpWebsitesAsync();
        var knowledgeRoomId = await CreateKnowledgeRoomAsync();
        var website = await AddWebsiteAsync(knowledgeRoomId, "https://203.0.113.1/pricing");
        var id = kind switch
        {
            "Instructions" => await CreateInstructionsRoomAsync(),
            "Custom" => (await CreateCustomRoom($"Autotest websites {Guid.NewGuid():N}")).Id,
            _ => int.MaxValue
        };

        using var response = await DeleteWebsiteResponseAsync(id, website.Id);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ErrorMessageAsync(response)).Should().Be(NoRoomMessage);
        (await StoredUrlsAsync(knowledgeRoomId)).Should().Equal("https://203.0.113.1/pricing");
    }
}
