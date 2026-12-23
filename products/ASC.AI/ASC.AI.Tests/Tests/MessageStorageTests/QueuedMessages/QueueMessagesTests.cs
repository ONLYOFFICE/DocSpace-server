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
/// <c>POST ai/queue-messages</c>: it hands a running reply the messages its user queued, and only while that reply's
/// response is open, to the caller whose request opened it. Who may call it is checked before the body.
/// </summary>
[Trait("Category", "Chat")]
[Trait("Feature", "AI/QueuedMessages")]
[SlowClass]
public class QueueMessagesTests(AspireAppFixture fixture) : QueuedMessageTestBase(fixture)
{
    private const string QueueIdRefused = "queueId must be a string of 1 to 64 letters, digits, \"-\" or \"_\"";

    [Fact]
    public async Task QueueMessages_WhileTheReplyRuns_Returns200()
    {
        var (profile, threadId) = await CreateScriptedThreadAsync();
        var queueId = Guid.NewGuid().ToString("N");
        await using var round = await OpenHeldRoundAsync(threadId, profile.Id, queueId);
        round.StatusCode.Should().Be(HttpStatusCode.OK);

        var (status, body) = await QueueAsync(queueId, "Also list the files changed this week.");

        status.Should().Be(HttpStatusCode.OK, body);
        body.Should().Be(Accepted);
    }

    [Fact]
    public async Task QueueMessages_MemberOnTheirOwnThread_Returns200()
    {
        var profile = await CreateProfileOnAsync(Provider);
        var roomId = await CreateRoomAsync();
        var member = await InviteContact(EmployeeType.User, TestContext.Current.CancellationToken);
        await InviteToRoomAsync(roomId, member);
        await _aiChatClient.Authenticate(member);
        var thread = await CreateThreadAsync(profileId: profile.Id, entityId: roomId.ToString());
        var queueId = Guid.NewGuid().ToString("N");
        await using var round = await OpenHeldRoundAsync(thread.ThreadId, profile.Id, queueId);

        var (status, body) = await QueueAsync(queueId, "Also list the files of this room.");

        // The lowest role that runs a reply: queue-messages asks for no more than the round did.
        status.Should().Be(HttpStatusCode.OK, body);
        body.Should().Be(Accepted);
    }

    [Fact]
    public async Task QueueMessages_NoReplyOfTheQueueId_Returns409()
    {
        var (profile, threadId) = await CreateScriptedThreadAsync();
        await using var round = await OpenHeldRoundAsync(threadId, profile.Id, Guid.NewGuid().ToString("N"));

        var (status, body) = await QueueAsync(Guid.NewGuid().ToString("N"), "Also list the files.");

        status.Should().Be(HttpStatusCode.Conflict, body);
        ErrorOf(body).Should().Be(NoRound);
    }

