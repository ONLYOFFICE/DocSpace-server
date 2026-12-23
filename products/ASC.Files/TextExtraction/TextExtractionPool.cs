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

#nullable enable
namespace ASC.Files.TextExtraction;

/// <summary>
/// Runs document parsing on dedicated threads, not on thread-pool threads, so that seconds of CPU per document
/// neither block a request thread nor starve the thread pool. The number of threads is the cap on parallel parsing in
/// the process. A free thread takes an <see cref="ExtractionPriority.Interactive"/> job before a
/// <see cref="ExtractionPriority.Background"/> one, except on every fourth job the threads take, counted over all of
/// them, which tries the background queue first: while both queues wait, a background job is passed over at most
/// three times in a row. A thread that finds the queue it tries first empty takes from the other one. Jobs of one
/// priority run in the order they came.
/// </summary>
/// <remarks>
/// The pool also caps the documents that are being prepared for parsing, read into a sandbox of their own: as many
/// per priority as it has threads (<see cref="EnterAsync"/>). Without the cap every waiting
/// document would hold its sandbox and its content; with one cap for both priorities an interactive document would
/// wait for its turn behind the background ones.
/// <para>
/// A job cancelled while it waits never runs: its task ends at once and it lets go of its work, so the work's captures
/// (the document's sandbox) are not held while the job waits to be skipped by the thread that reaches it. A job
/// cancelled while it runs gets its token cancelled, and its task ends only when the work returns, so a caller never
/// gets its task back while the work still uses what the caller gave it. Disposing the pool, on host shutdown,
/// cancels every waiting and running job and waits for the threads, 10 seconds for all of them together; a job given
/// after that is cancelled at once, and a document gets no turn any more.
/// </para>
/// </remarks>
[Singleton]
public sealed class TextExtractionPool : IDisposable
{
    private const int BackgroundEvery = 4;

    private static readonly TimeSpan _defaultStopWait = TimeSpan.FromSeconds(10);

    private readonly ConcurrentQueue<Job> _interactive = new();
    private readonly ConcurrentQueue<Job> _background = new();
    private readonly SemaphoreSlim _queued = new(0);
    private readonly SemaphoreSlim _interactiveGate;
    private readonly SemaphoreSlim _backgroundGate;
    private readonly CancellationTokenSource _stopping = new();
    private readonly Thread[] _threads;
    private readonly TimeSpan _stopWait;
    private int _picks;

    public TextExtractionPool(TextExtractionSettings settings)
        : this(settings.Threads)
    {
    }

    internal TextExtractionPool(int threads, TimeSpan? stopWait = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(threads);

        _stopWait = stopWait ?? _defaultStopWait;
        _interactiveGate = new SemaphoreSlim(threads);
        _backgroundGate = new SemaphoreSlim(threads);
        _threads = new Thread[threads];

        for (var i = 0; i < threads; i++)
        {
            _threads[i] = new Thread(Work)
            {
                IsBackground = true,
                Name = $"Text extraction {i + 1}"
            };
            _threads[i].Start();
        }
    }

    /// <summary>
    /// Runs the extraction of a document of <paramref name="priority"/> when its turn comes: as many extractions per
    /// priority run at once as the pool has threads. The extraction parses through the <see cref="ExtractionTurn"/> it
    /// is given, and the turn is given back when <paramref name="extraction"/> ends, whichever way it ends.
    /// </summary>
    /// <exception cref="OperationCanceledException">The token was cancelled while the document waited, or the pool is disposed.</exception>
    public async Task<string?> EnterAsync(ExtractionPriority priority, Func<ExtractionTurn, Task<string?>> extraction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(extraction);

        var gate = GetGate(priority);

        await gate.WaitAsync(cancellationToken);

        try
        {
            _stopping.Token.ThrowIfCancellationRequested();

            return await extraction(new ExtractionTurn(this, priority));
        }
        finally
        {
            gate.Release();
        }
    }

