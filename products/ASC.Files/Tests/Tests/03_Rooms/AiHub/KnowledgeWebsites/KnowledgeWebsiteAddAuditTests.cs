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
/// The audit trail of <c>addKnowledgeWebsite</c>: an added website is recorded with the room and the website id,
/// not its address; a refused call is not. Each absence is asserted after a later website of the same test has been seen recorded.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeWebsiteAddAuditTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    [Fact]
    public async Task Add_IsAuditedWithTheRoomAndTheWebsiteId()
    {
        await SetUpVectorizationAsync();
        await _webApiClient.Authenticate(Owner);
        var title = $"audit-websites-{Guid.NewGuid():N}";
        var roomId = (await CreateSectionRoomAsync(RoomType.KnowledgeRoom, title)).Id;

        var website = await AddWebsiteAsync(roomId, "https://example.com/pricing");

        var text = AddedText(title, website.Id);
        var events = await PollAuditEventsAsync(all => all.Exists(e => e.Action == text));
        var added = events.Single(e => e.Action == text);
        added.Location.Should().Be(LocationType.Agents);
        added.UserId.Should().Be(Owner.Id);
    }

    [Fact]
    public async Task Add_SameAddressTwice_IsAuditedOnce()
    {
        await SetUpVectorizationAsync();
        await _webApiClient.Authenticate(Owner);
        var title = $"audit-websites-{Guid.NewGuid():N}";
        var roomId = (await CreateSectionRoomAsync(RoomType.KnowledgeRoom, title)).Id;
        var website = await AddWebsiteAsync(roomId, "https://example.com/pricing");

        using var repeated = await AddWebsiteResponseAsync(roomId, "https://example.com/pricing");
        var later = await AddWebsiteAsync(roomId, "https://example.com/later");

        repeated.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var laterText = AddedText(title, later.Id);
        var events = await PollAuditEventsAsync(all => all.Exists(e => e.Action == laterText));
        AddedActions(events, title).Should().BeEquivalentTo(AddedText(title, website.Id), laterText);
    }

    [Fact]
    public async Task Add_ByAViewer_IsNotAudited()
    {
        await SetUpVectorizationAsync();
        await _webApiClient.Authenticate(Owner);
        var title = $"audit-websites-{Guid.NewGuid():N}";
        var roomId = (await CreateSectionRoomAsync(RoomType.KnowledgeRoom, title)).Id;
        var viewer = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, viewer, FileShare.Read);

        await _filesClient.Authenticate(viewer);
        using var refused = await AddWebsiteResponseAsync(roomId, "https://example.com/refused");
        await _filesClient.Authenticate(Owner);
        var later = await AddWebsiteAsync(roomId, "https://example.com/later");

        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var laterText = AddedText(title, later.Id);
        var events = await PollAuditEventsAsync(all => all.Exists(e => e.Action == laterText));
        AddedActions(events, title).Should().Equal(laterText);
    }

    private static string AddedText(string title, int websiteId)
    {
        return $"Website with ID {websiteId} added to knowledge base {title}";
    }

    private static IEnumerable<string> AddedActions(List<AuditEventDto> events, string title)
    {
        return events
            .Select(e => e.Action)
            .Where(action => action.StartsWith("Website with ID ", StringComparison.Ordinal) && action.EndsWith($" added to knowledge base {title}", StringComparison.Ordinal));
    }

    private async Task<List<AuditEventDto>> PollAuditEventsAsync(Func<List<AuditEventDto>, bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            var events = (await _auditTrailDataApi.GetAuditEventsByFilterAsync(cancellationToken: TestContext.Current.CancellationToken)).Response ?? [];

            if (until(events) || DateTime.UtcNow >= deadline)
            {
                return events;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }
}
