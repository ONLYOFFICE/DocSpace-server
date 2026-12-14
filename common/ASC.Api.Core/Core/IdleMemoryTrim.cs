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
/// Gives back the memory a busy period left in the heap once the process is idle again: one compacting collection
/// of the whole heap when little is allocated any more and enough has been allocated since the previous one.
/// </summary>
/// <remarks>
/// On unless <c>core:memory:idleTrim:enabled</c> is <c>false</c>. Nothing is collected here before the process has
/// had a collection of generation 2: the count is <see cref="GC.CollectionCount(int)"/>, which also counts a
/// collection our own code forced (the warm-up trim, <c>core:warmup:trimMemory</c>). A failure of a collection is
/// logged and the next period is checked as usual.
/// </remarks>
public static class IdleMemoryTrim
{
    public const string EnabledKey = "core:memory:idleTrim:enabled";
    public const string PeriodKey = "core:memory:idleTrim:period";
    public const string IdleAllocatedKey = "core:memory:idleTrim:idleAllocatedMb";
    public const string MinAllocatedKey = "core:memory:idleTrim:minAllocatedMb";

    private const long BytesInMegabyte = 1024 * 1024;

    /// <summary>What the check works by, in bytes.</summary>
    public readonly record struct Limits(long IdleAllocatedBytes, long MinAllocatedBytes);

    /// <summary>The counters of the runtime the check reads.</summary>
    public readonly record struct Sample(long AllocatedBytes, int Gen2Collections);

    /// <summary>
    /// Starts the periodic check and returns its task, which ends when <paramref name="stopping"/> is cancelled;
    /// a completed task when the check is switched off.
    /// </summary>
    public static Task StartAsync(IConfiguration configuration, ILogger logger, CancellationToken stopping, TimeProvider timeProvider = null, Func<Sample> sample = null, System.Action collect = null)
    {
        // a flag, on when the key is missing or unreadable
        if (!configuration.ReadBool(EnabledKey, true, logger))
        {
            logger.InfoIdleMemoryTrimOff(EnabledKey);

            return Task.CompletedTask;
        }

        // how often the allocation is looked at, and the time over which it has to stay low: from 10 seconds to 1 hour,
        // one minute ("0.00:01:00") by default
        var period = configuration.ReadInterval(PeriodKey, TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(10), TimeSpan.FromHours(1), logger);

        return RunAsync(period, ReadLimits(configuration, logger), logger, stopping, timeProvider ?? TimeProvider.System, sample ?? Read, collect ?? WarmupMemoryTrim.Collect);
    }

    /// <summary>The limits the configuration asks for, each within its bounds.</summary>
    public static Limits ReadLimits(IConfiguration configuration, ILogger logger)
    {
        // megabytes: the process counts as idle while it allocates at most this much per period; 1 to 1024, 16 by default
        var idleAllocatedMb = configuration.ReadInt(IdleAllocatedKey, 16, 1, 1024, logger);

        // megabytes allocated since the previous collection below which another one has nothing to give back;
        // 16 to 65536, 256 by default
        var minAllocatedMb = configuration.ReadInt(MinAllocatedKey, 256, 16, 65536, logger);

        // An idle limit at or above the minimum would call a busy process idle: one that allocates between the two per
        // period would be collected every period. The idle limit is held to half the minimum, so a process has to stay
        // under it for two periods at least before the minimum is reached again.
        var highestIdleMb = minAllocatedMb / 2;
        if (idleAllocatedMb > highestIdleMb)
        {
            logger.WarnIdleMemoryTrimIdleLimitLowered(IdleAllocatedKey, idleAllocatedMb, highestIdleMb, MinAllocatedKey, minAllocatedMb);
            idleAllocatedMb = highestIdleMb;
        }

        return new Limits(idleAllocatedMb * BytesInMegabyte, minAllocatedMb * BytesInMegabyte);
    }

    /// <summary>
    /// Whether to collect now: the process has had a collection of generation 2, it allocated at most
    /// the idle limit over the last period, and at least the minimum since the previous collection made here.
    /// </summary>
    public static bool ShouldCollect(long allocatedInPeriod, long allocatedSinceCollection, int gen2Collections, Limits limits)
    {
        return gen2Collections > 0 && allocatedInPeriod <= limits.IdleAllocatedBytes && allocatedSinceCollection >= limits.MinAllocatedBytes;
    }

    private static Sample Read()
    {
        return new Sample(GC.GetTotalAllocatedBytes(), GC.CollectionCount(GC.MaxGeneration));
    }

    private static async Task RunAsync(TimeSpan period, Limits limits, ILogger logger, CancellationToken stopping, TimeProvider timeProvider, Func<Sample> sample, System.Action collect)
    {
        using var timer = new PeriodicTimer(period, timeProvider);

        var previous = sample();
        var allocatedAtCollection = previous.AllocatedBytes;

        try
        {
            while (await timer.WaitForNextTickAsync(stopping).ConfigureAwait(false))
            {
                var current = sample();
                var allocatedInPeriod = current.AllocatedBytes - previous.AllocatedBytes;
                previous = current;

                if (!ShouldCollect(allocatedInPeriod, current.AllocatedBytes - allocatedAtCollection, current.Gen2Collections, limits))
                {
                    continue;
                }

                try
                {
                    var committedBefore = GC.GetGCMemoryInfo().TotalCommittedBytes;
                    var start = TimeProvider.System.GetTimestamp();

                    collect();

                    logger.InfoIdleMemoryTrimmed(ToMegabytes(current.AllocatedBytes - allocatedAtCollection), ToMegabytes(committedBefore),
                        ToMegabytes(GC.GetGCMemoryInfo().TotalCommittedBytes), TimeProvider.System.GetElapsedTime(start).TotalMilliseconds);
                }
                catch (Exception e)
                {
                    logger.ErrorIdleMemoryTrimFailed(e);
                }

                // also after a failure: the next attempt waits for the minimum again instead of repeating every period
                previous = sample();
                allocatedAtCollection = previous.AllocatedBytes;
            }
        }
        catch (OperationCanceledException)
        {
            // the host is stopping
        }
    }

    private static double ToMegabytes(long bytes)
    {
        return bytes / (double)BytesInMegabyte;
    }
}
