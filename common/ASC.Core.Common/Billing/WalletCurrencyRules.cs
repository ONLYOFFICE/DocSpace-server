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

/// <summary>A price of a wallet service with the currency it is in.</summary>
public readonly record struct WalletPrice(decimal Value, string Currency, string CurrencySymbol)
{
    /// <summary>The base price, as the quota carries it.</summary>
    public static WalletPrice BaseOf(TenantQuota quota)
    {
        return new WalletPrice(quota.Price, quota.PriceISOCurrencySymbol, quota.PriceCurrencySymbol);
    }
}

/// <summary>
/// The decisions about the currency of a wallet, as functions of what they decide on, so that each is checked by a unit
/// test.
/// </summary>
public static class WalletCurrencyRules
{
    /// <summary>
    /// Whether the wallet may be topped up in <paramref name="currency"/>: with an account only in the currency of the
    /// account, whatever currencies are open for new accounts now; without one in any of
    /// <paramref name="openCurrencies"/>.
    /// </summary>
    public static bool AcceptsDeposit(string currency, string accountCurrency, IReadOnlyCollection<string> openCurrencies)
    {
        return string.IsNullOrEmpty(accountCurrency) ? openCurrencies.Contains(currency) : currency == accountCurrency;
    }

    /// <summary>
    /// The refusal of a currency, with the ones that are accepted: whoever tops the wallet up need not have the right to
    /// read its balance.
    /// </summary>
    public static string UnsupportedCurrencyMessage(IReadOnlyCollection<string> accepted)
    {
        const string message = "Unsupported currency";

        return accepted.Count switch
        {
            0 => message,
            1 => $"{message}. Use {accepted.First()}",
            _ => $"{message}. Use one of: {string.Join(", ", accepted)}"
        };
    }

    /// <summary>
    /// The currencies the automatic top-up can be stored in: those the wallet has a sub-account in, and only that of the
    /// account when the account names one.
    /// </summary>
    public static List<string> AutoTopUpCurrencies(Balance balance)
    {
        return (balance.SubAccounts ?? [])
            .Select(subAccount => subAccount.Currency)
            .Where(currency => string.IsNullOrEmpty(balance.AccountCurrency) || currency == balance.AccountCurrency)
            .ToList();
    }

    /// <summary>
    /// The refusal of a currency for the automatic top-up: the currencies it accepts, or that the wallet has no sub-account
    /// yet - then even the currency of the account is refused, and naming it would send the payer back to it.
    /// </summary>
    public static string AutoTopUpRefusal(Balance balance)
    {
        var accepted = AutoTopUpCurrencies(balance);
        var message = UnsupportedCurrencyMessage(accepted);

        if (accepted.Count > 0)
        {
            return message;
        }

        return string.IsNullOrEmpty(balance.AccountCurrency)
            ? $"{message}. The wallet has no sub-account"
            : $"{message}. The wallet has no sub-account in {balance.AccountCurrency}, the currency of its account";
    }

    /// <summary>An amount converted at the rate, rounded up to cents.</summary>
    public static decimal Convert(decimal amount, decimal rate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rate);

        return Math.Ceiling(amount * rate * 100) / 100;
    }

    /// <summary>
    /// The total of the rows of a tariff that the current quota is priced by: the first row, and every other one but the
    /// wallet add-ons, as the quotas are added up. Null when a row is not a wallet service or the rows are priced in
    /// different currencies: such prices have no total in the currency of the wallet.
    /// </summary>
    public static WalletPrice? TotalOf(IReadOnlyList<(TenantQuota Quota, int Quantity, WalletPrice Price)> rows)
    {
        var priced = rows.Where((row, index) => index == 0 || !(row.Quota.Wallet && row.Quota.Additional)).ToList();

        if (priced.Count == 0 || priced.Exists(row => !row.Quota.Wallet || row.Price.Currency != priced[0].Price.Currency))
        {
            return null;
        }

        return priced[0].Price with { Value = priced.Sum(row => row.Price.Value * row.Quantity) };
    }

    /// <summary>
    /// What merged usage totals took from the account: the sum with its currency when every total names an amount and
    /// all of them the same currency, otherwise neither, since a partial or mixed sum is no amount.
    /// </summary>
    public static (decimal? Amount, string Currency) MergeAccountAmounts(IEnumerable<CustomerServiceUsage> totals)
    {
        var all = totals.ToList();

        if (all.Count == 0 || all.Exists(t => t.AccountAmount == null || string.IsNullOrEmpty(t.AccountCurrency) || t.AccountCurrency != all[0].AccountCurrency))
        {
            return (null, null);
        }

        return (all.Sum(t => t.AccountAmount), all[0].AccountCurrency);
    }

    /// <summary>
    /// The currencies with the given codes in the order of the codes; a code the accounting service does not list is left
    /// out.
    /// </summary>
    public static List<Currency> InOrderOf(IEnumerable<string> codes, IReadOnlyCollection<Currency> currencies)
    {
        return codes
            .Select(code => currencies.FirstOrDefault(c => c.Code == code))
            .Where(currency => currency != null)
            .ToList();
    }
}
