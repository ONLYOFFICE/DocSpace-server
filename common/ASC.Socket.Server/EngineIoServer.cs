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

public sealed class EngineIoOptions
{
    public string Path { get; set; } = "/socket.io";
    public TimeSpan PingInterval { get; set; } = TimeSpan.FromSeconds(25);
    public TimeSpan PingTimeout { get; set; } = TimeSpan.FromSeconds(20);
    public int MaxPayload { get; set; } = 1_000_000;

    /// <summary>
    /// Packets a session may have waiting to be sent. A client that stops reading (a polling client that never GETs,
    /// a WebSocket reader that does not keep up) is closed by the packet that exceeds the limit, instead of growing in
    /// memory.
    /// </summary>
    public int MaxQueuedPackets { get; set; } = 10_000;

    /// <summary>The same limit in characters: a few large events fill the memory long before 10 000 packets wait.</summary>
    public long MaxQueuedCharacters { get; set; } = 10_000_000;

    /// <summary>How long a session may stay without a Socket.IO socket: the <c>connectTimeout</c> of socket.io.</summary>
    public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(45);

    /// <summary>How long a WebSocket may probe a polling session: the <c>upgradeTimeout</c> of engine.io.</summary>
    public TimeSpan UpgradeTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Rooms one socket may be in. A join over the limit is ignored with a warning.</summary>
    public int MaxRoomsPerSocket { get; set; } = 10_000;

    /// <summary>Characters in the name of a room. A join of a longer one is ignored with a warning.</summary>
    public int MaxRoomNameLength { get; set; } = 2_048;

    /// <summary>How long a closed WebSocket waits for the peer's close frame before it is aborted.</summary>
    public TimeSpan CloseGracePeriod { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The mark of this node at the start of every session ID it issues (<c>&lt;mark&gt;.&lt;random&gt;</c>), so that a
    /// proxy in front of several nodes can send the requests of a session to the node that opened it. Empty: the session
    /// IDs carry no mark.
    /// </summary>
    public string NodeMark { get; set; } = "";

    /// <summary>
    /// The mark of the node with this address: the first 8 hexadecimal digits, lower case, of the MD5 of the address as
    /// <see cref="IPAddress.ToString"/> writes it (IPv4 dotted, IPv6 compressed, without brackets). The proxy finds the
    /// node by computing the same from the addresses it resolves, so the format is a contract with it. Empty for an empty
    /// or invalid address.
    /// </summary>
    public static string NodeMarkFor(string? address)
    {
        if (!IPAddress.TryParse(address?.Trim(), out var ip))
        {
            return "";
        }

        // Not a security measure: the mark only names a node, the random part keeps the session ID unguessable.
        var hash = MD5.HashData(Encoding.ASCII.GetBytes(ip.ToString()));
        return Convert.ToHexStringLower(hash, 0, 4);
    }
}

/// <summary>The answer to a new session: whether it may open, and what the server keeps about its caller.</summary>
/// <param name="Allowed">False answers 403.</param>
/// <param name="State">What the server keeps about the caller; null is answered with CONNECT_ERROR.</param>
/// <param name="EndsAt">When the session closes at the latest (UTC), for a caller whose right to it ends; null for no end.</param>
/// <param name="Unavailable">The caller could not be checked (a dependency is down): answered 503.</param>
public readonly record struct HandshakeDecision(bool Allowed, object? State, DateTime? EndsAt = null, bool Unavailable = false);

/// <summary>
/// Engine.IO v4 server: the handshake, long-polling (GET drains, POST delivers), WebSocket, and the upgrade from
/// polling to WebSocket. What travels inside MESSAGE packets is the business of <see cref="SocketIoServer"/>.
/// </summary>
public sealed class EngineIoServer(EngineIoOptions options, ILogger logger)
{
    private static readonly JsonSerializerOptions _json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly ConcurrentDictionary<string, EngineIoConnection> _connections = new();
    private volatile bool _stopping;

