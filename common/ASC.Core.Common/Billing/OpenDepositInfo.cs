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
/// Whether the portal has a wallet top-up the billing service has not closed yet, as answered by <c>billing/GetOpenDeposit</c>.
/// The billing service answers with one status: when several open invoices are found, <see cref="ActionRequired"/> wins
/// over <see cref="Processing"/>.
/// </summary>
public class OpenDepositInfo
{
    /// <summary>No open top-up, also when the portal has no Stripe customer.</summary>
    public const string None = "none";

    /// <summary>A top-up whose money is on its way: the bank is still processing the payment (usually SEPA, sometimes a card).</summary>
    public const string Processing = "processing";

    /// <summary>A top-up that waits for the user: a 3-D Secure confirmation, or a payment the bank declined while the invoice stayed open.</summary>
    public const string ActionRequired = "action_required";

    /// <summary>
    /// The status of the open top-up: <see cref="None"/>, <see cref="Processing"/> or <see cref="ActionRequired"/>.
    /// Kept as the string the billing service sent, so a status added later reaches the caller instead of failing the call.
    /// </summary>
    public string Status { get; init; }

    /// <summary>
    /// <see cref="Status"/> as one of the statuses this version knows, matched exactly; null for any other value, a
    /// status the billing service added later included.
    /// </summary>
    public OpenDepositStatus? GetKnownStatus()
    {
        return Status switch
        {
            None => OpenDepositStatus.None,
            Processing => OpenDepositStatus.Processing,
            ActionRequired => OpenDepositStatus.ActionRequired,
            _ => null
        };
    }
}

/// <summary>
/// Whether the portal has a wallet top-up that is not finished yet.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<OpenDepositStatus>))]
public enum OpenDepositStatus
{
    /// <summary>
    /// No top-up is open. A new top-up needs no warning.
    /// </summary>
    [Description("No top-up is open")]
    None,

    /// <summary>
    /// The bank still processes the money of an earlier top-up, usually a SEPA transfer, sometimes a card payment. The
    /// wallet shows it once the payment settles.
    /// </summary>
    [Description("The bank still processes the money of an earlier top-up")]
    Processing,

    /// <summary>
    /// An earlier top-up waits for the payer: a 3-D Secure confirmation, or a payment the bank declined while its
    /// invoice stays open. When top-ups in both states are open, this one is reported.
    /// </summary>
    [Description("An earlier top-up waits for the payer to confirm or fix the payment")]
    ActionRequired
}
