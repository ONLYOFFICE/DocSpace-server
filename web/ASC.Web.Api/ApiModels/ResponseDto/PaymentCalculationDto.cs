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
/// The parameters of the calculated payment amount.
/// </summary>
public class PaymentCalculationDto
{
    /// <summary>
    /// The operation unique identifier.
    /// </summary>
    /// <example>123456789</example>
    public long OperationId { get; init; }

    /// <summary>
    /// The calculated payment amount.
    /// </summary>
    /// <example>10.0</example>
    public decimal Amount { get; init; }

    /// <summary>
    /// The three-character ISO 4217 currency symbol used for the payment calculation.
    /// </summary>
    /// <example>USD</example>
    public string Currency { get; init; }

    /// <summary>
    /// The quantity associated with the payment calculation.
    /// </summary>
    /// <example>1</example>
    public int Quantity { get; init; }

    /// <summary>
    /// The bonuses of the portal that do not pay for this purchase, in the currency of the wallet account:
    /// the wallet money alone has to cover `amount`. It is absent when the bonuses can pay, when the portal has none, or when the billing service does not
    /// report it.
    /// </summary>
    /// <example>5.0</example>
    public decimal? GoodwillNotApplied { get; init; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class PaymentCalculationDtoMapper
{
    public static partial PaymentCalculationDto Map(this PaymentCalculation source);
}