    public EngineIoOptions Options { get; } = options;
    internal ILogger Logger { get; } = logger;

    // Each warning of this server can come once per connection or per packet: each has a throttle, per process.
    internal WarningThrottle QueueFullThrottle { get; } = new();
    internal WarningThrottle HandlerFailedThrottle { get; } = new();
    internal WarningThrottle RoomLimitThrottle { get; } = new();
    internal WarningThrottle AuthenticateFailedThrottle { get; } = new();
    internal WarningThrottle CloseHandlerFailedThrottle { get; } = new();
    internal WarningThrottle WebSocketFailedThrottle { get; } = new();
    private readonly WarningThrottle _requestServicesThrottle = new();

    /// <summary>Where the server reports its numbers; null reports none.</summary>
    public SocketMetrics? Metrics { get; init; }

    public int ConnectionCount => _connections.Count;

    internal IEnumerable<EngineIoConnection> Connections => _connections.Select(pair => pair.Value);

    /// <summary>Called for every new session, before its first packet is handled.</summary>
    public Action<EngineIoConnection>? OnConnection { get; set; }

    /// <summary>
    /// Runs on the request that opens a session, where the request's services (tenant, authentication) are
    /// available. <c>Allowed = false</c> answers 403 as engine.io's <c>allowRequest</c> does; <c>State</c> is kept on
    /// the connection (<see cref="EngineIoConnection.State"/>) for the Socket.IO CONNECT to decide on: a null state
    /// is answered with CONNECT_ERROR there, as a failed authentication middleware of socket.io answers.
    /// </summary>
    public Func<HttpContext, ValueTask<HandshakeDecision>> AuthorizeHandshake { get; set; } =
        _ => ValueTask.FromResult(new HandshakeDecision(true, new object()));

    internal void Remove(EngineIoConnection connection) => _connections.TryRemove(connection.Sid, out _);

    /// <summary>
    /// Closes every session and opens no new one: a handshake is answered 503, a request of a closed session as one of an
    /// unknown session (400). The clients reconnect to another node, or to this one once it is back.
    /// </summary>
    public void Shutdown(string reason)
    {
        _stopping = true;
        foreach (var connection in _connections.Values)
        {
            connection.Close(reason);
        }
    }

