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
/// The spans of the Socket.IO server: the handshake check, each event of a client and each broadcast to a room. The
/// span of a WebSocket request itself ends, and is exported, only when the session closes.
/// </summary>
public static class SocketTelemetry
{
    /// <summary>The name of the activity source and of the meter (<see cref="SocketMetrics"/>).</summary>
    public const string Name = "ASC.Socket.Server";

    internal static readonly ActivitySource Source = new(Name);

    /// <summary>
    /// Starts a trace of its own for an event of a client, linked to the request of the session: as a part of that
    /// request it would belong to one trace that grows for as long as the session lives.
    /// </summary>
    internal static ClientEvent StartClientEvent(string eventName, string socketId) => new(eventName, socketId);

    internal static Activity? StartBroadcast(string eventName, string room)
    {
        if (!Source.HasListeners())
        {
            return null;
        }

        return Source.StartActivity("socket broadcast " + eventName, ActivityKind.Producer)
            ?.SetTag("docspace.socket.event", eventName)
            .SetTag("docspace.socket.room", room);
    }

    /// <summary>The event of a ready array <c>["event", ...args]</c>.</summary>
    internal static string EventName(string eventArray)
    {
        var end = eventArray.Length > 2 ? eventArray.IndexOf('"', 2) : -1;
        return end < 0 ? "" : eventArray[2..end];
    }

    internal readonly struct ClientEvent : IDisposable
    {
        private readonly Activity? _request;
        private readonly Activity? _activity;

        public ClientEvent(string eventName, string socketId)
        {
            if (!Source.HasListeners())
            {
                return;
            }

            _request = Activity.Current;
            Activity.Current = null;
            _activity = Source.StartActivity("socket event " + eventName, ActivityKind.Consumer, default(ActivityContext), links: _request is null ? null : [new ActivityLink(_request.Context)])
                ?.SetTag("docspace.socket.event", eventName)
                .SetTag("docspace.socket.id", socketId);
            if (_activity is null)
            {
                Activity.Current = _request;
            }
        }

        public void Dispose()
        {
            if (_activity is not null)
            {
                _activity.Dispose();
                Activity.Current = _request;
            }
        }
    }
}
