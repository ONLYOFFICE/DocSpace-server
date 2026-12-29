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
/// One answer about an account, kept by a scoped service while the same account of the same portal asks again: a page
/// asks the same question for every entry it lists.
/// </summary>
/// <remarks>
/// The portal is part of the key, as in the other answers the scoped services keep for a portal
/// (<see cref="PrivateRoomsGate"/>): a background scope may switch tenants. The answer is replaced as one reference:
/// the entries of a page are mapped side by side, and a reader gets either the answer kept before or the new one.
/// A write in the same scope does not drop the answer: it stays until another one is kept in its place or the scope
/// ends, which is why a scope without a request keeps none (see the <c>Keep</c> that takes <c>inRequest</c>).
/// </remarks>
internal sealed class AccountMemo<T>
{
    private Answer _answer;

    /// <summary>The answer kept for <paramref name="account"/> of the portal <paramref name="tenantId"/>, if it is the one kept.</summary>
    public bool TryGet(int tenantId, Guid account, out T value)
    {
        var answer = _answer;
        if (answer != null && answer.TenantId == tenantId && answer.Account == account)
        {
            value = answer.Value;

            return true;
        }

        value = default;

        return false;
    }

    /// <summary>Keeps <paramref name="value"/> as the answer for <paramref name="account"/> of the portal <paramref name="tenantId"/>, in place of the one kept before.</summary>
    public T Keep(int tenantId, Guid account, T value)
    {
        _answer = new Answer(tenantId, account, value);

        return value;
    }

    /// <summary>
    /// Keeps <paramref name="value"/> only while a request is served, and gives it back either way. A scope without a
    /// request (a file operation, a background task) can run on after the answer changed, so it keeps nothing and its
    /// owner asks every time, as it did before the answer was kept.
    /// </summary>
    public T Keep(int tenantId, Guid account, T value, bool inRequest)
    {
        return inRequest ? Keep(tenantId, account, value) : value;
    }

    private sealed record Answer(int TenantId, Guid Account, T Value);
}
