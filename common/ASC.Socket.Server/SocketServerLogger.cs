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

internal static partial class SocketServerLogger
{
    [LoggerMessage(LogLevel.Debug, "Socket.IO {sid}: the WebSocket ended")]
    public static partial void DebugSocketWebSocketEnded(this ILogger logger, string sid, Exception exception);

    [LoggerMessage(LogLevel.Debug, "Socket.IO {sid}: a packet could not be parsed, the connection is closed")]
    public static partial void DebugSocketParseError(this ILogger logger, string sid, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Socket.IO {sid}: the client does not read, {packets} packets of {characters} characters wait to be sent, the connection is closed; further cases within a minute are not logged")]
    public static partial void WarningSocketQueueFull(this ILogger logger, string sid, int packets, long characters);

    [LoggerMessage(LogLevel.Warning, "Socket.IO {sid}: a room was not joined, the socket is in {rooms} rooms and the name has {length} characters; further cases within a minute are not logged")]
    public static partial void WarningSocketRoomLimit(this ILogger logger, string sid, int rooms, int length);

    [LoggerMessage(LogLevel.Warning, "Socket.IO {sid}: an event handler failed; further failures within a minute are not logged")]
    public static partial void WarningSocketHandlerFailed(this ILogger logger, string sid, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Socket.IO {sid}: authentication failed; further failures within a minute are not logged")]
    public static partial void WarningSocketAuthenticateFailed(this ILogger logger, string sid, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Socket.IO {sid}: the WebSocket failed in an unexpected way; further failures within a minute are not logged")]
    public static partial void WarningSocketWebSocketFailed(this ILogger logger, string sid, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Socket.IO {sid}: the close handler failed; further failures within a minute are not logged")]
    public static partial void WarningSocketCloseHandlerFailed(this ILogger logger, string sid, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Socket.IO {sid}: the services of the request that opened the WebSocket could not be released; further cases within a minute are not logged")]
    public static partial void WarningSocketRequestServicesNotReleased(this ILogger logger, string sid, Exception exception);
}
