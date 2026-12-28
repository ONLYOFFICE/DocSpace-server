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

namespace ASC.ActiveDirectory.ComplexOperations;

public enum LdapAccessRightChangeKind
{
    Give,
    Take,

    /// <summary>Only when the user holds it: a right nobody recorded may have been given by hand.</summary>
    TakeIfHeld
}

public sealed record LdapAccessRightChange(LdapSettings.AccessRight Right, string UserId, LdapAccessRightChangeKind Kind);

/// <summary>The changes that bring the rights an earlier synchronization gave to the ones the LDAP groups give now.</summary>
public static class LdapAccessRightsPlan
{
    /// <remarks>
    /// The rights of the users in no group are taken first, so a failure to give a right does not leave them. For the
    /// others the full access is given first, and taken before the other rights are given, because its loss takes the right to
    /// each product too (<c>WebItemSecurity.SetProductAdministrator</c>). So only a user whose full access becomes a right to
    /// products has a moment without any. A user with the full access keeps the rights to products: they add nothing to it.
    /// </remarks>
    /// <param name="recorded">The rights the last synchronization gave.</param>
    /// <param name="wanted">The rights the LDAP groups give now.</param>
    /// <param name="currentUserId">Whoever started the synchronization: they keep their recorded rights when in no group.</param>
    public static List<LdapAccessRightChange> Changes(
        IReadOnlyDictionary<LdapSettings.AccessRight, List<string>> recorded,
        IReadOnlyDictionary<LdapSettings.AccessRight, List<string>> wanted,
        string currentUserId)
    {
        var full = wanted.TryGetValue(LdapSettings.AccessRight.FullAccess, out var users) ? users.ToHashSet() : [];
        var wantedUsers = wanted.SelectMany(r => r.Value).ToHashSet();

        return
        [
            .. recorded.OrderBy(r => r.Key).SelectMany(r => r.Value.Where(u => u != currentUserId && !wantedUsers.Contains(u))
                .Select(u => new LdapAccessRightChange(r.Key, u, LdapAccessRightChangeKind.Take))),
            .. full.Select(u => new LdapAccessRightChange(LdapSettings.AccessRight.FullAccess, u, LdapAccessRightChangeKind.Give)),
            .. wantedUsers.Except(full).SelectMany(u => Enum.GetValues<LdapSettings.AccessRight>()
                .Where(r => !wanted.TryGetValue(r, out var holders) || !holders.Contains(u))
                .Select(r => new LdapAccessRightChange(r, u, LdapAccessRightChangeKind.TakeIfHeld))),
            .. wanted.Where(r => r.Key != LdapSettings.AccessRight.FullAccess).SelectMany(r => r.Value
                .Select(u => new LdapAccessRightChange(r.Key, u, LdapAccessRightChangeKind.Give)))
        ];
    }
}
