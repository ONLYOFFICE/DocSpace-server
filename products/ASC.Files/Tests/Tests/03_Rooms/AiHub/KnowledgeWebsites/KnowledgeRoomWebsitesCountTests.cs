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
/// <c>websitesCount</c> of a Knowledge room: in the AI rooms section, in the room's own answer and in <c>current</c> of its
/// listing. The field is read from the raw answer: the pinned SDK predates it.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeRoomWebsitesCountTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    private const int Completed = 1;
    private const int Failed = 2;

    [Fact]
    public async Task WebsitesCount_WebsitesInEveryStateAndAFile_Is3InTheSectionInTheRoomAndInItsListing()
    {
        var roomId = await CreateKnowledgeRoomAsync([], ["a.docx"]);
        await InsertWebsiteAsync(roomId, "https://203.0.113.1/a", Owner.Id);
        await InsertWebsiteAsync(roomId, "https://203.0.113.1/b", Owner.Id, Completed);
        await InsertWebsiteAsync(roomId, "https://203.0.113.1/c", Owner.Id, Failed);

        (await CountInSectionAsync(roomId)).Should().Be(3);
        (await CountInRoomAsync(roomId)).Should().Be(3);
        (await CountInListingAsync(roomId)).Should().Be(3);
    }

    [Theory]
    [InlineData("?filterValue=pricing")]
    [InlineData("?extension=docx")]
    [InlineData("?count=1&startIndex=1")]
    public async Task WebsitesCount_FilteredOrPagedListing_IsTheNumberOfTheWholeRoom(string query)
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        await InsertWebsiteAsync(roomId, "https://203.0.113.1/pricing", Owner.Id);
        await InsertWebsiteAsync(roomId, "https://203.0.113.1/help", Owner.Id);

        (await CountInListingAsync(roomId, query)).Should().Be(2);
    }

    [Fact]
    public async Task WebsitesCount_SeveralRoomsInTheSection_EachCarriesItsOwn()
    {
        await SetUpWebsitesAsync();
        var oneId = await CreateKnowledgeRoomAsync();
        var emptyId = await CreateKnowledgeRoomAsync();
        await InsertWebsiteAsync(oneId, "https://203.0.113.1/a", Owner.Id);

        var section = await GetAiHubSectionAsync();

        CountOf(section, oneId).Should().Be(1);
        CountOf(section, emptyId).Should().Be(0);
    }

    [Fact]
    public async Task WebsitesCount_AfterADelete_LeavesTheDeletedWebsiteOut()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        await InsertWebsiteAsync(roomId, "https://203.0.113.1/kept", Owner.Id);
        var deleted = await InsertWebsiteAsync(roomId, "https://203.0.113.1/deleted", Owner.Id);

        await DeleteWebsiteAsync(roomId, deleted);

        (await CountInRoomAsync(roomId)).Should().Be(1);
    }

    [Fact]
    public async Task WebsitesCount_InstructionsRoomAndProject_CarryNoField()
    {
        var instructionsId = await CreateInstructionsRoomAsync();
        var projectId = await CreateProjectAsync();

        (await CountInRoomAsync(instructionsId)).Should().BeNull();
        (await CountInRoomAsync(projectId)).Should().BeNull();
    }

    private async Task<int?> CountInSectionAsync(int roomId)
    {
        return CountOf(await GetAiHubSectionAsync(), roomId);
    }

    private async Task<int?> CountInRoomAsync(int roomId)
    {
        using var response = await GetRoomResponseAsync(roomId);

        return CountOf(await Files.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken));
    }

    private async Task<int?> CountInListingAsync(int roomId, string query = "")
    {
        using var response = await Files.GetAsync($"api/2.0/files/{roomId}{query}", TestContext.Current.CancellationToken);

        return CountOf((await Files.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken)).GetProperty("current"));
    }

    private static int? CountOf(JsonElement section, int roomId)
    {
        return CountOf(section.GetProperty("folders").EnumerateArray().Single(f => f.GetProperty("id").GetInt32() == roomId));
    }

    private static int? CountOf(JsonElement folder)
    {
        return folder.TryGetProperty("websitesCount", out var count) && count.ValueKind != JsonValueKind.Null
            ? count.GetInt32()
            : null;
    }
}
