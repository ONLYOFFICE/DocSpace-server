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
/// Helpers for the messages a user queues while a reply runs: a round the provider holds open, its request carrying a
/// <c>queueId</c>, and the call of <c>ai/queue-messages</c> that hands it messages.
/// </summary>
/// <remarks>
/// Raw on purpose: <c>ai/queue-messages</c> is newer than the pinned SDK, whose models of the stream routes carry
/// neither <c>queueId</c> nor <c>queuedMessages</c> either. The bodies start from the SDK models where there is one.
/// </remarks>
public abstract class QueuedMessageTestBase(AspireAppFixture fixture) : MessagePart1TestBase(fixture)
{
    protected const string QueueMessagesPath = "/api/2.0/ai/ai/queue-messages";
    protected const string ApproveToolCallPath = "/api/2.0/ai/ai/approve-tool-call";
    protected const string DenyToolCallPath = "/api/2.0/ai/ai/deny-tool-call";

    /// <summary>What <c>ai/queue-messages</c> answers when the round took the messages.</summary>
    protected const string Accepted = """{"accepted":true}""";

    /// <summary>The <c>error</c> of the 409 <c>ai/queue-messages</c> answers when it finds no round of the caller and queue.</summary>
    protected const string NoRound = "no reply of this queue is running in this process";

    /// <summary>How long a round the client left is polled for until the service lets its queue go.</summary>
    protected static TimeSpan ReleaseTimeout { get; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// A reply whose stream is open, its model answer held by the provider: by <see cref="MessagePart1TestBase.StallStreams"/>
    /// for <see cref="MessagePart1TestBase.StallTime"/>, after which the reply ends on its own, or by
    /// <see cref="HoldNextStream"/> until the test opens its gate. A call of <c>ai/queue-messages</c> that has to find
    /// the round open is made within that window. Hanging up ends the round.
    /// </summary>
    protected sealed class HeldRound(HttpRequestMessage request, HttpResponseMessage response, CancellationTokenSource hangUp) : IAsyncDisposable
    {
        private readonly System.Text.StringBuilder _read = new();
        private StreamReader? _reader;

        public HttpStatusCode StatusCode => response.StatusCode;

        /// <summary>
        /// Reads the stream up to the first frame of <paramref name="type"/>, within
        /// <see cref="MessagePart1TestBase.ReplyTimeout"/>; false when it ended, or the time ran out, without one.
        /// </summary>
        public async Task<bool> ReadUntilAsync(string type)
        {
            var found = false;
            await ReadLinesAsync(line => found = ChatRound.Parse(response.StatusCode, line).OfType(type).Any());

            return found;
        }

        /// <summary>
        /// The whole stream, what <see cref="ReadUntilAsync"/> read included, within
        /// <see cref="MessagePart1TestBase.ReplyTimeout"/>; what had come when the time ran out, if it did.
        /// </summary>
        public async Task<ChatRound> ReadToEndAsync()
        {
            await ReadLinesAsync(_ => false);

            return ChatRound.Parse(response.StatusCode, _read.ToString());
        }

        /// <summary>
        /// Reads lines until <paramref name="stop"/> answers true, the stream ends or <see cref="MessagePart1TestBase.ReplyTimeout"/>
        /// runs out. Running out ends the read like the end of the stream, so the test fails on an assertion that shows what
        /// had come, not on the cancellation; the test's own cancellation is passed on.
        /// </summary>
        private async Task ReadLinesAsync(Func<string, bool> stop)
        {
            hangUp.CancelAfter(ReplyTimeout);

            try
            {
                _reader ??= new StreamReader(await response.Content.ReadAsStreamAsync(hangUp.Token));

                while (await _reader.ReadLineAsync(hangUp.Token) is { } line)
                {
                    _read.Append(line).Append('\n');

                    if (stop(line))
                    {
                        return;
                    }
                }
            }
            catch (OperationCanceledException) when (!TestContext.Current.CancellationToken.IsCancellationRequested)
            {
                _read.Append("(no further frame within ").Append(ReplyTimeout).Append(")\n");
            }
        }

        /// <summary>The client goes away: the unread response is dropped with its connection.</summary>
        public async ValueTask DisposeAsync()
        {
            await hangUp.CancelAsync();
            _reader?.Dispose();
            response.Dispose();
            request.Dispose();
            hangUp.Dispose();
        }
    }

    /// <summary>
    /// Sends a question through <c>send-with-stream</c> with <paramref name="queueId"/> and returns once the stream has
    /// opened with 200. The service opens the round's queue before it answers. Unless <paramref name="held"/> is
    /// false, the reply is held by <see cref="MessagePart1TestBase.StallStreams"/>; pass false
    /// after <see cref="HoldNextStream"/>.
    /// </summary>
    /// <remarks>
    /// Call it after the profile is created: the stall answers the profile's tool probe as well. <paramref name="fields"/>
    /// are set on the body besides <c>queueId</c>.
    /// </remarks>
    protected async Task<HeldRound> OpenHeldRoundAsync(
        string threadId,
        string profileId,
        string queueId,
        string question = "Write a long essay.",
        bool held = true,
        params (string Name, System.Text.Json.Nodes.JsonNode? Value)[] fields)
    {
        if (held)
        {
            StallStreams(Provider);
        }

        var body = new AiSendStreamBody(threadId: threadId, userMessage: BuildUserMessage(question), profileId: profileId);
        var hangUp = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var request = new HttpRequestMessage(HttpMethod.Post, SendWithStreamPath)
        {
            Content = new StringContent(With(body.ToJson(), [("queueId", queueId), .. fields]), System.Text.Encoding.UTF8, "application/json")
        };
        var response = await _aiChatClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, hangUp.Token);
        var round = new HeldRound(request, response, hangUp);

        if (response.StatusCode != HttpStatusCode.OK)
        {
            var refusal = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            await round.DisposeAsync();
            response.StatusCode.Should().Be(HttpStatusCode.OK, "the round has to run for its queue to open: " + refusal);
        }

        return round;
    }