    [Fact]
    public async Task QueueMessages_AfterTheReplyEnded_Returns409()
    {
        var (profile, threadId) = await CreateScriptedThreadAsync();
        var queueId = Guid.NewGuid().ToString("N");
        Provider.Enqueue(StubModelProvider.Text("OK"));
        var body = new AiSendStreamBody(threadId: threadId, userMessage: BuildUserMessage("Reply with OK."), profileId: profile.Id);

        // The whole stream is read: the reply has ended when the call returns.
        using (var response = await new RawApiClient(_aiChatClient).PostRawAsync(
                   SendWithStreamPath,
                   With(body.ToJson(), ("queueId", queueId)),
                   TestContext.Current.CancellationToken))
        {
            var round = ChatRound.Parse(response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            round.ShouldBeHealthy();
        }

        var before = await ReadMessagesAsync(threadId);

        var (status, error) = await QueueAsync(queueId, "Too late for that reply.");

        // Watched for a while: a message the route had handed on would land within it.
        await Task.Delay(SettleTime, TestContext.Current.CancellationToken);
        var after = await ReadMessagesAsync(threadId);

        status.Should().Be(HttpStatusCode.Conflict, error);
        ErrorOf(error).Should().Be(NoRound);
        after.Select(m => m.Id).Should().Equal(before.Select(m => m.Id), "nothing is stored for a reply that has ended");
    }

    [Fact]
    public async Task QueueMessages_AfterTheClientHungUp_Returns409()
    {
        var (profile, threadId) = await CreateScriptedThreadAsync();
        var queueId = Guid.NewGuid().ToString("N");
        var round = await OpenHeldRoundAsync(threadId, profile.Id, queueId);
        (await QueueAsync(queueId, "Taken while the reply runs.")).Status.Should().Be(HttpStatusCode.OK);

        await round.DisposeAsync();

        // The service learns of the hang-up when the socket closes: polled, the last answer asserted.
        var deadline = DateTime.UtcNow + ReleaseTimeout;
        var (status, body) = await QueueAsync(queueId, "Sent after the hang-up.");

        while (status == HttpStatusCode.OK && DateTime.UtcNow < deadline)
        {
            await Task.Delay(200, TestContext.Current.CancellationToken);
            (status, body) = await QueueAsync(queueId, "Sent after the hang-up.");
        }

        status.Should().Be(HttpStatusCode.Conflict, body);
        ErrorOf(body).Should().Be(NoRound);
    }

    [Fact]
    public async Task QueueMessages_Guest_Returns403()
    {
        var guest = await InviteGuest(TestContext.Current.CancellationToken);
        await _aiChatClient.Authenticate(guest);

        var (status, body) = await QueueAsync(Guid.NewGuid().ToString("N"), "From a guest.");

        status.Should().Be(HttpStatusCode.Forbidden, body);
        ErrorOf(body).Should().Be("Forbidden");
    }

    [Fact]
    public async Task QueueMessages_Anonymous_Returns401()
    {
        await _aiChatClient.Authenticate(null);

        var (status, body) = await QueueAsync(Guid.NewGuid().ToString("N"), "From nobody.");

        status.Should().Be(HttpStatusCode.Unauthorized, body);
        ErrorOf(body).Should().Be("Unauthorized");
    }

    [Fact]
    public async Task QueueMessages_AiDisabled_Returns403BeforeReadingTheBody()
    {
        await SwitchPortalAiOffAsync();

        // A body the route would refuse with 400: the gate answers first.
        var (status, body) = await QueueRawAsync("{}");

        status.Should().Be(HttpStatusCode.Forbidden, body);
        ErrorOf(body).Should().Be("Forbidden");
    }

    public static TheoryData<string, string, string> MalformedBodies => new()
    {
        { "no queueId", """{"messages":[{"id":"a","role":"user","content":"hi"}]}""", "queueId is required" },
        { "a queueId with a slash", """{"queueId":"a/b","messages":[{"id":"a","role":"user","content":"hi"}]}""", QueueIdRefused },
        { "no message", """{"queueId":"q1","messages":[]}""", "messages must be a non-empty array" },
        { "a message without an id", """{"queueId":"q1","messages":[{"role":"user","content":"hi"}]}""", "messages[0].id must be a string of 1 to 64 letters, digits, \"-\" or \"_\"" },
        { "a message without text", """{"queueId":"q1","messages":[{"id":"a","role":"user","content":"  "}]}""", "messages[0] must contain non-empty text content or an attachment" }
    };

    [Theory]
    [MemberData(nameof(MalformedBodies))]
    public async Task QueueMessages_MalformedBody_Returns400(string @case, string rawJson, string expected)
    {
        var (status, body) = await QueueRawAsync(rawJson);

        status.Should().Be(HttpStatusCode.BadRequest, @case + ": " + body);
        ErrorOf(body).Should().Be(expected, @case);
    }

    [Fact]
    public async Task QueueMessages_FiftyFirstMessageOfARound_Returns409AndFiftyAreTaken()
    {
        var (profile, threadId) = await CreateScriptedThreadAsync();
        var queueId = Guid.NewGuid().ToString("N");
        await using var round = await OpenHeldRoundAsync(threadId, profile.Id, queueId);

        var taken = new[] { await QueueRangeAsync(queueId, 0, 20), await QueueRangeAsync(queueId, 20, 20), await QueueRangeAsync(queueId, 40, 10) };
        var over = await QueueRangeAsync(queueId, 50, 1);

        taken.Select(t => t.Status).Should().Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK], string.Join("\n", taken.Select(t => t.Body)));
        over.Status.Should().Be(HttpStatusCode.Conflict, over.Body);
        ErrorOf(over.Body).Should().Be("a reply takes at most 50 queued messages");
    }

    [Fact]
    public async Task QueueMessages_OverHalfAMebibyteForARound_Returns409()
    {
        var (profile, threadId) = await CreateScriptedThreadAsync();
        var queueId = Guid.NewGuid().ToString("N");
        await using var round = await OpenHeldRoundAsync(threadId, profile.Id, queueId);
        // One message of about 99 000 bytes a call: under the 100 kB body limit, so five calls stay under 512 KiB
        // and the sixth goes over it.
        var text = new string('x', 99_000);

        var taken = new List<(HttpStatusCode Status, string Body)>();
        for (var i = 0; i < 5; i++)
        {
            taken.Add(await QueueRangeAsync(queueId, i, 1, text));
        }

        var over = await QueueRangeAsync(queueId, 5, 1, text);

        taken.Select(t => t.Status).Should().AllBeEquivalentTo(HttpStatusCode.OK, string.Join("\n", taken.Select(t => t.Body)));
        over.Status.Should().Be(HttpStatusCode.Conflict, over.Body);
        ErrorOf(over.Body).Should().Be("a reply takes at most 512 KiB of queued messages");
    }

    [Fact]
    public async Task QueueMessages_TwentyOneMessages_Returns400AndTwentyAreTaken()
    {
        var (profile, threadId) = await CreateScriptedThreadAsync();
        var queueId = Guid.NewGuid().ToString("N");
        await using var round = await OpenHeldRoundAsync(threadId, profile.Id, queueId);

        var over = await QueueAsync(queueId, [.. Enumerable.Range(0, 21).Select(i => $"message {i}")]);
        var atLimit = await QueueAsync(queueId, [.. Enumerable.Range(0, 20).Select(i => $"message {i}")]);

        over.Status.Should().Be(HttpStatusCode.BadRequest, over.Body);
        ErrorOf(over.Body).Should().Be("messages may carry at most 20 messages");
        atLimit.Status.Should().Be(HttpStatusCode.OK, atLimit.Body);
        atLimit.Body.Should().Be(Accepted);
    }
}
