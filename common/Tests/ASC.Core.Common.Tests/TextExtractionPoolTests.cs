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
/// <see cref="TextExtractionPool"/>: its threads cap how many jobs run at once, interactive jobs go before
/// background ones that came earlier except on every fourth job taken, a cancelled job never runs if it waits, or
/// gets its token cancelled and ends when its work returns, and disposing the pool cancels what is waiting, what is
/// running and what comes after and waits for its threads once for all of them. As many extractions per priority
/// run at once as the pool has threads.
/// </summary>
public sealed class TextExtractionPoolTests
{
    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task RunAsync_MoreJobsThanThreads_RunsAtMostTheThreadCountAtOnce()
    {
        using var pool = new TextExtractionPool(2);
        using var release = new ManualResetEventSlim();
        var running = 0;
        var mostAtOnce = 0;

        var jobs = Enumerable.Range(0, 6).Select(i => pool.RunAsync(token =>
        {
            var now = Interlocked.Increment(ref running);
            InterlockedMax(ref mostAtOnce, now);
            release.Wait(token);
            Interlocked.Decrement(ref running);

            return i.ToString(CultureInfo.InvariantCulture);
        }, ExtractionPriority.Background, TestContext.Current.CancellationToken)).ToList();

        await WaitUntilAsync(() => Volatile.Read(ref running) == 2);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Volatile.Read(ref running).Should().Be(2);

        release.Set();
        var results = await Task.WhenAll(jobs).WaitAsync(_wait, TestContext.Current.CancellationToken);

        results.Should().Equal("0", "1", "2", "3", "4", "5");
        mostAtOnce.Should().Be(2);
    }

