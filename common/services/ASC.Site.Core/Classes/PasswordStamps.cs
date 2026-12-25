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

namespace ASC.Site.Core.Classes;

/// <summary>The latest "password change instructions sent" audit event of a portal for one target.</summary>
public readonly record struct PasswordInstructionsEvent(int TenantId, string Target, DateTime Date);

/// <summary>When the password of a portal's user was last changed, as <c>core_usersecurity</c> keeps it.</summary>
public readonly record struct PasswordChange(int TenantId, Guid UserId, DateTime? LastModified);

/// <summary>
/// The password stamp of each account of a region: the later of the last "password change instructions sent"
/// audit event and the last password change. A link to change the password carries it, so that a newer request
/// or a changed password makes the older link invalid.
/// </summary>
public static class PasswordStamps
{
    /// <summary>
    /// Matches the rows read for a whole region to its accounts by portal and user. The rows are read with one
    /// list of portals and one list of users, so they may hold an event of a listed user on another listed portal;
    /// such a row belongs to no account and is left out.
    /// </summary>
    public static Dictionary<(int TenantId, Guid UserId), DateTime> Resolve(
        IEnumerable<TenantUser> users,
        IEnumerable<PasswordInstructionsEvent> events,
        IEnumerable<PasswordChange> changes)
    {
        var eventDates = new Dictionary<(int, Guid), DateTime>();

        foreach (var e in events)
        {
            // The target of this audit action is the user id; the column is text.
            if (!Guid.TryParse(e.Target, out var userId))
            {
                continue;
            }

            var key = (e.TenantId, userId);

            if (!eventDates.TryGetValue(key, out var known) || e.Date > known)
            {
                eventDates[key] = e.Date;
            }
        }

        var changeDates = ChangeDates(changes);

        var result = new Dictionary<(int TenantId, Guid UserId), DateTime>();

        foreach (var user in users)
        {
            var key = (user.TenantId, user.UserId);
            var eventDate = eventDates.GetValueOrDefault(key, DateTime.MinValue);

            result[key] = changeDates.TryGetValue(key, out var changeDate) && changeDate >= eventDate ? changeDate : eventDate;
        }

        return result;
    }

    /// <summary>
    /// The date an instructions event has to be later than to change the stamp of any of the accounts: the earliest
    /// of their password changes. An event that is not later than the change of its own account leaves that stamp
    /// alone, and no change of the accounts is earlier than this date. Null when an account has no dated change:
    /// its stamp is then the date of its latest event, however old.
    /// </summary>
    public static DateTime? EventsOfInterestSince(IEnumerable<TenantUser> users, IEnumerable<PasswordChange> changes)
    {
        var changeDates = ChangeDates(changes);
        DateTime? since = null;

        foreach (var user in users)
        {
            if (!changeDates.TryGetValue((user.TenantId, user.UserId), out var changeDate))
            {
                return null;
            }

            if (since is null || changeDate < since)
            {
                since = changeDate;
            }
        }

        return since;
    }

    /// <summary>
    /// Puts the stamps of the two regions into one set. A portal id is unique within its region only, so the region
    /// is part of the key.
    /// </summary>
    public static Dictionary<(TenantRegion Region, int TenantId, Guid UserId), DateTime> ByRegion(
        IReadOnlyDictionary<(int TenantId, Guid UserId), DateTime> eu,
        IReadOnlyDictionary<(int TenantId, Guid UserId), DateTime> us)
    {
        var result = new Dictionary<(TenantRegion Region, int TenantId, Guid UserId), DateTime>();

        foreach (var (key, stamp) in eu)
        {
            result[(TenantRegion.Eu, key.TenantId, key.UserId)] = stamp;
        }

        foreach (var (key, stamp) in us)
        {
            result[(TenantRegion.Us, key.TenantId, key.UserId)] = stamp;
        }

        return result;
    }

    private static Dictionary<(int, Guid), DateTime> ChangeDates(IEnumerable<PasswordChange> changes)
    {
        var changeDates = new Dictionary<(int, Guid), DateTime>();

        foreach (var c in changes)
        {
            if (c.LastModified.HasValue)
            {
                changeDates[(c.TenantId, c.UserId)] = c.LastModified.Value;
            }
        }

        return changeDates;
    }
}
