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

namespace ASC.AI.Tests.Tests.ChatTests;

/// <summary>
/// The model of an AI agent, the successor of "the model of an agent room" in chat.spec.ts: the agent's own model
/// (else the portal's Chat binding) answers every round that names the agent, whatever the composer sends, and the
/// only way to change it is <c>PUT files/rooms/{id}/model</c>. The TypeScript suite ran this against an agent with a
/// fixed profile; the agent routes are gone and the AI agent took over that role.
/// </summary>
[Trait("Category", "Chat")]
[Trait("Feature", "AI/Chat")]
public class ChatAgentModelTests(AspireAppFixture fixture) : ChatAgentTestBase(fixture)
{
    [Fact]
    public async Task Send_AgentWithItsOwnModel_RunsOnItAndNotOnThePortalBinding()
    {
        // Arrange: the portal-wide Chat binding points somewhere else on purpose, so "the agent's model answered"
        // cannot be "it fell back to the portal's".
        var (ownProvider, own) = await NewChatModelAsync();
        var (portalProvider, portal) = await NewChatModelAsync();
        await AssignAsync(AiActionType.Chat, portal.Id);

        var agentId = await CreateAgentOnAsync(own);
        var entityId = agentId.ToString();
        var question = NewQuestion();

        // A composer with no picker creates the thread and sends with no profileId at all.
        var thread = await CreateAgentThreadAsync(agentId);

        // Act
        var round = await SendWithStreamAsync(thread.ThreadId, question, entityId: entityId);

        // Assert
        round.ShouldBeHealthy();
        StreamedRequestsCarrying(ownProvider, question).Should().NotBeEmpty($"the agent's own model answered\n{ownProvider.Describe()}");
        StreamedRequestsCarrying(portalProvider, question).Should().BeEmpty($"not the portal's\n{portalProvider.Describe()}");
        (await StoredModelOfAsync(thread.ThreadId)).Should().Be(own.Id, "the conversation ended up on the agent's model");
        (await AgentModelAsync(agentId)).Should().Be(own.Id);
    }

    [Fact]
    public async Task Send_AgentWithNoModelOfItsOwn_RunsOnThePortalChatBinding()
    {
        // Arrange
        var (portalProvider, portal) = await NewChatModelAsync();
        await AssignAsync(AiActionType.Chat, portal.Id);

        var agentId = await CreateAgentAsync();
        var question = NewQuestion();
        var thread = await CreateAgentThreadAsync(agentId);

        // Act
        var round = await SendWithStreamAsync(thread.ThreadId, question, entityId: agentId.ToString());

        // Assert
        round.ShouldBeHealthy();
        StreamedRequestsCarrying(portalProvider, question).Should().NotBeEmpty($"the portal's Chat model answered\n{portalProvider.Describe()}");
        (await AgentModelAsync(agentId)).Should().BeNull("the agent never had a model of its own, and the round did not give it one");
    }

    [Fact]
    public async Task SetModel_AnotherProfile_MovesTheAgentAndLeavesExistingThreadsAlone()
    {
        // Arrange: the only way to change the fixed model, and the counterpart of "rebinding Chat does not move an
        // existing thread" for the agent scope.
        var (firstProvider, first) = await NewChatModelAsync();
        var (secondProvider, second) = await NewChatModelAsync();
        var agentId = await CreateAgentOnAsync(first);
        var entityId = agentId.ToString();
        var before = await CreateAgentThreadAsync(agentId, first.Id);

        // Act
        await SetAgentModelAsync(agentId, second);

        // Assert
        (await AgentModelAsync(agentId)).Should().Be(second.Id, "the agent carries the new model");
        (await StoredModelOfAsync(before.ThreadId)).Should().Be(first.Id, "a conversation started before the switch keeps the model it ran on");

        // A new thread, sent the way a picker-less client sends, is answered by the new model.
        var after = await CreateAgentThreadAsync(agentId);
        var question = NewQuestion();
        var round = await SendWithStreamAsync(after.ThreadId, question, entityId: entityId);

        round.ShouldBeHealthy();
        StreamedRequestsCarrying(secondProvider, question).Should().NotBeEmpty($"the new model answered\n{secondProvider.Describe()}");
        StreamedRequestsCarrying(firstProvider, question).Should().BeEmpty($"the old one was not asked\n{firstProvider.Describe()}");
        (await StoredModelOfAsync(before.ThreadId)).Should().Be(first.Id, "and the older thread is still untouched");
    }

