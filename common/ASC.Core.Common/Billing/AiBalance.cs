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

namespace ASC.Core.Billing;

/// <summary>
/// The money of a customer that pays for AI, by the sub-account it is on. An AI request is paid from the AI quota, then
/// from the bonuses, then from the AI wallet, then from the wallet if <see cref="Fallback"/> allows it.
/// </summary>
public class AiBalance
{
    /// <summary>
    /// The currency of every amount here.
    /// </summary>
    public string AccountCurrency { get; init; }

    /// <summary>
    /// The total a new AI request can be paid with now: what the open requests of every service and the debts leave.
    /// </summary>
    public decimal Available { get; init; }

    /// <summary>
    /// What pays for AI after the AI wallet is spent.
    /// </summary>
    public AiFallback Fallback { get; init; }

    /// <summary>
    /// The AI quotas in force now; null while the AI sub-accounts are off.
    /// </summary>
    public AiFunds Quota { get; init; }

    /// <summary>
    /// The bonuses; with the AI sub-accounts on it is always there, zeros without a bonus.
    /// </summary>
    public AiFunds Bonus { get; init; }

    /// <summary>
    /// The AI wallet; null while the AI sub-accounts are off.
    /// </summary>
    public AiFunds Wallet { get; init; }

    /// <summary>
    /// The wallet; null when it does not pay for AI (<see cref="AiFallback.Stop"/>).
    /// </summary>
    public AiFunds Main { get; init; }

    /// <summary>
    /// The AI quotas in force now and not spent in full. One bought for a later period appears when that period starts.
    /// </summary>
    public List<AiQuotaLot> QuotaLots { get; init; }

    /// <summary>
    /// Whether the accounting service keeps the AI money of its customers on sub-accounts of their own. It answers with
    /// the AI wallet, also an empty one, only when it does.
    /// </summary>
    [JsonIgnore]
    public bool Enabled
    {
        get => Wallet != null;
    }
}

/// <summary>
/// The money on one sub-account.
/// </summary>
public class AiFunds
{
    /// <summary>
    /// The money on the sub-account. The AI wallet and the wallet can be below zero.
    /// </summary>
    public decimal Balance { get; init; }

    /// <summary>
    /// What the open requests and the debts leave of the balance for a new AI request.
    /// </summary>
    public decimal Available { get; init; }
}

/// <summary>
/// An AI quota not spent in full.
/// </summary>
public class AiQuotaLot
{
    /// <summary>
    /// The ID of the operation that bought the quota.
    /// </summary>
    public long OperationId { get; init; }

    /// <summary>
    /// The bought amount.
    /// </summary>
    public decimal Amount { get; init; }

    /// <summary>
    /// The part of the amount left to spend.
    /// </summary>
    public decimal Remaining { get; init; }

    /// <summary>
    /// The start of the paid period.
    /// </summary>
    public DateTime? StartsAt { get; init; }

    /// <summary>
    /// The end of the paid period, when the rest is written off.
    /// </summary>
    public DateTime? ExpiresAt { get; init; }
}

/// <summary>
/// A transfer between the wallet and the AI wallet.
/// </summary>
public class AiTransferResult
{
    /// <summary>
    /// The ID of the operation.
    /// </summary>
    public long OperationId { get; init; }

    /// <summary>
    /// The moved amount.
    /// </summary>
    public decimal Amount { get; init; }

    /// <summary>
    /// The currency of the amount.
    /// </summary>
    public string Currency { get; init; }
}

/// <summary>
/// What pays for AI after the AI wallet is spent.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AiFallback
{
    /// <summary>
    /// The wallet pays for AI after the AI wallet is spent.
    /// </summary>
    [Description("The wallet pays for AI after the AI wallet is spent")]
    MainBalance = 1,

    /// <summary>
    /// The wallet never pays for AI: AI stops after the AI wallet is spent.
    /// </summary>
    [Description("AI stops after the AI wallet is spent")]
    Stop = 2
}
