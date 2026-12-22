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

namespace ASC.MessagingSystem.EF.Context;

public partial class MessagesContext
{
    [PreCompileQuery]
    public Task<DateTime?> LastAuditEventDateAsync(int tenantId)
    {
        return Queries.LastAuditEventDateAsync(this, tenantId);
    }

    [PreCompileQuery]
    public Task<DateTime?> LastSuccessLoginDateAsync(int tenantId)
    {
        return Queries.LastSuccessLoginDateAsync(this, tenantId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbLoginEvent> LoginEventsAsync(int tenantId, Guid userId, IEnumerable<int> loginActions, DateTime date)
    {
        return Queries.LoginEventsAsync(this, tenantId, userId, loginActions, date);
    }

    [PreCompileQuery]
    public Task<int> DeleteLoginEventsAsync(int tenantId, int loginEventId)
    {
        return Queries.DeleteLoginEventsAsync(this, tenantId, loginEventId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbLoginEvent> LoginEventsByUserIdAsync(int tenantId, Guid userId)
    {
        return Queries.LoginEventsByUserIdAsync(this, tenantId, userId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbLoginEvent> LoginEventsByTenantIdAsync(int tenantId)
    {
        return Queries.LoginEventsByTenantIdAsync(this, tenantId);
    }

    [PreCompileQuery]
    public Task<DbLoginEvent> LoginEventsByIdAsync(int tenantId, int id)
    {
        return Queries.LoginEventsByIdAsync(this, tenantId, id);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbLoginEvent> LoginEventsExceptThisAsync(int tenantId, Guid userId, int loginEventId)
    {
        return Queries.LoginEventsExceptThisAsync(this, tenantId, userId, loginEventId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<Tuple<DbAuditEvent, DbFilesAuditReference>> GetAuditEventsByReferences(int tenantId, int entryId, byte entryType, int offset, int count, DateTime? fromDate, DateTime? toDate)
    {
        return Queries.GetAuditEventsByReferences(this, tenantId, entryId, entryType, offset, count, fromDate, toDate);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<Tuple<DbAuditEvent, DbFilesAuditReference>> GetAuditEventsByReferencesBefore(int tenantId, int entryId, byte entryType, int beforeEventId, int count, DateTime? fromDate, DateTime? toDate)
    {
        return Queries.GetAuditEventsByReferencesBefore(this, tenantId, entryId, entryType, beforeEventId, count, fromDate, toDate);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<Tuple<DbAuditEvent, DbFilesAuditReference>> GetFilteredAuditEventsByReferences(int tenantId, int entryId, byte entryType, int offset, int count, IEnumerable<int> filterFolderIds, IEnumerable<int> filterFilesIds, IEnumerable<int> filterFolderActions, IEnumerable<int> filterFileActions, DateTime? fromDate, DateTime? toDate)
    {
        return Queries.GetFilteredAuditEventsByReferences(this, tenantId, entryId, entryType, offset, count, filterFolderIds, filterFilesIds, filterFolderActions, filterFileActions, fromDate, toDate);
    }

    [PreCompileQuery]
    public Task<int> GetAuditEventsByReferencesTotalCount(int tenantId, int entryId, byte entryType, DateTime? fromDate, DateTime? toDate)
    {
        return Queries.GetAuditEventsByReferencesTotalCount(this, tenantId, entryId, entryType, fromDate, toDate);
    }

    [PreCompileQuery]
    public Task<int> GetFilteredAuditEventsByReferencesTotalCount(int tenantId, int entryId, byte entryType, IEnumerable<int> filterFolderIds, IEnumerable<int> filterFilesIds, IEnumerable<int> filterFolderActions, IEnumerable<int> filterFileActions, DateTime? fromDate, DateTime? toDate)
    {
        return Queries.GetFilteredAuditEventsByReferencesTotalCount(this, tenantId, entryId, entryType, filterFolderIds, filterFilesIds, filterFolderActions, filterFileActions, fromDate, toDate);
    }

    [PreCompileQuery]
    public Task<DbLoginEvent> LoginEventOfUserAsync(int tenantId, Guid userId, int id)
    {
        return Queries.LoginEventOfUserAsync(this, tenantId, userId, id);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbLoginEvent> SuccessfulLoginEventsBeforeAsync(int tenantId, Guid userId, int beforeId, int count)
    {
        return Queries.SuccessfulLoginEventsBeforeAsync(this, tenantId, userId, beforeId, count);
    }

    [PreCompileQuery]
    public Task<int> FailedLoginEventsCountAsync(int tenantId, Guid userId, string login, int afterId, int beforeId, DateTime since)
    {
        return Queries.FailedLoginEventsCountAsync(this, tenantId, userId, login, afterId, beforeId, since);
    }
}

static file class Queries
{
    // The last activity of a portal: the date only, newest by date. The (tenant_id, date) index serves that order
    // as a reverse range that stops at the first entry. Newest by id instead reads every event of the portal from
    // the table to sort them, or walks the primary key back through the events of every other portal.
    public static readonly Func<MessagesContext, int, Task<DateTime?>> LastAuditEventDateAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (MessagesContext ctx, int tenantId) =>
                ctx.AuditEvents
                    .Where(r => r.TenantId == tenantId)
                    .OrderByDescending(r => r.Date)
                    .Select(r => (DateTime?)r.Date)
                    .FirstOrDefault());

    // The same for the last successful sign-in, or sign-out: whoever signed out was signed in. The actions are the
    // list every other reader of successful sign-ins uses; a compiled query evaluates the field when it is compiled,
    // so they reach the database as a plain IN list of constants. EF.Constant must not wrap it: it expects a
    // parameter and fails to translate on the constant the compiled query has already made of the field.
    public static readonly Func<MessagesContext, int, Task<DateTime?>> LastSuccessLoginDateAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (MessagesContext ctx, int tenantId) =>
                ctx.LoginEvents
                    .Where(r => r.TenantId == tenantId
                                && (LoginActions.Success.Contains(r.Action ?? 0)
                                    || r.Action == (int)MessageAction.Logout))
                    .OrderByDescending(r => r.Date)
                    .Select(r => (DateTime?)r.Date)
                    .FirstOrDefault());

    public static readonly Func<MessagesContext, int, Guid, IEnumerable<int>, DateTime, IAsyncEnumerable<DbLoginEvent>> LoginEventsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (MessagesContext ctx, int tenantId, Guid userId, IEnumerable<int> loginActions, DateTime date) =>
                ctx.LoginEvents
                    .Where(r => r.TenantId == tenantId
                                && r.UserId == userId
                                && loginActions.Contains(r.Action ?? 0)
                                && r.Date >= date
                                && r.Active)
                    .OrderByDescending(r => r.Id)
                    .AsQueryable());

    public static readonly Func<MessagesContext, int, int, Task<int>> DeleteLoginEventsAsync =
        (MessagesContext ctx, int tenantId, int loginEventId) =>
            ctx.LoginEvents
                .Where(r => r.TenantId == tenantId && r.Id == loginEventId)
                .ExecuteUpdateAsync(r => r.SetProperty(p => p.Active, false));

    public static readonly Func<MessagesContext, int, Guid, IAsyncEnumerable<DbLoginEvent>> LoginEventsByUserIdAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (MessagesContext ctx, int tenantId, Guid userId) =>
                ctx.LoginEvents
                    .Where(r => r.TenantId == tenantId
                                && r.UserId == userId
                                && r.Active));

    public static readonly Func<MessagesContext, int, IAsyncEnumerable<DbLoginEvent>> LoginEventsByTenantIdAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery((MessagesContext ctx, int tenantId) =>
            ctx.LoginEvents.Where(r => r.TenantId == tenantId && r.Active));

    public static readonly Func<MessagesContext, int, int, Task<DbLoginEvent>> LoginEventsByIdAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery((MessagesContext ctx, int tenantId, int id) =>
            ctx.LoginEvents.SingleOrDefault(e => e.TenantId == tenantId && e.Id == id));

    public static readonly Func<MessagesContext, int, Guid, int, IAsyncEnumerable<DbLoginEvent>> LoginEventsExceptThisAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (MessagesContext ctx, int tenantId, Guid userId, int loginEventId) =>
                ctx.LoginEvents
                    .Where(r => r.TenantId == tenantId
                                && r.UserId == userId
                                && r.Id != loginEventId
                                && r.Active));

    public static readonly Func<MessagesContext, int, int, byte, int, int, DateTime?, DateTime?, IAsyncEnumerable<Tuple<DbAuditEvent, DbFilesAuditReference>>> GetAuditEventsByReferences =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (MessagesContext ctx, int tenantId, int entryId, byte entryType, int offset, int count, DateTime? fromDate, DateTime? toDate) =>
                ctx.AuditEvents.Join(
                        ctx.FilesAuditReferences,
                        e => e.Id,
                        r => r.AuditEventId, (@event, reference) => new { @event, reference })
                    .Where(x =>
                        x.@event.TenantId == tenantId &&
                        x.reference.EntryId == entryId &&
                        x.reference.EntryType == entryType &&
                        (fromDate == null || x.@event.Date >= fromDate) &&
                        (toDate == null || x.@event.Date <= toDate))
                    .OrderByDescending(x => x.@event.Id)
                    .Skip(offset)
                    .Take(count)
                    .Select(x => new Tuple<DbAuditEvent, DbFilesAuditReference>(x.@event, x.reference)));

    // The history of an entry, newest first, resuming below an event id instead of skipping an offset. The cursor
    // and the order are on the reference's event id, equal to the event's own through the join: the reference key
    // (entry_id, entry_type, audit_event_id) serves them as a reverse range that stops at the batch size, while an
    // order on the event's id is sorted over every event of the portal.
    public static readonly Func<MessagesContext, int, int, byte, int, int, DateTime?, DateTime?, IAsyncEnumerable<Tuple<DbAuditEvent, DbFilesAuditReference>>> GetAuditEventsByReferencesBefore =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (MessagesContext ctx, int tenantId, int entryId, byte entryType, int beforeEventId, int count, DateTime? fromDate, DateTime? toDate) =>
                ctx.AuditEvents.Join(
                        ctx.FilesAuditReferences,
                        e => e.Id,
                        r => r.AuditEventId, (@event, reference) => new { @event, reference })
                    .Where(x =>
                        x.@event.TenantId == tenantId &&
                        x.reference.EntryId == entryId &&
                        x.reference.EntryType == entryType &&
                        x.reference.AuditEventId < beforeEventId &&
                        (fromDate == null || x.@event.Date >= fromDate) &&
                        (toDate == null || x.@event.Date <= toDate))
                    .OrderByDescending(x => x.reference.AuditEventId)
                    .Take(count)
                    .Select(x => new Tuple<DbAuditEvent, DbFilesAuditReference>(x.@event, x.reference)));

    public static readonly Func<MessagesContext, int, int, byte, int, int, IEnumerable<int>, IEnumerable<int>, IEnumerable<int>, IEnumerable<int>, DateTime?, DateTime?, IAsyncEnumerable<Tuple<DbAuditEvent, DbFilesAuditReference>>> GetFilteredAuditEventsByReferences =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (MessagesContext ctx, int tenantId, int entryId, byte entryType, int offset, int count, IEnumerable<int> folders, IEnumerable<int> files, IEnumerable<int> filterFolderActions, IEnumerable<int> filterFileActions, DateTime? fromDate, DateTime? toDate) =>
                 ctx.AuditEvents
                        .Join(ctx.FilesAuditReferences,
                            e => e.Id,
                            r => r.AuditEventId, (@event, reference) => new { @event, reference })
                        .Where(x => x.@event.TenantId == tenantId &&
                                 (x.reference.EntryId == entryId ||
                                 (folders.Contains(x.reference.EntryId) && filterFolderActions.Contains(x.@event.Action ?? 0) && x.reference.EntryType == 1) ||
                                 (files.Contains(x.reference.EntryId) && filterFileActions.Contains(x.@event.Action ?? 0) && x.reference.EntryType == 2)) &&
                                 (fromDate == null || x.@event.Date >= fromDate) &&
                                 (toDate == null || x.@event.Date <= toDate))
                    .OrderByDescending(x => x.@event.Id)
                    .GroupBy(x => x.@event.Id)
                    .Where(g => g.Count() > 1)
                    .Skip(offset)
                    .Take(count)
                    .Select(g =>
                            new Tuple<DbAuditEvent, DbFilesAuditReference>(g.FirstOrDefault().@event, g.FirstOrDefault().reference)));

    public static readonly Func<MessagesContext, int, int, byte, DateTime?, DateTime?, Task<int>> GetAuditEventsByReferencesTotalCount =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (MessagesContext ctx, int tenantId, int entryId, byte entryType, DateTime? fromDate, DateTime? toDate) =>
                ctx.AuditEvents
                    .Join(ctx.FilesAuditReferences,
                        e => e.Id,
                        r => r.AuditEventId, (@event, reference) => new { @event, reference })
                    .Count(x => x.@event.TenantId == tenantId &&
                                x.reference.EntryId == entryId &&
                                x.reference.EntryType == entryType &&
                                (fromDate == null || x.@event.Date >= fromDate) &&
                                (toDate == null || x.@event.Date <= toDate)));

    public static readonly Func<MessagesContext, int, int, byte, IEnumerable<int>, IEnumerable<int>, IEnumerable<int>, IEnumerable<int>, DateTime?, DateTime?, Task<int>> GetFilteredAuditEventsByReferencesTotalCount =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (MessagesContext ctx, int tenantId, int entryId, byte entryType, IEnumerable<int> folders, IEnumerable<int> files, IEnumerable<int> filterFolderActions, IEnumerable<int> filterFileActions, DateTime? fromDate, DateTime? toDate) =>
                ctx.AuditEvents
                    .Join(ctx.FilesAuditReferences,
                        e => e.Id,
                        r => r.AuditEventId, (@event, reference) => new { @event, reference })
                    .Where(x =>
                        x.@event.TenantId == tenantId &&
                        (x.reference.EntryId == entryId ||
                         (folders.Contains(x.reference.EntryId) && filterFolderActions.Contains(x.@event.Action ?? 0) && x.reference.EntryType == 1) ||
                         (files.Contains(x.reference.EntryId) && filterFileActions.Contains(x.@event.Action ?? 0) && x.reference.EntryType == 2)) &&
                        (fromDate == null || x.@event.Date >= fromDate) &&
                        (toDate == null || x.@event.Date <= toDate))
                    .GroupBy(x => x.@event.Id)
                    .Select(g => new
                    {
                        Id = g.Key,
                        UniqueEntryCount = g.Select(x => x.reference.EntryId).Distinct().Count()
                    })
                    .Count(g => g.UniqueEntryCount > 1));

    // The three reads of the suspicious-login check (SuspiciousLoginNotifier.CheckAsync), in the order it makes them.
    // The action lists are the fields of LoginActions, evaluated when the query is compiled: they reach the database
    // as an IN list of constants.
    public static readonly Func<MessagesContext, int, Guid, int, Task<DbLoginEvent>> LoginEventOfUserAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (MessagesContext ctx, int tenantId, Guid userId, int id) =>
                ctx.LoginEvents.FirstOrDefault(e => e.Id == id && e.TenantId == tenantId && e.UserId == userId));

    public static readonly Func<MessagesContext, int, Guid, int, int, IAsyncEnumerable<DbLoginEvent>> SuccessfulLoginEventsBeforeAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (MessagesContext ctx, int tenantId, Guid userId, int beforeId, int count) =>
                ctx.LoginEvents
                    .Where(e => e.TenantId == tenantId
                                && e.UserId == userId
                                && e.Id < beforeId
                                && e.Action.HasValue
                                && LoginActions.Success.Contains(e.Action.Value))
                    .OrderByDescending(e => e.Id)
                    .Take(count));

    public static readonly Func<MessagesContext, int, Guid, string, int, int, DateTime, Task<int>> FailedLoginEventsCountAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (MessagesContext ctx, int tenantId, Guid userId, string login, int afterId, int beforeId, DateTime since) =>
                ctx.LoginEvents
                    .Count(e => e.TenantId == tenantId
                                && e.Date >= since
                                && e.Id > afterId
                                && e.Id < beforeId
                                && (e.UserId == userId || e.Login == login)
                                && e.Action.HasValue
                                && LoginActions.Fail.Contains(e.Action.Value)));
}
