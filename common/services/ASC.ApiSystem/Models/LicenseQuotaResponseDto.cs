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
/// The use of the Document Server license.
/// </summary>
// No parameterless constructor: the XML formatter skips such a type, so the answer is JSON whatever the Accept header asks for.
public class LicenseQuotaResponseDto(Dictionary<string, DateTime> userQuota, DocumentServerLicenseDto license, int totalUsers, int portalUsers, int externalUsers, bool licenseTypeByUsers)
{
    /// <summary>
    /// The users that take a place in the license: the user ID and the date when the place becomes free, in UTC.
    /// Empty if there are none or the Document Server gave no data.
    /// </summary>
    /// <example>{"00000000-0000-0000-0000-000000000000":"2026-01-31T00:00:00Z"}</example>
    public Dictionary<string, DateTime> UserQuota { get; } = userQuota.ToDictionary(row => row.Key, row => BillingTime.AsUtc(row.Value));

    /// <summary>
    /// The Document Server license. Missing if the Document Server gave no license data.
    /// </summary>
    /// <example>{"users_count":100,"connections":0}</example>
    public DocumentServerLicenseDto License { get; init; } = license;

    /// <summary>
    /// The number of entries in `userQuota`.
    /// </summary>
    /// <example>12</example>
    public int TotalUsers { get; init; } = totalUsers;

    /// <summary>
    /// The number of `userQuota` entries whose ID is a GUID, as the IDs of portal accounts are.
    /// </summary>
    /// <example>10</example>
    public int PortalUsers { get; init; } = portalUsers;

    /// <summary>
    /// The number of `userQuota` entries with any other ID, such as anonymous users of an external link.
    /// </summary>
    /// <example>2</example>
    public int ExternalUsers { get; init; } = externalUsers;

    /// <summary>
    /// True if the license sets a number of users and no number of connections. False in every other case,
    /// also when there is no license data.
    /// </summary>
    /// <example>true</example>
    public bool LicenseTypeByUsers { get; init; } = licenseTypeByUsers;
}
