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
/// and both serve the next wraps, so a call that stores many does not take it for each. A wrap that ends when the lock was
/// held for <see cref="HoldLimit"/> releases it, and the next one takes it and reads the key again; a call that goes on
/// with other files asks for the same after each (<see cref="ReleaseAtLimitAsync"/>). So a change of the key waits for
/// that long and one file more, not for the call. No wrap is stored under a key that was changed before it. A
/// lock that was not taken fails every later wrap of the call. A key that was not read fails its wrap alone: the next one
/// tries again.
/// A release that fails is reported and not thrown, as in <see cref="RecoveryKeyChangeOrder"/>.
/// </summary>
/// <param name="takeLock">Takes the lock of the key.</param>
/// <param name="readKey">Reads the key as stored.</param>
/// <param name="releaseFailed">Reports a release that failed.</param>
/// <param name="timeProvider">Measures how long the lock is held; the system clock when unset.</param>
public sealed class RecoveryKeyWraps(Func<Task<IDistributedLockHandle>> takeLock, Func<Task<RecoveryKeySettings>> readKey, Action<Exception> releaseFailed, TimeProvider timeProvider = null) : IAsyncDisposable
{
    /// <summary>How long one call may keep a change of the key waiting before it lets it in between two wraps.</summary>
    public static readonly TimeSpan HoldLimit = TimeSpan.FromSeconds(5);

    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;
    private IDistributedLockHandle _handle;
    private long _takenAt;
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
            if (_handle == null)
            {
                _handle = await takeLock();
                _takenAt = _time.GetTimestamp();
            }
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

        if (_key is not { State: RecoveryKeyState.Active } || _key.Id != keyId)
        {
            return null;
        }

        try
        {
            return await store();
        }
        finally
        {
            await ReleaseAtLimitAsync();
        }
    }

    /// <summary>
    /// Releases the lock when it was held for <see cref="HoldLimit"/>; a later wrap takes it again. For a call that goes on
    /// with work that stores no wrap.
    /// </summary>
    public async ValueTask ReleaseAtLimitAsync()
    {
        if (_handle != null && _time.GetElapsedTime(_takenAt) >= HoldLimit)
        {
            await DisposeAsync();
        }
    }

    /// <summary>Releases the lock when it is held; a later wrap takes it again.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_handle == null)
        {
            return;
        }

        var handle = _handle;
        (_handle, _key, _keyRead) = (null, null, false);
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
