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
/// The indexing of a website added to a Knowledge room: the answer of <c>addKnowledgeWebsite</c> carries the state the
/// row is stored with, and the task the AI worker runs writes its outcome, which <c>getKnowledgeWebsites</c> and
/// <c>getFolderByFolderId</c> show; the room's own <c>vectorizationStatus</c> counts its websites. The portal of a test
/// cannot index a page: the embedding key that <see cref="AiHubTestBase.SetUpVectorizationAsync"/> plants is not a real
/// one, and the portal has no web-search provider, so the indexing ends <c>Failed</c>.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeWebsiteVectorizationTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    private const int InProgress = 0;

    private const int Completed = 1;

    private const int Failed = 2;

    [Fact]
    public async Task Add_AnswersTheWebsiteInProgress()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();

        var website = await AddWebsiteAsync(roomId, "https://203.0.113.1/help");

        website.VectorizationStatus.Should().Be(InProgress);
        website.Title.Should().Be("https://203.0.113.1/help", "the page is not read yet");
    }

    [Fact]
    public async Task Title_StoredPageTitle_IsListed_AndTheAddressWithoutOne()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var titled = await InsertWebsiteAsync(roomId, "https://203.0.113.1/pricing", Owner.Id, Completed, "Pricing 💶 - Example");
        var untitled = await InsertWebsiteAsync(roomId, "https://203.0.113.1/docs", Owner.Id, Completed);

        var expected = new[] { (titled, "Pricing 💶 - Example"), (untitled, "https://203.0.113.1/docs") };

        (await GetWebsitesAsync(roomId)).Response!.Select(w => (w.Id, w.Title)).Should().BeEquivalentTo(expected);
        (await GetListingAsync(roomId)).Websites!.Select(w => (w.Id, w.Title)).Should().BeEquivalentTo(expected);
    }

    [Fact]
    public async Task Indexing_PageNotIndexed_ListsTheWebsiteFailed()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var added = await AddWebsiteAsync(roomId, "https://203.0.113.1/pricing");

        var websites = await PollWebsitesAsync(roomId, page => page.Single().VectorizationStatus != InProgress);

        websites.Select(w => (w.Id, w.VectorizationStatus)).Should().Equal((added.Id, Failed));

        var listing = await GetListingAsync(roomId);

        listing.Websites!.Select(w => (w.Id, w.VectorizationStatus)).Should().Equal((added.Id, Failed));
        listing.Websites!.Single().Title.Should().Be("https://203.0.113.1/pricing", "a failed indexing stores no title");
    }

    [Fact]
    public async Task VectorizationStatus_OnlyAFailedWebsite_IsFailedInTheSectionAndInTheRoom()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        await InsertWebsiteAsync(roomId, "https://203.0.113.1/failed", Owner.Id, Failed);

        StatusOf((await GetAiHubSectionAsync()).GetProperty("folders").EnumerateArray().Single(f => f.GetProperty("id").GetInt32() == roomId))
            .Should().Be(Failed);

        using var room = await GetRoomResponseAsync(roomId);
        StatusOf(await Files.ReadAsync<JsonElement>(room, TestContext.Current.CancellationToken)).Should().Be(Failed);
    }

    private static int? StatusOf(JsonElement folder)
    {
        return folder.TryGetProperty("vectorizationStatus", out var status) && status.ValueKind != JsonValueKind.Null
            ? status.GetInt32()
            : null;
    }
}
