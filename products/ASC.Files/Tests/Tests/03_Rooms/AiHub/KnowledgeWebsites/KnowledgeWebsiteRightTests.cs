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
/// <c>security.CreateWebsite</c> of a room, by which a client offers to add a website: true only for a Knowledge room
/// where the caller may create content, while web search is on for the portal. It is read next to <c>security.Create</c>,
/// the right to add files, which does not depend on web search.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeWebsiteRightTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    [Fact]
    public async Task CreateWebsite_Owner_IsTrue()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();

        (await GetRightsAsync(roomId)).Should().Be(new Rights(Create: true, CreateWebsite: true));
    }

    [Theory]
    [InlineData(FileShare.ContentCreator, true)]
    [InlineData(FileShare.Read, false)]
    public async Task CreateWebsite_Member_IsTrueOnlyWithTheRightToCreateContent(FileShare access, bool expected)
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var member = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, member, access);

        await _filesClient.Authenticate(member);

        (await GetRightsAsync(roomId)).Should().Be(new Rights(Create: expected, CreateWebsite: expected));
    }

    [Fact]
    public async Task CreateWebsite_WebSearchOff_IsFalseWhileCreateIsTrue()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();

        (await GetRightsAsync(roomId)).Should().Be(new Rights(Create: true, CreateWebsite: false));
    }

    /// <summary>
    /// Vectorization is not set up on this portal, so the Knowledge room is an Instructions room turned into one in the
    /// database: the state of a room made while vectorization was on, after it was switched off.
    /// </summary>
    [Fact]
    public async Task CreateWebsite_VectorizationOff_IsFalseAsCreateIs()
    {
        await SetUpWebSearchAsync();
        var roomId = await CreateInstructionsRoomAsync();
        await MakeKnowledgeRoomAsync(roomId);

        (await GetRightsAsync(roomId)).Should().Be(new Rights(Create: false, CreateWebsite: false));
    }

    [Theory]
    [InlineData(RoomType.InstructionsRoom)]
    [InlineData(RoomType.CustomRoom)]
    public async Task CreateWebsite_OtherRoom_IsFalseWhileCreateIsTrue(RoomType roomType)
    {
        await SetUpWebsitesAsync();
        var roomId = (await CreateSectionRoomAsync(roomType)).Id;

        (await GetRightsAsync(roomId)).Should().Be(new Rights(Create: true, CreateWebsite: false));
    }

    /// <summary>The two rights of the room, as the account signed in on the files client reads them.</summary>
    private async Task<Rights> GetRightsAsync(int roomId)
    {
        using var response = await GetRoomResponseAsync(roomId);
        var room = await Files.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);
        var security = room.GetProperty("security");

        return new Rights(security.GetProperty("Create").GetBoolean(), security.GetProperty("CreateWebsite").GetBoolean());
    }

    private sealed record Rights(bool Create, bool CreateWebsite);
}
