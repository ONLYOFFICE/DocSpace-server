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

namespace ASC.Web.Files.Services.DocumentService;

/// <summary>
/// How often the document service is asked whether a conversion or a build has ended.
/// </summary>
public static class DocumentServicePolling
{
    private const int FrequentRequests = 12;

    private static readonly TimeSpan _frequentDelay = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan _delay = TimeSpan.FromSeconds(1);

    /// <summary>
    /// The wait before a request, numbered from 1: 250 ms before each of the first 12, so that a short job is not kept
    /// waiting, and a second before the later ones.
    /// </summary>
    public static TimeSpan GetDelay(int request)
    {
        return request <= FrequentRequests ? _frequentDelay : _delay;
    }

    /// <summary>
    /// Asks until the answer says the job has ended, or fails once <paramref name="limit"/> has passed: the requests and
    /// the waits between them are cancelled at the limit, so a request that hangs does not outlast it.
    /// </summary>
    internal static async Task<T> AskUntilEndedAsync<T>(Func<CancellationToken, Task<T>> ask, Func<T, bool> isEnded, TimeSpan limit)
    {
        using var deadline = new CancellationTokenSource(limit);

        try
        {
            for (var request = 1; ; request++)
            {
                var answer = await ask(deadline.Token);
                if (isEnded(answer))
                {
                    return answer;
                }

                await Task.Delay(GetDelay(request), deadline.Token);
            }
        }
        catch (OperationCanceledException e) when (deadline.IsCancellationRequested)
        {
            throw new TimeoutException($"The document service did not finish within {limit.TotalSeconds} seconds", e);
        }
    }
}
