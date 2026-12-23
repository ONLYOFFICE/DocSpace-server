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

namespace ASC.AI.Tests.Tests.MessageStorageTests.QueuedMessages;

/// <summary>
/// What a round does with a message <c>ai/queue-messages</c> handed it: the engine stores it once every tool call of
/// an answer has its result, reports it with <c>user-message-stored</c> and sends it to the model with the next
/// request; an answer that ends without a tool call stores none of it.
/// </summary>
/// <remarks>
/// The message is queued once the stream has reported the question stored, after the point where the engine reads the
/// messages queued with the request itself, and the model's answer is held by the provider until then
/// (<see cref="QueuedMessageTestBase.HoldNextStream"/>), so the order does not depend on timing. The tool the model calls is one the round does not offer: the engine
/// answers it with an error result itself, with no approval and no tool service.
/// </remarks>
[Trait("Category", "Chat")]
[Trait("Feature", "AI/QueuedMessages")]
[SlowClass]
public class QueuedMessageDeliveryTests(AspireAppFixture fixture) : QueuedMessageTestBase(fixture)
{
    private const string QueuedText = "Also list the files changed this week.";

    [Fact]
    public async Task QueueMessages_DuringAToolCall_TheRoundStoresItAndTheModelReadsIt()
    {
        var (profile, threadId) = await CreateScriptedThreadAsync();
        var queueId = Guid.NewGuid().ToString("N");
        var gate = HoldNextStream(StubModelProvider.ToolCall("lookup_unknown_tool"), StubModelProvider.Text("Here is the list."));
        var requestsBefore = StreamedRequests(Provider);
        await using var round = await OpenHeldRoundAsync(threadId, profile.Id, queueId, "Summarize the room.", held: false);

        (await round.ReadUntilAsync("user-message-stored")).Should().BeTrue("the stream reports the question stored");
        var (status, body) = await QueueAsync(queueId, QueuedText);
        gate.SetResult();
        var stream = await round.ReadToEndAsync();

        status.Should().Be(HttpStatusCode.OK, body);
        stream.StreamError.Should().BeNull(stream.ToString());
        StoredClientIds(stream).Should().Equal([null, "m0"], "the question, then the queued message m0: " + stream);
        StreamedRequests(Provider).Should().Be(requestsBefore + 2, "the answer with the tool call, then the reply after it\n" + Provider.Describe());
        LastStreamedRequest(Provider).Should().Contain(QueuedText, "the model reads the queued message with the tool result");

        var stored = await WaitForMessagesAsync(threadId, m => Replies(m).Any(r => TextOf(r) == "Here is the list."));
        Questions(stored).Select(TextOf).Should().Equal(["Summarize the room.", QueuedText], "the queued message is stored after the question");
        stored.Select(m => m.Role).Should().Equal(
            [AiThreadMessageLike.RoleEnum.User, AiThreadMessageLike.RoleEnum.Assistant, AiThreadMessageLike.RoleEnum.User, AiThreadMessageLike.RoleEnum.Assistant],
            "the answer with the tool call, the queued turn, then the reply goes on in a new assistant message");
    }

