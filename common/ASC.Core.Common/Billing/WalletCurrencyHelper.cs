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
/// The currency the wallet of a portal is kept in and the prices of the wallet services in it. A portal with an
/// account pays in the currency of the account; one without gets the currency of its region when the accounting
/// service opens accounts in it, and the default currency otherwise.
/// </summary>
[Scope]
public class WalletCurrencyHelper(ITariffService tariffService, TenantManager tenantManager, RegionHelper regionHelper)
{
    /// <summary>
    /// The currency of the wallet: the currency of the account, or the one an account opened now would get.
    /// </summary>
    public async Task<string> GetWalletCurrencyAsync(int tenantId, bool refresh = false)
    {
        var balance = await tariffService.GetCustomerBalanceAsync(tenantId, refresh);

        return string.IsNullOrEmpty(balance?.AccountCurrency) ? await GetNewAccountCurrencyAsync() : balance.AccountCurrency;
    }

    /// <summary>
    /// The currency an account opened now would get: the currency of the region when it is open for accounts, the
    /// default currency of the setting <c>core:accounting:currencies</c> otherwise and with an accounting service that
    /// does not mark its currencies.
    /// </summary>
    public async Task<string> GetNewAccountCurrencyAsync()
    {
        var defaultCurrency = tariffService.GetSupportedAccountingCurrencies().First();
        var accountCurrencies = await tariffService.GetAccountingAccountCurrenciesAsync();

        if (accountCurrencies is not { Count: > 1 })
        {
            return defaultCurrency;
        }

        var regionCurrency = await regionHelper.GetRegionCurrencyAsync();

        return accountCurrencies.Contains(regionCurrency) ? regionCurrency : defaultCurrency;
    }

    /// <summary>
    /// The price of one unit of a wallet service: its price in <paramref name="walletCurrency"/> when the service has
    /// one, otherwise the base price as the quota carries it, which the accounting service converts when it charges.
    /// </summary>
    public async Task<(decimal Price, string Currency, string CurrencySymbol)> GetWalletPriceAsync(TenantQuota quota, string walletCurrency)
    {
        var paymentId = quota.GetPaymentId();

        if (!string.IsNullOrEmpty(paymentId) && !string.IsNullOrEmpty(walletCurrency) && walletCurrency != quota.PriceISOCurrencySymbol)
        {
            var prices = await tenantManager.GetProductPriceInfoAsync([paymentId], wallet: true);

            if (prices.TryGetValue(paymentId, out var byCurrency) && byCurrency.TryGetValue(walletCurrency, out var price))
            {
                return (price, walletCurrency, await GetCurrencySymbolAsync(walletCurrency));
            }
        }

        return (quota.Price, quota.PriceISOCurrencySymbol, quota.PriceCurrencySymbol);
    }

    /// <summary>
    /// What <paramref name="quantity"/> units of a wallet service take from a wallet in <paramref name="walletCurrency"/>:
    /// the price in that currency, or the base price at the rate the accounting service charges at now, rounded up to
    /// cents. Throws <see cref="BillingException"/> when the rate cannot be read: the amount is not known then.
    /// </summary>
    public async Task<decimal> GetWalletAmountAsync(TenantQuota quota, int quantity, string walletCurrency)
    {
        var (price, currency, _) = await GetWalletPriceAsync(quota, walletCurrency);
        var amount = price * quantity;

        if (string.IsNullOrEmpty(currency) || string.Equals(currency, walletCurrency, StringComparison.OrdinalIgnoreCase))
        {
            return amount;
        }

        var rate = await tariffService.GetAccountingExchangeRateAsync(currency, walletCurrency)
            ?? throw new BillingException($"The exchange rate from {currency} to {walletCurrency} could not be read");

        return Math.Ceiling(amount * rate.Rate * 100) / 100;
    }

    private async Task<string> GetCurrencySymbolAsync(string code)
    {
        try
        {
            var symbol = (await tariffService.GetAllAccountingCurrenciesAsync())?.FirstOrDefault(c => c.Code == code)?.Symbol;

            return string.IsNullOrEmpty(symbol) ? code : symbol;
        }
        catch (Exception)
        {
            // the symbol only decorates the price: the code stands in for it
            return code;
        }
    }
}