    [Fact]
    public async Task RunAsync_BothQueuesWaiting_EveryFourthJobTakenIsABackgroundOne()
    {
        using var pool = new TextExtractionPool(1);
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var order = new ConcurrentQueue<string>();

        var blocker = pool.RunAsync(token =>
        {
            started.Set();
            release.Wait(token);

            return "blocker";
        }, ExtractionPriority.Background, TestContext.Current.CancellationToken);
        started.Wait(_wait, TestContext.Current.CancellationToken).Should().BeTrue();

        var background = Enumerable.Range(1, 3).Select(i => $"b{i}").ToList();
        var interactive = Enumerable.Range(1, 12).Select(i => $"i{i}").ToList();
        var jobs = background.Select(name => Record(name, ExtractionPriority.Background))
            .Concat(interactive.Select(name => Record(name, ExtractionPriority.Interactive)))
            .ToList();

        release.Set();
        await Task.WhenAll(jobs.Append(blocker)).WaitAsync(_wait, TestContext.Current.CancellationToken);

        var taken = order.ToList();
        taken.Where(background.Contains).Should().Equal(background);
        taken.Where(interactive.Contains).Should().Equal(interactive);

        var positions = background.Select(name => taken.IndexOf(name)).ToList();
        positions[0].Should().BeLessThanOrEqualTo(3);
        (positions[1] - positions[0] - 1).Should().Be(3);
        (positions[2] - positions[1] - 1).Should().Be(3);

        Task<string?> Record(string name, ExtractionPriority priority)
        {
            return pool.RunAsync(_ =>
            {
                order.Enqueue(name);

                return name;
            }, priority, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task RunAsync_CancelledWhileQueued_IsCancelledAndNeverRuns()
    {
        using var pool = new TextExtractionPool(1);
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var cancellation = new CancellationTokenSource();
        var ran = false;

        var blocker = pool.RunAsync(token =>
        {
            started.Set();
            release.Wait(token);

            return "blocker";
        }, ExtractionPriority.Background, TestContext.Current.CancellationToken);
        started.Wait(_wait, TestContext.Current.CancellationToken).Should().BeTrue();

        var queued = pool.RunAsync(_ =>
        {
            ran = true;

            return "queued";
        }, ExtractionPriority.Interactive, cancellation.Token);

        await cancellation.CancelAsync();

        var wait = () => queued.WaitAsync(_wait, TestContext.Current.CancellationToken);
        (await wait.Should().ThrowAsync<OperationCanceledException>()).Which.CancellationToken.Should().Be(cancellation.Token);

        release.Set();
        await blocker.WaitAsync(_wait, TestContext.Current.CancellationToken);
        ran.Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_CancelledWhileQueued_LetsGoOfWhatTheWorkCaptures()
    {
        using var pool = new TextExtractionPool(1);
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var cancellation = new CancellationTokenSource();

        var blocker = pool.RunAsync(token =>
        {
            started.Set();
            release.Wait(token);

            return "blocker";
        }, ExtractionPriority.Background, TestContext.Current.CancellationToken);
        started.Wait(_wait, TestContext.Current.CancellationToken).Should().BeTrue();

        var (queued, captured) = QueueCapturing(pool, cancellation.Token);

        await cancellation.CancelAsync();
        var wait = () => queued.WaitAsync(_wait, TestContext.Current.CancellationToken);
        await wait.Should().ThrowAsync<OperationCanceledException>();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        captured.IsAlive.Should().BeFalse();

        release.Set();
        await blocker.WaitAsync(_wait, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task RunAsync_CancelledWhileRunning_CancelsTheTokenOfTheJob()
    {
        using var pool = new TextExtractionPool(1);
        using var started = new ManualResetEventSlim();
        using var cancellation = new CancellationTokenSource();

        var job = pool.RunAsync(token =>
        {
            started.Set();
            token.WaitHandle.WaitOne();
            token.ThrowIfCancellationRequested();

            return null;
        }, ExtractionPriority.Background, cancellation.Token);
        started.Wait(_wait, TestContext.Current.CancellationToken).Should().BeTrue();

        await cancellation.CancelAsync();

        var wait = () => job.WaitAsync(_wait, TestContext.Current.CancellationToken);
        await wait.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task RunAsync_CancelledWhileRunning_EndsOnlyWhenTheWorkReturns()
    {
        using var pool = new TextExtractionPool(1);
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var cancellation = new CancellationTokenSource();

        var job = pool.RunAsync(_ =>
        {
            started.Set();
            release.Wait(TestContext.Current.CancellationToken);

            return "done";
        }, ExtractionPriority.Background, cancellation.Token);
        started.Wait(_wait, TestContext.Current.CancellationToken).Should().BeTrue();

        await cancellation.CancelAsync();
        await Task.Delay(200, TestContext.Current.CancellationToken);
        job.IsCompleted.Should().BeFalse();

        release.Set();
        (await job.WaitAsync(_wait, TestContext.Current.CancellationToken)).Should().Be("done");
    }

    [Fact]
    public async Task RunAsync_TokenAlreadyCancelled_ReturnsACancelledTask()
    {
        using var pool = new TextExtractionPool(1);
        var ran = false;

        var job = pool.RunAsync(_ =>
        {
            ran = true;

            return null;
        }, ExtractionPriority.Interactive, new CancellationToken(canceled: true));

        var wait = () => job.WaitAsync(_wait, TestContext.Current.CancellationToken);
        await wait.Should().ThrowAsync<OperationCanceledException>();
        ran.Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_JobThrows_PassesTheExceptionToTheCaller()
    {
        using var pool = new TextExtractionPool(1);

        var job = pool.RunAsync(_ => throw new InvalidOperationException("failed"), ExtractionPriority.Background, TestContext.Current.CancellationToken);

        var wait = () => job.WaitAsync(_wait, TestContext.Current.CancellationToken);
        (await wait.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Be("failed");
    }

    [Fact]
    public async Task Dispose_WithRunningQueuedAndLaterJobs_CancelsThemAll()
    {
        var pool = new TextExtractionPool(1);
        using var started = new ManualResetEventSlim();
        var queuedRan = false;

        var running = pool.RunAsync(token =>
        {
            started.Set();
            token.WaitHandle.WaitOne();
            token.ThrowIfCancellationRequested();

            return null;
        }, ExtractionPriority.Background, TestContext.Current.CancellationToken);
        started.Wait(_wait, TestContext.Current.CancellationToken).Should().BeTrue();

        var queued = new[]
        {
            pool.RunAsync(QueuedJob, ExtractionPriority.Background, TestContext.Current.CancellationToken),
            pool.RunAsync(QueuedJob, ExtractionPriority.Interactive, TestContext.Current.CancellationToken)
        };

        pool.Dispose();

        foreach (var job in queued.Append(running))
        {
            var wait = () => job.WaitAsync(_wait, TestContext.Current.CancellationToken);
            await wait.Should().ThrowAsync<OperationCanceledException>();
        }

        queuedRan.Should().BeFalse();

        var afterStop = pool.RunAsync(QueuedJob, ExtractionPriority.Interactive, TestContext.Current.CancellationToken);
        afterStop.IsCanceled.Should().BeTrue();
        queuedRan.Should().BeFalse();

        string? QueuedJob(CancellationToken _)
        {
            queuedRan = true;

            return null;
        }
    }

    [Fact]
    public async Task Dispose_JobsThatDoNotStop_WaitsForAllTheThreadsTogether()
    {
        var stopWait = TimeSpan.FromSeconds(1);
        var pool = new TextExtractionPool(3, stopWait);
        using var started = new CountdownEvent(3);
        using var release = new ManualResetEventSlim();

        var jobs = Enumerable.Range(0, 3).Select(_ => pool.RunAsync(_ =>
        {
            started.Signal();
            release.Wait(TestContext.Current.CancellationToken);

            return null;
        }, ExtractionPriority.Background, TestContext.Current.CancellationToken)).ToList();
        started.Wait(_wait, TestContext.Current.CancellationToken).Should().BeTrue();

        var stopwatch = Stopwatch.StartNew();
        pool.Dispose();
        stopwatch.Stop();

        release.Set();
        await Task.WhenAll(jobs).WaitAsync(_wait, TestContext.Current.CancellationToken);

        stopwatch.Elapsed.Should().BeGreaterThan(stopWait * 0.9).And.BeLessThan(stopWait * 2);
    }

    [Fact]
    public async Task EnterAsync_MoreDocumentsThanThreads_RunsAsManyPerPriorityAsThreads()
    {
        using var pool = new TextExtractionPool(2);
        var release = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var background = 0;
        var interactive = 0;

        var extractions = Enumerable.Range(0, 3)
            .Select(_ => pool.EnterAsync(ExtractionPriority.Background, _ => Started(ref background), TestContext.Current.CancellationToken))
            .Concat(Enumerable.Range(0, 3).Select(_ => pool.EnterAsync(ExtractionPriority.Interactive, _ => Started(ref interactive), TestContext.Current.CancellationToken)))
            .ToList();

        await WaitUntilAsync(() => Volatile.Read(ref background) == 2 && Volatile.Read(ref interactive) == 2);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Volatile.Read(ref background).Should().Be(2);
        Volatile.Read(ref interactive).Should().Be(2);

        release.SetResult("done");
        await Task.WhenAll(extractions).WaitAsync(_wait, TestContext.Current.CancellationToken);

        background.Should().Be(3);
        interactive.Should().Be(3);

        Task<string?> Started(ref int started)
        {
            Interlocked.Increment(ref started);

            return release.Task;
        }
    }

    [Fact]
    public async Task EnterAsync_WorkRunThroughTheTurn_WaitsInTheQueueOfTheTurnsPriority()
    {
        using var pool = new TextExtractionPool(1);
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var order = new ConcurrentQueue<string>();

        var blocker = pool.RunAsync(token =>
        {
            started.Set();
            release.Wait(token);

            return "blocker";
        }, ExtractionPriority.Background, TestContext.Current.CancellationToken);
        started.Wait(_wait, TestContext.Current.CancellationToken).Should().BeTrue();

        var extractions = new[]
        {
            Record("background", ExtractionPriority.Background),
            Record("interactive", ExtractionPriority.Interactive)
        };

        release.Set();
        await Task.WhenAll(extractions.Append(blocker)).WaitAsync(_wait, TestContext.Current.CancellationToken);

        order.Should().Equal("interactive", "background");

        Task<string?> Record(string name, ExtractionPriority priority)
        {
            return pool.EnterAsync(priority, turn => turn.RunAsync(_ =>
            {
                order.Enqueue(name);

                return name;
            }, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task EnterAsync_CancelledWhileWaiting_IsCancelledNeverRunsAndTakesNoTurn()
    {
        using var pool = new TextExtractionPool(1);
        using var cancellation = new CancellationTokenSource();
        var release = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ran = false;

        var first = pool.EnterAsync(ExtractionPriority.Interactive, _ => release.Task, TestContext.Current.CancellationToken);
        var waiting = pool.EnterAsync(ExtractionPriority.Interactive, _ =>
        {
            ran = true;

            return Task.FromResult<string?>(null);
        }, cancellation.Token);
        await cancellation.CancelAsync();

        var wait = () => waiting.WaitAsync(_wait, TestContext.Current.CancellationToken);
        await wait.Should().ThrowAsync<OperationCanceledException>();

        release.SetResult("first");
        await first.WaitAsync(_wait, TestContext.Current.CancellationToken);
        var next = await pool.EnterAsync(ExtractionPriority.Interactive, _ => Task.FromResult<string?>("next"), TestContext.Current.CancellationToken)
            .WaitAsync(_wait, TestContext.Current.CancellationToken);

        next.Should().Be("next");
        ran.Should().BeFalse();
    }

    [Fact]
    public async Task EnterAsync_ExtractionThrows_PassesTheExceptionAndGivesTheTurnBack()
    {
        using var pool = new TextExtractionPool(1);

        var failed = () => pool.EnterAsync(ExtractionPriority.Background, _ => throw new InvalidOperationException("failed"), TestContext.Current.CancellationToken);
        (await failed.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Be("failed");

        var next = await pool.EnterAsync(ExtractionPriority.Background, _ => Task.FromResult<string?>("next"), TestContext.Current.CancellationToken)
            .WaitAsync(_wait, TestContext.Current.CancellationToken);

        next.Should().Be("next");
    }

    [Fact]
    public async Task EnterAsync_PoolDisposed_IsCancelledAndNeverRuns()
    {
        var pool = new TextExtractionPool(1);
        var ran = false;
        pool.Dispose();

        var enter = () => pool.EnterAsync(ExtractionPriority.Interactive, _ =>
        {
            ran = true;

            return Task.FromResult<string?>(null);
        }, TestContext.Current.CancellationToken);

        await enter.Should().ThrowAsync<OperationCanceledException>();
        ran.Should().BeFalse();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (Task<string?> Job, WeakReference Captured) QueueCapturing(TextExtractionPool pool, CancellationToken cancellationToken)
    {
        var content = new byte[1024];
        var job = pool.RunAsync(_ => content.Length.ToString(CultureInfo.InvariantCulture), ExtractionPriority.Background, cancellationToken);

        return (job, new WeakReference(content));
    }

    private static void InterlockedMax(ref int target, int value)
    {
        var current = Volatile.Read(ref target);
        while (value > current)
        {
            var seen = Interlocked.CompareExchange(ref target, value, current);
            if (seen == current)
            {
                return;
            }

            current = seen;
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + _wait;

        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }
}
