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
/// The queue fields of the routes that run a reply: a malformed <c>queueId</c> or <c>queuedMessages</c> is refused with
/// 400 before anything is stored or reaches the model, and on approve and deny before the check of the tool call
/// (which answers 409 for a message that holds none). The OpenAI-shaped route checks a <c>queueId</c> as well, but opens
/// no queue with it.
/// </summary>
[Trait("Category", "Chat")]
[Trait("Feature", "AI/QueuedMessages")]
[SlowClass]
public class QueueFieldsOfAReplyTests(AspireAppFixture fixture) : QueuedMessageTestBase(fixture)
{
    private const string QueueIdRefused = "queueId must be a string of 1 to 64 letters, digits, \"-\" or \"_\"";
    private const string IdRefused = "queuedMessages[0].id must be a string of 1 to 64 letters, digits, \"-\" or \"_\"";

    private static System.Text.Json.Nodes.JsonArray TwentyOneMessages() =>
        new([.. Enumerable.Range(0, 21).Select(i => (System.Text.Json.Nodes.JsonNode)Queued($"m{i}", $"message {i}"))]);

    public static TheoryData<string, string, string> MalformedFields => new()
    {
        { SendWithStreamPath, "queueId", QueueIdRefused },
        { SendWithStreamPath, "message without id", IdRefused },
        { SendWithStreamPath, "twenty-one messages", "queuedMessages may carry at most 20 messages" },
        { SendWithStreamOpenAiPath, "queueId", QueueIdRefused },
        { SendWithStreamOpenAiPath, "message without id", IdRefused },
        { ApproveToolCallPath, "queueId", QueueIdRefused },
        { ApproveToolCallPath, "message without id", IdRefused },
        { DenyToolCallPath, "queueId", QueueIdRefused },
        { DenyToolCallPath, "message without id", IdRefused }
    };

    private const string SendWithStreamOpenAiPath = "/api/2.0/ai/ai/send-with-stream-openai";

    [Theory]
    [MemberData(nameof(MalformedFields))]
    public async Task Route_MalformedQueueField_Returns400AndStoresNothing(string path, string field, string expected)
    {
        var (profile, threadId) = await CreateScriptedThreadAsync();
        var question = $"Queued question {Guid.NewGuid():N}";
        var stored = await SendAnsweredAsync(threadId, "Reply with OK.", "OK", profile.Id);
        var replyId = Replies(stored)[^1].Id;

        var bad = field switch
        {
            "queueId" => ("queueId", (System.Text.Json.Nodes.JsonNode?)"a/b"),
            "message without id" => ("queuedMessages", new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject { ["role"] = "user", ["content"] = "hi" })),
            _ => ("queuedMessages", (System.Text.Json.Nodes.JsonNode?)TwentyOneMessages())
        };
        var body = path == SendWithStreamPath || path == SendWithStreamOpenAiPath
            ? new AiSendStreamBody(threadId: threadId, userMessage: BuildUserMessage(question), profileId: profile.Id).ToJson()
            // The reply holds no tool call: without the refusal of the queue field, the answer would be 409.
            : new AiApproveToolCallRequest(result: "done", threadId: threadId, messageId: replyId, idx: 0, profileId: profile.Id).ToJson();
        var requestsBefore = StreamedRequests(Provider);

        using var response = await new RawApiClient(_aiChatClient).PostRawAsync(path, With(body, bad), TestContext.Current.CancellationToken);
        var answer = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Watched for a while: a round that had started would land its question and reply within it.
        await Task.Delay(SettleTime, TestContext.Current.CancellationToken);
        var after = await ReadMessagesAsync(threadId);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, answer);
        ErrorOf(answer).Should().Be(expected);
        after.Select(m => m.Id).Should().Equal(stored.Select(m => m.Id), "the refused request stored nothing");
        StreamedRequests(Provider).Should().Be(requestsBefore, "the refused request reached no model");
    }

    [Fact]
    public async Task SendWithStreamOpenAi_QueueId_OpensNoQueue()
    {
        var (profile, threadId) = await CreateScriptedThreadAsync();
        var queueId = Guid.NewGuid().ToString("N");
        StallStreams(Provider);
        var body = new AiSendStreamBody(threadId: threadId, userMessage: BuildUserMessage("Write a long essay."), profileId: profile.Id);
        using var hangUp = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var request = new HttpRequestMessage(HttpMethod.Post, SendWithStreamOpenAiPath)
        {
            Content = new StringContent(With(body.ToJson(), ("queueId", queueId)), System.Text.Encoding.UTF8, "application/json")
        };
        using var response = await _aiChatClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, hangUp.Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var (status, error) = await QueueAsync(queueId, "Not for an OpenAI-shaped stream.");
        await hangUp.CancelAsync();

        // Its stream reports no stored user message, so the caller could not tell which queued message the round took.
        status.Should().Be(HttpStatusCode.Conflict, error);
        ErrorOf(error).Should().Be(NoRound);
    }

    [Fact]
    public async Task SendWithStream_BareRound_OpensNoQueue()
    {
        var (profile, threadId) = await CreateScriptedThreadAsync();
        var queueId = Guid.NewGuid().ToString("N");
        await using var round = await OpenHeldRoundAsync(threadId, profile.Id, queueId, fields: ("bare", true));

        var (status, error) = await QueueAsync(queueId, "Not for a bare round.");

        // A bare round reads no queue, so it opens none: the message stays the caller's.
        status.Should().Be(HttpStatusCode.Conflict, error);
        ErrorOf(error).Should().Be(NoRound);
    }

    [Fact]
    public async Task SendWithStream_QueueIdARunningRoundHolds_Returns409AndStoresNothing()
    {
        var (profile, threadId) = await CreateScriptedThreadAsync();
        var queueId = Guid.NewGuid().ToString("N");
        await using var round = await OpenHeldRoundAsync(threadId, profile.Id, queueId);
        var question = $"Second question {Guid.NewGuid():N}";
        var body = new AiSendStreamBody(threadId: threadId, userMessage: BuildUserMessage(question), profileId: profile.Id);

        using var response = await new RawApiClient(_aiChatClient).PostRawAsync(
            SendWithStreamPath, With(body.ToJson(), ("queueId", queueId)), TestContext.Current.CancellationToken);
        var answer = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var (status, queueBody) = await QueueAsync(queueId, "For the round that runs.");

        // Watched for a while: a round that had started would land its question within it.
        await Task.Delay(SettleTime, TestContext.Current.CancellationToken);
        var after = await ReadMessagesAsync(threadId);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict, answer);
        ErrorOf(answer).Should().Be("a reply of this queueId is already running");
        Questions(after).Select(TextOf).Should().NotContain(question, "the refused round stored nothing");
        status.Should().Be(HttpStatusCode.OK, "the running round keeps its queue: " + queueBody);
    }
}
