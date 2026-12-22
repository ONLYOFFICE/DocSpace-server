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

namespace ASC.Core.Common.Tests;

/// <summary>
/// A clock that waits for nothing: a pause of up to <see cref="LongestPause"/>, as the retry pipelines make, moves it on by
/// that long at once, and a longer timer, such as a deadline, fires when the clock gets to it. So a test of a deadline
/// runs in no time and reads from <see cref="Elapsed"/> the very moment the code under test gave up.
/// </summary>
/// <remarks>
/// The clock stops at a timer that fires on the way: a pause a deadline cuts short is not waited out, its token is
/// cancelled by then. It is for code that has one such deadline and pauses one after another.
/// </remarks>
internal sealed class SkippingClock : TimeProvider
{
    public static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(5);

    private readonly Lock _lock = new();
    private readonly List<SkippingTimer> _timers = [];
    private TimeSpan _elapsed;

    /// <summary>How far the clock has moved since it was made.</summary>
    public TimeSpan Elapsed
    {
        get
        {
            lock (_lock)
            {
                return _elapsed;
            }
        }
    }

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => Elapsed.Ticks;

    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch + Elapsed;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new SkippingTimer(this, callback, state);
        timer.Change(dueTime, period);

        return timer;
    }

    /// <summary>
    /// Moves the clock on by <paramref name="time"/>, or up to the first timer due by then, which it fires. True when
    /// one was.
    /// </summary>
    public bool Advance(TimeSpan time)
    {
        SkippingTimer? due;

        lock (_lock)
        {
            var target = _elapsed + time;
            due = _timers.Where(timer => timer.DueAt <= target).MinBy(timer => timer.DueAt);
            _elapsed = due?.DueAt ?? target;

            if (due is not null)
            {
                _timers.Remove(due);
            }
        }

        // outside the lock: what the timer cancels or resumes may start the next one
        due?.Fire();

        return due is not null;
    }

    private void Schedule(SkippingTimer timer, TimeSpan dueTime)
    {
        lock (_lock)
        {
            _timers.Remove(timer);

            if (dueTime == Timeout.InfiniteTimeSpan)
            {
                return;
            }

            timer.DueAt = _elapsed + dueTime;
            _timers.Add(timer);
        }

        if (dueTime <= LongestPause)
        {
            Advance(dueTime);
        }
    }

    private void Remove(SkippingTimer timer)
    {
        lock (_lock)
        {
            _timers.Remove(timer);
        }
    }

    private sealed class SkippingTimer(SkippingClock clock, TimerCallback callback, object? state) : ITimer
    {
        public TimeSpan DueAt { get; set; }

        public void Fire() => callback(state);

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            if (period != Timeout.InfiniteTimeSpan)
            {
                throw new NotSupportedException("A periodic timer would never let the clock stop.");
            }

            clock.Schedule(this, dueTime);

            return true;
        }

        public void Dispose() => clock.Remove(this);

        public ValueTask DisposeAsync()
        {
            Dispose();

            return ValueTask.CompletedTask;
        }
    }
}