    /// <summary>
    /// Holds the next streamed chat request of <see cref="MessagePart1TestBase.Provider"/> until
    /// the returned gate is opened (at most <see cref="MessagePart1TestBase.StallTime"/>), then
    /// answers it with <paramref name="first"/>; every later streamed request gets <paramref name="then"/>.
    /// </summary>
    /// <remarks>Add it after the profile is created: the profile's tool probe is a streamed request as well.</remarks>
    protected TaskCompletionSource HoldNextStream(ScriptedAnswer first, ScriptedAnswer then)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var requests = 0;

        Provider.Server
            .Given(Request.Create().WithPath("/v1/chat/completions").UsingPost()
                .WithBody((string? body) => StubModelProvider.IsStreamed(body)))
            .AtPriority(0)
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "text/event-stream")
                .WithSseBody(async (_, queue) =>
                {
                    if (Interlocked.Increment(ref requests) == 1)
                    {
                        await Task.WhenAny(gate.Task, Task.Delay(StallTime));
                        queue.Write(first.Body);
                    }
                    else
                    {
                        queue.Write(then.Body);
                    }

                    queue.Close();
                }));

        return gate;
    }

    /// <summary>Hands the round of <paramref name="queueId"/> one message per text, as whoever the chat client is signed in as.</summary>
    /// <remarks>The message ids are <c>m0</c>, <c>m1</c>, ... in the order of <paramref name="texts"/>.</remarks>
    protected Task<(HttpStatusCode Status, string Body)> QueueAsync(string queueId, params string[] texts) =>
        QueueRawAsync(new System.Text.Json.Nodes.JsonObject
        {
            ["queueId"] = queueId,
            ["messages"] = new System.Text.Json.Nodes.JsonArray([.. texts.Select((text, i) => (System.Text.Json.Nodes.JsonNode)Queued($"m{i}", text))])
        }.ToJsonString());

    /// <summary>Hands the round of <paramref name="queueId"/> the messages <c>m{from}</c> to <c>m{from + count - 1}</c>, each <paramref name="text"/>.</summary>
    protected Task<(HttpStatusCode Status, string Body)> QueueRangeAsync(string queueId, int from, int count, string text = "queued") =>
        QueueRawAsync(new System.Text.Json.Nodes.JsonObject
        {
            ["queueId"] = queueId,
            ["messages"] = new System.Text.Json.Nodes.JsonArray([.. Enumerable.Range(from, count).Select(i => (System.Text.Json.Nodes.JsonNode)Queued($"m{i}", text))])
        }.ToJsonString());

    /// <summary>Posts <paramref name="rawJson"/> to <c>ai/queue-messages</c> as it is.</summary>
    protected async Task<(HttpStatusCode Status, string Body)> QueueRawAsync(string rawJson)
    {
        using var response = await new RawApiClient(_aiChatClient).PostRawAsync(QueueMessagesPath, rawJson, TestContext.Current.CancellationToken);

        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>The <c>error</c> of an answer of the chat service, or the whole body when it carries none.</summary>
    protected static string ErrorOf(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);

            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("error", out var error)
                ? error.GetString() ?? body
                : body;
        }
        catch (JsonException)
        {
            return body;
        }
    }

    /// <summary>The client ids the <c>user-message-stored</c> frames of a round reported (the round's own question has none).</summary>
    protected static List<string?> StoredClientIds(ChatRound round) =>
        [.. round.OfType("user-message-stored").Select(f => f.TryGetProperty("clientMessageId", out var id) ? id.GetString() : null)];

    /// <summary>A queued user message: its client <paramref name="id"/> and one text block.</summary>
    protected static System.Text.Json.Nodes.JsonObject Queued(string id, string text) => new()
    {
        ["id"] = id,
        ["role"] = "user",
        ["content"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject { ["type"] = "text", ["text"] = text })
    };

    /// <summary><paramref name="json"/> with <paramref name="fields"/> set on its root object.</summary>
    protected static string With(string json, params (string Name, System.Text.Json.Nodes.JsonNode? Value)[] fields)
    {
        var root = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();

        foreach (var (name, value) in fields)
        {
            root[name] = value;
        }

        return root.ToJsonString();
    }
}