    [Fact]
    public async Task SendWithStream_QueuedMessages_AreStoredRightAfterTheQuestionAndTheModelReadsThem()
    {
        var (profile, threadId) = await CreateScriptedThreadAsync();
        Provider.Enqueue(StubModelProvider.Text("Both answered."));
        var requestsBefore = StreamedRequests(Provider);
        var body = new AiSendStreamBody(threadId: threadId, userMessage: BuildUserMessage("Summarize the room."), profileId: profile.Id);
        var snapshot = new System.Text.Json.Nodes.JsonArray(Queued("s0", QueuedText));

        // No queueId: the messages queued before the request left come with it.
        using var response = await new RawApiClient(_aiChatClient).PostRawAsync(
            SendWithStreamPath, With(body.ToJson(), ("queuedMessages", snapshot)), TestContext.Current.CancellationToken);
        var stream = ChatRound.Parse(response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        stream.ShouldBeHealthy();
        StoredClientIds(stream).Should().Equal([null, "s0"], "the question, then the queued message s0: " + stream);
        StreamedRequests(Provider).Should().Be(requestsBefore + 1, "one answer for both\n" + Provider.Describe());
        LastStreamedRequest(Provider).Should().Contain(QueuedText, "the model reads the queued message with the question");

        var stored = await WaitForMessagesAsync(threadId, m => Replies(m).Any(r => TextOf(r) == "Both answered."));
        Questions(stored).Select(TextOf).Should().Equal(["Summarize the room.", QueuedText], "the queued message is stored right after the question");
        stored.Select(m => m.Role).Should().Equal(
            [AiThreadMessageLike.RoleEnum.User, AiThreadMessageLike.RoleEnum.User, AiThreadMessageLike.RoleEnum.Assistant],
            "both user turns come before the one reply");
    }

    [Fact]
    public async Task QueueMessages_AnotherMemberNamesTheOwnersQueueId_Returns409AndTheRoundStoresOnlyTheOwners()
    {
        var (profile, threadId) = await CreateScriptedThreadAsync();
        var queueId = Guid.NewGuid().ToString("N");
        var member = await InviteContact(EmployeeType.User, TestContext.Current.CancellationToken);
        var gate = HoldNextStream(StubModelProvider.ToolCall("lookup_unknown_tool"), StubModelProvider.Text("Here is the list."));
        await using var round = await OpenHeldRoundAsync(threadId, profile.Id, queueId, "Summarize the room.", held: false);

        (await round.ReadUntilAsync("user-message-stored")).Should().BeTrue("the stream reports the question stored");
        await _aiChatClient.Authenticate(member);
        var (memberStatus, memberBody) = await QueueAsync(queueId, "Injected by another member.");
        await _aiChatClient.Authenticate(Owner);
        var (ownerStatus, ownerBody) = await QueueAsync(queueId, QueuedText);
        gate.SetResult();
        var stream = await round.ReadToEndAsync();

        memberStatus.Should().Be(HttpStatusCode.Conflict, memberBody);
        ErrorOf(memberBody).Should().Be(NoRound, "another caller's round is answered as no round at all");
        ownerStatus.Should().Be(HttpStatusCode.OK, "the member's call left the owner's round open: " + ownerBody);
        // Both calls carry the id m0: had the round taken the member's message, the owner's would have been a repeat.
        StoredClientIds(stream).Should().Equal([null, "m0"], "the question, then the owner's message: " + stream);
        LastStreamedRequest(Provider).Should().NotContain("Injected by another member.");

        var stored = await WaitForMessagesAsync(threadId, m => Replies(m).Any(r => TextOf(r) == "Here is the list."));
        Questions(stored).Select(TextOf).Should().Equal(["Summarize the room.", QueuedText], "only the owner's message is stored");
    }

    [Fact]
    public async Task QueueMessages_AnswerWithoutAToolCall_TheMessageIsNotStored()
    {
        var (profile, threadId) = await CreateScriptedThreadAsync();
        var queueId = Guid.NewGuid().ToString("N");
        var gate = HoldNextStream(StubModelProvider.Text("Short answer."), StubModelProvider.Text("Not asked for."));
        var requestsBefore = StreamedRequests(Provider);
        await using var round = await OpenHeldRoundAsync(threadId, profile.Id, queueId, "Summarize the room.", held: false);

        (await round.ReadUntilAsync("user-message-stored")).Should().BeTrue("the stream reports the question stored");
        var (status, body) = await QueueAsync(queueId, QueuedText);
        gate.SetResult();
        var stream = await round.ReadToEndAsync();

        // Taken while the round ran, then left unread: the answer ended before any point where the engine reads it.
        status.Should().Be(HttpStatusCode.OK, body);
        stream.ShouldBeHealthy();
        StoredClientIds(stream).Should().Equal([null], "only the question is reported stored: " + stream);
        StreamedRequests(Provider).Should().Be(requestsBefore + 1, "one answer, no tool call\n" + Provider.Describe());

        var stored = await WaitForMessagesAsync(threadId, m => Replies(m).Any(r => TextOf(r) == "Short answer."));
        Questions(stored).Select(TextOf).Should().Equal(["Summarize the room."], "the queued message is not stored");
    }
}
