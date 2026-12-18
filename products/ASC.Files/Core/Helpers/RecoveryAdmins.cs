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
namespace ASC.Files.Core.Helpers;

/// <summary>
/// Who is a recovery administrator of a portal: the portal owner, and each user of the stored list who is an active
/// DocSpace admin at the moment of the call. The owner is never stored.
/// </summary>
public static class RecoveryAdmins
{
    /// <summary>
    /// The most ids a sent list may hold once repeats and the owner's id are left out: five people with the owner. A
    /// longer list stored earlier is still read.
    /// </summary>
    public const int Limit = 4;

    /// <summary>Whether <paramref name="userId"/> is a recovery administrator now.</summary>
    public static bool Is(Guid userId, Guid ownerId, IReadOnlyCollection<Guid> stored, Func<Guid, bool> isActiveAdmin)
    {
        return userId == ownerId || (stored.Contains(userId) && isActiveAdmin(userId));
    }

    /// <summary>The ids of the stored list that are recovery administrators now, in their stored order; the rest are dropped.</summary>
    public static List<Guid> Current(IEnumerable<Guid> stored, Guid ownerId, Func<Guid, bool> isActiveAdmin)
    {
        return [.. stored.Where(id => id != ownerId && isActiveAdmin(id))];
    }

    /// <summary>
    /// A sent list as it is stored: each id once, in the order first sent, without the owner. A missing list, or one
    /// that keeps more than <see cref="Limit"/> ids after that, is refused.
    /// </summary>
    public static List<Guid> Normalize(IReadOnlyCollection<Guid> sent, Guid ownerId)
    {
        if (sent == null)
        {
            throw new ArgumentException(null, "userIds");
        }

        List<Guid> stored = [.. sent.Distinct().Where(id => id != ownerId)];

        return stored.Count <= Limit ? stored : throw new ArgumentException(null, "userIds");
    }
}
