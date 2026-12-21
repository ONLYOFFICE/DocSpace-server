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
/// The money of the portal that pays for AI, by where it is kept. An AI request is paid from the AI quota first, then
/// from the bonuses, then from the AI wallet, and last from the wallet if `fallback` allows it. Every amount is in
/// `currency`.
/// </summary>
/// <example>
/// {
///   "currency": "USD",
///   "available": 92.5,
///   "fallback": "MainBalance",
///   "quota": {"balance": 18.0, "available": 17.5},
///   "bonus": {"balance": 5.0, "available": 5.0},
///   "wallet": {"balance": 20.0, "available": 20.0},
///   "main": {"balance": 50.0, "available": 50.0},
///   "quotaLots": [{"operationId": 987654, "amount": 30.0, "remaining": 18.0, "startsAt": "2026-12-01T12:00:00.0000000+03:00", "expiresAt": "2027-01-01T12:00:00.0000000+03:00"}]
/// }
/// </example>
public class AiBalanceDto
{
    /// <summary>
    /// The currency of every amount here, as a three-character ISO 4217 symbol.
    /// </summary>
    /// <example>USD</example>
    public string Currency { get; init; }

    /// <summary>
    /// The total that the next AI request can be paid with, after debts and running requests of every service.
    /// </summary>
    /// <example>92.5</example>
    public decimal Available { get; init; }

    /// <summary>
    /// What pays for AI after the AI wallet is spent.
    /// </summary>
    /// <example>MainBalance</example>
    public AiFallback Fallback { get; init; }

    /// <summary>
    /// The AI quotas in force now. The rest of a quota is lost when its period ends. A quota bought for a later period is
    /// not counted until that period starts.
    /// </summary>
    /// <example>{"balance": 18.0, "available": 17.5}</example>
    public AiFundsDto Quota { get; init; }

    /// <summary>
    /// The bonuses of the portal. Both amounts are 0 when the portal has none to pay with.
    /// </summary>
    /// <example>{"balance": 5.0, "available": 5.0}</example>
    public AiFundsDto Bonus { get; init; }

    /// <summary>
    /// The AI wallet: the portal's own money set apart for AI. It does not expire.
    /// </summary>
    /// <example>{"balance": 20.0, "available": 20.0}</example>
    public AiFundsDto Wallet { get; init; }

    /// <summary>
    /// The wallet of the portal. Absent when `fallback` is `Stop`, since the wallet then does not pay for AI.
    /// </summary>
    /// <example>{"balance": 50.0, "available": 50.0}</example>
    public AiFundsDto Main { get; init; }

    /// <summary>
    /// The AI quotas in force now and not spent in full, in the order they are spent. An empty list means that no quota
    /// pays for AI now. A quota bought for a later period appears when that period starts.
    /// </summary>
    /// <example>[{"operationId": 987654, "amount": 30.0, "remaining": 18.0, "startsAt": "2026-12-01T12:00:00.0000000+03:00", "expiresAt": "2027-01-01T12:00:00.0000000+03:00"}]</example>
    public List<AiQuotaLotDto> QuotaLots { get; init; }
}

/// <summary>
/// The money in one of the places that pay for AI.
/// </summary>
public class AiFundsDto
{
    /// <summary>
    /// The money kept there. A negative amount is a debt.
    /// </summary>
    /// <example>18.0</example>
    public decimal Balance { get; init; }

    /// <summary>
    /// The part of `balance` that debts and running requests leave for a new AI request.
    /// </summary>
    /// <example>17.5</example>
    public decimal Available { get; init; }
}

/// <summary>
/// One AI quota not spent in full: how much was bought, how much is left, and until when.
/// </summary>
public class AiQuotaLotDto
{
    /// <summary>
    /// The ID of the accounting operation that credited the quota.
    /// </summary>
    /// <example>987654</example>
    public long OperationId { get; init; }

    /// <summary>
    /// The amount the quota was bought for. It does not fall as the quota is spent; `remaining` does.
    /// </summary>
    /// <example>30.0</example>
    public decimal Amount { get; init; }

    /// <summary>
    /// The part of `amount` that is left to spend.
    /// </summary>
    /// <example>18.0</example>
    public decimal Remaining { get; init; }

    /// <summary>
    /// The date and time from which the quota can be spent. It carries its own offset. Null when the accounting
    /// service gave no start date.
    /// </summary>
    /// <example>2026-12-01T12:00:00.0000000+03:00</example>
    public ApiDateTime StartsAt { get; init; }

    /// <summary>
    /// The date and time when the rest of the quota is lost. It carries its own offset. Null when the accounting
    /// service gave no end date.
    /// </summary>
    /// <example>2027-01-01T12:00:00.0000000+03:00</example>
    public ApiDateTime ExpiresAt { get; init; }
}

/// <summary>
/// A transfer between the wallet and the AI wallet that has been made.
/// </summary>
public class AiWalletTransferDto
{
    /// <summary>
    /// The ID of the accounting operation that moved the money.
    /// </summary>
    /// <example>987655</example>
    public long OperationId { get; init; }

    /// <summary>
    /// The moved amount.
    /// </summary>
    /// <example>20.5</example>
    public decimal Amount { get; init; }

    /// <summary>
    /// The currency of `amount`, as a three-character ISO 4217 symbol.
    /// </summary>
    /// <example>USD</example>
    public string Currency { get; init; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class AiWalletTransferDtoMapper
{
    public static partial AiWalletTransferDto Map(this AiTransferResult source);
}

[Scope]
[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public partial class AiBalanceDtoMapper(ApiDateTimeHelper apiDateTimeHelper)
{
    [MapProperty(nameof(AiBalance.AccountCurrency), nameof(AiBalanceDto.Currency))]
    public partial AiBalanceDto Map(AiBalance source);

    // The accounting service gives its times in UTC; the client sees them with the offset of the portal.
    private ApiDateTime MapDate(DateTime? source) => apiDateTimeHelper.Get(BillingTime.AsUtc(source));
}
