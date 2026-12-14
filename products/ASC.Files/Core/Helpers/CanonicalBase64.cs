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

namespace ASC.Files.Core.Helpers;

/// <summary>
/// Base64 in its one canonical spelling: padded, without white space, and the bits after the last byte zero. A value
/// that decodes to the same bytes in another spelling is refused, since such values are stored and compared as sent.
/// </summary>
public static class CanonicalBase64
{
    /// <summary>Whether <paramref name="value"/> is the canonical base64 of exactly <paramref name="length"/> bytes.</summary>
    public static bool Is(string value, int length) => TryDecode(value, length, length, out _);

    /// <summary>
    /// Decodes <paramref name="value"/> when it is the canonical base64 of <paramref name="minLength"/> to
    /// <paramref name="maxLength"/> bytes; <paramref name="bytes"/> then holds them, and nothing is decoded otherwise.
    /// </summary>
    public static bool TryDecode(string value, int minLength, int maxLength, out byte[] bytes)
    {
        bytes = null;
        if (string.IsNullOrEmpty(value) || value.Length > (maxLength + 2) / 3 * 4)
        {
            return false;
        }

        var buffer = new byte[maxLength + 3];

        // Convert skips white space, so the bytes are encoded again and compared.
        if (!Convert.TryFromBase64String(value, buffer, out var written) || written < minLength || written > maxLength ||
            Convert.ToBase64String(buffer, 0, written) != value)
        {
            return false;
        }

        bytes = buffer[..written];

        return true;
    }
}
