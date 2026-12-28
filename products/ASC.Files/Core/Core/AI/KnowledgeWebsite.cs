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

namespace ASC.Files.Core.Core.AI;

/// <summary>
/// A website of a Knowledge room. <see cref="Title"/> is the title of the page the last completed indexing read, in a
/// duplicate of the room the one of the original until then, and the address while there is none.
/// </summary>
public record KnowledgeWebsite(int Id, int RoomId, string Url, string Title, Guid CreateBy, DateTime CreateOn, VectorizationStatus VectorizationStatus)
{
    public const int MaxUrlLength = DbFilesKnowledgeWebsiteExtension.UrlMaxLength;
    public const int MaxTitleLength = DbFilesKnowledgeWebsiteExtension.TitleMaxLength;

    /// <summary>
    /// The address as it is stored: the value without its surrounding spaces, when that is an absolute <c>http</c> or
    /// <c>https</c> URL with a host, no user name, no space or control character, and at most
    /// <see cref="MaxUrlLength"/> characters; otherwise null.
    /// </summary>
    public static string NormalizeUrl(string url)
    {
        var trimmed = url?.Trim();

        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxUrlLength)
        {
            return null;
        }

        if (trimmed.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)) ||
            !Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps ||
            string.IsNullOrEmpty(uri.Host) ||
            !string.IsNullOrEmpty(uri.UserInfo))
        {
            return null;
        }

        return trimmed;
    }

    /// <summary>
    /// The page title as it is stored: without its surrounding spaces, cut to <see cref="MaxTitleLength"/> characters
    /// and never inside a surrogate pair; null for a blank one.
    /// </summary>
    public static string NormalizeTitle(string title)
    {
        var trimmed = title?.Trim();

        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (trimmed.Length <= MaxTitleLength)
        {
            return trimmed;
        }

        var length = char.IsHighSurrogate(trimmed[MaxTitleLength - 1]) ? MaxTitleLength - 1 : MaxTitleLength;

        return trimmed[..length];
    }
}
