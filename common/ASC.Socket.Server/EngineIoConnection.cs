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

/// <summary>
/// One Engine.IO v4 session. Outgoing packets go through one queue whichever transport is active: a long-poll GET
/// drains it while the session is on polling, the WebSocket writer loop once the session is upgraded.
/// </summary>
public sealed class EngineIoConnection
{
    private readonly Channel<OutgoingPacket> _outgoing = Channel.CreateUnbounded<OutgoingPacket>(new UnboundedChannelOptions
    {
        SingleReader = false,
        SingleWriter = false
    });

    private static readonly OutgoingPacket _ping = new("2");

    // engine.io's check interval of an upgrade: how often a waiting poll is released while the probe is open.
    private static readonly TimeSpan _pollReleaseInterval = TimeSpan.FromMilliseconds(100);

    private static readonly TimeSpan _endCheckInterval = TimeSpan.FromHours(1);

    /// <summary>Bytes of the receive buffer a session keeps after a message, for the next one.</summary>
    internal const int MaxKeptMessageCapacity = 16_384;

    private readonly EngineIoServer _server;

    // Completes when the session closes: the heartbeat stops waiting for its next ping.
    private readonly TaskCompletionSource _closedSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // The token source of the running WebSocket reader. Close cancels it a grace period later, so a WebSocket whose
    // peer never answers the close frame (a half-open TCP connection) stops waiting in ReceiveAsync. The reader owns
    // and disposes it.
    private CancellationTokenSource? _reader;

    // Who hands the session its incoming packets: nobody, a POST that is being handled, or, for good, the WebSocket. One
    // source at a time, so two packets of a session are never handled at once.
    private const int InboundFree = 0;
    private const int InboundPost = 1;
    private const int InboundWebSocket = 2;
    private int _inbound;

    private int _pollActive;
    private int _closed;
    private int _queued;
    private long _queuedCharacters;
    private int _upgrading;
    private int _pingSent;
    private TaskCompletionSource? _pendingPong;

    internal EngineIoConnection(EngineIoServer server, string sid)
    {
        _server = server;
        Sid = sid;
    }

    public string Sid { get; }

    /// <summary>What <see cref="EngineIoServer.AuthorizeHandshake"/> decided about the caller.</summary>
    public object? State { get; init; }
    public bool IsUpgraded { get; private set; }
    public bool IsClosed => Volatile.Read(ref _closed) == 1;

    /// <summary>Completes when the session closes.</summary>
    internal Task Closed => _closedSignal.Task;

    /// <summary>Set by the Socket.IO layer, under its lock, once the socket of this session was disconnected: what the
    /// handshake decided opens one socket, not another one later.</summary>
    internal bool IsSpent { get; set; }

    /// <summary>Raised for every Engine.IO MESSAGE packet (the Socket.IO layer lives there).</summary>
    public Func<EngineIoConnection, string, ValueTask>? OnMessage { get; set; }
    public Action<EngineIoConnection, string>? OnClose { get; set; }

    internal WebSocket? WebSocket { get; private set; }

    /// <summary>Queues a raw Engine.IO packet ("2", "4..." and so on). Never blocks.</summary>
    public bool Send(string packet) => Send(new OutgoingPacket(packet));

    /// <summary>Queues a packet shared by many connections (a broadcast): it is encoded once, not per socket.</summary>
    public bool Send(OutgoingPacket packet)
    {
        if (IsClosed)
        {
            return false;
        }

        var packets = Interlocked.Increment(ref _queued);
        var characters = Interlocked.Add(ref _queuedCharacters, packet.Text.Length);
        if (packets > _server.Options.MaxQueuedPackets || characters > _server.Options.MaxQueuedCharacters)
        {
            Uncount(packet);
            if (_server.QueueFullThrottle.ShouldLog())
            {
                _server.Logger.WarningSocketQueueFull(Sid, packets, characters);
            }
            Close("transport error");
            return false;
        }

        if (_outgoing.Writer.TryWrite(packet))
        {
            return true;
        }

        Uncount(packet);
        return false;
    }

    private void Uncount(OutgoingPacket packet)
    {
        Interlocked.Decrement(ref _queued);
        Interlocked.Add(ref _queuedCharacters, -packet.Text.Length);
    }

