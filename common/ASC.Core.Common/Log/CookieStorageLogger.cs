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
internal static partial class CookieStorageLogger
{
    // The value of an auth cookie is never logged: it opens the session.
    [LoggerMessage(LogLevel.Error, "Authenticate error: tenant {tenant}, userid {userid}, indexTenant {indexTenant}, expire {expire}, loginEvent {loginEvent}")]
    public static partial void AuthenticateError(this ILogger<CookieStorage> logger, int tenant, Guid userId, int indexTenant, string expire, int loginEvent, Exception exception);

    [LoggerMessage(LogLevel.Debug, "The authentication cookie was refused: it was not issued by this installation in the current format")]
    public static partial void DebugCookieRefused(this ILogger<CookieStorage> logger);

    [LoggerMessage(LogLevel.Error, "Failed to get login event ID from cookie: loginEvent {loginEventId}")]
    public static partial void ErrorLoginEvent(this ILogger<CookieStorage> logger, int loginEventId, Exception exception);
}