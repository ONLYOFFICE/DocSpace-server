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

namespace ASC.Socket.Server;

/// <summary>A connected Socket.IO client on the main namespace "/".</summary>
public sealed class SocketIoSocket
{
    private readonly SocketIoServer _server;

    internal SocketIoSocket(SocketIoServer server, EngineIoConnection connection, object user)
    {
        _server = server;
        Connection = connection;
        User = user;
        Id = Convert.ToBase64String(RandomNumberGenerator.GetBytes(15)).Replace('+', '-').Replace('/', '_');
    }

    public string Id { get; }
    public object User { get; }
    internal EngineIoConnection Connection { get; }

    /// <summary>Read and changed under the server's membership lock only.</summary>
    internal HashSet<string> Rooms { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// What the socket does with each event of its client; any other event is ignored. One table serves every socket of
    /// its kind, so a handler gets the socket instead of holding it.
    /// </summary>
    public FrozenDictionary<string, Action<SocketIoSocket, JsonElement>> Handlers { get; set; } = FrozenDictionary<string, Action<SocketIoSocket, JsonElement>>.Empty;

    public void Join(string room) => _server.Join(this, room);
    public void Leave(string room) => _server.Leave(this, room);
    public IReadOnlyCollection<string> JoinedRooms => _server.RoomsOf(this);

    public void Emit(string eventName, object? data = null) =>
        Connection.SendMessage(SocketIoServer.EventPacket(eventName, data));

    internal void Dispatch(string eventName, JsonElement data)
    {
        if (Handlers.TryGetValue(eventName, out var handler))
        {
            using var activity = SocketTelemetry.StartClientEvent(eventName, Id);
            handler(this, data);
        }
    }
}

/// <summary>
/// Socket.IO v5 over <see cref="EngineIoServer"/>: CONNECT with authentication, EVENT dispatch, DISCONNECT, and
/// rooms. A broadcast serialises its packet once and queues the same string on every member.
/// </summary>
public sealed class SocketIoServer
{
    private static readonly JsonSerializerOptions _json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly ConcurrentDictionary<string, SocketIoSocket> _byConnection = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<SocketIoSocket, byte>> _rooms = new(StringComparer.Ordinal);

    // Registration, joins and leaves change two maps that must agree (a socket's Rooms and the room's members), and a
    // socket must not join after its connection is gone: they run under one lock. Broadcasts read without it.
    private readonly Lock _membership = new();
    private readonly ILogger _logger;

    public SocketIoServer(EngineIoServer engine)
    {
        Engine = engine;
        _logger = engine.Logger;
        engine.OnConnection = connection =>
        {
            connection.OnMessage = HandleMessageAsync;
            connection.OnClose = (closed, reason) => Disconnect(closed, reason);
            _ = CloseWithoutSocketAsync(connection);
        };
        engine.Metrics?.Observe(this);
    }

    public EngineIoServer Engine { get; }

    /// <summary>
    /// Closes a session that has no socket <see cref="EngineIoOptions.ConnectTimeout"/> after it opened: one that sent
    /// no CONNECT, or whose CONNECT was refused.
    /// </summary>
    private async Task CloseWithoutSocketAsync(EngineIoConnection connection)
    {
        await Task.WhenAny(Task.Delay(Engine.Options.ConnectTimeout), connection.Closed);
        if (!connection.IsClosed && !_byConnection.ContainsKey(connection.Sid))
        {
            connection.Close("connect timeout");
        }
    }

    /// <summary>
    /// Closes the session of a disconnected socket after <see cref="EngineIoOptions.CloseGracePeriod"/>, which lets what
    /// is queued for it, the DISCONNECT last, reach the client. socket.io-client closes the session itself at once.
    /// </summary>
    private async Task CloseDisconnectedAsync(EngineIoConnection connection, string reason)
    {
        await Task.WhenAny(Task.Delay(Engine.Options.CloseGracePeriod), connection.Closed);
        connection.Close(reason);
    }

    /// <summary>
    /// Decides on CONNECT. Returns the user state of the socket, or null to answer CONNECT_ERROR. By default the state
    /// the handshake decided (<see cref="EngineIoConnection.State"/>).
    /// </summary>
    public Func<EngineIoConnection, JsonElement?, ValueTask<object?>> Authenticate { get; set; } =
        (connection, _) => ValueTask.FromResult(connection.State);

