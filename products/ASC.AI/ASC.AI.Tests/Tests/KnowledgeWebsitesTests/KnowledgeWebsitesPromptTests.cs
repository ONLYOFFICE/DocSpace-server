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
/// The websites of the Knowledge rooms in the prompt of a chat round (<c>tools/list</c> of the AI service): each room
/// that holds websites named with its id and number of websites, no address, and the websites tool; nothing without the
/// web crawling tool.
/// </summary>
[Trait("Category", "AI")]
[Trait("Feature", "AI/KnowledgeWebsites")]
public class KnowledgeWebsitesPromptTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    [Fact]
    public async Task List_RoomsWithWebsites_NamesEachRoomWithItsIdAndCountAndOffersTheTool()
    {
        await SetUpVectorizationAsync();
        var first = await CreateKnowledgeRoomAsync(16);
        var second = await CreateKnowledgeRoomAsync(15);
        var empty = await CreateKnowledgeRoomAsync(0);

        var round = await ListToolsAsync(Round(true, first.Id, second.Id, empty.Id));

        RoomLines(round.Prompt).Should().BeEquivalentTo(
            $"- Knowledge base \"{first.Title}\" (id {first.Id}): 16 websites",
            $"- Knowledge base \"{second.Title}\" (id {second.Id}): 15 websites");
        AddressLines(round.Prompt).Should().BeEmpty();
        round.Prompt.Should().Contain("no knowledge search result ever comes from them")
            .And.Contain($"- For every question except greetings, thanks and questions about your capabilities, call the {WebsitesTool} tool");
        round.Names.Should().Contain(WebsitesTool);
    }

    [Fact]
    public async Task List_OneWebsite_NamesTheRoomAndOffersTheTool()
    {
        await SetUpVectorizationAsync();
        var room = await CreateKnowledgeRoomAsync(1);

        var round = await ListToolsAsync(Round(true, room.Id));

        RoomLines(round.Prompt).Should().Equal($"- Knowledge base \"{room.Title}\" (id {room.Id}): 1 website");
        AddressLines(round.Prompt).Should().BeEmpty();
        round.Names.Should().Contain(WebsitesTool);
    }

    [Fact]
    public async Task List_WebsiteMarkedDeleted_IsNotCounted()
    {
        await SetUpVectorizationAsync();
        var room = await CreateKnowledgeRoomAsync(2);
        await MarkDeletedAsync(room.Id, room.Urls[0]);

        var round = await ListToolsAsync(Round(true, room.Id));

        RoomLines(round.Prompt).Should().Equal($"- Knowledge base \"{room.Title}\" (id {room.Id}): 1 website");
    }

    [Fact]
    public async Task List_RoomsWithoutWebsites_PromptAndToolsAreThoseOfARoundWithoutCrawling()
    {
        await SetUpVectorizationAsync();
        var first = await CreateKnowledgeRoomAsync(0);
        var second = await CreateKnowledgeRoomAsync(0);

        var withCrawling = await ListToolsAsync(Round(true, first.Id, second.Id));
        var withoutCrawling = await ListToolsAsync(Round(false, first.Id, second.Id));

        withCrawling.Prompt.Should().NotContain(WebsitesBlock).And.Be(withoutCrawling.Prompt);
        withCrawling.Names.Should().Equal(withoutCrawling.Names);
    }

    [Fact]
    public async Task List_ChatInsideAKnowledgeRoom_NamesTheRoomAndOffersTheTool()
    {
        await SetUpVectorizationAsync();
        var room = await CreateKnowledgeRoomAsync(2);

        var round = await ListToolsAsync(new { folderId = room.Id, webCrawlingAvailable = true });

        RoomLines(round.Prompt).Should().Equal($"- Knowledge base \"{room.Title}\" (id {room.Id}): 2 websites");
        round.Names.Should().Contain(WebsitesTool);
    }

    [Fact]
    public async Task List_RoomTheCallerCannotRead_DoesNotNameIt()
    {
        await SetUpVectorizationAsync();
        var readable = await CreateKnowledgeRoomAsync(1);
        var unreadable = await CreateKnowledgeRoomAsync(1);
        var user = await InviteContact(EmployeeType.User, TestContext.Current.CancellationToken);
        await ShareRoomAsync(readable.Id, user.Id, FileShare.Read);

        await _aiClient.Authenticate(user);
        var round = await ListToolsAsync(Round(true, readable.Id, unreadable.Id));

        RoomLines(round.Prompt).Should().Equal($"- Knowledge base \"{readable.Title}\" (id {readable.Id}): 1 website");
        round.Prompt.Should().NotContain($"(id {unreadable.Id})");
    }

    [Fact]
    public async Task List_VectorizationOff_NamesTheRoomAndOffersTheToolAlthoughTheKnowledgeSearchIsNotOffered()
    {
        var room = await CreateKnowledgeRoomWithoutVectorizationAsync("https://203.0.113.1/a/help", "https://203.0.113.1/b/pricing");

        var round = await ListToolsAsync(Round(true, room.Id));

        RoomLines(round.Prompt).Should().Equal($"- Knowledge base \"{room.Title}\" (id {room.Id}): 2 websites");
        round.Names.Should().Contain(WebsitesTool).And.NotContain(KnowledgeSearchTool);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public async Task List_NoCrawlingTool_NoWebsitesBlockAndNoTool(bool? webCrawlingAvailable)
    {
        await SetUpVectorizationAsync();
        var room = await CreateKnowledgeRoomAsync(1);
        (await ListToolsAsync(Round(true, room.Id))).Names.Should().Contain(WebsitesTool, "the premise: with the crawling tool the round gets the websites");

        var round = await ListToolsAsync(Round(webCrawlingAvailable, room.Id));

        round.Prompt.Should().NotContain(WebsitesBlock).And.NotContain($"(id {room.Id})");
        round.Names.Should().NotContain(WebsitesTool);
    }

    private static List<string> RoomLines(string prompt)
    {
        return [.. prompt.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.StartsWith("- Knowledge base ", StringComparison.Ordinal))];
    }
}
