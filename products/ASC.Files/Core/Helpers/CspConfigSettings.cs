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

namespace ASC.Web.Api.Core;

[Singleton]
public class CspConfigSettings(IConfiguration configuration, ILogger<CspConfigSettings> logger, IFusionCacheProvider cacheProvider)
{
    private readonly IFusionCache _cache = cacheProvider.GetMemoryCache();

    // how long a bound section stays in the memory cache; a reload of the configuration replaces it sooner
    private static readonly TimeSpan _sectionExpiration = TimeSpan.FromHours(1);

    // bytes of the Content-Security-Policy header the portal serves: 1024 (1 KB) to 65536 (64 KB), 15360 (15 KB) when
    // not set or 0; a negative value is raised to 1024
    public int MaxSize { get; } = ReadMaxSize(configuration, logger);

    // the sections the header is built from; a section that is not listed is bound on every call
    private static readonly string[] _sectionKeys = ["csp:default", "csp:firebase", "csp:zendesk", "csp:oform", "csp:websearch", "csp:analytics", "csp:captcha"];

    /// <summary>
    /// The lists of a <c>csp:*</c> section. A listed section is bound once per loaded configuration, kept in the
    /// memory cache of the process, and bound again after the configuration is reloaded or the entry expires, so an
    /// edited file is followed as it was when every header bound it.
    /// </summary>
    /// <returns>A copy the caller may change; null when the configuration has no such section.</returns>
    public CspOptions GetOptions(string key)
    {
        if (Array.IndexOf(_sectionKeys, key) < 0)
        {
            return configuration.GetSection(key).Get<CspOptions>();
        }

        var cacheKey = GetSectionCacheKey(key);
        var bound = _cache.GetOrSet(cacheKey, _ => Bind(key), _sectionExpiration);
        if (bound.ReloadToken.HasChanged)
        {
            bound = Bind(key);
            _cache.Set(cacheKey, bound, _sectionExpiration);
        }

        return bound.Options?.Copy();
    }

    /// <summary>
    /// The key of a bound section in the memory cache: one value per installation, so the tenant part is -1.
    /// </summary>
    internal static string GetSectionCacheKey(string key)
    {
        return "-1" + "cspsection" + key;
    }

    private BoundSection Bind(string key)
    {
        // The token is taken before the section is read: after a reload in between it says "changed", and the
        // next call binds the section again.
        var reloadToken = configuration.GetReloadToken();

        return new BoundSection(reloadToken, configuration.GetSection(key).Get<CspOptions>());
    }

    private sealed record BoundSection(IChangeToken ReloadToken, CspOptions Options);

    private static int ReadMaxSize(IConfiguration configuration, ILogger logger)
    {
        const string key = "csp:default:maxSize";
        const int defaultMaxSize = 15 * 1024;

        if (int.TryParse(configuration[key], NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value == 0)
        {
            logger.WarningZeroReadAsDefault(key);

            return defaultMaxSize;
        }

        return configuration.ReadInt(key, defaultMaxSize, 1024, 64 * 1024, logger);
    }
}
