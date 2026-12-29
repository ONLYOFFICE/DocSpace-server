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
/// Finds the notifications the socket hub dropped during a run, by reading the log of the process that serves the hub: Web.Studio, or the Monolith on its stack.
/// </summary>
/// <remarks>
/// The notifiers build some of their method names at run time and send them in the background, and a dropped one fails
/// nothing: the operation succeeds and the client just stays stale. So the contract between the C# notifiers and the
/// methods of the hub (<c>DocSpaceEvents</c>) is checked on what the run really sent, whichever suite and whichever test
/// caused it. That process logs an event its hub has no method for (once a minute per method) and one the hub failed on (once a
/// minute) as <c>SocketServiceClient</c>. An event another service could not publish is in that service's log and is not found here.
/// </remarks>
internal static partial class SocketHubRefusals
{
    internal const string LogDateFormat = "yyyy-MM-dd HH:mm:ss";

    /// <summary>
    /// Returns "hub/method" with the number of times a drop of each was logged since <paramref name="since"/>.
    /// </summary>
    /// <param name="logsDirectory">The log folder of the run.</param>
    /// <param name="since">The start of the run, in local time, which is what the services write.</param>
    /// <exception cref="FileNotFoundException">Neither Web.Studio nor the Monolith wrote a log since <paramref name="since"/>.</exception>
    public static async Task<Dictionary<string, int>> FindAsync(string logsDirectory, DateTime since)
    {
        var refusals = new Dictionary<string, int>();

        // web.studio.log or monolith.log and what NLog archived of it; the .sql and .asp logs hold no warnings of the hub.
        var files = EnumerateLogs(logsDirectory, since)
            .Where(p => !Path.GetFileName(p).Contains(".sql", StringComparison.Ordinal) && !Path.GetFileName(p).Contains(".asp", StringComparison.Ordinal))
            .ToList();

        if (files.Count == 0)
        {
            // Not "no refusals": without the log nothing was checked.
            throw new FileNotFoundException($"Neither Web.Studio nor the Monolith wrote a log of this run in {logsDirectory}, so the dropped notifications cannot be read.");
        }

        foreach (var path in files)
        {
            await ScanAsync(path, since, refusals);
        }

        return refusals;
    }

    /// <summary>Counts the dropped events of one log file, from the lines written at or after <paramref name="since"/>.</summary>
    internal static async Task ScanAsync(string path, DateTime since, Dictionary<string, int> refusals)
    {
        await foreach (var line in ReadLinesAsync(path))
        {
            var match = DroppedLine().Match(line);

            if (match.Success
                && DateTime.TryParseExact(match.Groups["date"].Value, LogDateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                && date >= since)
            {
                var key = match.Groups["method"].Value;

                refusals[key] = refusals.GetValueOrDefault(key) + 1;
            }
        }
    }

    /// <summary>The logs of the process that serves the hub, Web.Studio or the Monolith, written to since <paramref name="since"/>, the archived ones included.</summary>
    internal static IEnumerable<string> EnumerateLogs(string logsDirectory, DateTime since)
    {
        return Directory.Exists(logsDirectory)
            ? new[] { "web.studio*", "monolith.*" }.SelectMany(mask => Directory.EnumerateFiles(logsDirectory, mask)).Where(p => File.GetLastWriteTime(p) >= since)
            : [];
    }

    /// <summary>The lines of a log the service may still be writing, or of one NLog archived into a zip (daily, or over its size limit).</summary>
    internal static async IAsyncEnumerable<string> ReadLinesAsync(string path)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, System.IO.FileShare.ReadWrite | System.IO.FileShare.Delete);
        using var archive = path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? new ZipArchive(file, ZipArchiveMode.Read) : null;
        await using var content = archive is null ? file : archive.Entries.Single().Open();
        using var reader = new StreamReader(content);

        while (await reader.ReadLineAsync() is { } line)
        {
            yield return line;
        }
    }

    // SocketServiceClientLogger.WarningUnknownSocketMethod and ErrorSocketDispatch, in the layout of nlog.config: "date,ms|level|[thread]|logger - message|..."
    [GeneratedRegex(@"^(?<date>\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}),\d+\|(WARN|ERROR)\|.*The socket hub of this process (has no method|failed on the event) (?<method>\S+);")]
    private static partial Regex DroppedLine();
}
