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

namespace ASC.Api.Core.Core;

/// <summary>
/// One compacting collection of the whole heap when the start-up work is over, so that what the warm-up allocated
/// and dropped is collected then and not when later work happens to fill the heap.
/// </summary>
/// <remarks>
/// Off unless <c>core:warmup:trimMemory</c> is <c>true</c>. A failure of the collection is logged and goes no
/// further.
/// </remarks>
public static class WarmupMemoryTrim
{
    public const string ConfigurationKey = "core:warmup:trimMemory";

    /// <summary>
    /// With the collection switched on, collects once when <paramref name="backgroundWarmups"/> have ended, however
    /// each of them ended. Otherwise does not collect and returns a completed task.
    /// </summary>
    public static Task StartAsync(IConfiguration configuration, IReadOnlyCollection<Task> backgroundWarmups, ILogger logger, System.Action collect = null)
    {
        // a flag, off when the key is missing or unreadable
        if (!configuration.ReadBool(ConfigurationKey, false, logger))
        {
            return Task.CompletedTask;
        }

        return CollectAfterAsync(backgroundWarmups, logger, collect ?? Collect);
    }

    /// <summary>A blocking, compacting collection of every generation and of the large object heap.</summary>
    public static void Collect()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }

    private static async Task CollectAfterAsync(IReadOnlyCollection<Task> backgroundWarmups, ILogger logger, System.Action collect)
    {
        // a warm-up that failed is reported where it was started; here only its end matters
        await Task.WhenAll(backgroundWarmups).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        try
        {
            var committedBefore = GC.GetGCMemoryInfo().TotalCommittedBytes;
            var start = TimeProvider.System.GetTimestamp();

            collect();

            logger.InfoWarmupMemoryTrimmed(ToMegabytes(committedBefore), ToMegabytes(GC.GetGCMemoryInfo().TotalCommittedBytes),
                TimeProvider.System.GetElapsedTime(start).TotalMilliseconds);
        }
        catch (Exception e)
        {
            logger.ErrorWarmupMemoryTrimFailed(e);
        }
    }

    private static double ToMegabytes(long bytes)
    {
        return bytes / (1024d * 1024d);
    }
}