    /// <summary>
    /// Was a product hole: the chat context dropped an agent the caller could not "use AI" in (<c>FileSecurity.CanUseAi</c>
    /// needs RoomManager or ContentCreator, while an agent member held Read), so a member's round was not bound to the
    /// agent and ran on whatever the composer sent or the portal binding named. Fixed by making ContentCreator the
    /// member role of an agent in place of Read.
    /// </summary>
    [Fact]
    [Trait("Category", "Bug")]
    public async Task GetModel_AgentMember_ReadsTheFixedModelAndChatsOnIt()
    {
        // Arrange: where a composer with a hidden picker gets the name of the fixed model from, for a member as well.
        var (provider, model) = await NewChatModelAsync();
        var (otherProvider, other) = await NewChatModelAsync();
        await AssignAsync(AiActionType.Chat, other.Id);

        var agentId = await CreateAgentOnAsync(model);
        var member = await InviteToAgentAsync(agentId, EmployeeType.User);

        // Act
        var seenByMember = await AgentModelAsync(agentId, member);

        await _aiChatClient.Authenticate(member);
        var catalogue = await _aiProfiles.AiProfilesListAsync(TestContext.Current.CancellationToken);
        var thread = await CreateAgentThreadAsync(agentId);
        var question = NewQuestion();
        var round = await SendWithStreamAsync(thread.ThreadId, question, entityId: agentId.ToString());

        // Assert
        seenByMember.Should().Be(model.Id, "a member reads the model the agent is fixed on");
        catalogue.Select(p => p.Id).Should().Contain(new[] { model.Id, other.Id }, "the catalogue is served whole inside an agent, the other model included");
        round.ShouldBeHealthy();
        StreamedRequestsCarrying(provider, question).Should().NotBeEmpty($"the member's round ran on the agent's model\n{provider.Describe()}");
        StreamedRequestsCarrying(otherProvider, question).Should().BeEmpty($"not on the portal's\n{otherProvider.Describe()}");
    }

    [Fact]
    public async Task OpenOrCreate_AgentThreadWithAnotherProfile_DoesNotStampIt()
    {
        // Arrange
        var (_, first) = await NewChatModelAsync();
        var (_, second) = await NewChatModelAsync();
        var agentId = await CreateAgentOnAsync(first);
        var entityId = agentId.ToString();
        var thread = await CreateAgentThreadAsync(agentId);

        // Act: the open call carries a whole profile object — the client's default pick, not a write.
        var opened = await _aiThreads.AiThreadsOpenOrCreateAsync(
            new AiThreadsOpenOrCreateRequest(
                threadId: thread.ThreadId,
                profile: second,
                profileId: second.Id,
                firstMessage: BuildUserMessage("hello"),
                entityId: entityId),
            TestContext.Current.CancellationToken);

        // Assert
        opened.ThreadId.Should().Be(thread.ThreadId, "the existing thread is reused");
        (await StoredModelOfAsync(thread.ThreadId)).Should().NotBe(second.Id, "the open did not overwrite the thread with the profile it carried");

        var round = await SendWithStreamAsync(thread.ThreadId, NewQuestion(), entityId: entityId);
        round.ShouldBeHealthy();
        (await StoredModelOfAsync(thread.ThreadId)).Should().Be(first.Id, "the agent's own model is what the conversation ended up on");
    }

    [Fact]
    public async Task Send_BlankProfileIdInAgent_DoesNotLetThePortalModelIn()
    {
        // Arrange
        var (firstProvider, first) = await NewChatModelAsync();
        var (secondProvider, second) = await NewChatModelAsync();
        await AssignAsync(AiActionType.Chat, second.Id);

        var agentId = await CreateAgentOnAsync(first);
        var entityId = agentId.ToString();
        var thread = await CreateAgentThreadAsync(agentId);
        var question = NewQuestion();

        // Act
        var round = await SendWithStreamAsync(thread.ThreadId, question, profileId: "", entityId: entityId);

        // Assert
        round.ShouldBeHealthy();
        StreamedRequestsCarrying(firstProvider, question).Should().NotBeEmpty($"the agent decided\n{firstProvider.Describe()}");
        StreamedRequestsCarrying(secondProvider, question).Should().BeEmpty($"not the portal\n{secondProvider.Describe()}");

        var stored = await StoredModelOfAsync(thread.ThreadId);
        stored.Should().NotBe(second.Id, "a blank pick leaves the agent deciding, not the portal");
        (await _aiThreads.AiThreadsListAsync(entityId, cancellationToken: TestContext.Current.CancellationToken)).Single(t => t.ThreadId == thread.ThreadId).ProfileId.Should().Be(stored, "and the list agrees with get-by-id");
    }

    [Fact]
    public async Task Send_ProfileIdThatNamesNoModelInAgent_IsIgnoredAndTheAgentsModelAnswers()
    {
        // Arrange: outside an agent an unknown profileId is a 400 (Bug 83160, ChatThreadModelRulesTests). Inside one
        // the agent's model replaces whatever the composer sent before that check, so the choice cannot be
        // unresolvable — and the thread stays on the agent's model.
        var (provider, first) = await NewChatModelAsync();
        var agentId = await CreateAgentOnAsync(first);
        var thread = await CreateAgentThreadAsync(agentId, first.Id);
        var question = NewQuestion();

        // Act
        var round = await SendWithStreamAsync(thread.ThreadId, question, profileId: Guid.NewGuid().ToString(), entityId: agentId.ToString());

        // Assert
        round.ShouldBeHealthy();
        StreamedRequestsCarrying(provider, question).Should().NotBeEmpty($"the agent's model answered\n{provider.Describe()}");
        (await StoredModelOfAsync(thread.ThreadId)).Should().Be(first.Id, "the thread stays on the agent's model");
    }

