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

namespace ASC.Files.Core.Helpers;

/// <summary>
/// Lets the first caller of a key make a read whose answer may serve the callers that ask at the same time: they wait
/// until it has finished and look for the answer where the first one keeps it.
/// </summary>
internal sealed class FirstReads<TKey> where TKey : notnull
{
    private readonly ConcurrentDictionary<TKey, TaskCompletionSource> _reads = new();

    /// <summary>
    /// Gives the first caller of the key its turn at once and every later one after that turn was disposed. Only the
    /// first turn is waited for, so the callers that found no answer after it read side by side.
    /// </summary>
    public async ValueTask<Turn> EnterAsync(TKey key)
    {
        var own = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = _reads.GetOrAdd(key, own);

        if (first == own)
        {
            return new Turn(own);
        }

        await first.Task;

        return new Turn(null);
    }

    /// <summary>The turn of a caller. Disposing the first one lets the others go on, also when its read failed.</summary>
    internal readonly struct Turn(TaskCompletionSource own) : IDisposable
    {
        private readonly bool _entered = true;

        /// <summary>Whether the caller came after the first one, whose answer may be there now.</summary>
        public bool Waited => _entered && own == null;

        public void Dispose()
        {
            own?.TrySetResult();
        }
    }
}
