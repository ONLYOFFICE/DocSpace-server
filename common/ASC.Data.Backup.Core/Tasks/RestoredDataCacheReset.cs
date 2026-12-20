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

namespace ASC.Data.Backup.Tasks;

/// <summary>
/// The reset of what the processes keep in memory about the data a restore writes. The restore task calls
/// <see cref="ResetAsync"/> where its data is in place; a restore that fails or is cancelled after
/// <see cref="MarkDataWritten"/> gets one more reset before its exception goes on, so the processes do not keep what
/// they read before or during the write. A reset that fails on that path goes to <paramref name="onFailure"/> and
/// does not replace the exception of the restore. A restore that fails before it wrote anything resets nothing.
/// </summary>
internal sealed class RestoredDataCacheReset(Func<Task> reset, Action<Exception> onFailure)
{
    private bool _dataWritten;

    /// <summary>Called before the first write of the restore.</summary>
    public void MarkDataWritten()
    {
        _dataWritten = true;
    }

    public Task ResetAsync()
    {
        return reset();
    }

    public async Task RunAsync(Func<Task> restore)
    {
        try
        {
            await restore();
        }
        catch when (_dataWritten)
        {
            try
            {
                await reset();
            }
            catch (Exception e)
            {
                onFailure(e);
            }

            throw;
        }
    }
}
