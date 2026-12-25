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

namespace ASC.Web.Files.Classes;

/// <summary>
/// A change of a room that can fail after it was stored, since a step after the write fails the call. What was stored is
/// read again, and the change counts when it is there.
/// </summary>
public static class StoredChange
{
    /// <param name="change">The change.</param>
    /// <param name="isStored">Reads whether the change is in the store, after <paramref name="change"/> failed.</param>
    /// <param name="storedAnyway">Reports the failure of a change that is in the store; the call goes on.</param>
    /// <param name="undo">
    /// Takes back what the change wrote before it failed: with true when the store says the change is not there, with false
    /// when that could not be read. The failure of the change is thrown after it.
    /// </param>
    public static async Task RunAsync(Func<Task> change, Func<Task<bool>> isStored, Action<Exception> storedAnyway, Func<bool, Task> undo = null)
    {
        try
        {
            await change();
        }
        catch (Exception e)
        {
            var stored = await ReadAsync(isStored);
            if (stored == true)
            {
                storedAnyway(e);

                return;
            }

            if (undo != null)
            {
                await undo(stored.HasValue);
            }

            throw;
        }
    }

    // null when it cannot be read: the caller gets the failure of the change, not of this read.
    private static async Task<bool?> ReadAsync(Func<Task<bool>> isStored)
    {
        try
        {
            return await isStored();
        }
        catch (Exception)
        {
            return null;
        }
    }
}
