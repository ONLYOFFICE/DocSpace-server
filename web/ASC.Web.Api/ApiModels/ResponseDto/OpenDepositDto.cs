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
/// Whether the portal has a wallet top-up that is not finished yet, and the top-ups themselves.
/// </summary>
/// <example>
/// {
///   "status": "ActionRequired",
///   "deposits": [
///     {
///       "id": "in_1QAbc",
///       "status": "ActionRequired",
///       "amount": 50.0,
///       "currency": "USD",
///       "chargedAmount": 55.0,
///       "chargedCurrency": "USD",
///       "created": "2026-12-14T08:13:20Z",
///       "url": "https://invoice.stripe.com/i/abc"
///     }
///   ]
/// }
/// </example>
public class OpenDepositDto
{
    /// <summary>
    /// The state of the wallet top-ups that are not finished yet. When one waits for the payer and another is in the
    /// bank, it is `ActionRequired`.
    /// </summary>
    /// <example>ActionRequired</example>
    public OpenDepositStatus Status { get; init; }

    /// <summary>
    /// The top-ups that are not finished yet, oldest first. It is empty when none is open, which is when `status` is
    /// `None`.
    /// </summary>
    /// <example>[{"id": "in_1QAbc", "status": "ActionRequired", "amount": 50.0, "currency": "USD", "chargedAmount": 55.0, "chargedCurrency": "USD", "created": "2026-12-14T08:13:20Z", "url": "https://invoice.stripe.com/i/abc"}]</example>
    public List<OpenDepositItemDto> Deposits { get; set; }
}

/// <summary>
/// One wallet top-up that is not finished yet: how much it is for, what the bank charges, and where the payer can see it.
/// </summary>
public class OpenDepositItemDto
{
    /// <summary>
    /// The identifier of the top-up's invoice at the payment provider, for support and for reconciliation with the
    /// bank statement.
    /// </summary>
    /// <example>in_1QAbc</example>
    public string Id { get; init; }

    /// <summary>
    /// The state of this one top-up: `Processing` while the bank settles it, `ActionRequired` while it waits for the
    /// payer.
    /// </summary>
    /// <example>ActionRequired</example>
    public OpenDepositStatus Status { get; init; }

    /// <summary>
    /// The amount the top-up adds to the wallet, before tax, in `currency`. Show this amount to the payer rather than
    /// `chargedAmount`.
    /// </summary>
    /// <example>50.0</example>
    public decimal Amount { get; init; }

    /// <summary>
    /// The currency of `amount`, as an upper-case three-letter ISO 4217 code.
    /// </summary>
    /// <example>USD</example>
    public string Currency { get; init; }

    /// <summary>
    /// What the bank actually charges for the top-up, with tax, in `chargedCurrency`. It differs from `amount` for a
    /// taxed or a SEPA payment, and is meant for reconciliation rather than for display.
    /// </summary>
    /// <example>55.0</example>
    public decimal ChargedAmount { get; init; }

    /// <summary>
    /// The currency of `chargedAmount`, as an upper-case three-letter ISO 4217 code. A SEPA transfer is charged in
    /// `EUR` whatever `currency` is.
    /// </summary>
    /// <example>USD</example>
    public string ChargedCurrency { get; init; }

    /// <summary>
    /// When the top-up's invoice was created, as an ISO 8601 timestamp that carries its own offset: that of the
    /// portal's time zone, written as `Z` for a portal in UTC.
    /// </summary>
    /// <example>2026-12-14T08:13:20Z</example>
    public ApiDateTime Created { get; init; }

    /// <summary>
    /// The provider's page of the invoice, where the payer can see the payment and, when `status` is `ActionRequired`,
    /// finish it.
    /// </summary>
    /// <example>https://invoice.stripe.com/i/abc</example>
    public string Url { get; init; }
}

[Scope]
[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public partial class OpenDepositDtoMapper(ApiDateTimeHelper apiDateTimeHelper)
{
    public OpenDepositDto Map(OpenDepositInfo source)
    {
        var result = MapInfo(source);

        // The billing service answers "no open top-up" with an empty list; a missing list is normalised to empty too,
        // so the field is never null on the wire.
        result.Deposits ??= [];

        return result;
    }

    [MapPropertyFromSource(nameof(OpenDepositDto.Status), Use = nameof(ToInfoStatus))]
    private partial OpenDepositDto MapInfo(OpenDepositInfo source);

    [MapPropertyFromSource(nameof(OpenDepositItemDto.Status), Use = nameof(ToDepositStatus))]
    private partial OpenDepositItemDto MapItem(OpenDeposit source);

    // A status this version does not know says nothing the client could show, so it is answered like a check billing
    // could not make (402), not taken for "no open top-up". The same holds for the status of one top-up.
    private static OpenDepositStatus ToInfoStatus(OpenDepositInfo source)
    {
        return source.GetKnownStatus() ?? throw new BillingException("The billing service answered an unknown top-up status");
    }

    private static OpenDepositStatus ToDepositStatus(OpenDeposit source)
    {
        return source.GetKnownStatus() ?? throw new BillingException("The billing service answered an unknown top-up status");
    }

    private ApiDateTime MapCreated(DateTime source)
    {
        return apiDateTimeHelper.Get(source);
    }
}
