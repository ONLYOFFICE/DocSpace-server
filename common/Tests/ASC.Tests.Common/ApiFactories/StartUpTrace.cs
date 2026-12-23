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

namespace ASC.Tests.Common.ApiFactories;

/// <summary>
/// Writes when each resource of the stack changed its state, to the file named by <c>DOCSPACE_TEST_STARTUP_TRACE</c>;
/// without the variable it does nothing. The start of the stack is the largest fixed cost of a run, and the trace shows
/// which resource the others wait for.
/// </summary>
internal sealed class StartUpTrace : IDisposable
{
    private readonly Stopwatch _watch = Stopwatch.StartNew();
    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _lock = new();
    private string? _path = Environment.GetEnvironmentVariable("DOCSPACE_TEST_STARTUP_TRACE");
    private readonly Dictionary<string, string> _last = [];

    private StartUpTrace() { }

    public static StartUpTrace Begin(DistributedApplication app)
    {
        var trace = new StartUpTrace();

        if (!string.IsNullOrEmpty(trace._path))
        {
            _ = trace.WatchAsync(app.ResourceNotifications);
        }

        return trace;
    }

    public void Mark(string name)
    {
        if (string.IsNullOrEmpty(_path))
        {
            return;
        }

        lock (_lock)
        {
            if (_path == null)
            {
                return;
            }

            try
            {
                File.AppendAllText(_path, $"{_watch.Elapsed.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture)}\t{name}\n");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // a file another run writes to, or one that cannot be written: the trace ends, the run goes on
                Console.Error.WriteLine($"The start-up trace stopped: {e.Message}");
                _path = null;
            }
        }
    }

    private async Task WatchAsync(ResourceNotificationService notifications)
    {
        try
        {
            await foreach (var change in notifications.WatchAsync(_stop.Token))
            {
                var state = $"{change.Snapshot.State?.Text} {change.Snapshot.HealthStatus}".Trim();

                if (_last.GetValueOrDefault(change.ResourceId) != state)
                {
                    _last[change.ResourceId] = state;
                    Mark($"{change.Resource.Name}\t{state}");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // the stack is up
        }
        catch (Exception e)
        {
            // the trace only explains a slow start: its failure ends the trace, not the run
            Console.Error.WriteLine($"The start-up trace stopped: {e}");
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
    }
}
