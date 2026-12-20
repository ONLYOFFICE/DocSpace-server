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

namespace ASC.Core.Common.Tests;

[Trait("Category", "Socket")]
public class SocketServerTests
{
    private static (SocketIoServer Server, EngineIoConnection Connection) Connect(EngineIoOptions? options = null, Action<SocketIoSocket>? onConnection = null, ILogger? logger = null, object? state = null, bool authorized = true)
    {
        var engine = new EngineIoServer(options ?? new EngineIoOptions(), logger ?? NullLogger.Instance);
        var server = new SocketIoServer(engine) { OnConnection = onConnection };
        var connection = new EngineIoConnection(engine, "sid-1")
        {
            State = authorized ? state ?? new object() : null
        };
        engine.OnConnection!(connection);
        return (server, connection);
    }

    [Fact]
    public async Task Connect_Repeated_KeepsOneSocketAndCloseLeavesNoRoom()
    {
        var (server, connection) = Connect(onConnection: socket => socket.Join("5-change-my-type"));

        await connection.HandlePacketAsync("40");
        await connection.HandlePacketAsync("40");

        server.SocketCount.Should().Be(1);

        // Both CONNECTs are answered, with the one socket the connection has.
        var acks = (await connection.PollAsync(TestContext.Current.CancellationToken) ?? "")
            .Split('\x1e').Where(packet => packet.StartsWith("40{")).ToList();
        acks.Should().HaveCount(2).And.OnlyContain(ack => ack == acks[0]);

        connection.Close("transport close");
        server.SocketCount.Should().Be(0);
        server.RoomCount.Should().Be(0);
    }

    [Fact]
    public async Task Join_ConnectionClosed_JoinsNoRoom()
    {
        SocketIoSocket? connected = null;
        var (server, connection) = Connect(onConnection: socket => connected = socket);
        await connection.HandlePacketAsync("40");

        connection.Close("ping timeout");
        connected!.Join("5-DIR-1");

        server.RoomCount.Should().Be(0);
    }

    [Fact]
    public async Task Connect_ClosedWhileAuthenticating_RegistersNoSocket()
    {
        var (server, connection) = Connect();
        server.Authenticate = (c, _) =>
        {
            c.Close("transport close");
            return ValueTask.FromResult<object?>(new object());
        };

        await connection.HandlePacketAsync("40");

        server.SocketCount.Should().Be(0);
    }

    [Fact]
    public async Task JoinAndLeave_InParallel_KeepEveryMemberReachable()
    {
        var sockets = new List<SocketIoSocket>();
        var engine = new EngineIoServer(new EngineIoOptions(), NullLogger.Instance);
        var server = new SocketIoServer(engine) { OnConnection = s => { lock (sockets) { sockets.Add(s); } } };
        for (var i = 0; i < 8; i++)
        {
            var connection = new EngineIoConnection(engine, $"sid-{i}") { State = new object() };
            engine.OnConnection!(connection);
            await connection.HandlePacketAsync("40");
        }

        await Parallel.ForEachAsync(Enumerable.Range(0, 20_000), (i, _) =>
        {
            var socket = sockets[i % sockets.Count];
            socket.Join("5-DIR-1");
            if (i % 3 != 0)
            {
                socket.Leave("5-DIR-1");
            }
            return ValueTask.CompletedTask;
        });

        var joined = sockets.Count(s => s.JoinedRooms.Contains("5-DIR-1"));
        server.Emit("5-DIR-1", "e").Should().Be(joined);
    }

    [Fact]
    public async Task Receive_PacketThatDoesNotParse_ClosesWithoutThrowing()
    {
        var (_, connection) = Connect();
        await connection.HandlePacketAsync("40");

        await connection.HandlePacketAsync("42[");

        connection.IsClosed.Should().BeTrue();
    }

    [Fact]
    public void Send_PeerDoesNotRead_ClosesAtTheQueueLimit()
    {
        var (_, connection) = Connect(new EngineIoOptions { MaxQueuedPackets = 3 });

        Enumerable.Range(0, 3).Select(_ => connection.Send("4x")).ToList().Should().AllBeEquivalentTo(true);
        connection.Send("4x").Should().BeFalse();
        connection.IsClosed.Should().BeTrue();
    }