    internal Task<string?> RunAsync(Func<CancellationToken, string?> work, ExtractionPriority priority, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);

        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<string?>(cancellationToken);
        }

        if (_stopping.IsCancellationRequested)
        {
            return Task.FromCanceled<string?>(_stopping.Token);
        }

        var job = new Job(work, cancellationToken, _stopping.Token);

        (priority == ExtractionPriority.Interactive ? _interactive : _background).Enqueue(job);
        _queued.Release();

        return job.Task;
    }

    public void Dispose()
    {
        _stopping.Cancel();

        var started = Stopwatch.GetTimestamp();

        foreach (var thread in _threads)
        {
            var left = _stopWait - Stopwatch.GetElapsedTime(started);

            thread.Join(left > TimeSpan.Zero ? left : TimeSpan.Zero);
        }
    }

    private SemaphoreSlim GetGate(ExtractionPriority priority)
    {
        return priority == ExtractionPriority.Interactive ? _interactiveGate : _backgroundGate;
    }

    private void Work()
    {
        while (true)
        {
            try
            {
                _queued.Wait(_stopping.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            var backgroundFirst = Interlocked.Increment(ref _picks) % BackgroundEvery == 0;

            if (backgroundFirst
                    ? _background.TryDequeue(out var job) || _interactive.TryDequeue(out job)
                    : _interactive.TryDequeue(out job) || _background.TryDequeue(out job))
            {
                job.Run();
            }
        }
    }

    private sealed class Job
    {
        private const int Queued = 0;
        private const int Running = 1;
        private const int Cancelled = 2;

        private Func<CancellationToken, string?>? _work;
        private readonly CancellationToken _callerToken;
        private readonly CancellationTokenSource _cancellation;
        private readonly CancellationTokenRegistration _registration;
        private readonly TaskCompletionSource<string?> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _state;

        public Job(Func<CancellationToken, string?> work, CancellationToken callerToken, CancellationToken stoppingToken)
        {
            _work = work;
            _callerToken = callerToken;
            _cancellation = CancellationTokenSource.CreateLinkedTokenSource(callerToken, stoppingToken);
            _registration = _cancellation.Token.Register(static job => ((Job)job!).CancelWaiting(), this);
        }

        public Task<string?> Task => _completion.Task;

        public void Run()
        {
            if (Interlocked.CompareExchange(ref _state, Running, Queued) != Queued)
            {
                Discard();

                return;
            }

            try
            {
                _cancellation.Token.ThrowIfCancellationRequested();

                _completion.TrySetResult(_work!(_cancellation.Token));
            }
            catch (OperationCanceledException) when (_cancellation.IsCancellationRequested)
            {
                SetCanceled();
            }
            catch (Exception e)
            {
                _completion.TrySetException(e);
            }
            finally
            {
                Discard();
            }
        }

        private void Discard()
        {
            _registration.Dispose();
            _cancellation.Dispose();
        }

        private void CancelWaiting()
        {
            if (Interlocked.CompareExchange(ref _state, Cancelled, Queued) == Queued)
            {
                _work = null;
                SetCanceled();
            }
        }

        private void SetCanceled()
        {
            _completion.TrySetCanceled(_callerToken.IsCancellationRequested ? _callerToken : _cancellation.Token);
        }
    }
}

/// <summary>
/// The turn of a document in <see cref="TextExtractionPool"/>, given to its extraction by
/// <see cref="TextExtractionPool.EnterAsync"/>: the way to the pool's threads, in the queue of the document's
/// priority.
/// </summary>
public readonly struct ExtractionTurn
{
    private readonly TextExtractionPool _pool;
    private readonly ExtractionPriority _priority;

    internal ExtractionTurn(TextExtractionPool pool, ExtractionPriority priority)
    {
        _pool = pool;
        _priority = priority;
    }

    /// <summary>
    /// Runs <paramref name="work"/> on a thread of the pool and gives its result. <paramref name="cancellationToken"/>
    /// ends the task at once while the work waits for a thread, and reaches the work as its token once it runs.
    /// </summary>
    public Task<string?> RunAsync(Func<CancellationToken, string?> work, CancellationToken cancellationToken)
    {
        return _pool.RunAsync(work, _priority, cancellationToken);
    }
}
