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
/// What <c>addKnowledgeWebsite</c> pushes to clients: <c>s:modify-knowledge-website</c> with <c>cmd</c> create, the
/// website's id, the room's id and the website, to every account that may read the room, through
/// <c>{tenant}-DIR-{roomId}-{userId}</c>; a refused call sends nothing. Each absence is asserted after a later website
/// of the same test has been seen arriving.
/// </summary>
[Trait("Category", "Socket")]
[Trait("Feature", "AiHub")]
public class KnowledgeWebsiteAddEventsTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    private static readonly TimeSpan _noDeliveryWindow = TimeSpan.FromSeconds(2);

    [Fact]
    public async Task Add_ByAContentCreator_ReachesAViewerWithTheWebsite()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var creator = await InviteContact(EmployeeType.User);
        var viewer = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        await InviteToRoom(roomId, viewer, FileShare.Read);
        await using var socket = await ConnectAndWatchAsync(viewer, roomId);

        await _filesClient.Authenticate(creator);
        var website = await AddWebsiteAsync(roomId, "https://example.com/pricing");

        var created = await socket.WaitForAsync(ModifyKnowledgeWebsite, Created(website.Id), cancellationToken: TestContext.Current.CancellationToken);
        created.Payload.GetProperty("roomId").GetInt32().Should().Be(roomId);
        using var data = JsonDocument.Parse(created.Payload.GetProperty("data").GetString()!);
        data.RootElement.GetProperty("id").GetInt32().Should().Be(website.Id);
        data.RootElement.GetProperty("url").GetString().Should().Be("https://example.com/pricing");
        data.RootElement.GetProperty("createdBy").GetProperty("id").GetGuid().Should().Be(creator.Id);
    }

    [Fact]
    public async Task Add_SameAddressTwice_SendsNoSecondEvent()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        await using var socket = await ConnectAndWatchAsync(Owner, roomId);
        var first = await AddWebsiteAsync(roomId, "https://example.com/pricing");
        await socket.WaitForAsync(ModifyKnowledgeWebsite, Created(first.Id), cancellationToken: TestContext.Current.CancellationToken);

        using var repeated = await AddWebsiteResponseAsync(roomId, "https://example.com/pricing");
        var later = await AddWebsiteAsync(roomId, "https://example.com/later");
        await socket.WaitForAsync(ModifyKnowledgeWebsite, Created(later.Id), cancellationToken: TestContext.Current.CancellationToken);

        repeated.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var third = () => socket.WaitForCountAsync(ModifyKnowledgeWebsite, AnyCreated, 3, _noDeliveryWindow, TestContext.Current.CancellationToken);
        await third.Should().ThrowAsync<TimeoutException>("the repeated address was not added");
    }

    [Fact]
    public async Task Add_ByAViewer_SendsNoEvent()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var viewer = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, viewer, FileShare.Read);
        await using var socket = await ConnectAndWatchAsync(viewer, roomId);

        await _filesClient.Authenticate(viewer);
        using var refused = await AddWebsiteResponseAsync(roomId, "https://example.com/refused");
        await _filesClient.Authenticate(Owner);
        var later = await AddWebsiteAsync(roomId, "https://example.com/later");
        await socket.WaitForAsync(ModifyKnowledgeWebsite, Created(later.Id), cancellationToken: TestContext.Current.CancellationToken);

        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var second = () => socket.WaitForCountAsync(ModifyKnowledgeWebsite, AnyCreated, 2, _noDeliveryWindow, TestContext.Current.CancellationToken);
        await second.Should().ThrowAsync<TimeoutException>("the viewer's call was refused");
    }

    private async Task<PortalSocket> ConnectAndWatchAsync(User user, int roomId)
    {
        var socket = await ConnectSocket(user);

        await socket.SubscribeAsync(true, TestContext.Current.CancellationToken, $"DIR-{roomId}");

        return socket;
    }

    private static bool AnyCreated(JsonElement payload)
    {
        return payload.GetProperty("cmd").GetString() == "create";
    }

    private static Func<JsonElement, bool> Created(int websiteId)
    {
        return payload => AnyCreated(payload) && payload.GetProperty("id").GetInt32() == websiteId;
    }
}