    /// <summary>How many packets wait to be sent.</summary>
    internal int QueuedPackets => Volatile.Read(ref _queued);

    private bool TryDequeue(out OutgoingPacket packet)
    {
        if (_outgoing.Reader.TryRead(out packet!))
        {
            Uncount(packet);
            if (ReferenceEquals(packet, _ping))
            {
                Volatile.Write(ref _pingSent, 1);
            }
            return true;
        }
        return false;
    }

    /// <summary>Queues an Engine.IO MESSAGE packet.</summary>
    public bool SendMessage(string data) => Send("4" + data);

    public void Close(string reason)
    {
        if (Interlocked.Exchange(ref _closed, 1) == 1)
        {
            return;
        }

        _outgoing.Writer.TryComplete();
        _server.Remove(this);
        _server.Metrics?.Closed(reason);
        _closedSignal.TrySetResult();
        AbortReaderLater();

        // Before the close frame: the socket and its rooms are gone whatever becomes of the frame.
        try
        {
            OnClose?.Invoke(this, reason);
        }
        catch (Exception e)
        {
            // A failing handler must not stop the caller (Shutdown closes the next session, the heartbeat ends).
            if (_server.CloseHandlerFailedThrottle.ShouldLog())
            {
                _server.Logger.WarningSocketCloseHandlerFailed(Sid, e);
            }
        }

        if (WebSocket is { State: WebSocketState.Open } ws)
        {
            // Not awaited: a courtesy to the peer.
            _ = SendCloseFrameAsync(ws, CancellationToken.None);
        }
    }