    /// <summary>
    /// The agent factory took an image profile "without a word" and the agent could not chat at all (82926 on create,
    /// 82927 on update). An agent has no model at creation: <c>PUT files/rooms/{id}/model</c> is the one way to give
    /// it one, and it has to refuse a profile that cannot hold a conversation.
    /// </summary>
    [Fact]
    [Trait("Bug", "82927")]
    public async Task SetModel_ImageProfileOnAWorkingAgent_IsRefusedAndTheAgentKeepsItsModel()
    {
        // Arrange
        var (_, text) = await NewChatModelAsync();
        var image = await CreateCapableProfileAsync(NewProvider(), ImageOnlyCapabilities);
        var agentId = await CreateAgentOnAsync(text);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(async () => await SetAgentModelAsync(agentId, image));

        // Assert
        exception.ErrorCode.Should().Be(400, "a profile that cannot chat is not a model for an agent");
        (await AgentModelAsync(agentId)).Should().Be(text.Id, "a working agent is not moved onto a model that cannot hold a conversation");
    }

    [Fact]
    [Trait("Bug", "82926")]
    public async Task SetModel_ImageProfileOnAFreshAgent_IsRefusedAndTheAgentStaysWithoutModel()
    {
        // Arrange
        var image = await CreateCapableProfileAsync(NewProvider(), ImageOnlyCapabilities);
        var agentId = await CreateAgentAsync();

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(async () => await SetAgentModelAsync(agentId, image));

        // Assert
        exception.ErrorCode.Should().Be(400);
        (await AgentModelAsync(agentId)).Should().BeNull("no agent is built on a model that cannot hold a conversation");
    }

    /// <summary>
    /// The agent is bound to profile A and the conversation starts on it; the send then names profile B. The model a
    /// agent runs on is not the caller's to change, so B has to be refused or ignored — it must not be written onto
    /// the thread and used by every following turn.
    /// </summary>
    [Theory]
    [Trait("Bug", "82914")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Send_OtherProfileInAgent_CannotOverrideTheFixedModel(bool asMember)
    {
        // Arrange
        var (firstProvider, first) = await NewChatModelAsync();
        var (secondProvider, second) = await NewChatModelAsync();
        var agentId = await CreateAgentOnAsync(first);
        var entityId = agentId.ToString();

        if (asMember)
        {
            var member = await InviteToAgentAsync(agentId, EmployeeType.User);
            await _aiChatClient.Authenticate(member);
        }

        var thread = await CreateAgentThreadAsync(agentId, first.Id);
        var question = NewQuestion();

        // Act
        var round = await SendWithStreamAsync(thread.ThreadId, question, profileId: second.Id, entityId: entityId);

        // Assert
        round.ShouldBeHealthy();
        StreamedRequestsCarrying(firstProvider, question).Should().NotBeEmpty($"the agent's model answered\n{firstProvider.Describe()}");
        StreamedRequestsCarrying(secondProvider, question).Should().BeEmpty($"the model named in the send was not asked\n{secondProvider.Describe()}");
        (await StoredModelOfAsync(thread.ThreadId)).Should().NotBe(second.Id, "the conversation does not move onto a model the agent was not built on");
    }

    /// <summary>
    /// The same hole one step earlier: the override does not need a send, it can be baked in when the conversation is
    /// created. A thread in an agent has no model of its own to choose — the agent's is the model — so the create
    /// either refuses profile B or stores the agent's A.
    /// </summary>
    [Theory]
    [Trait("Bug", "82915")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Create_ThreadInAgentOnAnotherModel_DoesNotStoreIt(bool asMember)
    {
        // Arrange
        var (_, first) = await NewChatModelAsync();
        var (_, second) = await NewChatModelAsync();
        var agentId = await CreateAgentOnAsync(first);

        if (asMember)
        {
            var member = await InviteToAgentAsync(agentId, EmployeeType.User);
            await _aiChatClient.Authenticate(member);
        }

        // Act: a refusal leaves no thread to read, and that is one of the two shapes a fix can take, so the read is
        // conditional rather than asserted.
        string? stored = null;

        try
        {
            var created = await CreateAgentThreadAsync(agentId, second.Id);
            stored = await StoredModelOfAsync(created.ThreadId);
        }
        catch (ApiException exception) when (exception.ErrorCode is >= 400 and < 500)
        {
            // refused: nothing stored
        }

        // Assert
        stored.Should().NotBe(second.Id, "a thread in an agent cannot be created on another model");
    }
}
