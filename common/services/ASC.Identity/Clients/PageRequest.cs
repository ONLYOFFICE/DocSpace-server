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

namespace ASC.Identity.Clients;

/// <summary>Reads the paging parameters of a list as the query string carries them.</summary>
public static class PageRequest
{
    public const int MinLimit = 1;
    public const int MaxLimit = 50;

    /// <param name="value">The <c>limit</c> parameter as sent.</param>
    /// <param name="defaultLimit">The page size of a request without one; null when the parameter is required.</param>
    public static int Limit(string value, int? defaultLimit = null)
    {
        if (string.IsNullOrEmpty(value))
        {
            return defaultLimit ?? throw IdentityProblemException.BadRequest("Required request parameter 'limit' for method parameter type int is not present");
        }

        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var limit))
        {
            throw InvalidValue("limit");
        }

        return limit switch
        {
            < MinLimit => throw OutOfRange("limit must be at least 1"),
            > MaxLimit => throw OutOfRange("limit must be at most 50"),
            _ => limit
        };
    }

    /// <summary>A moment of the previous page as UTC; null when the parameter was not sent.</summary>
    public static DateTime? Moment(string value, string name)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var moment)
            ? moment.UtcDateTime
            : throw InvalidValue(name);
    }

    private static IdentityProblemException InvalidValue(string name)
    {
        return IdentityProblemException.BadRequest($"Invalid value for parameter '{name}'");
    }

    private static IdentityProblemException OutOfRange(string message)
    {
        return IdentityProblemException.Invalid([new FieldErrorDto { Field = "limit", Code = ClientValidator.ErrorName, Message = message }]);
    }
}
