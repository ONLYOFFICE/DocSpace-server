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
/// The history of a Knowledge room (<c>getFolderHistory</c>) for its websites: an added and a deleted website each
/// leave an entry with the initiator, the website id and the address; the adds of one user within one minute fold into
/// one entry; a refused call leaves none, asserted after a later add of the same test has been seen.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeWebsiteHistoryTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    [Fact]
    public async Task History_AddAndDelete_EntriesNameTheInitiatorTheWebsiteAndTheAddress()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var manager = await InviteContact(EmployeeType.RoomAdmin);
        await InviteToRoom(roomId, manager, FileShare.RoomManager);
        var website = await AddWebsiteAsync(roomId, "https://example.com/pricing");

        await _filesClient.Authenticate(manager);
        await DeleteWebsiteAsync(roomId, website.Id);
        await _filesClient.Authenticate(Owner);

        var history = await PollHistoryAsync(roomId, h => WebsiteRecordsOf(h, KnowledgeWebsiteDeleted).Count > 0);
        var deleted = WebsiteRecordsOf(history, KnowledgeWebsiteDeleted).Should().ContainSingle().Subject;
        deleted.Action.Key.Should().Be("KnowledgeWebsiteDeleted");
        deleted.Initiator.Id.Should().Be(manager.Id);
        deleted.WebsiteId.Should().Be(website.Id);
        deleted.WebsiteUrl.Should().Be("https://example.com/pricing");
        var added = WebsiteRecordsOf(history, KnowledgeWebsiteAdded).Should().ContainSingle().Subject;
        added.Action.Key.Should().Be("KnowledgeWebsiteAdded");
        added.Initiator.Id.Should().Be(Owner.Id);
        added.WebsiteId.Should().Be(website.Id);
        added.WebsiteUrl.Should().Be("https://example.com/pricing");
    }

    [Fact]
    public async Task History_TwoAddsWithinOneMinute_FoldIntoOneEntry()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        await WaitForTheStartOfAMinuteIfItEndsSoonAsync();

        var first = await AddWebsiteAsync(roomId, "https://example.com/first");
        var second = await AddWebsiteAsync(roomId, "https://example.com/second");

        var history = await PollHistoryAsync(roomId, h => WebsiteRecordsOf(h, KnowledgeWebsiteAdded).Count >= 2);
        var entry = history.Where(e => e.Action.Id == KnowledgeWebsiteAdded).Should().ContainSingle().Subject;
        entry.Related.Should().ContainSingle();
        new[] { entry.WebsiteId, entry.Related![0].WebsiteId }.Should().BeEquivalentTo(new int?[] { first.Id, second.Id });
    }

    [Fact]
    public async Task History_RefusedAdds_WriteNothing()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var viewer = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, viewer, FileShare.Read);
        var website = await AddWebsiteAsync(roomId, "https://example.com/pricing");

        await _filesClient.Authenticate(viewer);
        using var forbidden = await AddWebsiteResponseAsync(roomId, "https://example.com/refused");
        await _filesClient.Authenticate(Owner);
        using var conflict = await AddWebsiteResponseAsync(roomId, "https://example.com/pricing");
        var later = await AddWebsiteAsync(roomId, "https://example.com/later");

        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var history = await PollHistoryAsync(roomId, h => WebsiteRecordsOf(h, KnowledgeWebsiteAdded).Exists(r => r.WebsiteId == later.Id));
        WebsiteRecordsOf(history, KnowledgeWebsiteAdded).Select(r => (r.WebsiteId, r.WebsiteUrl, r.Initiator.Id)).Should().BeEquivalentTo(
        [
            ((int?)website.Id, "https://example.com/pricing", Owner.Id),
            ((int?)later.Id, "https://example.com/later", Owner.Id)
        ]);
    }

    /// <summary>
    /// The adds fold by the minute of the clock they fall in; with less than 15 seconds of the minute left, the two
    /// adds wait for the next one, so the test does not depend on where in the minute it starts.
    /// </summary>
    private static async Task WaitForTheStartOfAMinuteIfItEndsSoonAsync()
    {
        var now = DateTime.UtcNow;

        if (now.Second >= 45)
        {
            await Task.Delay(TimeSpan.FromSeconds(61 - now.Second), TestContext.Current.CancellationToken);
        }
    }
}
