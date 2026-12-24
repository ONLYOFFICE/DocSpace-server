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
/// The state of the setup wizard of a portal.
/// </summary>
public class TenantWizardSettingsDto
{
    /// <summary>
    /// False while the setup wizard waits for the owner. True if the owner completed it, or the portal was
    /// registered without it.
    /// </summary>
    /// <example>true</example>
    public bool Completed { get; init; }

    /// <summary>
    /// The date and time when the state was saved, in UTC, while `completed` is false. If `completed` is true, no state
    /// is stored, and this is the time when the server read it, not the time of completion. The first portal of a new
    /// server installation has no saved date until then: 0001-01-01T00:00:00Z.
    /// </summary>
    /// <example>2026-01-15T10:30:00Z</example>
    public DateTime LastModified
    {
        get;
        // stored in UTC, but MySQL gives it back without a kind, and it would be written without the Z
        init => field = BillingTime.AsUtc(value);
    }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class TenantWizardSettingsDtoMapper
{
    public static partial TenantWizardSettingsDto Map(this WizardSettings source);
}
