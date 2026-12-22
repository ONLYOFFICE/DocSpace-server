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
/// <remarks>
/// The members that decide what is paid or in which currency an account is opened throw when the accounting service
/// gives no usable answer. The <c>GetShown*</c> and <c>FindShown*</c> members only show something: they never throw for
/// such an answer, and wait for the accounting service for <see cref="_shownReadTimeout"/> at most.
/// </remarks>
[Scope]
public class WalletCurrencyHelper(
    ITariffService tariffService,
    TenantManager tenantManager,
    RegionHelper regionHelper,
    IFusionCacheProvider cacheProvider,
    ILogger<WalletCurrencyHelper> logger)
{
    private static readonly TimeSpan _shownReadTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _shownFailureDuration = TimeSpan.FromMinutes(1);

    private readonly IFusionCache _cache = cacheProvider.GetMemoryCache();

    /// <summary>
    /// The currency of the wallet: the currency of the account, or the one an account opened now would get. Throws when
    /// the accounting service cannot be read: a guess would open or charge the account in a wrong currency.
    /// </summary>
    public async Task<string> GetWalletCurrencyAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        var balance = await tariffService.ReadCustomerBalanceAsync(tenantId, cancellationToken);

        return string.IsNullOrEmpty(balance?.AccountCurrency) ? await GetNewAccountCurrencyAsync(cancellationToken) : balance.AccountCurrency;
    }

    /// <summary>
    /// The currency an account opened now would get: the currency of the region when it is open for accounts, the
    /// default currency of the setting <c>core:accounting:currencies</c> otherwise and with an accounting service that
    /// does not mark its currencies. Throws when the currencies cannot be read.
    /// </summary>
    public async Task<string> GetNewAccountCurrencyAsync(CancellationToken cancellationToken = default)
    {
        var defaultCurrency = tariffService.GetSupportedAccountingCurrencies().First();
        var accountCurrencies = await tariffService.GetAccountingAccountCurrenciesAsync().WaitAsync(cancellationToken);

        if (accountCurrencies is not { Count: > 1 })
        {
            return defaultCurrency;
        }

        var regionCurrency = await regionHelper.GetRegionCurrencyAsync();

        return accountCurrencies.Contains(regionCurrency) ? regionCurrency : defaultCurrency;
    }

    /// <summary>
    /// What <paramref name="quantity"/> units of a wallet service take from a wallet in <paramref name="walletCurrency"/>:
    /// the price in that currency, or the base price at the rate the accounting service charges at now, rounded up to
    /// cents. Throws when the prices or the rate cannot be read, and <see cref="WalletCurrencyNotConvertedException"/> when
    /// the accounting service gives no rate between the two currencies: the amount is not known then.
    /// </summary>
    public async Task<decimal> GetWalletAmountAsync(TenantQuota quota, int quantity, string walletCurrency)
    {
        var amount = quota.Price * quantity;

        if (IsInCurrency(quota, walletCurrency))
        {
            return amount;
        }

        var prices = await tariffService.ReadWalletServicePricesAsync(quota.GetPriceId());

        if (prices.TryGetValue(walletCurrency, out var price))
        {
            return price * quantity;
        }

        var rate = await tariffService.GetAccountingExchangeRateAsync(quota.PriceISOCurrencySymbol, walletCurrency)
            ?? throw new WalletCurrencyNotConvertedException(quota.PriceISOCurrencySymbol, walletCurrency);

        return WalletCurrencyRules.Convert(amount, rate.Rate);
    }

    /// <summary>
    /// The prices of one unit of the wallet services among <paramref name="quotas"/>, by the ID of the quota: the price
    /// in the currency of the wallet when the service has one, otherwise the base price, which the accounting service
    /// converts when it charges. All the prices are the base ones when the currency of the wallet cannot be read.
    /// </summary>
    public async Task<Dictionary<int, WalletPrice>> GetShownPricesAsync(int tenantId, IEnumerable<TenantQuota> quotas)
    {
        var services = quotas.Where(q => q.Wallet).DistinctBy(q => q.TenantId).ToList();
        var result = services.ToDictionary(q => q.TenantId, WalletPrice.BaseOf);

        if (services.Count == 0)
        {
            return result;
        }

        using var timeout = new CancellationTokenSource(_shownReadTimeout);

        var walletCurrency = await ReadShownAsync(GetAccountFailureCacheKey(tenantId),
            () => GetWalletCurrencyAsync(tenantId, timeout.Token),
            e => logger.WarningWalletCurrencyNotRead(tenantId, e));

        if (walletCurrency == null)
        {
            return result;
        }

        var toPrice = services.Where(q => !IsInCurrency(q, walletCurrency) && !string.IsNullOrEmpty(q.GetPriceId())).ToList();

        if (toPrice.Count == 0)
        {
            return result;
        }

        var prices = await ReadShownAsync(GetPricesFailureCacheKey(),
            () => tariffService.GetProductPriceInfoAsync(true, toPrice.Select(q => q.GetPriceId()).Distinct().ToList()).WaitAsync(timeout.Token),
            logger.WarningWalletPricesNotRead) ?? [];

        string symbol = null;

        foreach (var service in toPrice)
        {
            if (prices.TryGetValue(service.GetPriceId(), out var byCurrency) && byCurrency.TryGetValue(walletCurrency, out var price))
            {
                result[service.TenantId] = new WalletPrice(price, walletCurrency, symbol ??= await GetShownSymbolAsync(walletCurrency, timeout.Token));
            }
        }

        return result;
    }

    /// <summary>
    /// The price of the current quota of the portal in the currency of the wallet: its wallet services priced one by one
    /// and added up as the quota adds them. Null when they have no such total, and the price of the quota itself stays.
    /// </summary>
    public async Task<WalletPrice?> GetShownCurrentPriceAsync(int tenantId)
    {
        var tariff = await tariffService.GetTariffAsync(tenantId);
        var rows = new List<(TenantQuota Quota, int Quantity)>();

        foreach (var row in tariff.Quotas)
        {
            rows.Add((await tenantManager.GetTenantQuotaAsync(row.Id), row.Quantity));
        }

        var prices = await GetShownPricesAsync(tenantId, rows.Select(row => row.Quota));

        return WalletCurrencyRules.TotalOf(rows
            .Select(row => (row.Quota, row.Quantity, prices.TryGetValue(row.Quota.TenantId, out var price) ? price : WalletPrice.BaseOf(row.Quota)))
            .ToList());
    }

    /// <summary>
    /// The currency of the account of the portal; null when there is no account or it cannot be read now.
    /// </summary>
    public async Task<string> FindShownAccountCurrencyAsync(int tenantId)
    {
        using var timeout = new CancellationTokenSource(_shownReadTimeout);

        var currency = await ReadShownAsync(GetAccountFailureCacheKey(tenantId),
            async () => (await tariffService.ReadCustomerBalanceAsync(tenantId, timeout.Token))?.AccountCurrency,
            e => logger.WarningWalletCurrencyNotRead(tenantId, e));

        return string.IsNullOrEmpty(currency) ? null : currency;
    }

    /// <summary>
    /// The codes of the currencies of the accounting service by their IDs; empty when they cannot be read.
    /// </summary>
    public async Task<Dictionary<int, string>> GetShownCurrencyCodesAsync()
    {
        using var timeout = new CancellationTokenSource(_shownReadTimeout);

        return (await GetShownCurrenciesAsync(timeout.Token)).DistinctBy(c => c.Id).ToDictionary(c => c.Id, c => c.Code);
    }

    // a quota without a price carries no currency: there is nothing to convert
    private static bool IsInCurrency(TenantQuota quota, string currency)
    {
        return string.IsNullOrEmpty(quota.PriceISOCurrencySymbol) || string.Equals(quota.PriceISOCurrencySymbol, currency, StringComparison.OrdinalIgnoreCase);
    }

    // the symbol only decorates the price: the code stands in for it
    private async Task<string> GetShownSymbolAsync(string code, CancellationToken cancellationToken)
    {
        var symbol = (await GetShownCurrenciesAsync(cancellationToken)).Find(c => c.Code == code)?.Symbol;

        return string.IsNullOrEmpty(symbol) ? code : symbol;
    }

    private async Task<List<Currency>> GetShownCurrenciesAsync(CancellationToken cancellationToken)
    {
        return await ReadShownAsync(GetCurrenciesFailureCacheKey(),
            () => tariffService.GetAllAccountingCurrenciesAsync().WaitAsync(cancellationToken),
            logger.WarningCurrenciesNotRead) ?? [];
    }

    /// <summary>
    /// A read that only shows something: null when it fails. The failure is remembered for
    /// <see cref="_shownFailureDuration"/> and logged when it is, so that pages opened meanwhile neither wait for the
    /// silent service again nor log it. The reads that decide about money do not look at that memory.
    /// </summary>
    private async Task<T> ReadShownAsync<T>(string failureKey, Func<Task<T>> read, Action<Exception> log) where T : class
    {
        if ((await _cache.TryGetAsync<bool>(failureKey)).HasValue)
        {
            return null;
        }

        try
        {
            return await read();
        }
        catch (Exception e)
        {
            await _cache.SetAsync(failureKey, true, _shownFailureDuration);
            log(e);

            return null;
        }
    }

    private static string GetAccountFailureCacheKey(int tenantId)
    {
        return $"{tenantId}wallet-account-not-read";
    }

    // The prices and the currencies are those of the accounting service, the same for every portal: no tenant id.
    private static string GetPricesFailureCacheKey()
    {
        return "wallet-prices-not-read";
    }

    private static string GetCurrenciesFailureCacheKey()
    {
        return "wallet-currencies-not-read";
    }
}
