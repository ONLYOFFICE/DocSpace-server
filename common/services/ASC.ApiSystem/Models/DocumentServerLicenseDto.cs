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
/// The license of the Document Server.
/// </summary>
public class DocumentServerLicenseDto
{
    /// <summary>
    /// The text of the license file. Missing if only the license fields are known.
    /// </summary>
    /// <example>{"customer_id":"customer123"}</example>
    public string OriginalLicense { get; init; }

    /// <summary>
    /// Whether the license allows branding.
    /// </summary>
    /// <example>true</example>
    public bool Branding { get; init; }

    /// <summary>
    /// Whether the license allows customization.
    /// </summary>
    /// <example>true</example>
    public bool Customization { get; init; }

    /// <summary>
    /// The `timelimited` flag of the license. It can be false for a license that has an end date, such as a trial.
    /// </summary>
    /// <example>false</example>
    public bool TimeLimited { get; init; }

    /// <summary>
    /// The date when the license starts, in UTC.
    /// </summary>
    /// <example>2026-01-01T00:00:00Z</example>
    [JsonPropertyName("start_date")]
    public DateTime StartDate
    {
        get;
        // a date without a zone is taken as UTC, as DocumentServiceLicense.ClassifyTrial takes the end date
        init => field = BillingTime.AsUtc(value);
    }

    /// <summary>
    /// The date when the license ends, in UTC.
    /// </summary>
    /// <example>2027-01-01T00:00:00Z</example>
    [JsonPropertyName("end_date")]
    public DateTime DueDate
    {
        get;
        init => field = BillingTime.AsUtc(value);
    }

    /// <summary>
    /// Whether the license is a trial.
    /// </summary>
    /// <example>false</example>
    public bool Trial { get; init; }

    /// <summary>
    /// The ID of the customer that owns the license.
    /// </summary>
    /// <example>customer123</example>
    [JsonPropertyName("customer_id")]
    public string CustomerId { get; init; }

    /// <summary>
    /// The key that identifies the license.
    /// </summary>
    /// <example>resource123</example>
    [JsonPropertyName("resource_key")]
    public string ResourceKey { get; init; }

    /// <summary>
    /// The number of users the license allows. 0 if the license does not count users.
    /// </summary>
    /// <example>100</example>
    [JsonPropertyName("users_count")]
    public int DSUsersCount { get; init; }

    /// <summary>
    /// The number of days after which a user frees the place in the license.
    /// </summary>
    /// <example>30</example>
    [JsonPropertyName("users_expire")]
    public int DSUsersExpire { get; init; }

    /// <summary>
    /// The number of simultaneous connections the license allows. 0 if the license does not count them.
    /// </summary>
    /// <example>0</example>
    [JsonPropertyName("connections")]
    public int DSConnections { get; init; }

    /// <summary>
    /// The signature of the license.
    /// </summary>
    /// <example>c2lnbmF0dXJl</example>
    [JsonPropertyName("signature")]
    public string Signature { get; init; }

    /// <summary>
    /// The `docspace_dev` flag of the license. False if the license has no such flag, which can be the case for
    /// a Docs Developer license too.
    /// </summary>
    /// <example>false</example>
    [JsonPropertyName("docspace_dev")]
    public bool Developer { get; init; }

    /// <summary>
    /// Whether the license allows the Automation API.
    /// </summary>
    /// <example>false</example>
    [JsonPropertyName("advanced_api")]
    public bool AutomationApi { get; init; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class DocumentServerLicenseDtoMapper
{
    public static partial DocumentServerLicenseDto Map(this License source);
}
