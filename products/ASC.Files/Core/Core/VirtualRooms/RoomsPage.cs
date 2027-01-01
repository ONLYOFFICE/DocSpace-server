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

namespace ASC.Files.Core.VirtualRooms;

/// <summary>
/// A page of the Rooms section that the database cuts: a list sorted by the date of the last change or by the date of
/// creation and read with a page size. The reader gets the rooms that can stand on the page in the order of the
/// listing (the first <see cref="Limit"/> rooms by the date, the rooms that share the date of the last of them and the
/// rooms the account pinned) and leaves the totals of the whole list here. The listing sorts what it got with its own
/// comparer and cuts the page, as it does with a list read whole.
/// </summary>
public class RoomsPage
{
    private RoomsPage(SortedByType sortedBy, bool ascending, int limit)
    {
        SortedBy = sortedBy;
        Ascending = ascending;
        Limit = limit;
    }

    /// <summary>DateAndTime or DateAndTimeCreation.</summary>
    public SortedByType SortedBy { get; }

    public bool Ascending { get; }

    /// <summary>The number of rooms from the start of the list to the end of the page.</summary>
    public int Limit { get; }

    /// <summary>Set by the reader that cut the page. While false the list was read whole and the totals are not set.</summary>
    public bool Applied { get; set; }

    /// <summary>The number of rooms of the whole list.</summary>
    public int Total { get; set; }

    /// <summary>The files counters of the rooms of the whole list, added up.</summary>
    public int FilesCount { get; set; }

    /// <summary>The folders counters of the rooms of the whole list, added up, and one for each room.</summary>
    public int FoldersCount { get; set; }

    /// <summary>
    /// The page for a listing, or null when the list has to be read whole: no page size, or an order the database does
    /// not give as the listing does (the listing compares titles in natural order, counts tags, reads used space).
    /// </summary>
    public static RoomsPage For(OrderBy orderBy, int from, int count)
    {
        if (orderBy == null || count <= 0 || orderBy.SortedBy is not (SortedByType.DateAndTime or SortedByType.DateAndTimeCreation))
        {
            return null;
        }

        var start = Math.Max(from, 0);

        // one more row is read past the limit, to see whether the date of the last room goes on
        return start < int.MaxValue - count ? new RoomsPage(orderBy.SortedBy, orderBy.IsAsc, start + count) : null;
    }
}
