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

namespace ASC.Common.Threading.HeartBeat.InMemoryHeartBeat;

internal static class InMemoryHeartBeatStore
{
    private static readonly ConcurrentDictionary<string, long> _keys = new();
    private static readonly ConcurrentDictionary<string, Guid> _owners = new();

    public static bool TryAdd(string key, TimeSpan timeout, Guid owner = default)
    {
        var expiresAt = timeout > TimeSpan.Zero
            ? Environment.TickCount64 + (long)timeout.TotalMilliseconds
            : long.MaxValue;

        if (!_keys.TryAdd(key, expiresAt))
        {
            return false;
        }

        _owners[key] = owner;

        return true;
    }

    /// <summary>Whether the key is alive and was added last with this owner.</summary>
    public static bool IsHeldBy(string key, Guid owner)
    {
        return Contains(key) && _owners.TryGetValue(key, out var current) && current == owner;
    }

    public static bool Contains(string key)
    {
        if (!_keys.TryGetValue(key, out var expiresAt))
        {
            return false;
        }

        if (Environment.TickCount64 <= expiresAt)
        {
            return true;
        }

        Remove(key);

        return false;
    }

    public static void Extend(string key, TimeSpan timeout)
    {
        if (_keys.ContainsKey(key))
        {
            _keys[key] = Environment.TickCount64 + (long)timeout.TotalMilliseconds;
        }
    }

    /// <summary>Removes the key when it is this owner's, as the Redis heartbeat releases its lock by its id only.</summary>
    public static void Remove(string key, Guid owner)
    {
        if (_owners.TryGetValue(key, out var current) && current == owner)
        {
            Remove(key);
        }
    }

    public static void Remove(string key)
    {
        _keys.TryRemove(key, out _);
        _owners.TryRemove(key, out _);
    }
}
