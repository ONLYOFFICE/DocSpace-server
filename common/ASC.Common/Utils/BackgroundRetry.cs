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
/// Makes an attempt and, when it fails, repeats it in the background until it succeeds: a service that starts before its broker
/// keeps running, and nothing else would connect it later.
/// </summary>
/// <param name="makeAttempt">The attempt itself.</param>
/// <param name="warn">Logs a failure with the seconds before the next attempt; called at most once a minute.</param>
/// <param name="stopping">Ends the attempts.</param>
/// <param name="clock">Measures the pauses, the system clock by default.</param>
public sealed class BackgroundRetry(Func<Task> makeAttempt, Action<double, Exception> warn, CancellationToken stopping, TimeProvider clock = null)
{
    private static readonly TimeSpan _initialDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _maxDelay = TimeSpan.FromSeconds(30);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly WarningThrottle _throttle = new();
    private volatile Task _lastAttempt = Task.CompletedTask;
    private TimeSpan _delay = _initialDelay;
    private long? _succeededAt;

    /// <summary>
    /// The first attempt of the last run while it runs, then the last finished one: whoever needs its result waits for the first
    /// attempt, and after that fails at once with the last error instead of waiting for the next attempt.
    /// </summary>
    public Task LastAttempt => _lastAttempt;

    /// <summary>
    /// Returns once an attempt succeeds, or with false when the attempts are ended. One run at a time; a short-lived success delays the next.
    /// </summary>
    public async Task<bool> RunAsync()
    {
        if (_succeededAt is not { } succeededAt || _clock.GetElapsedTime(succeededAt) >= _maxDelay)
        {
            _delay = _initialDelay;
        }
        else if (!await PauseAsync())
        {
            return false;
        }

        var attempt = _lastAttempt = makeAttempt();

        while (true)
        {
            try
            {
                await attempt;

                _succeededAt = _clock.GetTimestamp();

                return true;
            }
            catch (Exception ex)
            {
                if (stopping.IsCancellationRequested)
                {
                    return false;
                }

                if (_throttle.ShouldLog())
                {
                    warn(_delay.TotalSeconds, ex);
                }
            }

            if (!await PauseAsync())
            {
                return false;
            }

            attempt = makeAttempt();
            await attempt.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            _lastAttempt = attempt;
        }
    }

    // false when the attempts are ended
    private async Task<bool> PauseAsync()
    {
        await Task.Delay(_delay, _clock, stopping).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        _delay = _delay * 2 < _maxDelay ? _delay * 2 : _maxDelay;

        return !stopping.IsCancellationRequested;
    }
}
