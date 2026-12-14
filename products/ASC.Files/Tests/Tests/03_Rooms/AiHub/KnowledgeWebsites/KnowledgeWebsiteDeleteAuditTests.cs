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
/// The audit trail of <c>deleteKnowledgeWebsite</c>: a deleted website is recorded with the room and the address, a
/// call that deletes nothing is not. Each absence is asserted after a later deletion of the same test has been seen
/// recorded.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeWebsiteDeleteAuditTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    [Fact]
    public async Task AddAndDelete_AreAuditedWithTheRoomAndTheAddress()
    {
        await SetUpVectorizationAsync();
        await _webApiClient.Authenticate(Owner);
        var title = $"audit-websites-{Guid.NewGuid():N}";
        var roomId = (await CreateSectionRoomAsync(RoomType.KnowledgeRoom, title)).Id;
        var website = await AddWebsiteAsync(roomId, "https://example.com/pricing");

        await DeleteWebsiteAsync(roomId, website.Id);

        var text = DeletedText(title, "https://example.com/pricing");
        var events = await PollAuditEventsAsync(all => all.Exists(e => e.Action == text));
        var deleted = events.Single(e => e.Action == text);
        deleted.Location.Should().Be(LocationType.Agents);
        deleted.UserId.Should().Be(Owner.Id);
        events.Should().ContainSingle(e => e.Action == $"Website added to knowledge base {title}: https://example.com/pricing");
    }

    [Fact]
    public async Task Delete_Twice_IsAuditedOnce()
    {
        await SetUpVectorizationAsync();
        await _webApiClient.Authenticate(Owner);
        var title = $"audit-websites-{Guid.NewGuid():N}";
        var roomId = (await CreateSectionRoomAsync(RoomType.KnowledgeRoom, title)).Id;
        var website = await AddWebsiteAsync(roomId, "https://example.com/pricing");
        var later = await AddWebsiteAsync(roomId, "https://example.com/later");
        await DeleteWebsiteAsync(roomId, website.Id);

        using var repeated = await DeleteWebsiteResponseAsync(roomId, website.Id);
        await DeleteWebsiteAsync(roomId, later.Id);

        repeated.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var laterText = DeletedText(title, "https://example.com/later");
        var events = await PollAuditEventsAsync(all => all.Exists(e => e.Action == laterText));
        events.Should().ContainSingle(e => e.Action == laterText);
        events.Should().ContainSingle(e => e.Action == DeletedText(title, "https://example.com/pricing"));
    }

    [Fact]
    public async Task Delete_ByAnotherContentCreator_IsNotAudited()
    {
        await SetUpVectorizationAsync();
        await _webApiClient.Authenticate(Owner);
        var title = $"audit-websites-{Guid.NewGuid():N}";
        var roomId = (await CreateSectionRoomAsync(RoomType.KnowledgeRoom, title)).Id;
        var refusedWebsite = await AddWebsiteAsync(roomId, "https://example.com/refused");
        var later = await AddWebsiteAsync(roomId, "https://example.com/later");
        var another = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, another, FileShare.ContentCreator);

        await _filesClient.Authenticate(another);
        using var refused = await DeleteWebsiteResponseAsync(roomId, refusedWebsite.Id);
        await _filesClient.Authenticate(Owner);
        await DeleteWebsiteAsync(roomId, later.Id);

        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var laterText = DeletedText(title, "https://example.com/later");
        var events = await PollAuditEventsAsync(all => all.Exists(e => e.Action == laterText));
        events.Should().ContainSingle(e => e.Action == laterText);
        events.Should().NotContain(e => e.Action == DeletedText(title, "https://example.com/refused"));
    }

    private static string DeletedText(string title, string url)
    {
        return $"Website deleted from knowledge base {title}: {url}";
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
