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

namespace ASC.Files.Core.Data;

/// <summary>
/// Whether an account owns a linked "new" tag, as the tag DAOs of one scope have read it. Every read of what is new
/// in a folder starts from that question, and a start page asks it for several of its sections.
/// </summary>
/// <remarks>
/// <para>
/// The answer is kept as the task that reads it, so callers that ask at the same moment wait for one query. It is
/// kept only while a request is served, with its portal and account: a scope without a request (a file operation, the
/// queue that marks entries) runs on while other scopes write marks, so it asks every time. A read that failed is
/// not kept.
/// </para>
/// <para>
/// The DAO of the stored entries and the one of the connected storages write the same tables, so they share this
/// object, and a write through either of them that may link a tag forgets the answer (<see cref="Linking"/>). A
/// write that removes links does not: an answer "owns one" kept past it costs the queries the answer "owns none"
/// would have saved, and no mark. A mark another request makes while this one is served is seen by the next
/// request, as it is when it is made right after the read.
/// </para>
/// <para>
/// That holds for what a request answers with. A caller that stores what it derives from the answer past the request
/// asks with <c>readNow</c>: the answer is then read again, and kept in place of the earlier one. A caller that
/// decides a write from reads that start from the answer has just read a linked tag of the account, and says so
/// (<see cref="Note"/>): "owns one" is kept without a read, and those reads go to the database.
/// </para>
/// </remarks>
[Scope]
internal sealed class NewTagOwnerMemo(IHttpContextAccessor httpContextAccessor)
{
    private readonly Lock _gate = new();
    private Kept _kept;

    /// <summary>
    /// The answer for <paramref name="subject"/> of the portal <paramref name="tenantId"/>: the one the scope keeps,
    /// otherwise the one <paramref name="read"/> gives. With <paramref name="readNow"/> the kept one is not used:
    /// the answer is read again and kept in its place.
    /// </summary>
    public Task<bool> GetAsync(int tenantId, Guid subject, Func<int, Guid, Task<bool>> read, bool readNow = false)
    {
        if (httpContextAccessor?.HttpContext == null)
        {
            return read(tenantId, subject);
        }

        Kept kept;

        lock (_gate)
        {
            kept = _kept;

            if (readNow || kept == null || kept.TenantId != tenantId || kept.Subject != subject || kept.Failed)
            {
                // the read starts outside the lock, when the first caller asks for the value
                _kept = kept = new Kept(tenantId, subject, new Lazy<Task<bool>>(() => ReadAsync(read, tenantId, subject)));
            }
        }

        return kept.Answer.Value;
    }

    // a read that throws before its first await fails the task as well, so the next caller reads again
    private static async Task<bool> ReadAsync(Func<int, Guid, Task<bool>> read, int tenantId, Guid subject)
    {
        return await read(tenantId, subject);
    }

    /// <summary>
    /// Tells the scope that a caller has just read a linked "new" tag of <paramref name="subject"/>: while a request
    /// is served, the answer becomes "owns one" without a read. For a caller that goes on to decide a write from
    /// reads that start from the answer, whatever the request read before.
    /// </summary>
    public void Note(int tenantId, Guid subject)
    {
        if (httpContextAccessor?.HttpContext == null)
        {
            return;
        }

        lock (_gate)
        {
            _kept = new Kept(tenantId, subject, _ownsOne);
        }
    }

    private static readonly Lazy<Task<bool>> _ownsOne = new(() => Task.FromResult(true));

    /// <summary>
    /// Marks a write that may link a tag. The answer is forgotten when the write starts and again when it ends, so an
    /// answer read while the write was under way does not outlive it.
    /// </summary>
    public LinkingScope Linking()
    {
        Forget();

        return new LinkingScope(this);
    }

    private void Forget()
    {
        lock (_gate)
        {
            _kept = null;
        }
    }

    private sealed record Kept(int TenantId, Guid Subject, Lazy<Task<bool>> Answer)
    {
        public bool Failed => Answer.IsValueCreated && (Answer.Value.IsFaulted || Answer.Value.IsCanceled);
    }

    public readonly struct LinkingScope(NewTagOwnerMemo memo) : IDisposable
    {
        public void Dispose()
        {
            memo.Forget();
        }
    }
}
