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

internal static partial class SocketLogger
{
    [LoggerMessage(LogLevel.Warning, "{key} is not an IP address: '{address}'. The session IDs carry no node mark, so a proxy cannot route long polling by it")]
    public static partial void WarningSocketNodeAddressInvalid(this ILogger<SocketHost> logger, string key, string address);

    [LoggerMessage(LogLevel.Debug, "Socket {socketId} connected: user {userId}, tenant {tenantId}")]
    public static partial void DebugSocketConnected(this ILogger<SocketHost> logger, string socketId, string userId, int tenantId);

    [LoggerMessage(LogLevel.Debug, "Socket {socketId} disconnected: {reason}")]
    public static partial void DebugSocketDisconnected(this ILogger<SocketHost> logger, string socketId, string reason);

    [LoggerMessage(LogLevel.Debug, "Socket handshake: the Authorization header holds no OAuth token that opens a socket")]
    public static partial void DebugSocketTokenRefused(this ILogger<SocketHandshakeAuthenticator> logger);

    [LoggerMessage(LogLevel.Debug, "Socket handshake: the OAuth token is not valid")]
    public static partial void DebugSocketTokenInvalid(this ILogger<SocketHandshakeAuthenticator> logger, Exception exception);

    [LoggerMessage(LogLevel.Debug, "Socket handshake: the address belongs to no portal")]
    public static partial void DebugSocketTenantNotFound(this ILogger<SocketHandshakeAuthenticator> logger);

    [LoggerMessage(LogLevel.Debug, "Socket handshake: a global filter of the API refused it ({statusCode})")]
    public static partial void DebugSocketFilterRefused(this ILogger<SocketHandshakeAuthenticator> logger, int? statusCode);

    [LoggerMessage(LogLevel.Debug, "Socket handshake: the auth cookie does not authenticate")]
    public static partial void DebugSocketCookieRefused(this ILogger<SocketHandshakeAuthenticator> logger);

    [LoggerMessage(LogLevel.Debug, "Socket handshake: the share key is not valid ({status})")]
    public static partial void DebugSocketShareRefused(this ILogger<SocketHandshakeAuthenticator> logger, Status status);

    [LoggerMessage(LogLevel.Warning, "Socket handshake: the caller could not be checked; further failures within a minute are not logged")]
    public static partial void WarningSocketAuthenticationFailed(this ILogger<SocketHandshakeAuthenticator> logger, Exception exception);
}