    [Fact]
    public void Send_PeerDoesNotRead_ClosesAtTheCharacterLimitAndWarnsOnce()
    {
        var logger = new RecordingLogger<EngineIoServer>();
        var (server, connection) = Connect(new EngineIoOptions { MaxQueuedCharacters = 6 }, logger: logger);
        var another = new EngineIoConnection(server.Engine, "sid-2");

        connection.Send("4xx").Should().BeTrue();
        connection.Send("4xx").Should().BeTrue();
        connection.Send("4").Should().BeFalse();
        connection.IsClosed.Should().BeTrue();

        another.Send("4xxxxxx").Should().BeFalse();
        logger.Warnings.Should().ContainSingle();
    }

    [Fact]
    public void Options_ByDefault_AreThoseOfSocketIo()
    {
        // pingInterval, pingTimeout, upgradeTimeout and maxHttpBufferSize of engine.io 6, connectTimeout of socket.io 4.
        var options = new EngineIoOptions();

        options.PingInterval.Should().Be(TimeSpan.FromSeconds(25));
        options.PingTimeout.Should().Be(TimeSpan.FromSeconds(20));
        options.UpgradeTimeout.Should().Be(TimeSpan.FromSeconds(10));
        options.MaxPayload.Should().Be(1_000_000);
        options.ConnectTimeout.Should().Be(TimeSpan.FromSeconds(45));
        options.MaxQueuedPackets.Should().Be(10_000);
        options.MaxQueuedCharacters.Should().Be(10_000_000);
        options.MaxRoomsPerSocket.Should().Be(10_000);
        options.MaxRoomNameLength.Should().Be(2_048);
    }

    [Fact]
    public async Task Connect_AfterADisconnect_IsRefusedAndTheSessionCloses()
    {
        var connected = 0;
        var (server, connection) = Connect(new EngineIoOptions { CloseGracePeriod = TimeSpan.FromMilliseconds(300) }, socket =>
        {
            connected++;
            socket.Join("1-u1");
        });
        await connection.HandlePacketAsync("40");

        server.DisconnectRoom("1-u1").Should().Be(1);
        await connection.HandlePacketAsync("40");

        var packets = (await connection.PollAsync(TestContext.Current.CancellationToken))!.Split('\x1e');
        packets[^2].Should().Be("41");
        packets[^1].Should().StartWith("44").And.Contain("Authentication error");
        connected.Should().Be(1);
        server.SocketCount.Should().Be(0);
        server.RoomCount.Should().Be(0);
        await connection.Closed.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public async Task Session_WithoutASocket_ClosesAfterTheConnectTimeout(bool connects, bool authorized, bool closes)
    {
        var (_, connection) = Connect(new EngineIoOptions { ConnectTimeout = TimeSpan.FromMilliseconds(300) }, authorized: authorized);
        if (connects)
        {
            await connection.HandlePacketAsync("40");
        }

        var finished = await Task.WhenAny(connection.Closed, Task.Delay(TimeSpan.FromSeconds(closes ? 10 : 1), TestContext.Current.CancellationToken));

        (finished == connection.Closed).Should().Be(closes);
        connection.Close("test end");
    }

    [Fact]
    public async Task Join_OverTheRoomLimitOrWithALongerName_JoinsNoRoom()
    {
        SocketIoSocket? socket = null;
        var logger = new RecordingLogger<EngineIoServer>();
        var (_, connection) = Connect(new EngineIoOptions { MaxRoomsPerSocket = 2, MaxRoomNameLength = 3 }, s => socket = s, logger);
        await connection.HandlePacketAsync("40");

        socket!.Join("long");
        socket.Join("a");
        socket.Join("b");
        socket.Join("c");
        socket.JoinedRooms.Should().BeEquivalentTo(["a", "b"]);

        // A room left makes place for another; one joined twice takes one place.
        socket.Leave("a");
        socket.Join("b");
        socket.Join("abc");
        socket.JoinedRooms.Should().BeEquivalentTo(["b", "abc"]);
        logger.Warnings.Should().ContainSingle();
    }

    [Fact]
    public async Task Receive_HandlerFails_WarnsOncePerMinute()
    {
        var logger = new RecordingLogger<EngineIoServer>();
        var (_, connection) = Connect(onConnection: s => s.Handlers = new Dictionary<string, Action<SocketIoSocket, JsonElement>> { ["bad"] = (_, _) => throw new InvalidOperationException("bad") }.ToFrozenDictionary(), logger: logger);
        await connection.HandlePacketAsync("40");

        await connection.HandlePacketAsync("42[\"bad\"]");
        await connection.HandlePacketAsync("42[\"bad\"]");

        logger.Warnings.Should().ContainSingle();
        connection.IsClosed.Should().BeFalse();
    }

    [Fact]
    public async Task Heartbeat_PongsSentBeforeThePingWasRead_ClosesTheSession()
    {
        var (_, connection) = Connect();
        var heartbeat = connection.HeartbeatAsync(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(500));

        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!connection.IsClosed && DateTime.UtcNow < deadline)
        {
            await connection.HandlePacketAsync("3");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        connection.IsClosed.Should().BeTrue("the client reads nothing: its ping still waits in the queue");
        await heartbeat;
    }

    [Fact]
    public async Task Heartbeat_NoPongAndTimeoutLongerThanTheInterval_ClosesTheSession()
    {
        var (_, connection) = Connect();

        var heartbeat = connection.HeartbeatAsync(TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(100));

        (await Task.WhenAny(heartbeat, Task.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken))).Should().Be(heartbeat);
        connection.IsClosed.Should().BeTrue();
    }

