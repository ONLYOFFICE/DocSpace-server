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

namespace ASC.Web.Studio.Core.Notify;

/// <summary>
/// What the digest letters of one portal have in common during one mailing: its newest events and the types of the
/// rooms they name. They are read once and not again for each recipient. Create one for a portal and a mailing, and
/// drop it afterwards.
/// </summary>
public class WhatsNewPortalData
{
    /// <summary>The number of events a letter is built from at most.</summary>
    public const int EventsPerLetter = 100;

    /// <summary>
    /// The number of events read for all recipients. A recipient gets no events of their own, so more are read than a
    /// letter needs; the recipient whose own events leave too few of these gets a read of their own.
    /// </summary>
    public const int EventsPerPortal = 2 * EventsPerLetter;

    // By product, which chooses the actions, and by language: the title of a private room is replaced in the events by a
    // text in the language of the recipient.
    private readonly Dictionary<(Guid ProductId, string Language), List<AuditEvent>> _events = [];
    private readonly Dictionary<int, int?> _roomTypes = [];

    /// <summary>
    /// The newest events of others for the recipient, at most <see cref="EventsPerLetter"/>.
    /// </summary>
    /// <param name="productId">The product whose events they are.</param>
    /// <param name="userId">The recipient.</param>
    /// <param name="language">The language of the recipient, which the events are read in.</param>
    /// <param name="read">Reads the newest events, at most the given number, without those of the given user when there is one.</param>
    public async Task<List<AuditEvent>> GetEventsAsync(Guid productId, Guid userId, string language, Func<Guid?, int, Task<IEnumerable<AuditEvent>>> read)
    {
        if (!_events.TryGetValue((productId, language), out var newest))
        {
            newest = (await read(null, EventsPerPortal)).ToList();
            _events[(productId, language)] = newest;
        }

        var ofOthers = newest.Where(e => e.UserId != userId).Take(EventsPerLetter).ToList();

        // fewer than read means that the period has no more events
        if (ofOthers.Count == EventsPerLetter || newest.Count < EventsPerPortal)
        {
            return ofOthers;
        }

        return (await read(userId, EventsPerLetter)).ToList();
    }

    /// <summary>
    /// The type of the room, or null when the room is not there any more.
    /// </summary>
    public async Task<int?> GetRoomTypeAsync(int roomId, Func<int, Task<int?>> read)
    {
        if (!_roomTypes.TryGetValue(roomId, out var roomType))
        {
            roomType = await read(roomId);
            _roomTypes[roomId] = roomType;
        }

        return roomType;
    }
}
