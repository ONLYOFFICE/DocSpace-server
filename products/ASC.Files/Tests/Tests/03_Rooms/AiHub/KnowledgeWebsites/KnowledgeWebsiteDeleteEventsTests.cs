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
/// What <c>deleteKnowledgeWebsite</c> pushes to clients: <c>s:modify-knowledge-website</c> with <c>cmd</c> delete, the
/// website's id and the room's id, to every account that may read the room; a call that deletes nothing sends
/// nothing. Each absence is asserted after a later deletion of the same test has been seen arriving.
/// </summary>
[Trait("Category", "Socket")]
[Trait("Feature", "AiHub")]
public class KnowledgeWebsiteDeleteEventsTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    private static readonly TimeSpan _noDeliveryWindow = TimeSpan.FromSeconds(2);

    [Fact]
    public async Task Delete_ByARoomManager_ReachesAViewerWithTheId()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var website = await AddWebsiteAsync(roomId, "https://example.com/pricing");
        var manager = await InviteContact(EmployeeType.RoomAdmin);
        var viewer = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, manager, FileShare.RoomManager);
        await InviteToRoom(roomId, viewer, FileShare.Read);
        await using var socket = await ConnectAndWatchAsync(viewer, roomId);

        await _filesClient.Authenticate(manager);
        await DeleteWebsiteAsync(roomId, website.Id);

        var deleted = await socket.WaitForAsync(ModifyKnowledgeWebsite, Deleted(website.Id), cancellationToken: TestContext.Current.CancellationToken);
        deleted.Payload.GetProperty("roomId").GetInt32().Should().Be(roomId);
    }

    [Fact]
    public async Task Delete_Twice_SendsNoSecondEvent()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var website = await AddWebsiteAsync(roomId, "https://example.com/pricing");
        var later = await AddWebsiteAsync(roomId, "https://example.com/later");
        await using var socket = await ConnectAndWatchAsync(Owner, roomId);
        await DeleteWebsiteAsync(roomId, website.Id);
        await socket.WaitForAsync(ModifyKnowledgeWebsite, Deleted(website.Id), cancellationToken: TestContext.Current.CancellationToken);

        using var repeated = await DeleteWebsiteResponseAsync(roomId, website.Id);
        await DeleteWebsiteAsync(roomId, later.Id);
        await socket.WaitForAsync(ModifyKnowledgeWebsite, Deleted(later.Id), cancellationToken: TestContext.Current.CancellationToken);

        repeated.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var third = () => socket.WaitForCountAsync(ModifyKnowledgeWebsite, AnyDeleted, 3, _noDeliveryWindow, TestContext.Current.CancellationToken);
        await third.Should().ThrowAsync<TimeoutException>("the second deletion deleted nothing");
    }

    [Fact]
    public async Task Delete_ByAnotherContentCreator_SendsNoEvent()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var refusedWebsite = await AddWebsiteAsync(roomId, "https://example.com/refused");
        var later = await AddWebsiteAsync(roomId, "https://example.com/later");
        var another = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, another, FileShare.ContentCreator);
        await using var socket = await ConnectAndWatchAsync(Owner, roomId);

        await _filesClient.Authenticate(another);
        using var refused = await DeleteWebsiteResponseAsync(roomId, refusedWebsite.Id);
        await _filesClient.Authenticate(Owner);
        await DeleteWebsiteAsync(roomId, later.Id);
        await socket.WaitForAsync(ModifyKnowledgeWebsite, Deleted(later.Id), cancellationToken: TestContext.Current.CancellationToken);

        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var second = () => socket.WaitForCountAsync(ModifyKnowledgeWebsite, AnyDeleted, 2, _noDeliveryWindow, TestContext.Current.CancellationToken);
        await second.Should().ThrowAsync<TimeoutException>("the content creator's call was refused");
    }

    private async Task<PortalSocket> ConnectAndWatchAsync(User user, int roomId)
    {
        var socket = await ConnectSocket(user);

        await socket.SubscribeAsync(true, TestContext.Current.CancellationToken, $"DIR-{roomId}");

        return socket;
    }

    private static bool AnyDeleted(JsonElement payload)
    {
        return payload.GetProperty("cmd").GetString() == "delete";
    }

    private static Func<JsonElement, bool> Deleted(int websiteId)
    {
        return payload => AnyDeleted(payload) && payload.GetProperty("id").GetInt32() == websiteId;
    }
}
