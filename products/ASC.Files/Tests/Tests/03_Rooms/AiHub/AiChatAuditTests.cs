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

namespace ASC.Files.Tests.Tests._03_Rooms.AiHub;

/// <summary>
/// The audit trail of the AI rooms section: an AI project is recorded as an AI agent and an Instructions room as a
/// skill set, both in the AI Chat location, and an event inside one of them has the context "AI Chat: {title}". The
/// history of a skill set shows its own actions. A Knowledge room needs vectorization, which the test environment does
/// not have; its actions are chosen by the same <c>DocSpaceHelper</c> functions, whose unit tests cover every room type.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class AiChatAuditTests(AspireAppFixture fixture) : AiHubTestBase(fixture)
{
    // the generated MessageAction of the SDK predates the skill set actions
    private const MessageAction SkillSetCreated = (MessageAction)5166;
    private const MessageAction SkillSetRenamed = (MessageAction)5167;

    public static TheoryData<int, string> HubRoomKinds => new()
    {
        { AiProjectRoomType, "AI agent" },
        { InstructionsRoomType, "Skill set" }
    };

    [Theory]
    [MemberData(nameof(HubRoomKinds))]
    public async Task CreateRenameDelete_OfAHubRoom_AreAuditedUnderAiChat(int roomType, string kind)
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        await _webApiClient.Authenticate(Owner);
        var oldTitle = $"audit-old-{Guid.NewGuid():N}";
        var newTitle = $"audit-new-{Guid.NewGuid():N}";
        var roomId = (await CreateHubRoomAsync(roomType, oldTitle)).GetProperty("id").GetInt32();

        // Act
        using (var renamed = await UpdateRoomResponseAsync(roomId, new { title = newTitle }))
        {
            renamed.IsSuccessStatusCode.Should().BeTrue();
        }

        await DeleteRoomAndWaitAsync(roomId);

        // Assert
        var events = await PollAuditEventsAsync(all => all.Exists(e => e.Action == $"{kind} deleted"));

        var createdEvent = events.Single(e => e.Action == $"{kind} created");
        createdEvent.Context.Should().Be($"AI Chat: {oldTitle}");
        createdEvent.Location.Should().Be(LocationType.Agents);

        var renamedEvent = events.Single(e => e.Action == $"{kind} renamed: {newTitle}");
        renamedEvent.Context.Should().Be($"AI Chat: {oldTitle}");
        renamedEvent.Location.Should().Be(LocationType.Agents);

        var deletedEvent = events.Single(e => e.Action == $"{kind} deleted");
        deletedEvent.Context.Should().Be($"AI Chat: {newTitle}");
        deletedEvent.Location.Should().Be(LocationType.Agents);

        events.Should().NotContain(e => e.Action == "Room created");
    }

    [Fact]
    public async Task FileUploadedToASkillSet_HasTheAiChatContext()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        await _webApiClient.Authenticate(Owner);
        var title = $"audit-skills-{Guid.NewGuid():N}";
        var roomId = await CreateInstructionsRoomAsync(title);

        // Act
        await UploadSkillAsync(roomId, "audit-checker");

        // Assert
        var events = await PollAuditEventsAsync(all => all.Exists(e => e.ActionId == MessageAction.FileUploaded));
        events.Single(e => e.ActionId == MessageAction.FileUploaded).Context.Should().Be($"AI Chat: {title}");
    }

    [Fact]
    public async Task LinkingSourcesToAProject_IsAuditedAsLinkingToAnAiAgent()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        await _webApiClient.Authenticate(Owner);
        var projectTitle = $"audit-project-{Guid.NewGuid():N}";
        var skillSetTitle = $"audit-skills-{Guid.NewGuid():N}";
        var projectId = await CreateProjectAsync(projectTitle);
        var skillSetId = await CreateInstructionsRoomAsync(skillSetTitle);

        // Act
        using (var linked = await LinkSourcesAsync(projectId, skillSetId))
        {
            linked.IsSuccessStatusCode.Should().BeTrue();
        }

        using (var unlinked = await UnlinkSourcesAsync(projectId, skillSetId))
        {
            unlinked.IsSuccessStatusCode.Should().BeTrue();
        }

        // Assert
        var unlinkedText = $"Skill sets and knowledge bases unlinked from AI agent {projectTitle}: [{skillSetTitle}]";
        var events = await PollAuditEventsAsync(all => all.Exists(e => e.Action == unlinkedText));

        var linkedEvent = events.Single(e => e.Action == $"Skill sets and knowledge bases linked to AI agent {projectTitle}: [{skillSetTitle}]");
        linkedEvent.Context.Should().Be($"AI Chat: {projectTitle}");
        linkedEvent.Location.Should().Be(LocationType.Agents);

        var unlinkedEvent = events.Single(e => e.Action == unlinkedText);
        unlinkedEvent.Location.Should().Be(LocationType.Agents);
    }

    [Fact]
    public async Task GetFolderHistory_OfASkillSet_ShowsItsOwnActions()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var roomId = await CreateInstructionsRoomAsync($"history-{Guid.NewGuid():N}");

        // Act
        using (var response = await UpdateRoomResponseAsync(roomId, new { title = $"history-renamed-{Guid.NewGuid():N}" }))
        {
            response.IsSuccessStatusCode.Should().BeTrue();
        }

        // Assert
        var actions = await PollHistoryActionIdsAsync(roomId, ids => ids.Contains(SkillSetRenamed));
        actions.Should().Contain(SkillSetCreated);
        actions.Should().Contain(SkillSetRenamed);
        actions.Should().NotContain(MessageAction.RoomCreated);
        actions.Should().NotContain(MessageAction.RoomRenamed);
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

            await Task.Delay(1000, TestContext.Current.CancellationToken);
        }
    }

    private async Task<List<MessageAction?>> PollHistoryActionIdsAsync(int roomId, Func<List<MessageAction?>, bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            var history = (await _foldersApi.GetFolderHistoryAsync(roomId, cancellationToken: TestContext.Current.CancellationToken)).Response ?? [];
            var ids = history.ConvertAll(e => e.Action?.Id);

            if (until(ids) || DateTime.UtcNow >= deadline)
            {
                return ids;
            }

            await Task.Delay(1000, TestContext.Current.CancellationToken);
        }
    }
}
