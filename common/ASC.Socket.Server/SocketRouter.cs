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

/// <summary>One event for one room, as it travels between the nodes that serve sockets.</summary>
/// <param name="Room">The room the event goes to.</param>
/// <param name="EventArray">The Socket.IO event as the JSON array <c>["event", ...args]</c>.</param>
/// <param name="ExceptSocketId">A socket that must not get it (the sender of a client event), or null.</param>
/// <param name="Disconnect">Disconnects the sockets of the room instead of sending them an event.</param>
public sealed record SocketBroadcast(string Room, string EventArray, string? ExceptSocketId, bool Disconnect = false);

/// <summary>
/// Carries broadcasts to the other nodes that serve sockets, as the Redis adapter of socket.io does. A node delivers
/// to its own sockets itself; <see cref="Publish"/> is for the others only.
/// </summary>
public interface ISocketBackplane
{
    void Publish(SocketBroadcast broadcast);
}

/// <summary>
/// Sends events to rooms: to the sockets of this node at once, and through the backplane, when there is one, to the
/// sockets of the other nodes.
/// </summary>
public sealed class SocketRouter(SocketIoServer server, ISocketBackplane? backplane)
{
    public SocketIoServer Server { get; } = server;

    /// <summary>Sends to every socket of the room, on every node. Returns how many sockets of this node got it.</summary>
    public int Emit(string room, string eventArray, string? exceptSocketId = null)
    {
        var sent = Server.EmitArray(room, eventArray, exceptSocketId);
        backplane?.Publish(new SocketBroadcast(room, eventArray, exceptSocketId));
        return sent;
    }

    /// <summary>
    /// Disconnects every socket of the room, on every node (<c>io.in(room).disconnectSockets()</c>). Returns how many
    /// sockets of this node were disconnected.
    /// </summary>
    public int DisconnectSockets(string room)
    {
        var disconnected = Server.DisconnectRoom(room);
        backplane?.Publish(new SocketBroadcast(room, "", null, Disconnect: true));
        return disconnected;
    }

    /// <summary>Delivers a broadcast another node published.</summary>
    public int Deliver(SocketBroadcast broadcast) => broadcast.Disconnect
        ? Server.DisconnectRoom(broadcast.Room)
        : Server.EmitArray(broadcast.Room, broadcast.EventArray, broadcast.ExceptSocketId);

    /// <summary>Builds <c>["event"]</c> or <c>["event", arg]</c>.</summary>
    public static string EventArray(string eventName, Action<Utf8JsonWriter>? writeArgument = null)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>(128);
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = _encoder }))
        {
            writer.WriteStartArray();
            writer.WriteStringValue(eventName);
            writeArgument?.Invoke(writer);
            writer.WriteEndArray();
        }
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    // JSON.stringify escapes only what JSON requires; the default encoder of System.Text.Json also escapes HTML
    // characters and every non-ASCII one. Both are valid JSON for the client, this one is closer and shorter.
    private static readonly System.Text.Encodings.Web.JavaScriptEncoder _encoder =
        System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
}
