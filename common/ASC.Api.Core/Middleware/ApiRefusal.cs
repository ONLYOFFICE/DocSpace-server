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


namespace ASC.Api.Core.Middleware;

/// <summary>
/// The status and the message of a refusal of the caller's request (a 4xx) for the exceptions listed in
/// <see cref="Of"/>, as <see cref="CustomExceptionHandler"/> answers them, for a route that reports the refusal of one
/// item of a list instead of failing the whole call.
/// </summary>
public static class ApiRefusal
{
    /// <summary>
    /// The refusal for the exceptions of this table, or null for any other exception, which the route reports as a
    /// failure of the item. An exception the handler maps by other means (a lock that was not taken, a limit of wrong
    /// attempts) is not in the table.
    /// </summary>
    public static (int Status, string Message)? Of(Exception exception) => exception switch
    {
        ItemNotFoundException or FileNotFoundException or DirectoryNotFoundException => ((int)HttpStatusCode.NotFound, exception.Message),
        ArgumentException => ((int)HttpStatusCode.BadRequest, exception.Message),
        SecurityException or AuthorizingException or UnauthorizedAccessException => ((int)HttpStatusCode.Forbidden, "Access denied"),
        InvalidOperationException => ((int)HttpStatusCode.Forbidden, exception.Message),
        CustomHttpException { StatusCode: >= 400 and < 500 } http => (http.StatusCode, http.Message),
        _ => null
    };
}
