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

using System.Text.Json.Nodes;

using ASC.AI.Tests.Tests.MessageStorageTests;

namespace ASC.AI.Tests.Tests.QueuedMessageTests;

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

    /// <summary>How long a round the client left is polled for until the service lets its queue go.</summary>
    protected static TimeSpan ReleaseTimeout { get; } = TimeSpan.FromSeconds(10);

    /// <summary>A reply the provider holds (<see cref="MessagePart1TestBase.StallStreams"/>); hanging up ends it.</summary>
    protected sealed class HeldRound(HttpRequestMessage request, HttpResponseMessage response, CancellationTokenSource hangUp) : IAsyncDisposable
    {
        public HttpStatusCode StatusCode => response.StatusCode;

        /// <summary>The client goes away: the unread response is dropped with its connection.</summary>
        public async ValueTask DisposeAsync()
        {
            await hangUp.CancelAsync();
            response.Dispose();
            request.Dispose();
            hangUp.Dispose();
        }
    }

    /// <summary>
    /// Sends a question through <c>send-with-stream</c> with <paramref name="queueId"/> and returns once the stream has
    /// opened, the reply held by the provider. The service opens the round's queue before it answers.
    /// </summary>
    /// <remarks>Call it after the profile is created: the stall answers the profile's tool probe as well.</remarks>
    protected async Task<HeldRound> OpenHeldRoundAsync(string threadId, string profileId, string queueId)
    {
        StallStreams(Provider);
        var body = new AiSendStreamBody(threadId: threadId, userMessage: BuildUserMessage("Write a long essay."), profileId: profileId);
        var hangUp = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var request = new HttpRequestMessage(HttpMethod.Post, SendWithStreamPath)
        {
            Content = new StringContent(With(body.ToJson(), ("queueId", queueId)), System.Text.Encoding.UTF8, "application/json")
        };
        var response = await _aiChatClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, hangUp.Token);

        return new HeldRound(request, response, hangUp);
    }

    /// <summary>Hands the round of <paramref name="queueId"/> one message per text, as whoever the chat client is signed in as.</summary>
    protected Task<(HttpStatusCode Status, string Body)> QueueAsync(string queueId, params string[] texts) =>
        QueueRawAsync(new JsonObject
        {
            ["queueId"] = queueId,
            ["messages"] = new JsonArray([.. texts.Select((text, i) => (JsonNode)Queued($"m{i}", text))])
        }.ToJsonString());

    /// <summary>Posts <paramref name="rawJson"/> to <c>ai/queue-messages</c> as it is.</summary>
    protected async Task<(HttpStatusCode Status, string Body)> QueueRawAsync(string rawJson)
    {
        using var response = await new RawApiClient(_aiChatClient).PostRawAsync(QueueMessagesPath, rawJson, TestContext.Current.CancellationToken);

        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>A queued user message: its client <paramref name="id"/> and one text block.</summary>
    protected static JsonObject Queued(string id, string text) => new()
    {
        ["id"] = id,
        ["role"] = "user",
        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text })
    };

    /// <summary><paramref name="json"/> with <paramref name="fields"/> set on its root object.</summary>
    protected static string With(string json, params (string Name, JsonNode? Value)[] fields)
    {
        var root = JsonNode.Parse(json)!.AsObject();

        foreach (var (name, value) in fields)
        {
            root[name] = value;
        }

        return root.ToJsonString();
    }
}
