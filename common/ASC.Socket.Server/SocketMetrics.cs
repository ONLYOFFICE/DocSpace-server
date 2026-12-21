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
/// The numbers the Socket.IO server reports to OpenTelemetry.
/// </summary>
public sealed class SocketMetrics
{
    private readonly Meter _meter;
    private readonly Histogram<double> _handshakes;
    private readonly Counter<long> _closed;
    private readonly Counter<long> _sent;
    private readonly Counter<long> _received;

    public SocketMetrics(IMeterFactory meterFactory)
    {
        _meter = meterFactory.Create(SocketTelemetry.Name);
        _handshakes = _meter.CreateHistogram("docspace.socket.handshake.duration", "s", "How long the check of who opens a session took, by its result.", advice: new InstrumentAdvice<double>
        {
            HistogramBucketBoundaries = [0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10]
        });
        _closed = _meter.CreateCounter<long>("docspace.socket.closed", "{connection}", "Sessions closed, by reason.");
        _sent = _meter.CreateCounter<long>("docspace.socket.events.sent", "{event}", "Events queued for the sockets of a room, one per socket.");
        _received = _meter.CreateCounter<long>("docspace.socket.events.received", "{event}", "Events received from clients.");
    }

    /// <summary>Reports the open sessions, the rooms and the packets that wait in <paramref name="server"/>.</summary>
    internal void Observe(SocketIoServer server)
    {
        _meter.CreateObservableUpDownCounter("docspace.socket.connections", () =>
        {
            var webSockets = server.Engine.Connections.Count(connection => connection.IsUpgraded);
            return new[]
            {
                new Measurement<int>(webSockets, new KeyValuePair<string, object?>("transport", "websocket")),
                new Measurement<int>(Math.Max(0, server.Engine.ConnectionCount - webSockets), new KeyValuePair<string, object?>("transport", "polling"))
            };
        }, "{connection}", "Open sessions, by transport.");
        _meter.CreateObservableUpDownCounter("docspace.socket.rooms", () => server.RoomCount, "{room}", "Rooms with at least one socket.");
        _meter.CreateObservableUpDownCounter("docspace.socket.packets.queued", () => server.Engine.Connections.Sum(connection => (long)connection.QueuedPackets), "{packet}", "Packets that wait to be sent: they grow when clients do not read.");
    }

    internal void Handshake(TimeSpan duration, string result) =>
        _handshakes.Record(duration.TotalSeconds, new KeyValuePair<string, object?>("result", result));

    internal void Closed(string reason) => _closed.Add(1, new KeyValuePair<string, object?>("reason", reason));

    internal void Sent(int sockets) => _sent.Add(sockets);

    internal void Received() => _received.Add(1);
}
