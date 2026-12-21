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

namespace ASC.Files.Tests.Tests._03_Rooms.AiHub.KnowledgeWebsites;

/// <summary>
/// A deleted website is marked, not removed, until its chunks are gone: the row of a marked website is absent from every
/// answer, its address can be added again, a delete of it answers 404, and the sweep of the AI worker removes the row
/// once its mark is older than the period of the sweep (<c>ai:orphanVectorsCleaner:period</c>, 5 seconds on the stand).
/// The rows are marked through SQL, as a delete whose removal of the chunks failed leaves them.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeWebsiteMarkedDeletedTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    private const int Failed = 2;

    [Fact]
    public async Task List_MarkedWebsite_IsNotListedNorCounted()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var kept = await InsertWebsiteAsync(roomId, "https://203.0.113.1/kept", Owner.Id);
        var marked = await InsertWebsiteAsync(roomId, "https://203.0.113.1/marked", Owner.Id);
        await MarkDeletedAsync(marked, DateTime.UtcNow.AddDays(1));

        var page = await GetWebsitesAsync(roomId);

        page.Response!.Select(w => w.Id).Should().Equal(kept);
        page.Total.Should().Be(1);

        var listing = await GetListingAsync(roomId);

        listing.Websites!.Select(w => w.Id).Should().Equal(kept);
        listing.Total.Should().Be(1);
    }

    [Fact]
    public async Task VectorizationStatus_OnlyAMarkedFailedWebsite_IsNotFailed()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var marked = await InsertWebsiteAsync(roomId, "https://203.0.113.1/failed", Owner.Id, Failed);
        await MarkDeletedAsync(marked, DateTime.UtcNow.AddDays(1));

        using var room = await GetRoomResponseAsync(roomId);
        var content = await Files.ReadAsync<JsonElement>(room, TestContext.Current.CancellationToken);

        var status = content.TryGetProperty("vectorizationStatus", out var value) && value.ValueKind != JsonValueKind.Null ? value.GetInt32() : (int?)null;
        status.Should().NotBe(Failed);
    }

    [Fact]
    public async Task Add_AddressOfAMarkedWebsite_IsAddedAgain()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        const string url = "https://203.0.113.1/pricing";
        var marked = await InsertWebsiteAsync(roomId, url, Owner.Id);
        await MarkDeletedAsync(marked, DateTime.UtcNow.AddDays(1));

        var added = await AddWebsiteAsync(roomId, url);

        added.Id.Should().NotBe(marked);
        var page = await GetWebsitesAsync(roomId);
        page.Response!.Select(w => (w.Id, w.Url)).Should().Equal((added.Id, url));
    }

    [Fact]
    public async Task Add_AfterADelete_TheSameAddressIsAddedAgain()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        const string url = "https://203.0.113.1/pricing";
        var deleted = await AddWebsiteAsync(roomId, url);
        await DeleteWebsiteAsync(roomId, deleted.Id);

        var added = await AddWebsiteAsync(roomId, url);

        added.Id.Should().NotBe(deleted.Id);
        var page = await GetWebsitesAsync(roomId);
        page.Response!.Select(w => (w.Id, w.Url)).Should().Equal((added.Id, url));
    }

    [Fact]
    public async Task Delete_MarkedWebsite_Returns404()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var marked = await InsertWebsiteAsync(roomId, "https://203.0.113.1/pricing", Owner.Id);
        await MarkDeletedAsync(marked, DateTime.UtcNow.AddDays(1));

        using var response = await DeleteWebsiteResponseAsync(roomId, marked);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ErrorMessageAsync(response)).Should().Be(NoWebsiteMessage);
    }

    [Fact]
    public async Task Sweep_MarkOlderThanThePeriod_RemovesTheRowAndKeepsAYoungerMark()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var old = await InsertWebsiteAsync(roomId, "https://203.0.113.1/old", Owner.Id);
        var young = await InsertWebsiteAsync(roomId, "https://203.0.113.1/young", Owner.Id);
        await MarkDeletedAsync(old, DateTime.UtcNow.AddHours(-1));
        await MarkDeletedAsync(young, DateTime.UtcNow.AddDays(1));

        var deadline = DateTime.UtcNow.AddMinutes(2);
        var stored = await StoredUrlsAsync(roomId);

        while (stored.Contains("https://203.0.113.1/old") && DateTime.UtcNow < deadline)
        {
            await Task.Delay(500, TestContext.Current.CancellationToken);
            stored = await StoredUrlsAsync(roomId);
        }

        stored.Should().Equal("https://203.0.113.1/young");
    }
}