    [Fact]
    public async Task Heartbeat_EveryPingAnswered_KeepsTheSessionOpen()
    {
        var (_, connection) = Connect();

        // A session that closes stops answering polls: the deadline turns that into a failure, not a hang.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        var ct = deadline.Token;
        _ = connection.HeartbeatAsync(TimeSpan.FromMilliseconds(50), TimeSpan.FromSeconds(5));

        var answered = 0;
        while (answered < 5 && !connection.IsClosed)
        {
            var packets = await connection.PollAsync(ct);
            if (packets == "2")
            {
                await connection.HandlePacketAsync("3");
                answered++;
            }
        }

        connection.IsClosed.Should().BeFalse();
        connection.Close("test end");
    }

    [Fact]
    public async Task Upgrade_ProbeFails_LeavesTheSessionOnPolling()
    {
        var (_, connection) = Connect();
        using var probe = new ScriptedWebSocket(["2probe"]);

        await connection.RunWebSocketAsync(probe, isUpgrade: true, openPacket: null, TestContext.Current.CancellationToken);

        connection.IsClosed.Should().BeFalse();
        connection.IsUpgraded.Should().BeFalse();
    }

    [Fact]
    public async Task Upgrade_ProbeNotCompletedInTime_IsDroppedAndTheSessionStays()
    {
        var (_, connection) = Connect(new EngineIoOptions { UpgradeTimeout = TimeSpan.FromMilliseconds(200) });
        using var probe = new ScriptedWebSocket(["2probe"], hangAtEnd: true);

        // No request token on purpose, as below: only the timeout of the upgrade can end the probe.
        var run = connection.RunWebSocketAsync(probe, isUpgrade: true, openPacket: null, CancellationToken.None);
        await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        connection.IsClosed.Should().BeFalse();
        connection.IsUpgraded.Should().BeFalse();
    }