    public async Task HandleAsync(HttpContext context)
    {
        var query = context.Request.Query;
        if (query["EIO"] != "4")
        {
            await ErrorAsync(context, 5, "Unsupported protocol version");
            return;
        }

        var transport = query["transport"].ToString();
        var sid = query["sid"].ToString();

        if (_stopping && string.IsNullOrEmpty(sid))
        {
            await ErrorAsync(context, 3, "Bad request", StatusCodes.Status503ServiceUnavailable);
            return;
        }

        if (transport == "websocket")
        {
            if (!context.WebSockets.IsWebSocketRequest)
            {
                await ErrorAsync(context, 3, "Bad request");
                return;
            }

            if (string.IsNullOrEmpty(sid))
            {
                var decision = await AuthorizeAsync(context);
                if (await RefuseAsync(context, decision))
                {
                    return;
                }

                await RunSessionAsync(context, async () =>
                {
                    var connection = Open(decision);
                    using var ws = await AcceptWebSocketAsync(context, connection.Sid);
                    await connection.RunWebSocketAsync(ws, isUpgrade: false, OpenPacket(connection, upgrades: []), context.RequestAborted);
                });
                return;
            }

            if (!_connections.TryGetValue(sid, out var existing))
            {
                await ErrorAsync(context, 1, "Session ID unknown");
                return;
            }

            await RunSessionAsync(context, async () =>
            {
                if (!existing.TryBeginUpgrade())
                {
                    await ErrorAsync(context, 3, "Bad request");
                    return;
                }

                try
                {
                    using var upgradeWs = await AcceptWebSocketAsync(context, sid);
                    await existing.RunWebSocketAsync(upgradeWs, isUpgrade: true, openPacket: null, context.RequestAborted);
                }
                finally
                {
                    existing.EndUpgrade();
                }
            });
            return;
        }

        if (transport != "polling")
        {
            await ErrorAsync(context, 0, "Transport unknown");
            return;
        }

        if (string.IsNullOrEmpty(sid))
        {
            if (!HttpMethods.IsGet(context.Request.Method))
            {
                await ErrorAsync(context, 2, "Bad handshake method");
                return;
            }

            var decision = await AuthorizeAsync(context);
            if (await RefuseAsync(context, decision))
            {
                return;
            }

            var connection = Open(decision);
            await WriteTextAsync(context, OpenPacket(connection, upgrades: ["websocket"]));
            return;
        }

        if (!_connections.TryGetValue(sid, out var conn))
        {
            await ErrorAsync(context, 1, "Session ID unknown");
            return;
        }

        if (conn.IsUpgraded)
        {
            // engine.io's TRANSPORT_MISMATCH: a poll would take packets from the WebSocket of the session.
            await ErrorAsync(context, 3, "Bad request");
            return;
        }

        if (HttpMethods.IsGet(context.Request.Method))
        {
            var payload = await conn.PollAsync(context.RequestAborted);
            if (payload is null)
            {
                conn.Close("multiple polling requests");
                await ErrorAsync(context, 3, "Bad request");
                return;
            }

            await WriteTextAsync(context, payload);
            return;
        }

        if (HttpMethods.IsPost(context.Request.Method))
        {
            var body = await ReadBodyAsync(context.Request, Options.MaxPayload, context.RequestAborted);
            if (body is null)
            {
                // engine.io closes the session when a POST exceeds maxHttpBufferSize.
                conn.Close("transport error");
                await ErrorAsync(context, 3, "Bad request", StatusCodes.Status413PayloadTooLarge);
                return;
            }

            // engine.io's "data request overlap": the packets of a session are handled one after another, so a POST read
            // while those of another one are handled ends it, and one read after the WebSocket took the session over is
            // refused. Two bodies that are only being read do not overlap here, as they do in engine.io.
            if (!conn.TryBeginPost(out var overlap))
            {
                if (overlap)
                {
                    conn.Close("transport error");
                }
                await ErrorAsync(context, 3, "Bad request");
                return;
            }

            try
            {
                foreach (var packet in body.Split('\u001e'))
                {
                    await conn.HandlePacketAsync(packet);
                }
            }
            finally
            {
                conn.EndPost();
            }

            context.Response.ContentType = "text/html";
            await context.Response.WriteAsync("ok");
            return;
        }

        await ErrorAsync(context, 2, "Bad handshake method");
    }

    /// <summary>
    /// Reads a request body of at most <paramref name="limit"/> bytes, whether or not it declares its length (a chunked
    /// body does not). Null when the body is longer.
    /// </summary>
    internal static async Task<string?> ReadBodyAsync(HttpRequest request, int limit, CancellationToken ct)
    {
        if (request.ContentLength > limit)
        {
            return null;
        }

        using var body = new MemoryStream();
        var buffer = new byte[8192];
        int read;
        while ((read = await request.Body.ReadAsync(buffer, ct)) > 0)
        {
            if (body.Length + read > limit)
            {
                return null;
            }
            body.Write(buffer, 0, read);
        }

        return Encoding.UTF8.GetString(body.GetBuffer(), 0, (int)body.Length);
    }

    private async ValueTask<HandshakeDecision> AuthorizeAsync(HttpContext context)
    {
        var started = Stopwatch.GetTimestamp();
        var result = "error";
        using var activity = SocketTelemetry.Source.StartActivity("socket handshake");
        try
        {
            var decision = await AuthorizeHandshake(context);
            result = decision switch
            {
                { Unavailable: true } => "unavailable",
                { Allowed: false } => "forbidden",
                { State: null } => "unauthenticated",
                _ => "accepted"
            };
            return decision;
        }
        finally
        {
            activity?.SetTag("docspace.socket.result", result);
            Metrics?.Handshake(Stopwatch.GetElapsedTime(started), result);
        }
    }

