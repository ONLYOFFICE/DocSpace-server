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

namespace ASC.Web.Studio.Socket;

/// <summary>
/// The Socket.IO hub of DocSpace, served by Web.Studio (and by the monolith, which includes it) in place of the Node
/// service common/ASC.Socket.IO: the same path, protocol, rooms and events, so the frontend's socket.io-client does
/// not notice the change. Server events reach it through <see cref="SocketService"/>: those of this process directly
/// (<see cref="ILocalSocketHub"/>), those of the other services through <see cref="SocketCluster"/>. The broadcasts
/// a client relays to its room go to the hubs of the other processes the same way (<see cref="ClusterSocketBackplane"/>).
/// </summary>
public sealed class SocketHost : ILocalSocketHub, IHostedService, IDisposable
{
    /// <summary>
    /// The configuration key (an environment variable) with the IP address of this process as the proxy in front of
    /// several Web.Studio processes resolves it, e.g. <c>10.244.1.126</c>; the Kubernetes chart passes the pod IP.
    /// </summary>
    private const string NodeAddressKey = "SOCKET_NODE_ADDRESS";

    private const string FilesHub = "files";

    private readonly ILogger<SocketHost> _logger;
    private readonly ClusterSocketBackplane _backplane;
    private readonly SocketRouter _router;
    private readonly DocSpaceEvents _events;
    private readonly DocSpaceHub _hub;
    private readonly CancellationTokenSource _stopped = new();

    private readonly IHostApplicationLifetime _lifetime;
    private CancellationTokenRegistration _stopping;

    public SocketHost(SocketCluster cluster, IHostApplicationLifetime lifetime, IMeterFactory meterFactory, IConfiguration configuration, ILogger<SocketHost> logger)
    {
        _logger = logger;
        _lifetime = lifetime;

        // The intervals, the timeouts and the payload limit of EngineIoOptions are the defaults of socket.io 4, which the
        // Node service ran with; the limits of the send queue and of the rooms are this server's own.
        var options = new EngineIoOptions { NodeMark = ReadNodeMark(configuration, logger) };
        var engine = new EngineIoServer(options, logger)
        {
            Metrics = new SocketMetrics(meterFactory),
            AuthorizeHandshake = context => context.RequestServices.GetRequiredService<SocketHandshakeAuthenticator>().AuthorizeAsync(context)
        };
        Server = new SocketIoServer(engine)
        {
            OnDisconnect = (socket, reason) => _logger.DebugSocketDisconnected(socket.Id, reason)
        };

        _backplane = new ClusterSocketBackplane(cluster, logger);
        _router = new SocketRouter(Server, _backplane);
        _hub = new DocSpaceHub(_router)
        {
            Connected = socket =>
            {
                var user = (SocketUser)socket.User;
                _logger.DebugSocketConnected(socket.Id, user.Id, user.TenantId);
            }
        };

        // Every process with a hub gets every server event and handles it for its own sockets, so what the events emit
        // stays on this process: published again, each event would reach the other processes twice.
        _events = new DocSpaceEvents(new SocketRouter(Server, null));
    }

    /// <summary>
    /// The mark of this process in its session IDs, by which the proxy finds the process of a session. Not set: no mark,
    /// as a single process needs none. Not an IP address: no mark either, with a warning, since the proxy then cannot
    /// keep a polling session on its process.
    /// </summary>
    private static string ReadNodeMark(IConfiguration configuration, ILogger<SocketHost> logger)
    {
        var address = configuration[NodeAddressKey];
        var mark = EngineIoOptions.NodeMarkFor(address);
        if (mark.Length == 0 && !string.IsNullOrWhiteSpace(address))
        {
            logger.WarningSocketNodeAddressInvalid(NodeAddressKey, address);
        }

        return mark;
    }

    public SocketIoServer Server { get; }

    /// <summary>The hub that serves the connected sockets.</summary>
    public DocSpaceHub Hub => _hub;

    public bool Dispatch(string hub, string method, ReadOnlySpan<byte> body)
    {
        if (hub != FilesHub)
        {
            return false;
        }

        var reader = new Utf8JsonReader(body);
        using var document = JsonDocument.ParseValue(ref reader);
        return _events.Handle(method, document.RootElement);
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _backplane.Start(_router, _stopped.Token);

        // A socket is a request that does not end by itself, and the web server, which stops before this service, waits for
        // its requests until the shutdown timeout: the sockets are closed when the shutdown begins.
        _stopping = _lifetime.ApplicationStopping.Register(() => Server.Engine.Shutdown("server shutting down"));
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _stopped.CancelAsync();
        Server.Engine.Shutdown("server shutting down");
    }

    public void Dispose()
    {
        _stopping.Dispose();
        _stopped.Dispose();
    }
}
