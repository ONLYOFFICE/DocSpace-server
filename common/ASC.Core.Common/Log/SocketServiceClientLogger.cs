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

namespace ASC.Core.Common.Log;
internal static partial class SocketServiceClientLogger
{
    [LoggerMessage(LogLevel.Debug, "Method:{method}, Data:{data}")]
    public static partial void DebugMakeRequest(this ILogger<SocketServiceClient> logger, string method, string data);

    [LoggerMessage(LogLevel.Error, "Service Error")]
    public static partial void ErrorService(this ILogger<SocketServiceClient> logger, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The socket hub of this process has no method {hub}/{method}; the event is dropped")]
    public static partial void WarningUnknownSocketMethod(this ILogger<SocketServiceClient> logger, string hub, string method);

    [LoggerMessage(LogLevel.Warning, "{limit} socket events wait to be published to the other processes, further ones are dropped; further drops within a minute are not logged")]
    public static partial void WarningSocketEventsDropped(this ILogger<SocketServiceClient> logger, int limit);

    [LoggerMessage(LogLevel.Warning, "A socket event or broadcast could not be published to the other processes; further failures within a minute are not logged")]
    public static partial void WarningSocketPublishFailed(this ILogger<SocketCluster> logger, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The socket channel between the processes could not be subscribed to, the next attempt follows; further failures within a minute are not logged")]
    public static partial void WarningSocketSubscribeFailed(this ILogger<SocketCluster> logger, Exception exception);

    [LoggerMessage(LogLevel.Error, "A socket message of another process could not be handled")]
    public static partial void ErrorSocketMessage(this ILogger<SocketCluster> logger, Exception exception);
}
