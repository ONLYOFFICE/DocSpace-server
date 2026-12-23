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

namespace ASC.Core.Billing;

/// <summary>
/// Entry options of a price kept in the cache: long in the distributed level, short in the memory of a process, so
/// that a price removed from the distributed level reaches every process within the short time.
/// </summary>
public static class PriceCacheOptions
{
    /// <summary>
    /// Sets <paramref name="duration"/> for the entry and, when the cache has a distributed level,
    /// <paramref name="memoryDuration"/> for its copy in the memory of the process. A cache without that level (a
    /// host without Redis) keeps the price only in the memory, so the copy lives the whole
    /// <paramref name="duration"/> there: with the short one the source of the prices would be asked each time it ends.
    /// </summary>
    public static void Apply(FusionCacheEntryOptions options, bool hasDistributedLevel, TimeSpan duration, TimeSpan memoryDuration)
    {
        options.SetDuration(duration);

        if (hasDistributedLevel)
        {
            options.SetMemoryCacheDuration(memoryDuration);
        }
    }
}
