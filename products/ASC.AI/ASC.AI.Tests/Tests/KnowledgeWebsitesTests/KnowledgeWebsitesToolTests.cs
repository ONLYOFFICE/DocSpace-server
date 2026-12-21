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

namespace ASC.AI.Tests.Tests.KnowledgeWebsitesTests;

/// <summary>
/// The websites tool of a chat round (<c>tools/call</c> of the AI service): one page of the addresses of one of the
/// round's Knowledge rooms, newest first, with the room's total.
/// </summary>
[Trait("Category", "AI")]
[Trait("Feature", "AI/KnowledgeWebsites")]
public class KnowledgeWebsitesToolTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    [Fact]
    public async Task Call_NoLimitAndNoOffset_AnswersTheTwentyNewestAndTheTotal()
    {
        await SetUpVectorizationAsync();
        var room = await CreateKnowledgeRoomAsync(40);

        var outcome = await CallWebsitesToolAsync([room.Id], new { roomId = room.Id });

        outcome.Error.Should().BeNull();
        outcome.Page!.Urls.Should().Equal(room.NewestFirst.Take(20));
        outcome.Page.Total.Should().Be(40);
        outcome.Page.Offset.Should().Be(0);
    }

    [Fact]
    public async Task Call_WebsiteMarkedDeleted_IsNotListedNorCounted()
    {
        await SetUpVectorizationAsync();
        var room = await CreateKnowledgeRoomAsync(2);
        await MarkDeletedAsync(room.Id, room.Urls[0]);

        var outcome = await CallWebsitesToolAsync([room.Id], new { roomId = room.Id });

        outcome.Error.Should().BeNull();
        outcome.Page!.Urls.Should().Equal(room.Urls[1]);
        outcome.Page.Total.Should().Be(1);
    }

    [Fact]
    public async Task Call_LimitAboveTheMaximum_AnswersFifty()
    {
        await SetUpVectorizationAsync();
        var room = await CreateKnowledgeRoomAsync(52);

        var outcome = await CallWebsitesToolAsync([room.Id], new { roomId = room.Id, limit = 100 });

        outcome.Page!.Urls.Should().Equal(room.NewestFirst.Take(50));
        outcome.Page.Total.Should().Be(52);
    }

    [Fact]
    public async Task Call_LimitBelowTheMinimum_AnswersOneAddress()
    {
        await SetUpVectorizationAsync();
        var room = await CreateKnowledgeRoomAsync(31);

        var outcome = await CallWebsitesToolAsync([room.Id], new { roomId = room.Id, limit = 0 });

        outcome.Page!.Urls.Should().Equal(room.NewestFirst[0]);
    }

    [Fact]
    public async Task Call_NegativeOffset_StartsAtTheNewest()
    {
        await SetUpVectorizationAsync();
        var room = await CreateKnowledgeRoomAsync(31);

        var outcome = await CallWebsitesToolAsync([room.Id], new { roomId = room.Id, offset = -5, limit = 3 });

        outcome.Page!.Urls.Should().Equal(room.NewestFirst.Take(3));
        outcome.Page.Offset.Should().Be(0);
    }

    [Fact]
    public async Task Call_Offset_AnswersTheNextPage()
    {
        await SetUpVectorizationAsync();
        var room = await CreateKnowledgeRoomAsync(31);

        var outcome = await CallWebsitesToolAsync([room.Id], new { roomId = room.Id, offset = 20 });

        outcome.Page!.Urls.Should().Equal(room.NewestFirst.Skip(20));
        outcome.Page.Total.Should().Be(31);
    }

    [Fact]
    public async Task Call_RoomOutsideTheRound_AnswersAnErrorAndNoAddress()
    {
        await SetUpVectorizationAsync();
        var round = await CreateKnowledgeRoomAsync(31);
        var other = await CreateKnowledgeRoomAsync(2);

        var outcome = await CallWebsitesToolAsync([round.Id], new { roomId = other.Id });

        outcome.Error.Should().NotBeNullOrEmpty();
        outcome.Page.Should().BeNull();
    }

    [Fact]
    public async Task Call_ConnectedRoomTheCallerCannotRead_AnswersAnErrorAndNoAddress()
    {
        await SetUpVectorizationAsync();
        var readable = await CreateKnowledgeRoomAsync(31);
        var unreadable = await CreateKnowledgeRoomAsync(2);
        var user = await InviteContact(EmployeeType.User, TestContext.Current.CancellationToken);
        await ShareRoomAsync(readable.Id, user.Id, FileShare.Read);

        await _aiClient.Authenticate(user);
        var allowed = await CallWebsitesToolAsync([readable.Id, unreadable.Id], new { roomId = readable.Id, limit = 1 });
        var refused = await CallWebsitesToolAsync([readable.Id, unreadable.Id], new { roomId = unreadable.Id });

        allowed.Page!.Urls.Should().Equal(readable.NewestFirst[0]);
        refused.Error.Should().NotBeNullOrEmpty();
        refused.Page.Should().BeNull();
    }
}
