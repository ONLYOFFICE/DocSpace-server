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
/// What the end of a website's indexing pushes to clients: <c>s:modify-knowledge-website</c> with <c>cmd</c> update, the
/// ids of the website and the room, its <c>vectorizationStatus</c> and its <c>title</c>, to every account that may read the room, and
/// <c>update-folder</c> of the room to the AI rooms section, which an add and a delete of a website send too. The event
/// of the room carries no state: a client reads the room again. The portal of a test cannot index a page (see
/// <see cref="KnowledgeWebsiteVectorizationTests"/>), so the indexing ends <c>Failed</c>; the AI worker runs it after the
/// add returns, so the waits are long.
/// </summary>
[Trait("Category", "Socket")]
[Trait("Feature", "AiHub")]
public class KnowledgeWebsiteIndexingEventsTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    private const int InProgress = 0;

    private const int Failed = 2;

    private static readonly TimeSpan _indexingTimeout = TimeSpan.FromMinutes(2);

    [Fact]
    public async Task Indexing_Failed_ReachesAViewerWithTheIdsTheStateAndTheTitleOnly()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var viewer = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, viewer, FileShare.Read);
        await using var socket = await ConnectSocket(viewer);
        await socket.SubscribeAsync(true, TestContext.Current.CancellationToken, $"DIR-{roomId}");

        await _filesClient.Authenticate(Owner);
        var website = await AddWebsiteAsync(roomId, "https://203.0.113.1/pricing");

        var updated = await socket.WaitForAsync(ModifyKnowledgeWebsite, Updated(website.Id), _indexingTimeout, TestContext.Current.CancellationToken);
        updated.Payload.GetProperty("roomId").GetInt32().Should().Be(roomId);
        updated.Payload.GetProperty("vectorizationStatus").GetInt32().Should().Be(Failed);
        updated.Payload.GetProperty("title").GetString().Should().Be("https://203.0.113.1/pricing");
        updated.Payload.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo("cmd", "id", "roomId", "vectorizationStatus", "title");
    }

    [Fact]
    public async Task Indexing_Ends_SendsUpdateFolderOfTheRoomToTheSection()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        await using var socket = await ConnectAndWatchSectionAsync();

        await AddWebsiteAsync(roomId, "https://203.0.113.1/pricing");

        var act = () => socket.WaitForCountAsync("s:modify-folder", RoomUpdated(roomId), 2, _indexingTimeout, TestContext.Current.CancellationToken);
        await act.Should().NotThrowAsync("the add sends the first event of the room and the end of the indexing the second");
        var room = (await GetAiHubSectionAsync()).GetProperty("folders").EnumerateArray().Single(f => f.GetProperty("id").GetInt32() == roomId);
        room.GetProperty("vectorizationStatus").GetInt32().Should().Be(Failed);
    }

    [Fact]
    public async Task Add_Website_SendsUpdateFolderOfTheRoomToTheSection()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        await using var socket = await ConnectAndWatchSectionAsync();

        await AddWebsiteAsync(roomId, "https://203.0.113.1/pricing");

        var act = () => socket.WaitForAsync("s:modify-folder", RoomUpdated(roomId), cancellationToken: TestContext.Current.CancellationToken);
        await act.Should().NotThrowAsync("the room counts the added website");
    }

    [Fact]
    public async Task Delete_FailedWebsite_SendsUpdateFolderOfTheRoomToTheSection()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var websiteId = await InsertWebsiteAsync(roomId, "https://203.0.113.1/pricing", Owner.Id, Failed);
        await using var socket = await ConnectAndWatchSectionAsync();

        await DeleteWebsiteAsync(roomId, websiteId);

        var act = () => socket.WaitForAsync("s:modify-folder", RoomUpdated(roomId), cancellationToken: TestContext.Current.CancellationToken);
        await act.Should().NotThrowAsync("the room no longer counts the deleted website");
    }

    [Fact]
    public async Task Retry_FailedWebsites_ReachAViewerWithInProgress()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var websiteId = await InsertWebsiteAsync(roomId, "https://203.0.113.1/pricing", Owner.Id, Failed, "Pricing");
        var otherId = await InsertWebsiteAsync(roomId, "https://203.0.113.1/docs", Owner.Id, Failed);
        var viewer = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, viewer, FileShare.Read);
        await using var socket = await ConnectSocket(viewer);
        await socket.SubscribeAsync(true, TestContext.Current.CancellationToken, $"DIR-{roomId}");

        await _filesClient.Authenticate(Owner);
        using var response = await RetryWebsitesResponseAsync(roomId, websiteId, otherId);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        foreach (var (id, title) in new[] { (websiteId, "Pricing"), (otherId, "https://203.0.113.1/docs") })
        {
            var updated = await socket.WaitForAsync(ModifyKnowledgeWebsite, Updated(id), _indexingTimeout, TestContext.Current.CancellationToken);
            updated.Payload.GetProperty("roomId").GetInt32().Should().Be(roomId);
            updated.Payload.GetProperty("vectorizationStatus").GetInt32().Should().Be(InProgress);
            updated.Payload.GetProperty("title").GetString().Should().Be(title);
        }
    }

    private async Task<PortalSocket> ConnectAndWatchSectionAsync()
    {
        var sectionId = (await GetAiHubSectionAsync()).GetProperty("current").GetProperty("id").GetInt32();
        var socket = await ConnectSocket(Owner);

        await socket.SubscribeAsync(true, TestContext.Current.CancellationToken, $"DIR-{sectionId}");

        return socket;
    }

    private static Func<JsonElement, bool> Updated(int websiteId)
    {
        return payload => payload.GetProperty("cmd").GetString() == "update" && payload.GetProperty("id").GetInt32() == websiteId;
    }

    private static Func<JsonElement, bool> RoomUpdated(int roomId)
    {
        return payload => payload.GetProperty("cmd").GetString() == "update"
                          && payload.GetProperty("type").GetString() == "folder"
                          && payload.GetProperty("id").GetRawText() == roomId.ToString(CultureInfo.InvariantCulture);
    }
}
