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
/// The order of a change of the recovery key made under its lock: the change, then the record and the announcement
/// of a change that was stored, then the release of the lock. A release that fails is reported and not thrown: the
/// change is stored and recorded by then, and the lock expires by itself (the Redis lock stops its extension before
/// it asks for the release). A failure of the change keeps its exception and records nothing.
/// </summary>
public static class RecoveryKeyChangeOrder
{
    /// <param name="handle">The lock taken for the change, or null when none was taken.</param>
    /// <param name="change">The change: its result and whether it stored anything.</param>
    /// <param name="afterChange">The record and the announcement, run only when <paramref name="change"/> stored something.</param>
    /// <param name="releaseFailed">Reports a release that failed.</param>
    public static async Task<T> RunAsync<T>(
        IDistributedLockHandle handle,
        Func<Task<(T Result, bool Changed)>> change,
        Func<T, Task> afterChange,
        Action<Exception> releaseFailed)
    {
        try
        {
            var (result, changed) = await change();

            if (changed && afterChange != null)
            {
                await afterChange(result);
            }

            return result;
        }
        finally
        {
            if (handle != null)
            {
                try
                {
                    await handle.ReleaseAsync();
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    releaseFailed(exception);
                }
            }
        }
    }
}
