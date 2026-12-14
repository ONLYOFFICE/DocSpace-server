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

namespace ASC.Web.Api.ApiModels.ResponseDto;

/// <summary>
/// Whether the portal has a wallet top-up that is not finished yet.
/// </summary>
/// <example>
/// {
///   "status": "Processing"
/// }
/// </example>
public class OpenDepositDto
{
    /// <summary>
    /// The state of the wallet top-ups that are not finished yet. When one waits for the payer and another is in the
    /// bank, it is `ActionRequired`.
    /// </summary>
    /// <example>Processing</example>
    public OpenDepositStatus Status { get; init; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class OpenDepositDtoMapper
{
    [MapPropertyFromSource(nameof(OpenDepositDto.Status), Use = nameof(ToStatus))]
    public static partial OpenDepositDto Map(this OpenDepositInfo source);

    // A status this version does not know says nothing the client could show, so it is answered like a check billing
    // could not make (402), not taken for "no open top-up".
    private static OpenDepositStatus ToStatus(OpenDepositInfo source)
    {
        return source.GetKnownStatus() ?? throw new BillingException("The billing service answered an unknown top-up status");
    }
}
