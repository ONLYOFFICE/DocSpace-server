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

namespace ASC.AI.Tests.Tests.SkillTests;

/// <summary>
/// The <c>create_skill</c> tool of the chat against the real engine and the real Files service: a round whose folder
/// is an Instructions room offers the tool to the model, a call pauses for the user under the default permission mode,
/// and the approved call leaves the skill in the room as a file the Files service accepted as a skill.
/// </summary>
[Trait("Category", "Chat")]
[Trait("Feature", "AI/Skills")]
public class SkillCreateToolTests(AspireAppFixture fixture) : McpTests.McpTestBase(fixture)
{
    private const string CreateSkillTool = "create_skill";

    private const string SkillArguments =
        """{"title":"Sales report","description":"Drafts the weekly sales report. Use when asked for a sales summary.","instructions":"# Sales report\n\n1. Collect the numbers.\n2. Write the summary."}""";

    /// <summary>A model of the test's own with a thread in a room of the given type, the room being the round's folder.</summary>
    private async Task<McpTests.McpChat> StartChatInAsync(RoomType roomType)
    {
        var provider = NewProvider();
        var profile = await CreateProfileOnAsync(provider);
        var roomId = await NewRoomIdAsync(roomType);
        var thread = await CreateThreadAsync("Autotest create_skill thread", profile.Id, roomId.ToString());

        return new McpTests.McpChat(provider, profile, roomId, thread.ThreadId);
    }

    private async Task<List<string>> FileTitlesAsync(int roomId)
    {
        await FilesHttpClient.Authenticate(Owner);

        return [.. (await FoldersApi.GetFolderByFolderIdAsync(roomId, cancellationToken: TestContext.Current.CancellationToken))
            .Response.Files.OfType<FileDto>().Select(f => f.Title)];
    }

    [Fact]
    public async Task CreateSkill_InAnInstructionsRoom_IsOfferedPausesForTheUserAndSavesTheSkillOnceApproved()
    {
        var chat = await StartChatInAsync(RoomType.InstructionsRoom);
        ScriptToolOnOffer(chat.Provider, CreateSkillTool, SkillArguments, "Saved.");

        var round = await SendAsync(chat, "Save what we agreed on as a skill.");

        var context = $"{round}\n{chat.Provider.Describe()}";
        round.StatusCode.Should().Be(HttpStatusCode.OK, context);
        OfferedToolNames(chat.Provider).Should().Contain(name => name.EndsWith(CreateSkillTool, StringComparison.Ordinal), context);

        // The default permission mode: the call waits for the user, and nothing is in the room yet.
        var pending = Pending(round, "create_skill asks for approval of its own");
        (await FileTitlesAsync(chat.RoomId)).Should().BeEmpty("the call is not run before it is approved");

        var approved = await ApproveAsync(chat, pending);

        approved.StreamError.Should().BeNull($"{approved}\n{chat.Provider.Describe()}");
        (await FileTitlesAsync(chat.RoomId)).Should().Equal(["Sales report.md"], $"{approved}\n{chat.Provider.Describe()}");

        var skills = (await RoomsAiApi.GetRoomsSkillsAsync([chat.RoomId], TestContext.Current.CancellationToken)).Response;
        skills.Rooms.Should().ContainSingle().Which.Skills.Should().ContainSingle().Which.Name.Should().Be("sales-report");
    }

    [Fact]
    public async Task CreateSkill_InARoomThatIsNoSetOfSkills_IsNotOffered()
    {
        var chat = await StartChatInAsync(RoomType.CustomRoom);

        var round = await SendAsync(chat, "Save what we agreed on as a skill.");

        ShouldOfferToolsWithoutCreateSkill(round, chat.Provider);
    }

    [Fact]
    public async Task CreateSkill_ForARoomMemberWhoMayNotCreateFiles_IsNotOffered()
    {
        var chat = await StartChatInAsync(RoomType.InstructionsRoom);
        var member = await InviteContact(EmployeeType.User, TestContext.Current.CancellationToken);
        await ShareRoomAsync(chat.RoomId, member, FileShare.Read);
        await ActAsAsync(member);
        var thread = await CreateThreadAsync("Autotest create_skill member thread", chat.Profile.Id, chat.RoomId.ToString());

        var round = await SendAsync(chat, "Save what we agreed on as a skill.", threadId: thread.ThreadId);

        ShouldOfferToolsWithoutCreateSkill(round, chat.Provider);
    }

    /// <summary>The round reached the model with tools on offer, and <c>create_skill</c> was not among them.</summary>
    private static void ShouldOfferToolsWithoutCreateSkill(ChatRound round, StubModelProvider provider)
    {
        var context = $"{round}\n{provider.Describe()}";
        round.StatusCode.Should().Be(HttpStatusCode.OK, context);
        round.StreamError.Should().BeNull(context);
        OfferedToolNames(provider).Should().NotBeEmpty(context)
            .And.NotContain(name => name.EndsWith(CreateSkillTool, StringComparison.Ordinal), context);
    }
}
