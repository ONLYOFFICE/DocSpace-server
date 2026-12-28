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
/// The websites of a Knowledge room on a portal with vectorization and without web search: adding one and indexing a
/// failed one again are refused with 403, and <c>security.Vectorization</c> of a website is false, while a file is still
/// uploaded to the room and the account that added a website still deletes it. The websites are written by SQL, since
/// adding one through the API is refused here.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeWebsiteWebSearchOffTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    private const int Failed = 2;

    [Fact]
    public async Task Add_WebSearchOff_Returns403AndAddsNothing_WhileAFileIsUploaded()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();

        using var response = await AddWebsiteResponseAsync(roomId, "https://203.0.113.1/pricing");
        await UploadFileAsync(roomId, "a.docx");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorMessageAsync(response)).Should().Be(NoRightMessage);
        (await StoredUrlsAsync(roomId)).Should().BeEmpty();
        (await GetListingAsync(roomId)).Files.Should().Equal("a.docx");
    }

    [Fact]
    public async Task Add_WebSearchOff_AddressThatIsNoWebAddress_Returns403BeforeTheAddressIsChecked()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();

        using var response = await AddWebsiteResponseAsync(roomId, "example.com/pricing");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorMessageAsync(response)).Should().Be(NoRightMessage);
    }

    [Fact]
    public async Task Add_WebSearchOff_IdThatIsNoKnowledgeRoom_Returns404()
    {
        await SetUpVectorizationAsync();
        var instructionsRoomId = await CreateInstructionsRoomAsync();

        using var response = await AddWebsiteResponseAsync(instructionsRoomId, "https://203.0.113.1/pricing");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ErrorMessageAsync(response)).Should().Be(NoRoomMessage);
    }

    [Fact]
    public async Task Retry_WebSearchOff_Returns403AndTheWebsiteStaysFailed()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var websiteId = await InsertWebsiteAsync(roomId, "https://203.0.113.1/pricing", Owner.Id, Failed);

        using var response = await RetryWebsitesResponseAsync(roomId, websiteId);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorMessageAsync(response)).Should().Be(NoRightMessage);
        (await GetWebsitesAsync(roomId)).Response!.Select(w => (w.Id, w.VectorizationStatus)).Should().Equal((websiteId, Failed));
    }

    [Fact]
    public async Task Security_Vectorization_WebSearchOff_FalseForAFailedWebsite()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        await InsertWebsiteAsync(roomId, "https://203.0.113.1/pricing", Owner.Id, Failed);

        (await GetWebsitesAsync(roomId)).Response!.Single().Security!["Vectorization"].Should().BeFalse();
        (await GetListingAsync(roomId)).Websites!.Single().Security!["Vectorization"].Should().BeFalse();
    }

    [Fact]
    public async Task Delete_WebSearchOff_ByTheContentCreatorWhoAddedIt_IsDeleted()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var creator = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        var websiteId = await InsertWebsiteAsync(roomId, "https://203.0.113.1/pricing", creator.Id);

        await _filesClient.Authenticate(creator);
        await DeleteWebsiteAsync(roomId, websiteId);

        (await GetWebsitesAsync(roomId)).Response.Should().BeEmpty();
        (await PollStoredUrlsAsync(roomId, stored => stored.Count == 0)).Should().BeEmpty();
    }
}