    /// <summary>Sends the close frame. Never throws: a peer that is already gone fails the send, and nothing is left to close.</summary>
    private async Task SendCloseFrameAsync(WebSocket ws, CancellationToken ct)
    {
        try
        {
            await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, ct);
        }
        catch (Exception e)
        {
            _server.Logger.DebugSocketWebSocketEnded(Sid, e);
        }
    }

    /// <summary>Closes the session at <paramref name="endsAt"/> (UTC), when its caller's right to it ends.</summary>
    internal async Task CloseAtAsync(DateTime endsAt)
    {
        while (!IsClosed)
        {
            var left = endsAt - DateTime.UtcNow;
            if (left <= TimeSpan.Zero)
            {
                Close("session expired");
                return;
            }

            // In steps: the clock may be set meanwhile, and a wait of 50 days is refused. WaitAsync drops its timer when the
            // session closes; a timeout only means that the next step is due.
            await ((Task)_closedSignal.Task).WaitAsync(left < _endCheckInterval ? left : _endCheckInterval)
                .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private void AbortReaderLater()
    {
        try
        {
            Volatile.Read(ref _reader)?.CancelAfter(_server.Options.CloseGracePeriod);
        }
        catch (ObjectDisposedException)
        {
            // The reader ended and disposed its token source meanwhile: there is nothing left to abort.
        }
    }

    /// <summary>
    /// engine.io's heartbeat: a ping <paramref name="pingInterval"/> after the previous pong, and the session closes
    /// when no pong comes within <paramref name="pingTimeout"/> of a ping.
    /// </summary>
    internal async Task HeartbeatAsync(TimeSpan pingInterval, TimeSpan pingTimeout)
    {
        while (!IsClosed)
        {
            await Task.WhenAny(Task.Delay(pingInterval), _closedSignal.Task);
            if (IsClosed)
            {
                return;
            }

            var pong = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Volatile.Write(ref _pingSent, 0);
            Volatile.Write(ref _pendingPong, pong);
            Send(_ping);

            var answered = await Task.WhenAny(pong.Task, Task.Delay(pingTimeout), _closedSignal.Task);
            if (answered != pong.Task)
            {
                if (!IsClosed)
                {
                    Close("ping timeout");
                }
                return;
            }
        }
    }

    internal async ValueTask HandlePacketAsync(string packet)
    {
        if (packet.Length == 0)
        {
            return;
        }

        switch (packet[0])
        {
            case '1':
                Close("transport close");
                break;
            case '3':
                // Only a pong to a ping that left the queue counts, so a polling client that sends pongs without polling is
                // closed like a silent one. On a WebSocket a ping leaves the queue before the peer has read it.
                if (Volatile.Read(ref _pingSent) == 1)
                {
                    Interlocked.Exchange(ref _pendingPong, null)?.TrySetResult();
                }
                break;
            case '4':
                if (OnMessage is { } handler)
                {
                    await handler(this, packet[1..]);
                }
                break;
            // '2' from a client is not expected in v4, '5'/'6' only matter during an upgrade.
        }
    }

    // ---- polling ----------------------------------------------------------------------------------

    /// <summary>
    /// Claims the incoming side of the session for a POST whose body has been read, until <see cref="EndPost"/>. False
    /// while the packets of another POST are handled (<paramref name="overlap"/>) and once the WebSocket has it.
    /// </summary>
    internal bool TryBeginPost(out bool overlap)
    {
        var holder = Interlocked.CompareExchange(ref _inbound, InboundPost, InboundFree);
        overlap = holder == InboundPost;
        return holder == InboundFree;
    }

    internal void EndPost() => Volatile.Write(ref _inbound, InboundFree);

    /// <summary>Long-poll: waits for at least one packet, then returns everything queued, separated by 0x1E.</summary>
    internal async Task<string?> PollAsync(CancellationToken ct)
    {
        if (Interlocked.CompareExchange(ref _pollActive, 1, 0) != 0)
        {
            return null; // overlapping GET: protocol violation, caller answers 400 and closes
        }

        try
        {
            if (!await _outgoing.Reader.WaitToReadAsync(ct))
            {
                return "1"; // closed
            }

            var sb = new StringBuilder();
            while (TryDequeue(out var packet))
            {
                if (sb.Length > 0)
                {
                    sb.Append('\u001e');
                }
                sb.Append(packet.Text);
            }
            return sb.ToString();
        }
        catch (OperationCanceledException)
        {
            // The client aborted the GET; it polls again or reconnects.
            return string.Empty;
        }
        finally
        {
            Volatile.Write(ref _pollActive, 0);
        }
    }

    // ---- websocket --------------------------------------------------------------------------------

    /// <summary>Claims the session for an upgrade. False while another probe is open or after an upgrade.</summary>
    internal bool TryBeginUpgrade() =>
        !IsUpgraded && !IsClosed && Interlocked.CompareExchange(ref _upgrading, 1, 0) == 0;

    /// <summary>Gives the claim of <see cref="TryBeginUpgrade"/> back: the session may be probed again.</summary>
    internal void EndUpgrade() => Volatile.Write(ref _upgrading, 0);

    /// <summary>
    /// Answers the long poll of a session that is being upgraded with a noop, as often as the client asks again: the
    /// client sends its upgrade packet only once its last poll has returned.
    /// </summary>
    private async Task ReleasePollsAsync(CancellationToken ct)
    {
        try
        {
            while (!IsClosed && !IsUpgraded)
            {
                if (Volatile.Read(ref _pollActive) == 1 && QueuedPackets == 0)
                {
                    Send("6");
                }
                await Task.Delay(_pollReleaseInterval, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // The probe ended before the upgrade.
        }
    }

    /// <summary>Runs a WebSocket for this session until it closes. <paramref name="isUpgrade"/> is true when the
    /// session started on polling and this socket has to go through the probe first.</summary>
    internal async Task RunWebSocketAsync(WebSocket ws, bool isUpgrade, string? openPacket, CancellationToken requestAborted)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(requestAborted);
        Volatile.Write(ref _reader, linked);
        if (IsClosed)
        {
            AbortReaderLater();
        }
        var ct = linked.Token;
        Task? writer = null;
        Task? pollRelease = null;

        if (!isUpgrade)
        {
            // Before the client learns the sid: a poll or a POST with it must find the session taken by its WebSocket.
            Volatile.Write(ref _inbound, InboundWebSocket);
            WebSocket = ws;
            IsUpgraded = true;
        }
        else if (!IsClosed)
        {
            // engine.io's upgradeTimeout: a probe that does not become the transport in time is dropped.
            linked.CancelAfter(_server.Options.UpgradeTimeout);
        }

        try
        {
            if (openPacket != null)
            {
                await SendRawAsync(ws, openPacket, ct);
            }

            if (!isUpgrade)
            {
                writer = WriterLoopAsync(ws, ct);
            }

            // Every open session holds this buffer: what a client sends is short, a longer message arrives in parts.
            var buffer = new byte[512];
            using var message = new MemoryStream();
            while (ws.State == WebSocketState.Open && !IsClosed)
            {
                var result = await ws.ReceiveAsync(buffer, ct);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    break;
                }

                message.Write(buffer, 0, result.Count);
                if (message.Length > _server.Options.MaxPayload)
                {
                    break;
                }
                if (!result.EndOfMessage)
                {
                    continue;
                }

                var text = Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
                message.SetLength(0);
                if (message.Capacity > MaxKeptMessageCapacity)
                {
                    // One long message must not hold its size for the rest of the session.
                    message.Capacity = 0;
                }

                if (!IsUpgraded)
                {
                    if (text == "2probe")
                    {
                        await SendRawAsync(ws, "3probe", ct);
                        pollRelease ??= ReleasePollsAsync(ct);
                        continue;
                    }
                    if (text == "5")
                    {
                        if (Interlocked.CompareExchange(ref _inbound, InboundWebSocket, InboundFree) != InboundFree)
                        {
                            // A POST of the client is still handled: the probe is dropped, the session stays on polling.
                            break;
                        }

                        WebSocket = ws;
                        IsUpgraded = true;
                        linked.CancelAfter(Timeout.InfiniteTimeSpan);
                        if (IsClosed)
                        {
                            AbortReaderLater();
                        }
                        writer = WriterLoopAsync(ws, ct);
                        continue;
                    }

                    // Nothing else travels on a probe: the session's packets still come by polling.
                    break;
                }

                await HandlePacketAsync(text);
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException)
        {
            // The peer went away or the session was closed: the finally block ends the session.
            _server.Logger.DebugSocketWebSocketEnded(Sid, e);
        }
        catch (Exception e)
        {
            WarnWebSocketFailed(e);
        }
        finally
        {
            if (isUpgrade && !ReferenceEquals(WebSocket, ws))
            {
                // A probe that never became the transport: engine.io drops it and the session stays on polling.
                ws.Abort();
                await linked.CancelAsync();
            }
            else
            {
                Close("transport close");

                // The peer closed first: answer its close frame before the request ends and disposes the socket.
                if (ws.State == WebSocketState.CloseReceived)
                {
                    using var grace = new CancellationTokenSource(_server.Options.CloseGracePeriod);
                    await SendCloseFrameAsync(ws, grace.Token);
                }
            }

            // Both handle their own failures, so neither keeps the next step from running.
            if (pollRelease != null)
            {
                await pollRelease;
            }

            if (writer != null)
            {
                await writer;
            }

            Interlocked.CompareExchange(ref _reader, null, linked);
        }
    }

    private async Task WriterLoopAsync(WebSocket ws, CancellationToken ct)
    {
        try
        {
            while (await _outgoing.Reader.WaitToReadAsync(ct))
            {
                while (TryDequeue(out var packet))
                {
                    if (ws.State != WebSocketState.Open)
                    {
                        return;
                    }
                    await ws.SendAsync(packet.Bytes, WebSocketMessageType.Text, true, ct);
                }
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException)
        {
            // The socket failed or the session closed: either way the session ends here.
            _server.Logger.DebugSocketWebSocketEnded(Sid, e);
            Close("transport error");
        }
        catch (Exception e)
        {
            WarnWebSocketFailed(e);
            Close("transport error");
        }
    }

    private void WarnWebSocketFailed(Exception e)
    {
        if (_server.WebSocketFailedThrottle.ShouldLog())
        {
            _server.Logger.WarningSocketWebSocketFailed(Sid, e);
        }
    }

    private static Task SendRawAsync(WebSocket ws, string text, CancellationToken ct) =>
        ws.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, ct);
}

/// <summary>An Engine.IO packet with its UTF-8 bytes computed once, however many sockets it goes to.</summary>
public sealed class OutgoingPacket(string text)
{
    private byte[]? _bytes;

    public string Text { get; } = text;

    // A benign race: two writers may both encode, the result is the same.
    public ReadOnlyMemory<byte> Bytes => _bytes ??= Encoding.UTF8.GetBytes(Text);
}