    /// <summary>Raised when a connected socket goes away, with the Engine.IO reason ("transport close", ...).</summary>
    public Action<SocketIoSocket, string>? OnDisconnect { get; set; }

    /// <summary>
    /// Sets a new socket up - its handlers and rooms - before its client learns that it is connected. A failure refuses
    /// the connection. An event of a room joined here may reach the client before the answer to its CONNECT;
    /// socket.io-client has a buffer for such packets (<c>receiveBuffer</c>).
    /// </summary>
    public Action<SocketIoSocket>? OnConnecting { get; set; }

    /// <summary>Called once the client was told that it is connected: for the first events of the socket.</summary>
    public Action<SocketIoSocket>? OnConnection { get; set; }

    public int SocketCount => _byConnection.Count;
    public int RoomCount => _rooms.Count;

    /// <summary>Sends an event to every socket in the room except <paramref name="except"/>. Returns how many got it.</summary>
    public int Emit(string room, string eventName, object? data = null, SocketIoSocket? except = null) =>
        EmitPacket(room, eventName, new OutgoingPacket("4" + EventPacket(eventName, data)), except?.Id);

    /// <summary>
    /// Sends a ready event to the room: <paramref name="eventArray"/> is the JSON array <c>["event", ...args]</c>, so
    /// the caller decides how each argument is written (an argument JavaScript would leave undefined, for one).
    /// </summary>
    public int EmitArray(string room, string eventArray, string? exceptSocketId = null) =>
        EmitPacket(room, SocketTelemetry.EventName(eventArray), new OutgoingPacket("42" + eventArray), exceptSocketId);

    private int EmitPacket(string room, string eventName, OutgoingPacket packet, string? exceptSocketId)
    {
        if (!_rooms.TryGetValue(room, out var members))
        {
            return 0;
        }

        using var activity = SocketTelemetry.StartBroadcast(eventName, room);
        var sent = 0;
        foreach (var (socket, _) in members)
        {
            if (socket.Id != exceptSocketId && socket.Connection.Send(packet))
            {
                sent++;
            }
        }
        Engine.Metrics?.Sent(sent);
        activity?.SetTag("docspace.socket.recipients", sent);
        return sent;
    }

    /// <summary>
    /// <c>io.in(room).disconnectSockets()</c>: each socket of the room gets DISCONNECT and leaves all its rooms. A
    /// client closes its Engine.IO connection on it; one that does not is closed after a grace period, and a CONNECT it
    /// sends until then is refused, so it has to pass a new handshake. Returns how many sockets of this node were
    /// disconnected.
    /// </summary>
    public int DisconnectRoom(string room)
    {
        if (!_rooms.TryGetValue(room, out var members))
        {
            return 0;
        }

        var disconnected = 0;
        foreach (var socket in members.Keys.ToArray())
        {
            // After the events already queued for the socket, so a client gets the event that explains the disconnect.
            socket.Connection.SendMessage("1");
            if (Disconnect(socket.Connection, "server namespace disconnect"))
            {
                disconnected++;
            }
        }
        return disconnected;
    }

    internal static string EventPacket(string eventName, object? data)
    {
        var payload = data is null
            ? JsonSerializer.Serialize(new object[] { eventName }, _json)
            : JsonSerializer.Serialize(new object?[] { eventName, data }, _json);
        return "2" + payload;
    }

    internal void Join(SocketIoSocket socket, string room)
    {
        lock (_membership)
        {
            // A socket that is no longer registered (its connection closed meanwhile) joins nothing: Disconnect has
            // already left its rooms and would never see this one.
            if (!_byConnection.TryGetValue(socket.Connection.Sid, out var registered) || !ReferenceEquals(registered, socket))
            {
                return;
            }

            if (socket.Rooms.Contains(room))
            {
                return;
            }

            if (socket.Rooms.Count >= Engine.Options.MaxRoomsPerSocket || room.Length > Engine.Options.MaxRoomNameLength)
            {
                if (Engine.RoomLimitThrottle.ShouldLog())
                {
                    _logger.WarningSocketRoomLimit(socket.Connection.Sid, socket.Rooms.Count, room.Length);
                }
                return;
            }

            // Most rooms have one member (a user's own ones), and only the membership lock writes: one lock and room for
            // one are enough, where the default dictionary starts with a lock per processor and 31 buckets.
            _rooms.GetOrAdd(room, _ => new ConcurrentDictionary<SocketIoSocket, byte>(concurrencyLevel: 1, capacity: 1))[socket] = 0;
            socket.Rooms.Add(room);
        }
    }

