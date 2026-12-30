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

namespace ASC.Tests.Common.ApiFactories;

/// <summary>An event the socket hub delivered to a <see cref="PortalSocket"/>.</summary>
/// <param name="Name">The event name, such as <c>s:modify-folder</c>.</param>
/// <param name="Payload">The first argument of the event; undefined when it came without one.</param>
public sealed record SocketEvent(string Name, JsonElement Payload);

/// <summary>
/// A real Socket.IO client connected to the socket hub of Web.Studio (of the Monolith on its stack) the way the browser is: it authenticates with
/// the <c>asc_auth_key</c> cookie, joins rooms through <c>subscribe</c> and records what it receives. A test therefore
/// covers the whole way of an event: the API call, the C# notifier, the hub method, the room and the delivery.
/// </summary>
/// <remarks>
/// It connects past the router and sends the two headers the router would add: Web.Studio finds the portal the cookie
/// belongs to by them. The hub answers a <c>subscribe</c> with nothing to wait for, but that frame is on the wire
/// before the test starts the request that causes the event, and that request has to pass the API, the database and
/// the background sender to come back to the same Web.Studio process.
/// </remarks>
public sealed class PortalSocket : IAsyncDisposable
{
    private const string ConnectionInitEvent = "connection-init";

    private static readonly TimeSpan _connectionTimeout = TimeSpan.FromSeconds(30);

    // A deletion runs as a queued operation: the event can come long after the request was answered.
    private static readonly TimeSpan _defaultEventTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(50);

    private readonly SocketIO _socket;
    private readonly Lock _eventsLock = new();
    private readonly List<SocketEvent> _events = [];

    private PortalSocket(string portalName, string? token, string? authorization = null)
    {
        var headers = new Dictionary<string, string>
        {
            ["X-Forwarded-Proto"] = Uri.UriSchemeHttp,
            ["X-Forwarded-Host"] = portalName
        };

        if (token is not null)
        {
            headers["Cookie"] = $"asc_auth_key={token}";
        }

        if (authorization is not null)
        {
            headers["Authorization"] = authorization;
        }

        _socket = new SocketIO(
            new UriBuilder(Uri.UriSchemeHttp, IPAddress.Loopback.ToString(), HostPorts.Of(HubPort())).Uri,
            new SocketIOOptions
            {
                // A browser cannot put a header on a WebSocket: with one, the client starts by polling.
                Transport = authorization is null ? TransportProtocol.WebSocket : TransportProtocol.Polling,
                AutoUpgrade = authorization is not null,
                Reconnection = false,
                ConnectionTimeout = _connectionTimeout,
                ExtraHeaders = headers
            });

        _socket.OnAny(Record);
    }

    /// <summary>
    /// Connects to the socket hub and waits until it has finished setting the connection up.
    /// </summary>
    /// <param name="portalName">The portal the connection belongs to.</param>
    /// <param name="token">The value of the auth cookie; null connects without one.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    public static async Task<PortalSocket> ConnectAsync(string portalName, string? token, CancellationToken cancellationToken)
    {
        return await ConnectAsync(new PortalSocket(portalName, token), cancellationToken);
    }

    /// <summary>
    /// Connects with an Authorization header and no cookie, as the client's SocketHelper does in a frame that has an
    /// OAuth token: by polling first, then upgraded.
    /// </summary>
    /// <param name="portalName">The portal the connection belongs to.</param>
    /// <param name="authorization">The whole value of the header.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    public static async Task<PortalSocket> ConnectWithHeaderAsync(string portalName, string authorization, CancellationToken cancellationToken)
    {
        return await ConnectAsync(new PortalSocket(portalName, null, authorization), cancellationToken);
    }

    private static int _connections;

    // Of two copies of the socket role each takes every second connection, so an event reaches some of its listeners
    // through the copy that did not receive it. A connection stays with its copy, as behind a sticky balancer.
    private static int HubPort()
    {
        if (ServiceLogs.MonolithRequested)
        {
            return AppHostConstants.MonolithPort;
        }

        return ServiceLogs.CopiedRoles.Contains(AppHostConstants.SocketRole) && Interlocked.Increment(ref _connections) % 2 == 0
            ? AppHostConstants.SecondCopyPort(AppHostConstants.WebstudioPort)
            : AppHostConstants.WebstudioPort;
    }

