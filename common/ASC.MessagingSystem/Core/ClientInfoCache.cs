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

namespace ASC.MessagingSystem;

/// <summary>
/// The browser and platform texts of the User-Agent headers the audit and login events of a portal came with, kept
/// in the memory of the process, so that events with a header already seen are not parsed again. A header longer than
/// <see cref="MaxCachedLength"/> is parsed on every event and not kept.
/// </summary>
[Singleton]
public class ClientInfoCache(IFusionCacheProvider cacheProvider)
{
    /// <summary>The longest header that is kept, in characters.</summary>
    public const int MaxCachedLength = 256;

    private static readonly TimeSpan _duration = TimeSpan.FromMinutes(2);

    private readonly IFusionCache _cache = cacheProvider.GetMemoryCache();

    /// <summary>
    /// Fills the browser and the platform of the message from its User-Agent header.
    /// </summary>
    public void AddInfoMessage(EventMessage message)
    {
        var uaHeader = message.UaHeader;

        if (uaHeader.Length > MaxCachedLength)
        {
            Fill(message, Parse(uaHeader));
            return;
        }

        var key = GetCacheKey(message.TenantId, uaHeader);
        var cached = _cache.TryGet<ClientInfoTexts>(key);

        if (cached.HasValue)
        {
            Fill(message, cached.Value);
            return;
        }

        var texts = Parse(uaHeader);
        _cache.Set(key, texts, _duration);
        Fill(message, texts);
    }

    public static string GetCacheKey(int tenantId, string uaHeader)
    {
        return tenantId + "clientinfo" + uaHeader;
    }

    private static ClientInfoTexts Parse(string uaHeader)
    {
        var clientInfo = MessageSettings.GetClientInfo(uaHeader);

        return clientInfo == null ? null : new ClientInfoTexts(MessageSettings.GetBrowser(clientInfo), MessageSettings.GetPlatformAndDevice(clientInfo));
    }

    private static void Fill(EventMessage message, ClientInfoTexts texts)
    {
        if (texts != null)
        {
            message.Browser = texts.Browser;
            message.Platform = texts.Platform;
        }
    }
}

public sealed record ClientInfoTexts(string Browser, string Platform);
