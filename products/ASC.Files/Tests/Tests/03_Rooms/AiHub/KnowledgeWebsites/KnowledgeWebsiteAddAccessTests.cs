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
/// Who may call <c>addKnowledgeWebsite</c>: the right to create content in the Knowledge room, which a room manager and
/// a content creator have and a viewer has not, and which nobody has while vectorization is off. A portal without web
/// search is in <see cref="KnowledgeWebsiteWebSearchOffTests"/>.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeWebsiteAddAccessTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    public static TheoryData<EmployeeType, FileShare> Creators => new()
    {
        { EmployeeType.User, FileShare.ContentCreator },
        { EmployeeType.RoomAdmin, FileShare.RoomManager }
    };

    [Theory]
    [MemberData(nameof(Creators))]
    public async Task Add_ByAMemberWhoMayCreateContent_IsAdded(EmployeeType employeeType, FileShare access)
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var member = await InviteContact(employeeType);
        await InviteToRoom(roomId, member, access);

        await _filesClient.Authenticate(member);
        var website = await AddWebsiteAsync(roomId, "https://203.0.113.1/pricing");

        website.CreatedBy.Id.Should().Be(member.Id);
        (await StoredUrlsAsync(roomId)).Should().Equal("https://203.0.113.1/pricing");
    }

    [Fact]
    public async Task Add_ByAViewer_Returns403AndAddsNothing()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var viewer = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, viewer, FileShare.Read);

        await _filesClient.Authenticate(viewer);
        using var response = await AddWebsiteResponseAsync(roomId, "https://203.0.113.1/pricing");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorMessageAsync(response)).Should().Be(NoRightMessage);
        (await StoredUrlsAsync(roomId)).Should().BeEmpty();
    }

    [Fact]
    public async Task Add_ByAUserWithNoRoleInTheRoom_Returns403()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var outsider = await InviteContact(EmployeeType.RoomAdmin);

        await _filesClient.Authenticate(outsider);
        using var response = await AddWebsiteResponseAsync(roomId, "https://203.0.113.1/pricing");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorMessageAsync(response)).Should().Be(NoRightMessage);
        (await StoredUrlsAsync(roomId)).Should().BeEmpty();
    }

    /// <summary>
    /// Vectorization is not set up on this portal, so the Knowledge room is an Instructions room turned into one in the
    /// database: the state of a room made while vectorization was on, after it was switched off. Web search is on, so
    /// vectorization alone refuses the website.
    /// </summary>
    [Fact]
    public async Task Add_VectorizationOff_Returns403AsUploadingAFileDoes()
    {
        await SetUpWebSearchAsync();
        var roomId = await CreateInstructionsRoomAsync();
        await MakeKnowledgeRoomAsync(roomId);

        using var response = await AddWebsiteResponseAsync(roomId, "https://203.0.113.1/pricing");
        var upload = await Assert.ThrowsAsync<ApiException>(async () => await UploadSkillAsync(roomId, "pricing"));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorMessageAsync(response)).Should().Be(NoRightMessage);
        upload.ErrorCode.Should().Be(403);
        (await StoredUrlsAsync(roomId)).Should().BeEmpty();
    }
}
