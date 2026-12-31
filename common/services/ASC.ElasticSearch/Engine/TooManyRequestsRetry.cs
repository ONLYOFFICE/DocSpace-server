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

namespace ASC.ElasticSearch;

/// <summary>
/// Asks OpenSearch again about one entry it answered 429: its memory breaker was tripped, its write queue was full or its
/// disk is full, and the client gives such an answer back after one request (OpenSearchTooManyRequestsTests). It is for
/// background work alone: a request of a user, or a caller that holds a lock, would make others wait for the pauses, so
/// a write of one entry in <see cref="FactoryIndexer{T}"/> asks once unless its caller passes this object. The writes by a
/// query do not take it: with the block of a full disk OpenSearch repeats them itself, and answered 429 after about 60 s
/// and 11 repeats (3.5.0, measured 2026-12-22). The index of a list takes it for the documents it sends by blocks
/// (BaseIndexer.IndexWithContentAsync) and keeps longer waits of its own on top (FactoryIndexer.ListRetryPause), for
/// every caller.
/// </summary>
[Singleton]
public class TooManyRequestsRetry
{
    /// <summary>
    /// The pauses before the second and the third request.
    /// </summary>
    public static readonly IReadOnlyList<TimeSpan> Pauses = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)];

    /// <summary>
    /// How long after the first 429 the writes of the process may begin a pause. A 429 is about the whole server and can last
    /// for hours (a full disk): were each write to wait on its own, the index events would come faster than they are applied,
    /// their channel would fill up and hold the other events of the worker. The window bounds these pauses alone: a deletion
    /// holds its lane for as long as OpenSearch repeats it.
    /// </summary>
    public static readonly TimeSpan PauseWindow = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How long after that first 429 the next one opens the window again. Between the two a refused write is given back at once.
    /// </summary>
    public static readonly TimeSpan PauseInterval = TimeSpan.FromSeconds(30);

    private readonly ILogger _logger;
    private readonly TimeProvider _time;
    private readonly Func<TimeSpan, Task> _delay;

    // one warning per WarningThrottle.DefaultInterval per process; the writes that still fail are logged by their callers
    private readonly WarningThrottle _throttle = new();

    private readonly Lock _lock = new();
    private long? _windowOpened;

    public TooManyRequestsRetry(ILogger<TooManyRequestsRetry> logger) : this(logger, TimeProvider.System, Task.Delay)
    {
    }

    internal TooManyRequestsRetry(ILogger<TooManyRequestsRetry> logger, TimeProvider time, Func<TimeSpan, Task> delay)
    {
        _logger = logger;
        _time = time;
        _delay = delay;
    }

    /// <summary>
    /// Runs <paramref name="write"/>, and again after each pause while OpenSearch answers 429 and the window is open.
    /// </summary>
    public async Task RunAsync(Func<Task> write)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await write();

                return;
            }
            catch (OpenSearchClientException e) when (e.Response?.HttpStatusCode == 429 && attempt < Pauses.Count && MayPause())
            {
                if (_throttle.ShouldLog())
                {
                    _logger.WarningTooManyRequests(attempt + 1, Pauses.Count + 1, Pauses[attempt], e);
                }

                await _delay(Pauses[attempt]);
            }
        }
    }

    private bool MayPause()
    {
        lock (_lock)
        {
            var now = _time.GetTimestamp();

            if (_windowOpened is not { } opened || _time.GetElapsedTime(opened, now) >= PauseInterval)
            {
                _windowOpened = now;

                return true;
            }

            return _time.GetElapsedTime(opened, now) < PauseWindow;
        }
    }
}