    private static async Task<PortalSocket> ConnectAsync(PortalSocket socket, CancellationToken cancellationToken)
    {
        var started = Stopwatch.StartNew();
        try
        {
            await socket._socket.ConnectAsync(cancellationToken);
            await socket.WaitForAsync(ConnectionInitEvent, _ => true, _connectionTimeout, cancellationToken);

            return socket;
        }
        catch (ConnectionException e) when (started.Elapsed >= _connectionTimeout - TimeSpan.FromSeconds(1))
        {
            // A second of margin: the timer of the client may fire a little before this watch shows the whole timeout.
            // The client reports a server that never answered as it reports a refusal: a test of a refusal must not pass on it.
            await socket.DisposeAsync();
            throw new TimeoutException($"The socket hub did not answer the connection in {_connectionTimeout}.", e);
        }
        catch
        {
            await socket.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Joins rooms of the portal by the part after the tenant id (<c>DIR-12</c>, <c>users</c>), as the client does.
    /// </summary>
    /// <param name="individual">Also joins <c>{room}-{userId}</c>: an event with recipients is sent there.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    /// <param name="roomParts">The room parts to join.</param>
    public Task SubscribeAsync(bool individual, CancellationToken cancellationToken, params string[] roomParts)
    {
        return _socket.EmitAsync("subscribe", [new { roomParts, individual }], cancellationToken);
    }

    /// <summary>Joins rooms by their full names (<c>1-backup</c>), as the management client of a server installation does.</summary>
    /// <param name="cancellationToken">Cancels the send.</param>
    /// <param name="rooms">The full room names to join.</param>
    public Task SubscribeInSpacesAsync(CancellationToken cancellationToken, params string[] rooms)
    {
        return _socket.EmitAsync("subscribeInSpaces", [new { roomParts = rooms, individual = false }], cancellationToken);
    }

    /// <summary>Asks to join rooms with each part wrapped in an array, as a crafted client can send it.</summary>
    /// <param name="cancellationToken">Cancels the send.</param>
    /// <param name="roomParts">The room parts to wrap.</param>
    public Task SubscribeWithNestedPartsAsync(CancellationToken cancellationToken, params string[] roomParts)
    {
        return _socket.EmitAsync("subscribe", [new { roomParts = roomParts.Select(part => new[] { part }).ToArray(), individual = false }], cancellationToken);
    }

    /// <summary>Waits for an event that matches, whether it has already arrived or not.</summary>
    /// <exception cref="TimeoutException">Nothing matched in time; the message lists what did arrive.</exception>
    public async Task<SocketEvent> WaitForAsync(
        string name,
        Func<JsonElement, bool> match,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        var deadline = DateTime.UtcNow.Add(timeout ?? _defaultEventTimeout);

        while (true)
        {
            var found = Find(name, match);

            if (found is not null)
            {
                return found;
            }

            if (DateTime.UtcNow >= deadline)
            {
                throw new TimeoutException(
                    $"No matching '{name}' event arrived in time. Received: [{string.Join(", ", Received())}]");
            }

            await Task.Delay(_pollInterval, cancellationToken);
        }
    }

    /// <summary>
    /// Waits until at least <paramref name="count"/> events that match have arrived, counting the ones already there,
    /// and returns the last of them. For an entry that was announced before the action under test: the action has to
    /// add an event of its own, an earlier one in flight cannot stand in for it.
    /// </summary>
    /// <exception cref="TimeoutException">Too few matched in time; the message lists what did arrive.</exception>
    public async Task<SocketEvent> WaitForCountAsync(
        string name,
        Func<JsonElement, bool> match,
        int count,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        var deadline = DateTime.UtcNow.Add(timeout ?? _defaultEventTimeout);

        while (true)
        {
            var found = FindAll(name, match);

            if (found.Count >= count)
            {
                return found[^1];
            }

            if (DateTime.UtcNow >= deadline)
            {
                throw new TimeoutException(
                    $"{found.Count} of {count} matching '{name}' events arrived in time. Received: [{string.Join(", ", Received())}]");
            }

            await Task.Delay(_pollInterval, cancellationToken);
        }
    }

    /// <summary>
    /// Whether an event that matches arrives within the window. For a test that has already seen the event reach
    /// someone else, so the window only has to cover the difference between two deliveries.
    /// </summary>
    public async Task<bool> ArrivesWithinAsync(
        string name,
        Func<JsonElement, bool> match,
        TimeSpan window,
        CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow.Add(window);

        while (DateTime.UtcNow < deadline)
        {
            if (Find(name, match) is not null)
            {
                return true;
            }

            await Task.Delay(_pollInterval, cancellationToken);
        }

        return Find(name, match) is not null;
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_socket.Connected)
            {
                await _socket.DisconnectAsync();
            }
        }
        finally
        {
            _socket.Dispose();
        }
    }

    /// <summary>How many events that match have arrived so far.</summary>
    public int CountOf(string name, Func<JsonElement, bool> match)
    {
        return FindAll(name, match).Count;
    }

    /// <summary>The place of the first event that matches among all that have arrived, or -1: tells which of two came first.</summary>
    public int IndexOf(string name, Func<JsonElement, bool> match)
    {
        lock (_eventsLock)
        {
            return _events.FindIndex(e => e.Name == name && match(e.Payload));
        }
    }

    private SocketEvent? Find(string name, Func<JsonElement, bool> match)
    {
        lock (_eventsLock)
        {
            return _events.Find(e => e.Name == name && match(e.Payload));
        }
    }

    private List<SocketEvent> FindAll(string name, Func<JsonElement, bool> match)
    {
        lock (_eventsLock)
        {
            return _events.FindAll(e => e.Name == name && match(e.Payload));
        }
    }

    private List<string> Received()
    {
        lock (_eventsLock)
        {
            return _events.ConvertAll(e => $"{e.Name} {e.Payload}");
        }
    }

    private Task Record(string name, IEventContext context)
    {
        // RawText is the whole packet: the event name, then its arguments
        using var packet = JsonDocument.Parse(context.RawText);

        var payload = packet.RootElement.GetArrayLength() > 1 ? packet.RootElement[1].Clone() : default;

        lock (_eventsLock)
        {
            _events.Add(new SocketEvent(name, payload));
        }

        return Task.CompletedTask;
    }
}
