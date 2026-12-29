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
/// The websites of a duplicated Knowledge room (<c>duplicateBatchItems</c>): the copy holds the websites of the original
/// in their order, with their titles, added by the account that duplicates, and each is indexed again. The portal of a test cannot index a page (see
/// <see cref="KnowledgeWebsiteVectorizationTests"/>), so an indexing that ran ends <c>Failed</c>; the indexed websites of
/// an original are written by SQL.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeWebsiteDuplicateTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    private const int Completed = 1;

    private const int Failed = 2;

    private static readonly TimeSpan _noDeliveryWindow = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task Duplicate_ByARoomManager_CopiesTheWebsitesInOrderAndIndexesEachAgain()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        await InsertWebsiteAsync(roomId, "https://203.0.113.1/indexed", Owner.Id, Completed, "Pricing");
        await InsertWebsiteAsync(roomId, "https://203.0.113.1/failed", Owner.Id, Failed);
        var deleted = await InsertWebsiteAsync(roomId, "https://203.0.113.1/deleted", Owner.Id, Completed);
        await MarkDeletedAsync(deleted, DateTime.UtcNow.AddDays(1));
        await InsertWebsiteAsync(roomId, "https://203.0.113.1/waiting", Owner.Id);
        await UploadFileAsync(roomId, "a.docx");
        var original = (await GetWebsitesAsync(roomId)).Response!;
        var manager = await InviteContact(EmployeeType.RoomAdmin);
        await InviteToRoom(roomId, manager, FileShare.RoomManager);

        await _filesClient.Authenticate(manager);
        var copyId = await DuplicateAsync(roomId);

        (await StoredUrlsAsync(copyId)).Should().Equal("https://203.0.113.1/indexed", "https://203.0.113.1/failed", "https://203.0.113.1/waiting");
        (await GetListingAsync(copyId)).Files.Should().Equal("a.docx");
        var copied = await PollWebsitesAsync(copyId, websites => websites.TrueForAll(w => w.VectorizationStatus == Failed));
        copied.Select(w => (w.Url, w.Title, w.CreatedBy.Id, w.VectorizationStatus)).Should().BeEquivalentTo(new (string, string?, Guid, int?)[]
        {
            ("https://203.0.113.1/indexed", "Pricing", manager.Id, Failed),
            ("https://203.0.113.1/failed", "https://203.0.113.1/failed", manager.Id, Failed),
            ("https://203.0.113.1/waiting", "https://203.0.113.1/waiting", manager.Id, Failed)
        });
        (await GetWebsitesAsync(roomId)).Response!.Select(w => (w.Id, w.VectorizationStatus)).Should().Equal(original.Select(w => (w.Id, w.VectorizationStatus)));
    }

    [Fact]
    public async Task Duplicate_WebSearchOff_CopiesTheWebsitesFailedAndIndexesNone()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        await InsertWebsiteAsync(roomId, "https://203.0.113.1/pricing", Owner.Id, Completed, "Pricing");
        await using var socket = await ConnectAndWatchSectionAsync();

        var copyId = await DuplicateAsync(roomId);

        (await GetWebsitesAsync(copyId)).Response!.Select(w => (w.Url, w.Title, w.VectorizationStatus)).Should().Equal(("https://203.0.113.1/pricing", "Pricing", Failed));
        await socket.WaitForAsync("s:modify-folder", RoomEvent("create", copyId), cancellationToken: TestContext.Current.CancellationToken);
        var indexed = () => socket.WaitForCountAsync("s:modify-folder", RoomEvent("update", copyId), 1, _noDeliveryWindow, TestContext.Current.CancellationToken);
        await indexed.Should().ThrowAsync<TimeoutException>("the end of an indexing sends update-folder of the room, and none was queued");
    }

    [Fact]
    public async Task Duplicate_ManyWebsites_KeepsTheirOrder()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var urls = Enumerable.Range(1, 60).Select(i => $"https://203.0.113.1/{i * 37 % 61}").ToList();
        foreach (var url in urls)
        {
            await InsertWebsiteAsync(roomId, url, Owner.Id, Completed);
        }

        var copyId = await DuplicateAsync(roomId);

        (await StoredUrlsAsync(copyId)).Should().Equal(urls);
    }

    [Fact]
    public async Task Duplicate_HistoryOfTheCopy_NamesEachWebsiteAndWhoDuplicated()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        await InsertWebsiteAsync(roomId, "https://203.0.113.1/pricing", Owner.Id, Completed, "Pricing");
        await InsertWebsiteAsync(roomId, "https://203.0.113.1/docs", Owner.Id, Failed);
        var manager = await InviteContact(EmployeeType.RoomAdmin);
        await InviteToRoom(roomId, manager, FileShare.RoomManager);

        await _filesClient.Authenticate(manager);
        var copyId = await DuplicateAsync(roomId);

        var copied = (await GetWebsitesAsync(copyId)).Response!;
        copied.Should().HaveCount(2);
        var history = await PollHistoryAsync(copyId, h => WebsiteRecordsOf(h, KnowledgeWebsiteAdded).Count >= 2);
        WebsiteRecordsOf(history, KnowledgeWebsiteAdded).Select(r => (r.WebsiteId, r.WebsiteUrl, r.Initiator.Id))
            .Should().BeEquivalentTo(copied.Select(w => ((int?)w.Id, (string?)w.Url, manager.Id)));
    }

    private async Task<int> DuplicateAsync(int roomId)
    {
        var request = new DuplicateRequestDto(folderIds: [new(roomId)], fileIds: []) { ReturnSingleOperation = true };

        var operations = (await _filesOperationsApi.DuplicateBatchItemsAsync(request, TestContext.Current.CancellationToken)).Response;
        await WaitLongOperation(operations.FirstOrDefault()?.Id);

        return await FindCopyAsync(roomId);
    }

    /// <summary>The room of the AI rooms section the caller owns, named after the original with a number added.</summary>
    private async Task<int> FindCopyAsync(int roomId)
    {
        var title = (await GetRoomInfoAsync(roomId)).Title;

        return (await GetAiHubFoldersAsync()).Should().ContainSingle(f => f.Title == $"{title} (1)").Subject.Id;
    }

    private async Task<PortalSocket> ConnectAndWatchSectionAsync()
    {
        var sectionId = (await GetAiHubSectionAsync()).GetProperty("current").GetProperty("id").GetInt32();
        var socket = await ConnectSocket(Owner);

        await socket.SubscribeAsync(true, TestContext.Current.CancellationToken, $"DIR-{sectionId}");

        return socket;
    }

    private static Func<JsonElement, bool> RoomEvent(string command, int roomId)
    {
        return payload => payload.GetProperty("cmd").GetString() == command
                          && payload.GetProperty("type").GetString() == "folder"
                          && payload.GetProperty("id").GetRawText() == roomId.ToString(CultureInfo.InvariantCulture);
    }
}