    /// <summary>Answers a handshake that opens no session. False when it opens one.</summary>
    private static async Task<bool> RefuseAsync(HttpContext context, HandshakeDecision decision)
    {
        if (decision.Unavailable)
        {
            await ErrorAsync(context, 3, "Bad request", StatusCodes.Status503ServiceUnavailable);
            return true;
        }

        if (!decision.Allowed)
        {
            await ErrorAsync(context, 4, "Forbidden", StatusCodes.Status403Forbidden);
            return true;
        }

        return false;
    }

    private EngineIoConnection Open(HandshakeDecision decision)
    {
        var random = Convert.ToBase64String(RandomNumberGenerator.GetBytes(15)).Replace('+', '-').Replace('/', '_');
        // '.' is outside the base64url alphabet, so the mark cannot be mistaken for a part of the random string.
        var sid = Options.NodeMark.Length == 0 ? random : $"{Options.NodeMark}.{random}";
        var connection = new EngineIoConnection(this, sid) { State = decision.State };
        _connections[sid] = connection;
        OnConnection?.Invoke(connection);
        _ = connection.HeartbeatAsync(Options.PingInterval, Options.PingTimeout);
        if (decision.EndsAt is { } endsAt)
        {
            _ = connection.CloseAtAsync(endsAt);
        }
        if (_stopping)
        {
            // The shutdown began while the caller was authorized, and may have passed over this session.
            connection.Close("server shutting down");
        }
        return connection;
    }

    private string OpenPacket(EngineIoConnection connection, string[] upgrades) =>
        "0" + JsonSerializer.Serialize(new
        {
            sid = connection.Sid,
            upgrades,
            pingInterval = (int)Options.PingInterval.TotalMilliseconds,
            pingTimeout = (int)Options.PingTimeout.TotalMilliseconds,
            maxPayload = Options.MaxPayload
        }, _json);

    /// <summary>
    /// Runs a WebSocket session once the pipeline of the host is done with its request
    /// (<see cref="SocketIoEndpointRouteBuilderExtensions.UseSocketIoSessions"/>), or here when the host has no such step.
    /// </summary>
    private static Task RunSessionAsync(HttpContext context, Func<Task> session)
    {
        if (context.Features.Get<SocketSession>() is { } pending)
        {
            pending.Run = session;
            return Task.CompletedTask;
        }

        return session();
    }

    /// <summary>
    /// Accepts the WebSocket and ends the service scope of its request. The request lasts as long as the session, and
    /// its scope would keep every service the pipeline and the handshake check resolved until then, for each client.
    /// Nothing may use <see cref="HttpContext.RequestServices"/> of the request after this: its services are disposed.
    /// </summary>
    private async Task<WebSocket> AcceptWebSocketAsync(HttpContext context, string sid)
    {
        var ws = await context.WebSockets.AcceptWebSocketAsync();

        try
        {
            if (context.Features.Get<IServiceProvidersFeature>() is IAsyncDisposable requestServices)
            {
                await requestServices.DisposeAsync();
            }
        }
        catch (Exception e)
        {
            // A service that fails to dispose does not cost the client its session.
            if (_requestServicesThrottle.ShouldLog())
            {
                Logger.WarningSocketRequestServicesNotReleased(sid, e);
            }
        }

        return ws;
    }

    private static Task WriteTextAsync(HttpContext context, string text)
    {
        context.Response.ContentType = "text/plain; charset=UTF-8";
        context.Response.Headers.CacheControl = "no-store";
        return context.Response.WriteAsync(text);
    }

    private static Task ErrorAsync(HttpContext context, int code, string message, int status = StatusCodes.Status400BadRequest)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json";
        return context.Response.WriteAsync(JsonSerializer.Serialize(new { code, message }));
    }
}

/// <summary>The WebSocket session the endpoint allowed, for the first step of the pipeline to run after the last one.</summary>
internal sealed class SocketSession
{
    public Func<Task>? Run { get; set; }
}
