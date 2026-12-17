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

namespace ASC.Common.Utils;

/// <summary>
/// Lets one warning through per interval, for a condition that lasts (a dependency that stays down, a hub that keeps
/// refusing): the first occurrence is logged, the repeats within the interval are not. Per instance, so per process
/// when the instance is a static or a singleton.
/// </summary>
public sealed class WarningThrottle(TimeSpan interval)
{
    /// <summary>The interval of a throttle created without one: a minute.</summary>
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromMinutes(1);

    public WarningThrottle() : this(DefaultInterval)
    {
    }

    private long _last = long.MinValue;

    /// <summary>Whether a warning at <see cref="Environment.TickCount64"/> is to be logged.</summary>
    public bool ShouldLog() => ShouldLog(Environment.TickCount64);

    /// <summary>Whether a warning at <paramref name="nowMilliseconds"/> (a monotonic clock) is to be logged.</summary>
    public bool ShouldLog(long nowMilliseconds)
    {
        var last = Interlocked.Read(ref _last);
        if (last != long.MinValue && nowMilliseconds - last < (long)interval.TotalMilliseconds)
        {
            return false;
        }

        // Of two callers at the same moment, one logs.
        return Interlocked.CompareExchange(ref _last, nowMilliseconds, last) == last;
    }
}
