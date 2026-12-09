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


namespace ASC.Web.Api.Tests.Tests._02_Settings.Webhooks;

/// <summary>
/// The webhooks of the AI Chat rooms: an AI project raises the agent.* events, an Instructions room the skillSet.*
/// events, and neither raises a room.* event. A duplicate of an Instructions room raises skillSet.copied, and linking or
/// unlinking the sources of a project and choosing its model raise agent.updated for the project. The pinned SDK enum
/// has none of these bits, so a catch-all subscription stands in for them.
/// </summary>
[Trait("Category", "Settings")]
public class WebhookAiChatEventsTests(
    AspireAppFixture fixture)
    : WebhookDeliveryTestBase(fixture)
{
    [Fact]
    public async Task AiProjectCreated_IsAgentCreated()
    {
        // Arrange
        await PlantAiProfileAsync();
        var subscription = await CreateSubscriptionAsync(CreateReceiver());
        var title = $"project-{Guid.NewGuid():N}";

        // Act
        var projectId = await CreateHubRoomAsync(RoomType.AiProjectRoom, title);

        // Assert
        var payload = await WaitForEventPayloadAsync<RoomPayload>(subscription.Id, "agent.created", p => p.Title == title);

        payload.Should().NotBeNull("an AI project is an AI agent");
        payload!.Model.Id.GetInt().Should().Be(projectId);
        payload.Model.RoomType.Should().Be((int)RoomType.AiProjectRoom);

        await ShouldNotRaiseAsync(subscription.Id, "room.created", title);
    }

    [Fact]
    public async Task AiProjectDeleted_IsAgentDeleted()
    {
        // Arrange
        await PlantAiProfileAsync();
        var title = $"project-{Guid.NewGuid():N}";
        var projectId = await CreateHubRoomAsync(RoomType.AiProjectRoom, title);
        var subscription = await CreateSubscriptionAsync(CreateReceiver());

        // Act
        await _filesClient.Authenticate(Owner);
        await _roomsApi.DeleteRoomAsync(projectId, new DeleteRoomRequest(false), TestContext.Current.CancellationToken);

        // Assert
        (await WaitForEventPayloadAsync<RoomPayload>(subscription.Id, "agent.deleted", p => p.Id.GetInt() == projectId))
            .Should().NotBeNull("an AI project is an AI agent");

        await ShouldNotRaiseAsync(subscription.Id, "room.deleted", title);
    }

    [Fact]
    public async Task InstructionsRoomCreated_IsSkillSetCreated()
    {
        // Arrange
        var subscription = await CreateSubscriptionAsync(CreateReceiver());
        var title = $"skills-{Guid.NewGuid():N}";

        // Act
        var roomId = await CreateHubRoomAsync(RoomType.InstructionsRoom, title);

        // Assert
        var payload = await WaitForEventPayloadAsync<RoomPayload>(subscription.Id, "skillSet.created", p => p.Title == title);

        payload.Should().NotBeNull("an Instructions room is a skill set");
        payload!.Model.Id.GetInt().Should().Be(roomId);
        payload.Model.RoomType.Should().Be((int)RoomType.InstructionsRoom);
        payload.Json.GetProperty("roomType").ValueKind.Should().Be(JsonValueKind.Number);

        await ShouldNotRaiseAsync(subscription.Id, "room.created", title);
    }

    [Fact]
    public async Task InstructionsRoomRenamed_IsSkillSetUpdated()
    {
        // Arrange
        var roomId = await CreateHubRoomAsync(RoomType.InstructionsRoom, $"skills-{Guid.NewGuid():N}");
        var subscription = await CreateSubscriptionAsync(CreateReceiver());
        var title = $"renamed-{Guid.NewGuid():N}";

        // Act
        await _filesClient.Authenticate(Owner);
        await _roomsApi.UpdateRoomAsync(roomId, new UpdateRoomRequest(title: title), TestContext.Current.CancellationToken);

        // Assert
        (await WaitForEventPayloadAsync<RoomPayload>(subscription.Id, "skillSet.updated", p => p.Title == title))
            .Should().NotBeNull("an Instructions room is a skill set");

        await ShouldNotRaiseAsync(subscription.Id, "room.updated", title);
    }

    [Fact]
    public async Task InstructionsRoomDeleted_IsSkillSetDeleted()
    {
        // Arrange
        var title = $"skills-{Guid.NewGuid():N}";
        var roomId = await CreateHubRoomAsync(RoomType.InstructionsRoom, title);
        var subscription = await CreateSubscriptionAsync(CreateReceiver());

        // Act
        await _filesClient.Authenticate(Owner);
        await _roomsApi.DeleteRoomAsync(roomId, new DeleteRoomRequest(false), TestContext.Current.CancellationToken);

        // Assert
        (await WaitForEventPayloadAsync<RoomPayload>(subscription.Id, "skillSet.deleted", p => p.Id.GetInt() == roomId))
            .Should().NotBeNull("an Instructions room is a skill set");

        await ShouldNotRaiseAsync(subscription.Id, "room.deleted", title);
    }

    [Fact]
    public async Task InstructionsRoomDuplicated_IsSkillSetCopied()
    {
        // Arrange
        var title = $"skills-{Guid.NewGuid():N}";
        var roomId = await CreateHubRoomAsync(RoomType.InstructionsRoom, title);
        var subscription = await CreateSubscriptionAsync(CreateReceiver());

        // Act
        await _filesClient.Authenticate(Owner);
        await _operationsApi.DuplicateBatchItemsAsync(
            new DuplicateRequestDto(folderIds: [new DuplicateRequestDtoAllOfFolderIds(roomId)]), TestContext.Current.CancellationToken);

        // Assert
        var copy = await WaitForEventPayloadAsync<RoomPayload>(
            subscription.Id, "skillSet.copied", p => p.Id.GetInt() != roomId && p.Title.StartsWith(title, StringComparison.Ordinal));

        copy.Should().NotBeNull("the copy of a skill set raises skillSet.copied");
        copy!.Model.RoomType.Should().Be((int)RoomType.InstructionsRoom);

        await ShouldNotRaiseAsync(subscription.Id, "skillSet.created", title);
        await ShouldNotRaiseAsync(subscription.Id, "room.copied", title);
    }

    [Fact]
    public async Task LinkingSources_RaisesAgentUpdatedForTheProject_OnlyWhenARoomIsLinked()
    {
        // Arrange
        await PlantAiProfileAsync();
        var projectId = await CreateHubRoomAsync(RoomType.AiProjectRoom, $"project-{Guid.NewGuid():N}");
        var roomId = await CreateHubRoomAsync(RoomType.InstructionsRoom, $"skills-{Guid.NewGuid():N}");
        var subscription = await CreateSubscriptionAsync(CreateReceiver());

        // Act
        await _filesClient.Authenticate(Owner);
        await _roomsAiApi.LinkProjectSourcesAsync(projectId, new LinkAiProjectSourcesRequest([roomId]), TestContext.Current.CancellationToken);
        var linked = await WaitForEventCountAsync(subscription.Id, "agent.updated", projectId, 1);

        await _roomsAiApi.LinkProjectSourcesAsync(projectId, new LinkAiProjectSourcesRequest([roomId]), TestContext.Current.CancellationToken);
        await RaiseControlEventAsync(subscription.Id);

        // Assert
        linked.Should().Be(1, "linking a room changes the agent");
        (await CountEventsAsync(subscription.Id, "agent.updated", projectId)).Should().Be(1, "linking a room that is already linked changes nothing");
        (await CountEventsAsync(subscription.Id, "skillSet.updated", roomId)).Should().Be(0, "the linked room does not raise its own event");
    }

    [Fact]
    public async Task UnlinkingSources_RaisesAgentUpdatedForTheProject_OnlyWhenARoomIsUnlinked()
    {
        // Arrange
        await PlantAiProfileAsync();
        var projectId = await CreateHubRoomAsync(RoomType.AiProjectRoom, $"project-{Guid.NewGuid():N}");
        var roomId = await CreateHubRoomAsync(RoomType.InstructionsRoom, $"skills-{Guid.NewGuid():N}");

        await _filesClient.Authenticate(Owner);
        await _roomsAiApi.LinkProjectSourcesAsync(projectId, new LinkAiProjectSourcesRequest([roomId]), TestContext.Current.CancellationToken);

        var subscription = await CreateSubscriptionAsync(CreateReceiver());

        // Act
        await _filesClient.Authenticate(Owner);
        await _roomsAiApi.UnlinkProjectSourcesAsync(projectId, new UnlinkAiProjectSourcesRequest([roomId]), TestContext.Current.CancellationToken);
        var unlinked = await WaitForEventCountAsync(subscription.Id, "agent.updated", projectId, 1);

        await _roomsAiApi.UnlinkProjectSourcesAsync(projectId, new UnlinkAiProjectSourcesRequest([roomId]), TestContext.Current.CancellationToken);
        await RaiseControlEventAsync(subscription.Id);

        // Assert
        unlinked.Should().Be(1, "unlinking a room changes the agent");
        (await CountEventsAsync(subscription.Id, "agent.updated", projectId)).Should().Be(1, "unlinking a room that is not linked changes nothing");
        (await CountEventsAsync(subscription.Id, "skillSet.updated", roomId)).Should().Be(0, "the unlinked room does not raise its own event");
    }

    [Fact]
    public async Task SetModel_RaisesAgentUpdatedForTheProject_OnlyWhenTheModelChanges()
    {
        // Arrange
        var profileId = await PlantAiProfileAsync();
        var projectId = await CreateHubRoomAsync(RoomType.AiProjectRoom, $"project-{Guid.NewGuid():N}");
        var subscription = await CreateSubscriptionAsync(CreateReceiver());

        // Act
        await _filesClient.Authenticate(Owner);
        await _roomsAiApi.SetProjectModelAsync(projectId, new UpdateAiProjectModelRequest(profileId), TestContext.Current.CancellationToken);
        var changed = await WaitForEventCountAsync(subscription.Id, "agent.updated", projectId, 1);

        await _roomsAiApi.SetProjectModelAsync(projectId, new UpdateAiProjectModelRequest(profileId), TestContext.Current.CancellationToken);
        await RaiseControlEventAsync(subscription.Id);

        // Assert
        changed.Should().Be(1, "the model of the agent changed");
        (await CountEventsAsync(subscription.Id, "agent.updated", projectId)).Should().Be(1, "choosing the model already selected changes nothing");
    }

    private async Task<int> CreateHubRoomAsync(RoomType roomType, string title)
    {
        await _filesClient.Authenticate(Owner);

        var room = await _roomsApi.CreateRoomAsync(new CreateRoomRequestDto(title: title, roomType: roomType), TestContext.Current.CancellationToken);

        return room.Response.Id;
    }

    /// <summary>
    /// Creates a custom room and waits for its room.created. An event of the AI room published on any path before it
    /// is in the log by then, so its absence afterwards is a result, not a race.
    /// </summary>
    private async Task RaiseControlEventAsync(int configId)
    {
        var title = $"control-{Guid.NewGuid():N}";

        await CreateHubRoomAsync(RoomType.CustomRoom, title);

        (await WaitForEventPayloadAsync<RoomPayload>(configId, "room.created", p => p.Title == title))
            .Should().NotBeNull("the control room is announced as a room");
    }

    private async Task ShouldNotRaiseAsync(int configId, string trigger, string title)
    {
        await RaiseControlEventAsync(configId);

        (await WaitForEventPayloadAsync<RoomPayload>(configId, trigger, p => p.Title.StartsWith(title, StringComparison.Ordinal), timeoutSeconds: 0))
            .Should().BeNull($"a room of AI Chat raises no {trigger}");
    }

    private async Task<int> CountEventsAsync(int configId, string trigger, int roomId)
    {
        var count = 0;

        foreach (var record in await GetLogAsync(configId))
        {
            var webhook = WebhookParser.Parse(record.RequestPayload);

            if (webhook.Trigger == trigger && PayloadOf<RoomPayload>(webhook) is { } payload && payload.Id.GetInt() == roomId)
            {
                count++;
            }
        }

        return count;
    }

    private async Task<int> WaitForEventCountAsync(int configId, string trigger, int roomId, int count, int timeoutSeconds = 30)
    {
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);

        while (true)
        {
            var current = await CountEventsAsync(configId, trigger, roomId);

            if (current >= count || DateTime.UtcNow >= deadline)
            {
                return current;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }
}
