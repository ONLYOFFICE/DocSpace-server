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

namespace ASC.Data.Storage;

/// <summary>
/// The size a portal has in use, as a storage sees it while it works: the stored size as it was at the first use, plus
/// what was added through this storage since. The stored size is read once, before the first change is counted, so a
/// change this storage has written itself is not counted a second time. A caller waits for that read without holding
/// its thread: every write to a storage counts here, and a held thread per write is what a small server runs out of.
/// </summary>
internal sealed class QuotaRunningTotal(Func<Task<long>> readStored)
{
    private readonly Lazy<Task<long>> _stored = new(readStored);
    private long _added;

    public async ValueTask<long> GetAsync()
    {
        return await _stored.Value + Interlocked.Read(ref _added);
    }

    public async ValueTask AddAsync(long delta)
    {
        await _stored.Value;

        Interlocked.Add(ref _added, delta);
    }
}
