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
/// The wraps one call stores for the recovery key. The lock of the key is taken and the key is read with the first wrap,
/// and the lock is held until the call is done with its wraps, so a call that stores many takes it once. A change of the
/// key waits for the call, and no wrap is stored under a key that was changed before it. A lock that was not taken fails
/// every wrap of the call, which waits for it once. A key that was not read fails its wrap alone: the next one tries again.
/// A release that fails is reported and not thrown, as in <see cref="RecoveryKeyChangeOrder"/>.
/// </summary>
/// <param name="takeLock">Takes the lock of the key.</param>
/// <param name="readKey">Reads the key as stored.</param>
/// <param name="releaseFailed">Reports a release that failed.</param>
public sealed class RecoveryKeyWraps(Func<Task<IDistributedLockHandle>> takeLock, Func<Task<RecoveryKeySettings>> readKey, Action<Exception> releaseFailed) : IAsyncDisposable
{
    private IDistributedLockHandle _handle;
    private ExceptionDispatchInfo _lockFailure;
    private RecoveryKeySettings _key;
    private bool _keyRead;

    /// <summary>
    /// Stores a wrap for the key <paramref name="keyId"/> with <paramref name="store"/> if that key is the active key of
    /// the portal as stored. Returns what <paramref name="store"/> returned, or null when the key is another one now.
    /// </summary>
    public async Task<bool?> StoreAsync(Guid keyId, Func<Task<bool>> store)
    {
        _lockFailure?.Throw();
        try
        {
            _handle ??= await takeLock();
        }
        catch (Exception exception)
        {
            _lockFailure = ExceptionDispatchInfo.Capture(exception);
            throw;
        }

        if (!_keyRead)
        {
            _key = await readKey();
            _keyRead = true;
        }

        return _key is { State: RecoveryKeyState.Active } && _key.Id == keyId ? await store() : null;
    }

    public async ValueTask DisposeAsync()
    {
        if (_handle == null)
        {
            return;
        }

        try
        {
            await _handle.ReleaseAsync();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            releaseFailed(exception);
        }
    }
}
