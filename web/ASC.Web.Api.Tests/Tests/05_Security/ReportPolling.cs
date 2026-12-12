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

namespace ASC.Web.Api.Tests.Tests._05_Security;

/// <summary>
/// Polling of the report status endpoints (audit trail and login history). The report is a Document
/// Builder task that finishes after the request which started it returned, so the status is read on a
/// deadline and the last observed state is returned for the assertion message; the call never throws
/// on the deadline.
/// </summary>
public static class ReportPolling
{
    /// <summary>Reads the status until <paramref name="until"/> holds or the deadline passes.</summary>
    public static async Task<DocumentBuilderTaskDto?> PollAsync(
        Func<Task<DocumentBuilderTaskWrapper>> read,
        Func<DocumentBuilderTaskDto?, bool> until,
        TimeSpan timeout,
        TimeSpan interval)
    {
        var deadline = DateTime.UtcNow + timeout;

        while (true)
        {
            var task = (await read()).Response;

            if (until(task) || DateTime.UtcNow >= deadline)
            {
                return task;
            }

            await Task.Delay(interval, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Waits for the report to finish and returns its final status.</summary>
    public static Task<DocumentBuilderTaskDto?> PollCompletedAsync(Func<Task<DocumentBuilderTaskWrapper>> read)
    {
        return PollAsync(read, task => task is { IsCompleted: true }, TimeSpan.FromSeconds(120), TimeSpan.FromSeconds(1));
    }

    /// <summary>The id of the file a finished report wrote, as the status carries it.</summary>
    public static int ResultFileId(DocumentBuilderTaskDto task)
    {
        return int.Parse(task.ResultFileId!.ToString()!, CultureInfo.InvariantCulture);
    }
}