    [Fact]
    public async Task Upgrade_Completed_OutlivesTheTimeoutOfTheProbe()
    {
        var (_, connection) = Connect(new EngineIoOptions { UpgradeTimeout = TimeSpan.FromMilliseconds(200), CloseGracePeriod = TimeSpan.FromMilliseconds(100) });
        using var socket = new ScriptedWebSocket(["2probe", "5"], hangAtEnd: true);

        var run = connection.RunWebSocketAsync(socket, isUpgrade: true, openPacket: null, CancellationToken.None);
        (await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken))).Should().NotBe(run);

        connection.IsUpgraded.Should().BeTrue();
        connection.Close("test end");
        await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Upgrade_ProbeOpen_ReleasesEveryWaitingPoll()
    {
        var (_, connection) = Connect();
        using var probe = new ScriptedWebSocket(["2probe"], hangAtEnd: true);
        using var request = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        var run = connection.RunWebSocketAsync(probe, isUpgrade: true, openPacket: null, request.Token);
        for (var i = 0; i < 2; i++)
        {
            var poll = connection.PollAsync(TestContext.Current.CancellationToken);
            (await poll.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).Should().Be("6");
        }

        await request.CancelAsync();
        await run;
    }

    [Fact]
    public void TryBeginUpgrade_WhileAnotherIsOpen_ReturnsFalse()
    {
        var (_, connection) = Connect();

        connection.TryBeginUpgrade().Should().BeTrue();
        connection.TryBeginUpgrade().Should().BeFalse();
        connection.EndUpgrade();
        connection.TryBeginUpgrade().Should().BeTrue();
    }

    [Fact]
    public async Task Close_PeerNeverAnswers_StopsWaiting()
    {
        var (_, connection) = Connect(new EngineIoOptions { CloseGracePeriod = TimeSpan.FromMilliseconds(100) });
        using var silent = new ScriptedWebSocket([], hangAtEnd: true);

        // No request token on purpose: the request never ends here, so only the close of the session can end the reader.
        var run = connection.RunWebSocketAsync(silent, isUpgrade: false, openPacket: null, CancellationToken.None);
        await silent.Receiving.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        connection.Close("ping timeout");

        (await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken))).Should().Be(run);
    }

    [Fact]
    public async Task Post_BodyOverTheLimit_IsRefusedAlsoWithoutAContentLength()
    {
        var context = new DefaultHttpContext();
        context.Request.Body = new MemoryStream(new byte[101]);
        context.Request.ContentLength = null;

        (await EngineIoServer.ReadBodyAsync(context.Request, 100, TestContext.Current.CancellationToken)).Should().BeNull();

        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(new string('a', 100)));
        (await EngineIoServer.ReadBodyAsync(context.Request, 100, TestContext.Current.CancellationToken)).Should().HaveLength(100);
    }

    [Theory]
    [InlineData("undefined", "{\"fileId\":1}")]
    [InlineData("null", "{\"fileId\":1,\"room\":null}")]
    public async Task Emit_WithoutARoom_ReachesNoSocket(string name, string json)
    {
        var (server, connection) = Connect(onConnection: socket => socket.Join(name));
        await connection.HandlePacketAsync("40");
        var events = new DocSpaceEvents(new SocketRouter(server, null));

        using var body = JsonDocument.Parse(json);
        events.Handle("start-edit", body.RootElement).Should().BeTrue();

        var packets = await connection.PollAsync(TestContext.Current.CancellationToken);
        packets.Should().NotContain("s:start-edit-file");
    }

    /// <summary>A WebSocket that delivers the given text messages, then fails (or waits until cancelled).</summary>
    private sealed class ScriptedWebSocket(string[] messages, bool hangAtEnd = false, bool closeThrows = false, Exception? receiveFailure = null, Exception? sendFailure = null) : WebSocket
    {
        private int _next;

        /// <summary>Completes when the server waits for a message that does not come.</summary>
        public TaskCompletionSource Receiving { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private WebSocketState _state = WebSocketState.Open;

        public override WebSocketCloseStatus? CloseStatus => null;
        public override string? CloseStatusDescription => null;
        public override WebSocketState State => _state;
        public override string? SubProtocol => null;

        public override void Abort() => _state = WebSocketState.Aborted;

        public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
        {
            _state = WebSocketState.Closed;
            return Task.CompletedTask;
        }

        public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
        {
            if (closeThrows)
            {
                throw new InvalidOperationException("close");
            }
            _state = WebSocketState.CloseSent;
            return Task.CompletedTask;
        }

        public override void Dispose() => _state = WebSocketState.Closed;

        public override async Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken)
        {
            if (_next < messages.Length)
            {
                var bytes = Encoding.UTF8.GetBytes(messages[_next++]);
                bytes.CopyTo(buffer.Array!, buffer.Offset);
                return new WebSocketReceiveResult(bytes.Length, WebSocketMessageType.Text, true);
            }

            if (hangAtEnd)
            {
                Receiving.TrySetResult();
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            throw receiveFailure ?? new WebSocketException(WebSocketError.ConnectionClosedPrematurely);
        }

        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken) =>
            sendFailure is null ? Task.CompletedTask : Task.FromException(sendFailure);
    }

    [Fact]
    public async Task Connect_CallerNotAuthenticated_AnswersConnectError()
    {
        var (server, connection) = Connect(authorized: false);

        await connection.HandlePacketAsync("40");

        (await connection.PollAsync(TestContext.Current.CancellationToken)).Should().Be("44{\"message\":\"Authentication error\"}");
        server.SocketCount.Should().Be(0);
    }

    [Fact]
    public async Task Connect_Accepted_RunsOnConnectingBeforeTheAnswer()
    {
        var (server, connection) = Connect();
        var told = new List<bool>();
        server.OnConnecting = socket =>
        {
            connection.SendMessage("2[\"before\"]");
            socket.Join("r");
        };
        server.OnConnection = socket => told.Add(socket.JoinedRooms.Contains("r"));

        await connection.HandlePacketAsync("40");

        var packets = (await connection.PollAsync(TestContext.Current.CancellationToken))!.Split('\x1e');
        packets[0].Should().Be("42[\"before\"]");
        packets[1].Should().StartWith("40{");
        told.Should().Equal(true);
    }

    [Fact]
    public async Task Connect_SetUpFails_RefusesAndLeavesNothingBehind()
    {
        var logger = new RecordingLogger<EngineIoServer>();
        var (server, connection) = Connect(new EngineIoOptions { CloseGracePeriod = TimeSpan.FromMilliseconds(100) }, logger: logger);
        server.OnConnecting = socket =>
        {
            socket.Join("r");
            throw new InvalidOperationException("set up");
        };

        await connection.HandlePacketAsync("40");

        var packets = await connection.PollAsync(TestContext.Current.CancellationToken);
        packets.Should().StartWith("44{").And.NotContain("40{");
        server.SocketCount.Should().Be(0);
        server.RoomCount.Should().Be(0);
        logger.Warnings.Should().ContainSingle();
        await connection.Closed.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Close_CloseFrameFails_KeepsNoSocketRegistered()
    {
        var (server, connection) = Connect(onConnection: socket => socket.Join("r"));
        using var socket = new ScriptedWebSocket(["40"], hangAtEnd: true, closeThrows: true);
        var run = connection.RunWebSocketAsync(socket, isUpgrade: false, openPacket: null, TestContext.Current.CancellationToken);
        await socket.Receiving.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        server.SocketCount.Should().Be(1);

        connection.Close("ping timeout");

        server.SocketCount.Should().Be(0);
        server.RoomCount.Should().Be(0);
        connection.Closed.IsCompleted.Should().BeTrue();
        _ = run;
    }

    [Fact]
    public void Close_HandlerFails_WarnsOncePerMinute()
    {
        var logger = new RecordingLogger<EngineIoServer>();
        var engine = new EngineIoServer(new EngineIoOptions(), logger);
        for (var i = 0; i < 2; i++)
        {
            var connection = new EngineIoConnection(engine, $"sid-{i}") { OnClose = (_, _) => throw new InvalidOperationException("close") };
            connection.Close("test end");
        }

        logger.Warnings.Should().ContainSingle();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WebSocketSession_SocketFailsUnexpectedly_EndsAndWarnsOncePerMinute(bool onSend)
    {
        var logger = new RecordingLogger<EngineIoServer>();
        var server = new SocketIoServer(new EngineIoServer(new EngineIoOptions { CloseGracePeriod = TimeSpan.FromMilliseconds(100) }, logger));
        var failure = new InvalidOperationException("the transport is broken");
        for (var i = 0; i < 2; i++)
        {
            var connection = new EngineIoConnection(server.Engine, $"sid-{i}") { State = new object() };
            server.Engine.OnConnection!(connection);
            // The answer to the connect is what the writer fails to send.
            using var socket = onSend
                ? new ScriptedWebSocket(["40"], hangAtEnd: true, sendFailure: failure)
                : new ScriptedWebSocket(["40"], receiveFailure: failure);
            var run = connection.RunWebSocketAsync(socket, isUpgrade: false, openPacket: null, TestContext.Current.CancellationToken);

            await connection.Closed.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            await run.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        }

        server.SocketCount.Should().Be(0);
        logger.Warnings.Should().ContainSingle();
    }

    [Fact]
    public async Task Handshake_AuthenticationFails_WarnsOncePerMinute()
    {
        var logger = new RecordingLogger<EngineIoServer>();
        var (server, first) = Connect(logger: logger);
        server.Authenticate = (_, _) => throw new InvalidOperationException("authenticate");
        var second = new EngineIoConnection(server.Engine, "sid-2") { State = new object() };
        server.Engine.OnConnection!(second);

        await first.HandlePacketAsync("40");
        await second.HandlePacketAsync("40");

        logger.Warnings.Should().ContainSingle();
    }

    [Theory]
    [InlineData(-86_400_000, true)]
    [InlineData(0, true)]
    [InlineData(300, true)]
    [InlineData(3_600_000, false)]
    public async Task CloseAtAsync_RightOfTheCallerEnds_ClosesTheSession(int millisecondsLeft, bool closes)
    {
        var (_, connection) = Connect();
        var end = DateTime.UtcNow.AddMilliseconds(millisecondsLeft);

        _ = connection.CloseAtAsync(end);

        var finished = await Task.WhenAny(connection.Closed, Task.Delay(TimeSpan.FromSeconds(closes ? 10 : 1), TestContext.Current.CancellationToken));
        (finished == connection.Closed).Should().Be(closes);
        if (closes)
        {
            DateTime.UtcNow.Should().BeOnOrAfter(end);
        }
        connection.Close("test end");
    }

    /// <summary>An OAuth token may live longer than one wait can.</summary>
    [Fact]
    public async Task CloseAtAsync_EndInSixtyDays_WaitsUntilTheSessionCloses()
    {
        var (_, connection) = Connect();

        var wait = connection.CloseAtAsync(DateTime.UtcNow.AddDays(60));

        wait.IsCompleted.Should().BeFalse();
        connection.IsClosed.Should().BeFalse();
        connection.Close("test end");
        await wait.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    /// <summary>The longest wait <see cref="Task.WaitAsync(TimeSpan)"/> takes, 49.7 days: why the end of a session is waited for in steps.</summary>
    [Fact]
    public async Task WaitAsync_TimeoutOverUintMaxValueMinusOneMilliseconds_Throws()
    {
        var signal = new TaskCompletionSource();

        var accepted = signal.Task.WaitAsync(TimeSpan.FromMilliseconds(uint.MaxValue - 1), TestContext.Current.CancellationToken);
        var refused = () => signal.Task.WaitAsync(TimeSpan.FromMilliseconds(uint.MaxValue), TestContext.Current.CancellationToken);

        await refused.Should().ThrowAsync<ArgumentOutOfRangeException>();
        accepted.IsCompleted.Should().BeFalse();
        signal.SetResult();
        await accepted;
    }

    [Fact]
    public async Task Handshake_EndOfTheCallerOrUnchecked_PassesTheEndOrAnswers503()
    {
        var server = new EngineIoServer(new EngineIoOptions(), NullLogger.Instance);
        EngineIoConnection? opened = null;
        server.OnConnection = connection => opened = connection;

        server.AuthorizeHandshake = _ => ValueTask.FromResult(new HandshakeDecision(true, new object(), DateTime.UtcNow.AddMilliseconds(300)));
        await server.HandleAsync(PollingRequest(null));
        await opened!.Closed.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        server.AuthorizeHandshake = _ => ValueTask.FromResult(new HandshakeDecision(false, null, Unavailable: true));
        var unavailable = PollingRequest(null);
        await server.HandleAsync(unavailable);
        server.AuthorizeHandshake = _ => ValueTask.FromResult(new HandshakeDecision(false, null));
        var refused = PollingRequest(null);
        await server.HandleAsync(refused);

        unavailable.Response.StatusCode.Should().Be(StatusCodes.Status503ServiceUnavailable);
        refused.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
    }

    [Fact]
    public async Task Post_WhileAnotherIsHandled_IsRefusedAndEndsTheSession()
    {
        var engine = new EngineIoServer(new EngineIoOptions(), NullLogger.Instance);
        var authenticated = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = new SocketIoServer(engine) { Authenticate = (_, _) => new ValueTask<object?>(authenticated.Task) };
        await engine.HandleAsync(PollingRequest(null));
        var connection = engine.Connections.Single();

        var first = PollingRequest(connection.Sid, "40");
        var handled = engine.HandleAsync(first);
        var second = PollingRequest(connection.Sid, "40");
        await engine.HandleAsync(second);

        second.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
        connection.IsClosed.Should().BeTrue();
        authenticated.SetResult(null);
        await handled.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Post_OneAfterAnother_AreHandledAndTheWebSocketWaits()
    {
        var (_, connection) = Connect();

        connection.TryBeginPost(out _).Should().BeTrue();
        using var early = new ScriptedWebSocket(["2probe", "5"]);
        await connection.RunWebSocketAsync(early, isUpgrade: true, openPacket: null, TestContext.Current.CancellationToken);
        connection.IsUpgraded.Should().BeFalse("a post is still handled");
        connection.IsClosed.Should().BeFalse();
        connection.EndPost();

        connection.TryBeginPost(out _).Should().BeTrue();
        connection.EndPost();

        using var later = new ScriptedWebSocket(["2probe", "5"], hangAtEnd: true);
        _ = connection.RunWebSocketAsync(later, isUpgrade: true, openPacket: null, TestContext.Current.CancellationToken);
        await later.Receiving.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        connection.IsUpgraded.Should().BeTrue();
        connection.TryBeginPost(out var overlap).Should().BeFalse();
        overlap.Should().BeFalse("the session goes on over the WebSocket");
        connection.Close("test end");
    }

    [Theory]
    [InlineData("10.244.1.126", "d457819a")]
    [InlineData(" 10.244.1.126 ", "d457819a")]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("  ", "")]
    [InlineData("not-an-address", "")]
    public void NodeMarkFor_Address_IsTheStartOfItsMd5(string? address, string expected)
    {
        EngineIoOptions.NodeMarkFor(address).Should().Be(expected);
    }

    [Theory]
    [InlineData("fd00:10:244::1a")]
    [InlineData("fd00:10:244:0:0:0:0:1a")]
    [InlineData("[FD00:10:244::1A]")]
    public void NodeMarkFor_Ipv6_IsTheMarkOfTheCompressedForm(string address)
    {
        var compressed = Convert.ToHexStringLower(MD5.HashData("fd00:10:244::1a"u8))[..8];

        EngineIoOptions.NodeMarkFor(address).Should().Be(compressed);
    }

    [Theory]
    [InlineData("", @"^[A-Za-z0-9_-]{20}$")]
    [InlineData("d457819a", @"^d457819a\.[A-Za-z0-9_-]{20}$")]
    public async Task Handshake_NodeMark_StartsTheSessionId(string mark, string expected)
    {
        var engine = new EngineIoServer(new EngineIoOptions { NodeMark = mark }, NullLogger.Instance);

        await engine.HandleAsync(PollingRequest(null));

        engine.Connections.Single().Sid.Should().MatchRegex(expected);
        engine.Shutdown("test end");
    }

    private static DefaultHttpContext PollingRequest(string? sid, string? body = null)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = body is null ? HttpMethods.Get : HttpMethods.Post;
        context.Request.QueryString = new QueryString("?EIO=4&transport=polling" + (sid is null ? "" : "&sid=" + sid));
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body ?? ""));
        return context;
    }

    [Fact]
    public async Task Stop_NewAndOpeningSessions_AreRefusedAndClosed()
    {
        var server = new EngineIoServer(new EngineIoOptions(), NullLogger.Instance);
        var opened = new List<EngineIoConnection>();
        server.OnConnection = opened.Add;
        server.AuthorizeHandshake = _ =>
        {
            // The shutdown passes over a session that does not exist yet.
            server.Shutdown("server shutting down");
            return ValueTask.FromResult(new HandshakeDecision(true, null));
        };

        await server.HandleAsync(Handshake());
        var refused = Handshake();
        await server.HandleAsync(refused);

        opened.Should().ContainSingle().Which.Closed.IsCompleted.Should().BeTrue();
        server.ConnectionCount.Should().Be(0);
        refused.Response.StatusCode.Should().Be(StatusCodes.Status503ServiceUnavailable);

        static DefaultHttpContext Handshake()
        {
            var context = new DefaultHttpContext();
            context.Request.Method = HttpMethods.Get;
            context.Request.QueryString = new QueryString("?EIO=4&transport=polling");
            return context;
        }
    }
}