    internal void Leave(SocketIoSocket socket, string room)
    {
        lock (_membership)
        {
            LeaveLocked(socket, room);
        }
    }

    internal IReadOnlyCollection<string> RoomsOf(SocketIoSocket socket)
    {
        lock (_membership)
        {
            return socket.Rooms.ToArray();
        }
    }

    private void LeaveLocked(SocketIoSocket socket, string room)
    {
        socket.Rooms.Remove(room);
        if (_rooms.TryGetValue(room, out var members) && members.TryRemove(socket, out _) && members.IsEmpty)
        {
            _rooms.TryRemove(room, out _);
        }
    }

    private bool Disconnect(EngineIoConnection connection, string reason)
    {
        SocketIoSocket? socket;
        lock (_membership)
        {
            if (!_byConnection.TryRemove(connection.Sid, out socket))
            {
                return false;
            }

            foreach (var room in socket.Rooms.ToArray())
            {
                LeaveLocked(socket, room);
            }

            connection.IsSpent = true;
        }

        if (!connection.IsClosed)
        {
            _ = CloseDisconnectedAsync(connection, reason);
        }

        OnDisconnect?.Invoke(socket, reason);
        return true;
    }

    private async ValueTask HandleMessageAsync(EngineIoConnection connection, string data)
    {
        try
        {
            await HandlePacketAsync(connection, data);
        }
        catch (JsonException e)
        {
            // socket.io closes a client that sends a packet it cannot decode ("parse error").
            _logger.DebugSocketParseError(connection.Sid, e);
            connection.Close("parse error");
        }
        catch (Exception e)
        {
            // A failing event handler is the server's fault, not the client's: the socket stays, the next event runs.
            if (Engine.HandlerFailedThrottle.ShouldLog())
            {
                _logger.WarningSocketHandlerFailed(connection.Sid, e);
            }
        }
    }

    private async ValueTask HandlePacketAsync(EngineIoConnection connection, string data)
    {
        if (data.Length == 0)
        {
            return;
        }

        var type = data[0];
        var rest = data.AsSpan(1);

        // Namespace: only "/" is served, the client never sends another one.
        if (rest.Length > 0 && rest[0] == '/')
        {
            var comma = rest.IndexOf(',');
            var ns = comma < 0 ? rest.ToString() : rest[..comma].ToString();
            if (ns != "/")
            {
                connection.SendMessage("4" + ns + "," + JsonSerializer.Serialize(new { message = "Invalid namespace" }));
                return;
            }
            rest = comma < 0 ? [] : rest[(comma + 1)..];
        }

        // Optional ack id: the frontend never asks for acks, so it is read and ignored.
        var digits = 0;
        while (digits < rest.Length && char.IsAsciiDigit(rest[digits]))
        {
            digits++;
        }
        rest = rest[digits..];

        switch (type)
        {
            case '0':
                if (rest.IsEmpty)
                {
                    await ConnectAsync(connection, null);
                }
                else
                {
                    using var authDoc = JsonDocument.Parse(rest.ToString());
                    await ConnectAsync(connection, authDoc.RootElement.Clone());
                }
                break;
            case '1':
                _ = Disconnect(connection, "client namespace disconnect");
                break;
            case '2':
                if (_byConnection.TryGetValue(connection.Sid, out var socket) && !rest.IsEmpty)
                {
                    Engine.Metrics?.Received();
                    using var doc = JsonDocument.Parse(rest.ToString());
                    var root = doc.RootElement;
                    if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0 && root[0].ValueKind == JsonValueKind.String)
                    {
                        var arg = root.GetArrayLength() > 1 ? root[1].Clone() : default;
                        socket.Dispatch(root[0].GetString()!, arg);
                    }
                }
                break;
        }
    }

