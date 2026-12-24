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

namespace ASC.ApiSystem.Models;

/// <summary>
/// The portals where the account can sign in.
/// </summary>
// No parameterless constructor: the XML formatter skips such a type, so the answer is JSON whatever the Accept header asks for.
public class PortalSignInResponseDto(IEnumerable<PortalSignInLinkDto> tenants)
{
    /// <summary>
    /// The portals with their sign-in links. Empty if no portal has an account of the third-party profile.
    /// </summary>
    /// <example>[{"portalName":"https://myportal.example.com","portalLink":"https://myportal.example.com/confirm"}]</example>
    public IEnumerable<PortalSignInLinkDto> Tenants { get; init; } = tenants;
}

/// <summary>
/// A portal with a sign-in link for the account.
/// </summary>
public class PortalSignInLinkDto
{
    /// <summary>
    /// The address of the portal with its scheme, not its short name.
    /// </summary>
    /// <example>https://myportal.example.com</example>
    public required string PortalName { get; init; }

    /// <summary>
    /// The link that signs the account in to this portal.
    /// </summary>
    /// <example>https://myportal.example.com/confirm</example>
    public required string PortalLink { get; init; }
}
