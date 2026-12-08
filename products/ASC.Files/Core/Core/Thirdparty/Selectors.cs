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

namespace ASC.Files.Core.Core.Thirdparty;

public static partial class Selectors
{
    public static Regex Pattern => PatternRegex();

    [GeneratedRegex(@"^(?'selector'.*)-(?'id'\d+)(-(?'path'.*)){0,1}$", RegexOptions.Singleline)]
    private static partial Regex PatternRegex();

    [GeneratedRegex(@"^(?'id'\d+)(-(?'path'.*)){0,1}$", RegexOptions.Singleline)]
    private static partial Regex IdAndPathRegex();

    /// <summary>
    /// Splits an id of the provider whose selector id is <paramref name="selectorId"/>, "{selectorId}-{providerId}[-{path}]",
    /// into the groups "id" and "path". Only Success and these two groups are meaningful: on success, Value and Groups[0]
    /// are the matched part after "{selectorId}-", not the whole id, and Index is selectorId.Length + 1. A final newline
    /// is left out of Value when the id has no path and kept in the path when it has one.
    /// </summary>
    public static Match MatchProviderId(string selectorId, string id)
    {
        if (!HasProviderPrefix(selectorId, id))
        {
            return Match.Empty;
        }

        var start = selectorId.Length + 1;

        return IdAndPathRegex().Match(id, start, id.Length - start);
    }

    /// <summary>
    /// Whether <paramref name="id"/> is an id of the provider whose selector id is <paramref name="selectorId"/>;
    /// the same answer as the Success of <see cref="MatchProviderId"/>, without building a Match.
    /// </summary>
    public static bool IsProviderId(string selectorId, string id)
    {
        return HasProviderPrefix(selectorId, id) && IdAndPathRegex().IsMatch(id.AsSpan(selectorId.Length + 1));
    }

    private static bool HasProviderPrefix(string selectorId, string id)
    {
        return id is not null && id.Length > selectorId.Length && id[selectorId.Length] == '-' && id.StartsWith(selectorId, StringComparison.Ordinal);
    }

    public static readonly Selector WebDav = new() { Name = "WebDav", Id = "sbox" };
    public static readonly Selector SharePoint = new() { Name = "sharepoint", Id = "spoint" };
    public static readonly Selector GoogleDrive = new() { Name = "GoogleDrive", Id = "drive" };
    public static readonly Selector Box = new() { Name = "Box", Id = "box" };
    public static readonly Selector Dropbox = new() { Name = "Dropbox", Id = "dropbox" };
    public static readonly Selector OneDrive = new() { Name = "OneDrive", Id = "onedrive" };

    public static readonly List<Selector> All = [WebDav, SharePoint, GoogleDrive, Box, Dropbox, OneDrive];
    public static readonly List<Selector> StoredCache = [GoogleDrive, Box, Dropbox, OneDrive, WebDav];
}

public class Selector
{
    public string Name { get; init; }
    public string Id { get; init; }
}