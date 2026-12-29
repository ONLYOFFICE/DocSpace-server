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

namespace ASC.Files.Core.Security;

/// <summary>
/// The share records one request has read for a set of subjects. The listings of a start page each ask for the
/// records of the subjects of the calling account, some with the links available to it and some without.
/// </summary>
/// <remarks>
/// <para>
/// One read is kept, with its portal, as the task that makes it: a caller that asks for the same subjects, or for a
/// part of them, while it is made waits for it instead of sending a query of its own. The records of a part of the
/// subjects are the records of the kept read whose subject is one of them, which is what a read for that part alone
/// returns: the query selects by the subject and by nothing else of the list. A read that failed is not kept.
/// </para>
/// <para>
/// Nothing is kept in a scope without a request (a file operation, a background task), which runs on while other
/// scopes write. The lists handed out, and the records in them, are shared by the callers of the request: they are
/// read, never changed. The security DAO forgets the read when one of its writes starts and when it ends
/// (<see cref="Writing"/>), so a listing made after such a write of the same request reads again. The other writers
/// of share records (the deletion of a folder or a file, the conversion of an AI agent, a third-party account) do
/// not: a listing after one of them in the same request is answered from the kept read.
/// </para>
/// </remarks>
[Scope]
public sealed class SubjectRecordsMemo(IHttpContextAccessor httpContextAccessor)
{
    private readonly Lock _gate = new();
    private Kept _kept;

    /// <summary>
    /// The records of <paramref name="subjects"/> of the portal <paramref name="tenantId"/>: those of the read the
    /// request keeps when it covers the subjects, otherwise the ones <paramref name="read"/> returns, kept in place
    /// of the read kept before.
    /// </summary>
    public Task<List<FileShareRecord<string>>> GetAsync(int tenantId, HashSet<Guid> subjects, Func<HashSet<Guid>, Task<List<FileShareRecord<string>>>> read)
    {
        if (httpContextAccessor?.HttpContext == null)
        {
            return read(subjects);
        }

        Kept kept;

        lock (_gate)
        {
            kept = _kept;

            if (kept == null || kept.TenantId != tenantId || kept.Failed || !subjects.IsSubsetOf(kept.Subjects))
            {
                // a copy: the caller's set may change later, what the read covers may not.
                // The read starts outside the lock, when the first caller asks for the value.
                var covered = new HashSet<Guid>(subjects);
                _kept = kept = new Kept(tenantId, covered, new Lazy<Task<List<FileShareRecord<string>>>>(() => ReadAsync(read, covered)));
            }
        }

        return kept.RecordsOf(subjects);
    }

    // a read that throws before its first await fails the task as well, so the next caller reads again
    private static async Task<List<FileShareRecord<string>>> ReadAsync(Func<HashSet<Guid>, Task<List<FileShareRecord<string>>>> read, HashSet<Guid> subjects)
    {
        return await read(subjects);
    }

    /// <summary>The records of <paramref name="subjects"/> from the read the request keeps, when it covers them; null otherwise.</summary>
    public Task<List<FileShareRecord<string>>> Find(int tenantId, IReadOnlyCollection<Guid> subjects)
    {
        if (httpContextAccessor?.HttpContext == null)
        {
            return null;
        }

        Kept kept;

        lock (_gate)
        {
            kept = _kept;
        }

        if (kept == null || kept.TenantId != tenantId || kept.Failed)
        {
            return null;
        }

        var asked = subjects as HashSet<Guid> ?? [.. subjects];

        return asked.IsSubsetOf(kept.Subjects) ? kept.RecordsOf(asked) : null;
    }

    /// <summary>
    /// Marks a write of share records. The read is forgotten when the write starts and again when it ends, so a read
    /// made while the write was under way does not outlive it.
    /// </summary>
    public WritingScope Writing()
    {
        Forget();

        return new WritingScope(this);
    }

    private void Forget()
    {
        lock (_gate)
        {
            _kept = null;
        }
    }

    private sealed record Kept(int TenantId, HashSet<Guid> Subjects, Lazy<Task<List<FileShareRecord<string>>>> Records)
    {
        public bool Failed => Records.IsValueCreated && (Records.Value.IsFaulted || Records.Value.IsCanceled);

        /// <summary>The records of <paramref name="subjects"/>, which the read covers: the list of the read itself when they are all it asked for.</summary>
        public Task<List<FileShareRecord<string>>> RecordsOf(HashSet<Guid> subjects)
        {
            return subjects.Count == Subjects.Count ? Records.Value : PartAsync(Records.Value, subjects);
        }

        private static async Task<List<FileShareRecord<string>>> PartAsync(Task<List<FileShareRecord<string>>> read, HashSet<Guid> subjects)
        {
            var part = new List<FileShareRecord<string>>();

            foreach (var record in await read)
            {
                if (subjects.Contains(record.Subject))
                {
                    part.Add(record);
                }
            }

            return part;
        }
    }

    public readonly struct WritingScope(SubjectRecordsMemo memo) : IDisposable
    {
        public void Dispose()
        {
            memo.Forget();
        }
    }
}
