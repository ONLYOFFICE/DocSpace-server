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
/// The pauses between the attempts to reach a broker: they grow from one second to thirty, and only a success that has lasted starts them over.
/// </summary>
public sealed class BackgroundRetryTests
{
    private readonly PauseClock _clock = new();

    [Fact]
    public async Task RunAsync_EveryAttemptFails_PausesGrowFromOneSecondToThirty()
    {
        using var stopping = new CancellationTokenSource();
        var attempts = 0;
        var retry = CreateRetry(() =>
        {
            if (++attempts == 8)
            {
                stopping.Cancel();
            }

            return Task.FromException(new IOException("refused"));
        }, stopping.Token);

        (await retry.RunAsync()).Should().BeFalse();

        _clock.Pauses.Should().Equal(Seconds(1, 2, 4, 8, 16, 30, 30));
    }

    [Fact]
    public async Task RunAsync_SuccessIsLostAtOnce_PausesLongerEachTime()
    {
        var retry = CreateRetry(() => Task.CompletedTask, TestContext.Current.CancellationToken);

        for (var run = 0; run < 4; run++)
        {
            (await retry.RunAsync()).Should().BeTrue();
        }

        _clock.Pauses.Should().Equal(Seconds(1, 2, 4));
    }

    [Theory]
    [InlineData(29, 2)]
    [InlineData(30, null)]
    public async Task RunAsync_SuccessIsLostLater_PausesOnlyWhenItLastedLessThanHalfAMinute(int lastedSeconds, int? pauseSeconds)
    {
        var retry = CreateRetry(() => Task.CompletedTask, TestContext.Current.CancellationToken);
        await retry.RunAsync();
        await retry.RunAsync();
        _clock.Pauses.Clear();

        _clock.Advance(TimeSpan.FromSeconds(lastedSeconds));
        await retry.RunAsync();

        _clock.Pauses.Should().Equal(pauseSeconds is { } pause ? Seconds(pause) : []);
    }

    [Fact]
    public async Task RunAsync_SuccessHasLasted_PausesStartOver()
    {
        var retry = CreateRetry(() => Task.CompletedTask, TestContext.Current.CancellationToken);
        await retry.RunAsync();
        await retry.RunAsync();
        await retry.RunAsync();
        _clock.Advance(TimeSpan.FromMinutes(1));
        await retry.RunAsync();
        _clock.Pauses.Clear();

        await retry.RunAsync();

        _clock.Pauses.Should().Equal(Seconds(1));
    }

    [Fact]
    public async Task LastAttempt_SuccessIsLostAndTheNextAttemptIsPaused_IsNotWaitedFor()
    {
        var retry = CreateRetry(() => Task.CompletedTask, TestContext.Current.CancellationToken);
        await retry.RunAsync();
        Task? duringThePause = null;
        _clock.Paused = () => duringThePause = retry.LastAttempt;

        await retry.RunAsync();

        duringThePause.Should().NotBeNull();
        duringThePause!.IsCompletedSuccessfully.Should().BeTrue();
    }

    private BackgroundRetry CreateRetry(Func<Task> makeAttempt, CancellationToken stopping)
    {
        return new BackgroundRetry(makeAttempt, (_, _) => { }, stopping, _clock);
    }

    private static TimeSpan[] Seconds(params int[] seconds)
    {
        return [.. seconds.Select(second => TimeSpan.FromSeconds(second))];
    }

    /// <summary>
    /// A clock that writes down each pause and moves on by it at once.
    /// </summary>
    private sealed class PauseClock : TimeProvider
    {
        private long _elapsed;

        public List<TimeSpan> Pauses { get; } = [];

        public Action? Paused { get; set; }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp()
        {
            return Interlocked.Read(ref _elapsed);
        }

        public void Advance(TimeSpan time)
        {
            Interlocked.Add(ref _elapsed, time.Ticks);
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Pauses.Add(dueTime);
            Paused?.Invoke();
            Advance(dueTime);
            ThreadPool.QueueUserWorkItem(_ => callback(state));

            return DefaultResultProxy<ITimer>.Create();
        }
    }
}