    private async ValueTask ConnectAsync(EngineIoConnection connection, JsonElement? auth)
    {
        // The client sends one CONNECT per connection; a repeated one gets the socket it already has, so a connection
        // never holds more than one socket (and rooms) that its close would have to clean up.
        if (_byConnection.TryGetValue(connection.Sid, out var connected))
        {
            connection.SendMessage("0" + JsonSerializer.Serialize(new { sid = connected.Id }));
            return;
        }

        object? user;
        try
        {
            user = await Authenticate(connection, auth);
        }
        catch (Exception e)
        {
            if (Engine.AuthenticateFailedThrottle.ShouldLog())
            {
                _logger.WarningSocketAuthenticateFailed(connection.Sid, e);
            }
            user = null;
        }

        if (user is null)
        {
            RefuseConnect(connection);
            return;
        }

        var socket = new SocketIoSocket(this, connection, user);
        bool spent;
        lock (_membership)
        {
            spent = connection.IsSpent;

            // The connection may have closed, or a concurrent CONNECT may have registered, while Authenticate ran.
            if (!spent && (connection.IsClosed || !_byConnection.TryAdd(connection.Sid, socket)))
            {
                return;
            }
        }

        if (spent)
        {
            // Its socket was disconnected (a logout, a changed user type): the handshake's decision no longer counts.
            RefuseConnect(connection);
            return;
        }

        try
        {
            OnConnecting?.Invoke(socket);
        }
        catch (Exception e)
        {
            if (Engine.HandlerFailedThrottle.ShouldLog())
            {
                _logger.WarningSocketHandlerFailed(connection.Sid, e);
            }
            RefuseConnect(connection);
            _ = Disconnect(connection, "connect failed");
            return;
        }

        connection.SendMessage("0" + JsonSerializer.Serialize(new { sid = socket.Id }));
        OnConnection?.Invoke(socket);
    }

    private static void RefuseConnect(EngineIoConnection connection) =>
        connection.SendMessage("4" + JsonSerializer.Serialize(new { message = "Authentication error" }));
}

public static class SocketIoEndpointRouteBuilderExtensions
{
    /// <summary>
    /// The first step of the pipeline. A WebSocket request goes through the same steps as every other one, up to the
    /// Socket.IO endpoint, which only allows the session; the session itself runs here, after all of them have returned.
    /// A step that awaits the next one would otherwise stay in memory, for each client, until the client leaves. A step
    /// that answers the request itself, or changes its status on the way back, leaves it without a session.
    /// </summary>
    public static IApplicationBuilder UseSocketIoSessions(this IApplicationBuilder app) => app.Use(next => async context =>
    {
        // A WebSocket is an upgrade in HTTP/1.1 and an extended CONNECT in HTTP/2.
        if (!context.Request.Headers.ContainsKey(HeaderNames.Upgrade) && !HttpMethods.IsConnect(context.Request.Method))
        {
            await next(context);
            return;
        }

        var session = new SocketSession();
        context.Features.Set(session);
        await next(context);

        if (session.Run is not null && !context.Response.HasStarted && context.Response.StatusCode == StatusCodes.Status200OK)
        {
            await session.Run();
        }
    });

    /// <summary>
    /// Serves Engine.IO / Socket.IO under <see cref="EngineIoOptions.Path"/> as an endpoint. The WebSocket feature is
    /// added by the endpoint itself, so the host's middleware order does not matter. The endpoint allows anonymous
    /// callers: the handshake decides (<see cref="EngineIoServer.AuthorizeHandshake"/>), and an authentication
    /// handler must not answer, or clear cookies, on its own. Only the path itself is served, with or without a slash at
    /// its end: a filter of the API that decides by the end of the path (TenantStatusFilter) must not get one the caller
    /// chose.
    /// </summary>
    public static IEndpointConventionBuilder MapSocketIo(this IEndpointRouteBuilder endpoints, SocketIoServer server)
    {
        var loggerFactory = endpoints.ServiceProvider.GetRequiredService<ILoggerFactory>();
        var webSockets = new WebSocketMiddleware(
            server.Engine.HandleAsync,
            Options.Create(new WebSocketOptions { KeepAliveInterval = TimeSpan.Zero }), // Engine.IO pings itself
            loggerFactory);

        var path = server.Engine.Options.Path.TrimEnd('/');
        return endpoints.Map(path, webSockets.Invoke)
            .WithMetadata(new AllowAnonymousAttribute())
            .WithDisplayName("Socket.IO");
    }
}
