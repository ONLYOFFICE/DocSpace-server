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

namespace ASC.Core.Data;

/// <summary>
/// Adds to the quota rows of a portal for the callers of one process together. Every stored file adds to the row of
/// its portal, and the database keeps a row locked from its update to the commit, so the additions of one portal run
/// one after another, each for the time of a commit. The additions that arrive while one is being written wait here
/// instead of in the database and then go out as one write with their sum: one update of each row and one commit for
/// all of them. A caller still returns only after the write that carries its addition is committed, and gets the
/// failure of that write.
/// </summary>
[Singleton]
public class TenantQuotaRowCombiner
{
    private readonly Lock _lock = new();

    // The portals with an addition in flight; an entry leaves when its last write ends, so the size follows the
    // writes in flight, not the portals of the installation. Guarded by _lock, which is never held over a write.
    private readonly Dictionary<int, Portal> _portals = [];

    /// <summary>
    /// Adds the counters of the rows to their stored rows and returns the rows of the caller that are not stored yet.
    /// </summary>
    /// <param name="rows">The rows of one change: the portal's and the owner's.</param>
    /// <param name="write">
    /// Adds the given rows in one transaction, in the order given, and returns those of them that no stored row took.
    /// Called with the rows of the caller, or with the sum of several callers.
    /// </param>
    public async Task<List<TenantQuotaRow>> AddAsync(IReadOnlyList<TenantQuotaRow> rows, Func<IReadOnlyList<TenantQuotaRow>, Task<List<TenantQuotaRow>>> write)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(write);

        if (rows.Count == 0 || rows.Any(r => r.TenantId != rows[0].TenantId))
        {
            // nothing to share a write with: the rows of several portals go out as they are
            return await write(rows);
        }

        var tenantId = rows[0].TenantId;
        var call = new Call(rows);
        Portal portal;
        bool writes;

        lock (_lock)
        {
            if (!_portals.TryGetValue(tenantId, out portal))
            {
                portal = new Portal();
                _portals.Add(tenantId, portal);
            }

            portal.Waiting.Add(call);
            writes = !portal.Writing;
            portal.Writing = true;
        }

        if (!writes && !await call.Turn.Task)
        {
            // another caller wrote this addition with its own
            return await call.Result.Task;
        }

        // This caller writes for everyone who waits by now, itself included, and then passes the turn on: each write
        // runs in the request of a caller whose addition it carries.
        List<Call> batch;

        lock (_lock)
        {
            batch = portal.Waiting;
            portal.Waiting = [];
        }

        try
        {
            var notStored = await write(Sum(batch.Select(c => c.Rows)));

            foreach (var other in batch)
            {
                other.Result.TrySetResult(NotStoredOf(other.Rows, notStored));
            }
        }
        catch (Exception e)
        {
            foreach (var other in batch)
            {
                other.Result.TrySetException(e);
            }
        }
        finally
        {
            Call next = null;

            lock (_lock)
            {
                if (portal.Waiting.Count > 0)
                {
                    next = portal.Waiting[0];
                }
                else
                {
                    portal.Writing = false;
                    _portals.Remove(tenantId);
                }
            }

            foreach (var other in batch)
            {
                if (other != call)
                {
                    other.Turn.TrySetResult(false);
                }
            }

            next?.Turn.TrySetResult(true);
        }

        return await call.Result.Task;
    }

    /// <summary>
    /// The rows of several calls as one write: one row per owner and path with the sum of its counters, the rows of
    /// owners first and the portal's rows last, each group ordered by path and owner. The portal's row is the one
    /// every write of the portal needs, so it is locked last, for the commit only; the fixed order of the owners keeps
    /// two processes of this version from locking the same two rows in opposite orders. A process of the version
    /// before it wrote the rows as its caller gave them, the portal's row first: while both versions run next to each
    /// other during an update, the two orders can meet.
    /// </summary>
    internal static List<TenantQuotaRow> Sum(IEnumerable<IReadOnlyList<TenantQuotaRow>> calls)
    {
        return calls.SelectMany(rows => rows)
            .GroupBy(r => (r.TenantId, r.UserId, r.Path))
            .Select(g => g.Count() == 1
                ? g.First()
                : new TenantQuotaRow
                {
                    TenantId = g.Key.TenantId,
                    UserId = g.Key.UserId,
                    Path = g.Key.Path,
                    Tag = g.First().Tag,
                    Counter = g.Sum(r => r.Counter),
                    LastModified = g.Max(r => r.LastModified)
                })
            .OrderBy(r => r.UserId == Guid.Empty)
            .ThenBy(r => r.Path, StringComparer.Ordinal)
            .ThenBy(r => r.UserId)
            .ToList();
    }

    // A row of the sum that no stored row took was added for none of its callers: each gets its own row back.
    private static List<TenantQuotaRow> NotStoredOf(IReadOnlyList<TenantQuotaRow> rows, List<TenantQuotaRow> notStored)
    {
        if (notStored == null || notStored.Count == 0)
        {
            return [];
        }

        return rows.Where(r => notStored.Exists(n => n.TenantId == r.TenantId && n.UserId == r.UserId && n.Path == r.Path)).ToList();
    }

    private sealed class Portal
    {
        public List<Call> Waiting { get; set; } = [];
        public bool Writing { get; set; }
    }

    private sealed class Call(IReadOnlyList<TenantQuotaRow> rows)
    {
        public IReadOnlyList<TenantQuotaRow> Rows { get; } = rows;

        // true: the caller writes for those who wait; false: its addition was written by another caller
        public TaskCompletionSource<bool> Turn { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<List<TenantQuotaRow>> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
