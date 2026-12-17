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
    public async Task A_repeated_connect_keeps_one_socket_and_close_leaves_no_room_behind()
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
    public async Task A_socket_whose_connection_closed_joins_no_room()
    {
        SocketIoSocket? connected = null;
        var (server, connection) = Connect(onConnection: socket => connected = socket);
        await connection.HandlePacketAsync("40");

        connection.Close("ping timeout");
        connected!.Join("5-DIR-1");

        server.RoomCount.Should().Be(0);
    }

    [Fact]
    public async Task A_connection_that_closes_while_authenticating_registers_no_socket()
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
    public async Task Joins_and_leaves_of_one_room_in_parallel_keep_every_member_reachable()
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
    public async Task A_packet_that_does_not_parse_closes_the_connection_without_throwing()
    {
        var (_, connection) = Connect();
        await connection.HandlePacketAsync("40");

        await connection.HandlePacketAsync("42[");

        connection.IsClosed.Should().BeTrue();
    }

    [Fact]
    public void A_connection_that_does_not_read_is_closed_at_the_queue_limit()
    {
        var (_, connection) = Connect(new EngineIoOptions { MaxQueuedPackets = 3 });

        Enumerable.Range(0, 3).Select(_ => connection.Send("4x")).ToList().Should().AllBeEquivalentTo(true);
        connection.Send("4x").Should().BeFalse();
        connection.IsClosed.Should().BeTrue();
    }

    [Fact]
    public void A_connection_that_does_not_read_is_closed_at_the_limit_of_characters_and_warned_about_once()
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
    public void The_protocol_defaults_are_those_of_socket_io()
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
    public async Task A_disconnected_socket_cannot_connect_again_on_its_session_and_the_session_closes()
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
    public async Task A_session_without_a_socket_closes_after_the_connect_timeout(bool connects, bool authorized, bool closes)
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
    public async Task A_socket_joins_no_room_over_the_limit_or_with_a_longer_name()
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
    public async Task Failing_handlers_are_warned_about_once_a_minute()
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
    public async Task Pongs_sent_before_the_ping_was_read_do_not_keep_a_session_open()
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
    public async Task A_session_without_pong_closes_even_when_the_timeout_is_longer_than_the_interval()
    {
        var (_, connection) = Connect();

        var heartbeat = connection.HeartbeatAsync(TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(100));

        (await Task.WhenAny(heartbeat, Task.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken))).Should().Be(heartbeat);
        connection.IsClosed.Should().BeTrue();
    }

    [Fact]
    public async Task A_session_that_answers_every_ping_stays_open()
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
    public async Task A_failed_upgrade_probe_leaves_the_session_on_polling()
    {
        var (_, connection) = Connect();
        using var probe = new ScriptedWebSocket(["2probe"]);

        await connection.RunWebSocketAsync(probe, isUpgrade: true, openPacket: null, TestContext.Current.CancellationToken);

        connection.IsClosed.Should().BeFalse();
        connection.IsUpgraded.Should().BeFalse();
    }

    [Fact]
    public async Task A_probe_that_is_not_completed_in_time_is_dropped_and_the_session_stays()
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
    public async Task A_completed_upgrade_outlives_the_timeout_of_the_probe()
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
    public async Task While_a_probe_is_open_every_waiting_poll_is_released_not_only_the_first()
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
    public void A_session_is_probed_by_one_socket_at_a_time()
    {
        var (_, connection) = Connect();

        connection.TryBeginUpgrade().Should().BeTrue();
        connection.TryBeginUpgrade().Should().BeFalse();
        connection.EndUpgrade();
        connection.TryBeginUpgrade().Should().BeTrue();
    }

    [Fact]
    public async Task A_closed_session_stops_waiting_for_a_peer_that_never_answers()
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
    public async Task A_body_longer_than_the_limit_is_refused_also_without_a_content_length()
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
    public async Task An_event_without_a_room_reaches_no_socket_even_one_in_a_room_of_that_name(string name, string json)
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
    private sealed class ScriptedWebSocket(string[] messages, bool hangAtEnd = false, bool closeThrows = false) : WebSocket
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

            throw new WebSocketException(WebSocketError.ConnectionClosedPrematurely);
        }

        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    [Fact]
    public async Task A_caller_who_did_not_authenticate_is_told_so_on_connect()
    {
        var (server, connection) = Connect(authorized: false);

        await connection.HandlePacketAsync("40");

        (await connection.PollAsync(TestContext.Current.CancellationToken)).Should().Be("44{\"message\":\"Authentication error\"}");
        server.SocketCount.Should().Be(0);
    }

    [Fact]
    public async Task A_socket_has_its_handlers_and_rooms_before_its_client_knows_that_it_is_connected()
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
    public async Task A_socket_that_cannot_be_set_up_is_refused_and_leaves_nothing_behind()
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
    public async Task A_close_frame_that_fails_keeps_no_socket_registered()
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
    public void Failing_close_handlers_are_warned_about_once_a_minute()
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

    [Fact]
    public async Task Failing_authentication_is_warned_about_once_a_minute()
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
    public async Task A_session_closes_when_the_right_of_its_caller_ends(int millisecondsLeft, bool closes)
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

    [Fact]
    public async Task A_handshake_passes_the_end_of_its_caller_to_the_session_and_one_that_could_not_be_checked_is_answered_503()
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
    public async Task A_second_post_while_one_is_handled_is_refused_and_ends_the_session()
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
    public async Task Posts_one_after_another_are_handled_and_the_WebSocket_waits_for_the_one_that_is()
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

    private static DefaultHttpContext PollingRequest(string? sid, string? body = null)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = body is null ? HttpMethods.Get : HttpMethods.Post;
        context.Request.QueryString = new QueryString("?EIO=4&transport=polling" + (sid is null ? "" : "&sid=" + sid));
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body ?? ""));
        return context;
    }

    [Fact]
    public async Task A_server_that_stops_refuses_new_sessions_and_closes_one_that_was_being_opened()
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
