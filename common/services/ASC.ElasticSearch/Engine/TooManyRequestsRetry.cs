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
/// Asks OpenSearch again about one entry it answered 429: its memory breaker was tripped or its write queue was full,
/// and the client gives such an answer back after one request (OpenSearchTooManyRequestsTests). A write by a query may
/// have been applied in part; each of the writes that go through here (index of one entry, update by a script that sets,
/// adds what is missing or removes, delete by a query) gives the same result when it is applied again.
/// </summary>
public static class TooManyRequestsRetry
{
    /// <summary>
    /// The pauses before the second and the third request, three seconds in all besides the two requests, kept short
    /// since some of the callers are requests of a user. The bulk index of a list keeps its own longer waits.
    /// </summary>
    public static readonly IReadOnlyList<TimeSpan> Pauses = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)];

    // A 429 lasts for the whole server: one warning per WarningThrottle.DefaultInterval per process; the writes that
    // still fail are logged by their callers.
    private static readonly WarningThrottle _throttle = new();

    public static Task RunAsync(Func<Task> write, ILogger logger)
    {
        return RunAsync(write, logger, Pauses, Task.Delay);
    }

    /// <summary>Runs <paramref name="write"/>, and again after each pause while OpenSearch answers 429.</summary>
    public static async Task RunAsync(Func<Task> write, ILogger logger, IReadOnlyList<TimeSpan> pauses, Func<TimeSpan, Task> delay)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await write();

                return;
            }
            catch (OpenSearchClientException e) when (e.Response?.HttpStatusCode == 429 && attempt < pauses.Count)
            {
                if (_throttle.ShouldLog())
                {
                    logger.WarningTooManyRequests(attempt + 1, pauses.Count + 1, pauses[attempt], e);
                }

                await delay(pauses[attempt]);
            }
        }
    }
}
