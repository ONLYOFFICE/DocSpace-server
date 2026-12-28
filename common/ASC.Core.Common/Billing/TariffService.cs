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

[Singleton]
public class TenantExtraConfig(CoreBaseSettings coreBaseSettings, LicenseReaderConfig licenseReaderConfig)
{
    public bool Saas => !coreBaseSettings.Standalone;

    public bool Enterprise => coreBaseSettings.Standalone && !string.IsNullOrEmpty(licenseReaderConfig.LicensePath);

    public bool Developer => Enterprise && licenseReaderConfig.LicenseType == LicenseType.Developer;

    public bool Opensource => coreBaseSettings.Standalone && string.IsNullOrEmpty(licenseReaderConfig.LicensePath);
}


[Scope(typeof(ITariffService))]
public class TariffService(
    IQuotaService quotaService,
    ITenantService tenantService,
    CoreBaseSettings coreBaseSettings,
    CoreSettings coreSettings,
    TariffPaymentSettings paymentSettings,
    IDbContextFactory<CoreDbContext> coreDbContextManager,
    IFusionCacheProvider cacheProvider,
    IFusionCache hybridCache,
    IDistributedLockProvider distributedLockProvider,
    ILogger<TariffService> logger,
    BillingClient billingClient,
    AccountingClient accountingClient,
    DocsCloudClient docsCloudClient,
    IServiceProvider serviceProvider,
    ResiliencePipelineProvider<string> resiliencePipelineProvider,
    TenantExtraConfig tenantExtraConfig,
    TimeProvider timeProvider = null)
    : ITariffService
{
    private static readonly TimeSpan _defaultCacheExpiration = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _standaloneCacheExpiration = TimeSpan.FromMinutes(15);
    private TimeSpan _cacheExpiration = _defaultCacheExpiration;

    private const int DefaultTrialPeriod = 30;
    private const int MaxTopUpAttempts = 5;

    // The poll of the balance after a deposit makes 16 reads a second apart, at least 15 s while the accounting service
    // answers. Failing reads, each asked three times by the accounting client, or a read that hangs until the client's
    // timeout would stretch it past a minute after the charge, so the request that charged ends it here.
    private static readonly TimeSpan _balancePollDeadline = TimeSpan.FromSeconds(30);

    // The longest grace period the last answer about a delayed payment method is kept for: ten years
    internal const int MaxDelayedPaymentMethodGraceDays = 3650;

    private static readonly TimeSpan _participantServiceLimitsCacheDuration = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _participantServiceLimitsFailureCacheDuration = TimeSpan.FromMinutes(1);
    // The user lists wait this long for the limits before they are shown with the last ones known, and at most the hard
    // timeout when none are known yet; the read then finishes in the background and fills the cache.
    private static readonly TimeSpan _serviceLimitsFactorySoftTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _serviceLimitsFactoryHardTimeout = TimeSpan.FromSeconds(3);
    // How long the last limits known stay usable while the accounting service cannot be reached.
    private static readonly TimeSpan _serviceLimitsFailSafeMaxDuration = TimeSpan.FromHours(1);
    // Outlives every entry of a version; when it expires anyway, the next read simply starts a new one.
    private static readonly TimeSpan _serviceLimitsCacheVersionDuration = TimeSpan.FromDays(1);
    private const int ParticipantServiceLimitsPageSize = 100;
    private const int ParticipantServiceLimitsDefaultPageSize = 25;
    private static readonly TimeSpan _subscriptionExtensionTolerance = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _productPriceCacheDuration = TimeSpan.FromHours(1);
    private static readonly TimeSpan _productPriceMemoryCacheDuration = TimeSpan.FromMinutes(5);

    //private readonly int _activeUsersMin;
    //private readonly int _activeUsersMax;

    private int PaymentDelay => paymentSettings.Delay;
    private bool TrialEnabled => paymentSettings.TrialEnabled;

    public async Task<Tariff> GetTariffAsync(int tenantId, bool withRequestToPaymentSystem = true, bool refresh = false)
    {
        //single tariff for all portals
        if (coreBaseSettings.Standalone)
        {
            tenantId = -1;
        }

        var key = GetTariffCacheKey(tenantId);
        var tariff = refresh ? null : await GetFromCache<Tariff>(key);

        if (tariff == null)
        {
            await using (await distributedLockProvider.TryAcquireLockAsync($"{key}_lock"))
            {
                tariff = refresh ? null : await GetFromCache<Tariff>(key);
                if (tariff != null)
                {
                    tariff = await CalculateTariffAsync(tenantId, tariff);
                    return tariff;
                }

                tariff = await GetBillingInfoAsync(tenantId) ?? await CreateDefaultAsync();
                tariff = await CalculateTariffAsync(tenantId, tariff, askBilling: billingClient.Configured && withRequestToPaymentSystem, refresh);
                await InsertToCache(tenantId, tariff);

                if (billingClient.Configured && withRequestToPaymentSystem)
                {
                    try
                    {
                        var currentPayments = await billingClient.GetCurrentPaymentsAsync(await coreSettings.GetKeyAsync(tenantId), refresh);
                        if (currentPayments.Length == 0)
                        {
                            throw new BillingNotFoundException("Empty PaymentLast");
                        }

                        var asynctariff = await CreateDefaultAsync(true);
                        string email = null;
                        var tenantQuotas = await quotaService.GetTenantQuotasAsync();

                        foreach (var currentPayment in currentPayments.OrderBy(r => r.EndDate))
                        {
                            var quota = tenantQuotas.SingleOrDefault(q => q.ProductId == currentPayment.ProductId.ToString());
                            if (quota == null)
                            {
                                throw new InvalidOperationException($"Quota with id {currentPayment.ProductId} not found for portal {await coreSettings.GetKeyAsync(tenantId)}.");
                            }

                            asynctariff.Id = Math.Max(asynctariff.Id, currentPayment.PaymentId);

                            DateTime? quotaDueDate = null;
                            int? nextQuantity = null;
                            int? nextQuota = null;
                            if (quota.Wallet)
                            {
                                quotaDueDate = currentPayment.EndDate;
                                var existingQuota = tariff.Quotas.FirstOrDefault(x => x.Id == quota.TenantId);
                                if (existingQuota != null && existingQuota.DueDate == currentPayment.EndDate && existingQuota.Quantity == currentPayment.Quantity)
                                {
                                    nextQuantity = existingQuota.NextQuantity;
                                    nextQuota = existingQuota.NextQuota;
                                }
                                if (quota is { Additional: false })
                                {
                                    var paymentEndDate = 9999 <= currentPayment.EndDate.Year ? DateTime.MaxValue : currentPayment.EndDate;
                                    asynctariff.DueDate = DateTime.Compare(asynctariff.DueDate, paymentEndDate) < 0 ? asynctariff.DueDate : paymentEndDate;
                                }
                            }
                            else
                            {
                                var paymentEndDate = 9999 <= currentPayment.EndDate.Year ? DateTime.MaxValue : currentPayment.EndDate;

                                // track the DocsCloudTrial expiration per-quota so it becomes Overdue after the trial ends,
                                // instead of being folded into the tariff-level DueDate (which would expire the whole tariff)
                                if (quota.Additional)
                                {
                                    quotaDueDate = paymentEndDate;
                                }
                                else
                                {
                                    asynctariff.DueDate = DateTime.Compare(asynctariff.DueDate, paymentEndDate) < 0 ? asynctariff.DueDate : paymentEndDate;
                                }
                            }

                            asynctariff.Quotas = asynctariff.Quotas.Where(r => r.Id != quota.TenantId).ToList();
                            asynctariff.Quotas.Add(new Quota(quota.TenantId, currentPayment.Quantity, quota.Additional, quota.Wallet, quotaDueDate, nextQuantity, nextQuota));
                            email = currentPayment.PaymentEmail;
                        }

                        // need sort by additional, then by wallet so the non-wallet base plan is the aggregation base
                        asynctariff.Quotas = asynctariff.Quotas.OrderBy(q => q.Additional).ThenBy(q => q.Wallet).ToList();

                        if (asynctariff.Quotas.All(q => q.Additional))
                        {
                            if (tariff.Id != 0 && tariff.State >= TariffState.Paid && !await IsFreeTariffAsync(tariff))
                            {
                                throw new BillingNotFoundException($"Payment {tariff.Id} not found. Only additional payments available");
                            }

                            await AddInitialQuotaAsync(asynctariff, tenantId);
                        }

                        if (asynctariff.Id == tariff.Id)
                        {
                            asynctariff.OverdueQuotas = tariff.OverdueQuotas;
                        }

                        TenantQuota updatedQuota = null;

                        foreach (var quota in asynctariff.Quotas)
                        {
                            var tenantQuota = tenantQuotas.SingleOrDefault(q => q.TenantId == quota.Id);

                            tenantQuota *= quota.Quantity;

                            tenantQuota.DueDate = quota.DueDate;

                            updatedQuota += tenantQuota;
                        }

                        if (updatedQuota != null)
                        {
                            await updatedQuota.CheckAsync(serviceProvider);
                        }

                        if (!string.IsNullOrEmpty(email))
                        {
                            asynctariff.CustomerId = email;
                        }

                        if (await SaveBillingInfoAsync(tenantId, asynctariff))
                        {
                            asynctariff = await CalculateTariffAsync(tenantId, asynctariff, askBilling: true);
                            tariff = asynctariff;
                        }

                        await InsertToCache(tenantId, tariff);
                    }
                    catch (BillingNotFoundException billingNotFoundException)
                    {
                        if (tariff.Id != 0 && tariff.State == TariffState.Paid && !await IsFreeTariffAsync(tariff))
                        {
                            LogError(billingNotFoundException, tenantId.ToString());

                            tariff.DueDate = DateTime.Today.AddDays(-1);

                            if (await SaveBillingInfoAsync(tenantId, tariff))
                            {
                                tariff = await CalculateTariffAsync(tenantId, tariff, askBilling: true);
                                await InsertToCache(tenantId, tariff);
                            }
                        }
                    }
                    catch (Exception error)
                    {
                        LogError(error, tenantId.ToString());
                    }

                    if (tariff.Id == 0)
                    {
                        var asynctariff = await CreateDefaultAsync();

                        if (!await IsFreeTariffAsync(tariff))
                        {
                            asynctariff.DueDate = DateTime.Today.AddDays(-1);
                            asynctariff.State = TariffState.NotPaid;
                        }

                        if (await SaveBillingInfoAsync(tenantId, asynctariff))
                        {
                            asynctariff = await CalculateTariffAsync(tenantId, asynctariff, askBilling: true);
                            tariff = asynctariff;
                        }

                        await InsertToCache(tenantId, tariff);
                    }
                }
                else if (tenantExtraConfig.Enterprise && tariff.Id == 0 && tariff.LicenseDate == DateTime.MaxValue)
                {
                    var defaultQuota = await quotaService.GetTenantQuotaAsync(Tenant.DefaultTenant);

                    var quota = LicenseReader.CreateStartTrialQuota(defaultQuota);

                    await quotaService.SaveTenantQuotaAsync(quota);

                    tariff = new Tariff { Quotas = [new Quota(quota.TenantId, 1)], DueDate = DateTime.UtcNow.AddDays(DefaultTrialPeriod) };

                    await SetTariffAsync(Tenant.DefaultTenant, tariff, [quota]);
                    await InsertToCache(tenantId, tariff);
                }
            }
        }
        else
        {
            tariff = await CalculateTariffAsync(tenantId, tariff);
        }

        return tariff;
    }

    private async Task<IEnumerable<string>> CheckQuotaAndGetProductIds(int tenantId, Dictionary<string, int> quantity)
    {
        var allQuotas = (await quotaService.GetTenantQuotasAsync()).Where(q => !string.IsNullOrEmpty(q.ProductId)).ToList();
        var newQuotas = quantity.Keys.Select(name => allQuotas.Find(q => q.Name == name)).ToList();

        var tariff = await GetTariffAsync(tenantId);

        var quotas = tariff.Quotas
            .Where(quota => !quota.DueDate.HasValue || quota.DueDate.Value > DateTime.UtcNow)
            .ToList();

        // update the quantity of present quotas
        TenantQuota updatedQuota = null;
        foreach (var tariffRow in quotas)
        {
            var quotaId = tariffRow.Id;
            var qty = tariffRow.Quantity;

            var quota = await quotaService.GetTenantQuotaAsync(quotaId);

            var mustUpdateQuota = newQuotas.FirstOrDefault(q => q.TenantId == quota.TenantId);
            if (mustUpdateQuota != null)
            {
                qty = quantity[mustUpdateQuota.Name];
            }

            quota *= qty;

            quota.DueDate = tariffRow.DueDate;

            updatedQuota += quota;
        }

        // add new quotas
        var addedQuotas = newQuotas.Where(q => !quotas.Exists(t => t.Id == q.TenantId));
        foreach (var addedQuota in addedQuotas)
        {
            var qty = quantity[addedQuota.Name];

            var quota = addedQuota;

            quota *= qty;

            updatedQuota += quota;
        }

        if (updatedQuota != null)
        {
            await updatedQuota.CheckAsync(serviceProvider);
        }

        var productIds = newQuotas.Select(q => q.ProductId);

        return productIds;
    }

    private async Task<IEnumerable<string>> GetProductIds(Dictionary<string, int> quantity)
    {
        var productIds = (await quotaService.GetTenantQuotasAsync())
            .Where(q => !string.IsNullOrEmpty(q.ProductId) && quantity.ContainsKey(q.Name))
            .Select(q => q.ProductId);

        return productIds;
    }

    public async Task<bool> PaymentChangeAsync(int tenantId, Dictionary<string, int> quantity, ProductQuantityType productQuantityType, string currency, bool checkQuota, string customerParticipantName, Dictionary<string, string> metadata = null, bool throwIfFailure = false)
    {
        if (quantity == null || quantity.Count == 0 || !billingClient.Configured)
        {
            return false;
        }

        var productIds = checkQuota ? await CheckQuotaAndGetProductIds(tenantId, quantity) : await GetProductIds(quantity);

        bool changed;

        try
        {
            var portalId = await coreSettings.GetKeyAsync(tenantId);

            changed = await billingClient.ChangePaymentAsync(portalId, productIds, quantity.Values, productQuantityType, currency, customerParticipantName, metadata);

            if (changed)
            {
                await ClearCacheAsync(tenantId);

                await docsCloudClient.ClearCacheAsync(portalId);
            }
        }
        catch (Exception error)
        {
            // a caller that asked for the exception reports it itself, at the level it considers right:
            // the renewal service treats a timeout as an unknown outcome to re-check, not as an error
            if (throwIfFailure)
            {
                throw;
            }

            logger.ErrorWithException(error);

            return false;
        }

        if (!changed && throwIfFailure)
        {
            throw new BillingException("Payment change was declined");
        }

        return changed;
    }

    /// <summary>
    /// Asks the billing service itself, bypassing every cache, whether the subscription to <paramref name="productId"/>
    /// now ends after <paramref name="previousDueDate"/> - i.e. whether a payment change whose response was lost
    /// has actually been applied. Throws <see cref="BillingException"/> when the billing service gives no answer:
    /// the outcome is then still unknown.
    /// </summary>
    public async Task<bool> IsSubscriptionExtendedAsync(int tenantId, string productId, DateTime previousDueDate)
    {
        var portalId = await coreSettings.GetKeyAsync(tenantId);

        var currentPayments = await billingClient.GetCurrentPaymentsAsync(portalId, true);

        // MySQL datetime keeps no fractional seconds and rounds them, so the stored due date can differ from the
        // billing end date of an unchanged subscription by up to half a second either way. A renewal moves it by a
        // whole subscription period, so anything a second or more later is the renewal.
        var extended = currentPayments.Any(payment =>
            payment.ProductId.ToString() == productId &&
            payment.EndDate - previousDueDate >= _subscriptionExtensionTolerance);

        if (extended)
        {
            await ClearCacheAsync(tenantId);

            await docsCloudClient.ClearCacheAsync(portalId);
        }

        return extended;
    }

    public async Task<PaymentCalculation> PaymentCalculateAsync(int tenantId, Dictionary<string, int> quantity, ProductQuantityType productQuantityType, string currency)
    {
        if (quantity == null || quantity.Count == 0 || !billingClient.Configured)
        {
            return null;
        }

        var productIds = await GetProductIds(quantity);

        try
        {
            var response = await billingClient.CalculatePaymentAsync(await coreSettings.GetKeyAsync(tenantId), productIds, quantity.Values, productQuantityType, currency);

            return response;
        }
        catch (Exception error)
        {
            logger.ErrorWithException(error);

            return null;
        }
    }

    public async Task<SubscriptionBalanceInfo> GetSubscriptionBalanceInfoAsync(int tenantId, string productId)
    {
        if (!billingClient.Configured)
        {
            return null;
        }

        return await billingClient.GetSubscriptionBalanceInfoAsync(await coreSettings.GetKeyAsync(tenantId), productId);
    }

    public async Task<SubscriptionToWalletResult> SubscriptionBalanceToWalletAsync(int tenantId, string productId)
    {
        if (!billingClient.Configured)
        {
            return null;
        }

        var result = await billingClient.SubscriptionBalanceToWalletAsync(await coreSettings.GetKeyAsync(tenantId), productId);

        // Clear the cache to get up-to-date tariff and balance information.
        await ClearCacheAsync(tenantId);

        return result;
    }

    public async Task<PromoCodeResult> ApplyPromoCodeAsync(int tenantId, string promoCode, string initiator, string siteName = null, string accountCurrency = null)
    {
        var portalId = await coreSettings.GetKeyAsync(tenantId);
        var result = await billingClient.ApplyPromoCodeAsync(portalId, promoCode, initiator, siteName, accountCurrency);
        // The bonus lands on the goodwill account, which is never cached. Only a failed read of the wallet balance is,
        // and it must not outlive a call that has just reached the portal's customer - as after every other write.
        await hybridCache.RemoveAsync(GetAccountingBalanceCacheKey(tenantId));
        return result;
    }

    public async Task<bool> SwitchSubscriptionAsync(int tenantId, string fromProductId, string toProductId, int quantity, string customerParticipantName, Dictionary<string, string> metadata = null)
    {
        if (!billingClient.Configured)
        {
            return false;
        }

        try
        {
            var portalId = await coreSettings.GetKeyAsync(tenantId);

            var switched = await billingClient.SwitchSubscriptionAsync(portalId, fromProductId, toProductId, quantity, customerParticipantName, metadata);

            if (!switched)
            {
                return false;
            }

            await ClearCacheAsync(tenantId);

            await docsCloudClient.ClearCacheAsync(portalId);
        }
        catch (Exception error)
        {
            logger.ErrorWithException(error);

            return false;
        }

        return true;
    }

    public async Task<PaymentCalculation> CalculateSwitchSubscriptionAsync(int tenantId, string fromProductId, string toProductId, int quantity)
    {
        if (!billingClient.Configured)
        {
            return null;
        }

        try
        {
            var response = await billingClient.CalculateSwitchSubscriptionAsync(await coreSettings.GetKeyAsync(tenantId), fromProductId, toProductId, quantity);

            return response;
        }
        catch (Exception error)
        {
            logger.ErrorWithException(error);

            return null;
        }
    }

    public async Task<bool> GetDocsCloudTrialAsync(int tenantId, DocsCloudTrialCustomer customer)
    {
        if (!billingClient.Configured)
        {
            logger.WarningDocsCloudTrialBillingNotConfigured(tenantId);

            return false;
        }

        string portalId = null;

        try
        {
            portalId = await coreSettings.GetKeyAsync(tenantId);

            var (result, answer) = await billingClient.GetDocsCloudTrialAsync(portalId, customer);

            if (!result)
            {
                logger.WarningDocsCloudTrialDeclined(tenantId, answer);
            }

            await ClearCacheAsync(tenantId);

            await docsCloudClient.ClearCacheAsync(portalId);

            return result;
        }
        catch (PaymentServiceContractException error)
        {
            // The answer could not be read, so the trial may have been granted all the same: the cached tariff and
            // DocsCloud tenant are dropped as after any answer, or they would hide the new quota until they expire.
            logger.WarningDocsCloudTrialAnswerUnreadable(tenantId);

            LogError(error, tenantId.ToString());

            await ClearCacheAsync(tenantId);

            await docsCloudClient.ClearCacheAsync(portalId);

            return false;
        }
        catch (Exception error)
        {
            LogError(error, tenantId.ToString());

            return false;
        }
    }

    public async Task SetTariffAsync(int tenantId, Tariff tariff, List<TenantQuota> quotas = null)
    {
        ArgumentNullException.ThrowIfNull(tariff);

        if (tariff.Quotas == null ||
            (quotas ??= await tariff.Quotas
                .ToAsyncEnumerable()
                .Select(async (Quota q, CancellationToken _) => await quotaService.GetTenantQuotaAsync(q.Id)).ToListAsync())
            .Any(q => q == null))
        {
            return;
        }

        await SaveBillingInfoAsync(tenantId, tariff);

        if (quotas.Exists(q => q.Trial) && tenantId != Tenant.DefaultTenant)
        {
            // reset trial date
            var tenant = await tenantService.GetTenantAsync(tenantId);
            if (tenant != null)
            {
                tenant.VersionChanged = DateTime.UtcNow;
                await tenantService.SaveTenantAsync(coreSettings, tenant);
            }
        }
    }

    internal static string GetTariffCacheKey(int tenantId)
    {
        return $"{tenantId}:tariff";
    }


    internal static string GetBillingPaymentCacheKey(int tenantId)
    {
        return $"{tenantId}:billing:payments";
    }

    internal static string GetBillingCustomerCacheKey(int tenantId)
    {
        return $"{tenantId}:billing:customer";
    }

    internal static string GetAccountingBalanceCacheKey(int tenantId)
    {
        return $"{tenantId}:accounting:balance";
    }

    private async Task ClearCacheAsync(int tenantId)
    {
        await hybridCache.RemoveAsync(GetTariffCacheKey(tenantId));
        await hybridCache.RemoveAsync(GetBillingPaymentCacheKey(tenantId));
        await hybridCache.RemoveAsync(GetBillingCustomerCacheKey(tenantId));
        await hybridCache.RemoveAsync(GetAccountingBalanceCacheKey(tenantId));
    }

    public async Task<IEnumerable<PaymentInfo>> GetPaymentsAsync(int tenantId)
    {
        var key = GetBillingPaymentCacheKey(tenantId);
        var payments = await GetFromCache<List<PaymentInfo>>(key);
        if (payments == null)
        {
            await using (await distributedLockProvider.TryAcquireLockAsync($"{key}_lock"))
            {
                payments = await GetFromCache<List<PaymentInfo>>(key);
                if (payments != null)
                {
                    return payments;
                }

                payments = [];
                if (billingClient.Configured)
                {
                    try
                    {
                        var quotas = await quotaService.GetTenantQuotasAsync();
                        foreach (var pi in await billingClient.GetPaymentsAsync(await coreSettings.GetKeyAsync(tenantId)))
                        {
                            var quota = quotas.SingleOrDefault(q => q.ProductId == pi.ProductRef.ToString());
                            if (quota != null)
                            {
                                pi.QuotaId = quota.TenantId;
                            }

                            payments.Add(pi);
                        }
                    }
                    catch (Exception error)
                    {
                        LogError(error, tenantId.ToString());
                    }
                }

                await hybridCache.SetAsync(key, payments, TimeSpan.FromMinutes(10));
            }
        }

        return payments;
    }

    public async Task<Uri> GetShoppingUriAsync(int tenant, string affiliateId, string currency = null, string language = null, string customerEmail = null, Dictionary<string, int> quantity = null, string backUrl = null, string successUrl = null, bool checkoutSetup = false, string siteName = null, string accountCurrency = null)
    {
        List<TenantQuota> newQuotas = [];

        if (billingClient.Configured)
        {
            var allQuotas = (await quotaService.GetTenantQuotasAsync()).Where(q => !string.IsNullOrEmpty(q.ProductId) && q.Visible && !q.Wallet).ToList();
            newQuotas = quantity.Select(item => allQuotas.Find(q => q.Name == item.Key)).ToList();

            TenantQuota updatedQuota = null;
            foreach (var addedQuota in newQuotas)
            {
                var qty = quantity[addedQuota.Name];

                var quota = addedQuota;

                quota *= qty;

                updatedQuota += quota;
            }

            if (updatedQuota != null)
            {
                await updatedQuota.CheckAsync(serviceProvider);
            }
        }

        var hasQuantity = quantity != null && quantity.Count != 0;
        var keyBuilder = new StringBuilder("shopingurl_");
        keyBuilder.Append(hasQuantity ? string.Join('_', quantity.Keys.ToArray()) : "all");
        if (!string.IsNullOrEmpty(accountCurrency))
        {
            // the template differs by the placeholder of the account currency
            keyBuilder.Append("_ac");
        }
        if (!string.IsNullOrEmpty(affiliateId))
        {
            keyBuilder.Append($"_{affiliateId}");
        }

        // The portal domain names the billing customer created when the payment method is saved
        var withSiteName = checkoutSetup && !string.IsNullOrEmpty(siteName);
        if (checkoutSetup)
        {
            keyBuilder.Append(withSiteName ? "_setup_site" : "_setup");
        }

        var key = keyBuilder.ToString();
        var url = await cacheProvider.GetMemoryCache().GetOrSetNotNullAsync(key, async _ =>
        {
            var paymentUrl = string.Empty;
            if (billingClient.Configured)
            {
                var productIds = checkoutSetup ? [] : newQuotas.Select(q => q.ProductId);

                try
                {
                    paymentUrl =
                        await billingClient.GetPaymentUrlAsync(
                            "__Tenant__",
                            productIds,
                            affiliateId,
                            null,
                            !string.IsNullOrEmpty(currency) ? "__Currency__" : null,
                            !string.IsNullOrEmpty(language) ? "__Language__" : null,
                            !string.IsNullOrEmpty(customerEmail) ? "__CustomerEmail__" : null,
                            hasQuantity ? "__Quantity__" : null,
                            !string.IsNullOrEmpty(backUrl) ? "__BackUrl__" : null,
                            !string.IsNullOrEmpty(successUrl) ? "__SuccessUrl__" : null,
                            withSiteName ? "__SiteName__" : null,
                            !string.IsNullOrEmpty(accountCurrency) ? "__AccountCurrency__" : null
                            );
                }
                catch (Exception error)
                {
                    logger.ErrorWithException(error);
                }
            }

            return paymentUrl;
        }, _paymentLinkCacheDuration);

        ResetCacheExpiration();

        if (string.IsNullOrEmpty(url))
        {
            return null;
        }

        var result = new Uri(url
                               .Replace("__Tenant__", HttpUtility.UrlEncode(await coreSettings.GetKeyAsync(tenant)))
                               .Replace("__Currency__", HttpUtility.UrlEncode(currency ?? ""))
                               .Replace("__Language__", HttpUtility.UrlEncode((language ?? "").ToLower()))
                               .Replace("__CustomerEmail__", HttpUtility.UrlEncode(customerEmail ?? ""))
                               .Replace("__Quantity__", hasQuantity ? string.Join(',', quantity.Values) : "")
                               .Replace("__BackUrl__", HttpUtility.UrlEncode(backUrl ?? ""))
                               .Replace("__SuccessUrl__", HttpUtility.UrlEncode(successUrl ?? ""))
                               .Replace("__SiteName__", HttpUtility.UrlEncode(siteName ?? ""))
                               .Replace("__AccountCurrency__", HttpUtility.UrlEncode(accountCurrency ?? "")))
            ;
        return result;
    }

    public async Task<Dictionary<string, Dictionary<string, decimal>>> GetProductPriceInfoAsync(bool wallet, List<string> productIds)
    {
        ArgumentNullException.ThrowIfNull(productIds);

        Dictionary<string, Dictionary<string, decimal>> result = [];

        try
        {
            (result, var failures) = await ReadProductPriceInfoAsync(wallet, productIds);

            foreach (var failure in failures)
            {
                LogError(failure);
            }
        }
        catch (Exception error)
        {
            LogError(error);
        }

        // The payment service of a missing product failed: it goes without a price this time and is not cached, so the
        // next request asks for it again.
        foreach (var productId in productIds)
        {
            result.TryAdd(productId, []);
        }

        return result;
    }

    public async Task<(Dictionary<string, Dictionary<string, decimal>> Prices, IReadOnlyList<Exception> Failures)> ReadProductPriceInfoAsync(bool wallet, List<string> productIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(productIds);

        var ids = productIds.Distinct().ToList();

        if (!billingClient.Configured)
        {
            return (ids.ToDictionary(p => p, _ => new Dictionary<string, decimal>()), []);
        }

        var result = new Dictionary<string, Dictionary<string, decimal>>(ids.Count);
        var missing = new List<string>();

        // Every product is a key of its own, and a key missing from process memory is a Redis round trip,
        // so the keys are read, and later written, all at once rather than one after another.
        var cached = await Task.WhenAll(ids.Select(async productId =>
        {
            var key = GetProductPriceCacheKey(wallet, productId);
            var price = await hybridCache.TryGetAsync<Dictionary<string, decimal>>(key,
                SetProductPriceCacheOptions, cancellationToken);

            return (ProductId: productId, Price: price);
        }));

        foreach (var (productId, price) in cached)
        {
            if (price.HasValue)
            {
                result.Add(productId, price.Value);
            }
            else
            {
                missing.Add(productId);
            }
        }

        if (missing.Count == 0)
        {
            return (result, []);
        }

        var (prices, failures) = await RequestProductPricesAsync(wallet, missing, cancellationToken);

        foreach (var (productId, price) in prices)
        {
            result.Add(productId, price);
        }

        return (result, failures);
    }

    public async Task<Dictionary<string, decimal>> ReadWalletServicePricesAsync(string priceId)
    {
        var key = GetProductPriceCacheKey(true, priceId);
        var cached = await hybridCache.TryGetAsync<Dictionary<string, decimal>>(key, SetProductPriceCacheOptions);

        // the lists keep "no price" for an hour, but an amount to pay waits for the price, so it is asked for again
        if (cached.HasValue && cached.Value.Count > 0)
        {
            return cached.Value;
        }

        List<string> ids = [priceId];

        var answer = IsBillingProduct(priceId)
            ? await billingClient.GetProductPriceInfoAsync(true, ids)
            : await accountingClient.GetProductPriceInfoAsync(ids);

        var prices = answer.GetValueOrDefault(priceId) ?? [];

        await hybridCache.SetAsync(key, prices, SetProductPriceCacheOptions);

        return prices;
    }

    // numeric ids are products of the billing service, the other wallet ids are services of the accounting one
    private static bool IsBillingProduct(string priceId)
    {
        return int.TryParse(priceId, out _);
    }

    // The payment services price a whole list in one request, so the products missing from the cache are asked
    // for together: numeric ids are billing products, the other wallet ids are accounting services.
    // The answer holds every product of a service that answered; the products of a failed service are left out.
    private async Task<(Dictionary<string, Dictionary<string, decimal>> Prices, List<Exception> Failures)> RequestProductPricesAsync(bool wallet,
        List<string> productIds, CancellationToken cancellationToken)
    {
        if (!wallet)
        {
            var (planPrices, planFailure) = await RequestServicePricesAsync(false, productIds,
                ids => billingClient.GetProductPriceInfoAsync(false, ids), cancellationToken);

            return (planPrices, planFailure == null ? [] : [AsBillingFailure(planFailure)]);
        }

        var accountingServices = new List<string>();
        var billingProducts = new List<string>();

        foreach (var productId in productIds)
        {
            if (IsBillingProduct(productId))
            {
                billingProducts.Add(productId);
            }
            else
            {
                accountingServices.Add(productId);
            }
        }

        // The two services do not depend on each other, so they are asked at the same time.
        var accountingTask = RequestServicePricesAsync(true, accountingServices, accountingClient.GetProductPriceInfoAsync, cancellationToken);
        var billingTask = RequestServicePricesAsync(true, billingProducts,
            ids => billingClient.GetProductPriceInfoAsync(true, ids), cancellationToken);

        await Task.WhenAll(accountingTask, billingTask);

        var (result, accountingFailure) = await accountingTask;
        var (billingPrices, billingFailure) = await billingTask;

        foreach (var (productId, prices) in billingPrices)
        {
            result[productId] = prices;
        }

        return (result, [.. new[] { accountingFailure, AsBillingFailure(billingFailure) }.Where(failure => failure != null)]);

        // the end of the wait does not say by itself which of the services was silent
        static Exception AsBillingFailure(Exception failure)
        {
            return failure is OperationCanceledException ? new BillingTransportException("The billing service did not return the prices in time", failure) : failure;
        }
    }

    // One payment service failing must not cost the products of the other one, or those already cached, their
    // prices: the failure is returned and its products are left out of the answer. The token ends the wait only: an
    // answer that comes later is still cached for the next read.
    private async Task<(Dictionary<string, Dictionary<string, decimal>> Prices, Exception Failure)> RequestServicePricesAsync(bool wallet,
        List<string> productIds, Func<List<string>, Task<Dictionary<string, Dictionary<string, decimal>>>> request, CancellationToken cancellationToken)
    {
        if (productIds.Count == 0)
        {
            return ([], null);
        }

        try
        {
            return (await WalletCurrencyHelper.WaitForAsync(RequestAndCacheAsync(), cancellationToken), null);
        }
        catch (Exception error)
        {
            return ([], error);
        }

        async Task<Dictionary<string, Dictionary<string, decimal>>> RequestAndCacheAsync()
        {
            var answer = await request(productIds);

            // A product the service has no price for is answered as empty, so it is cached too and not asked for again.
            var prices = productIds.ToDictionary(productId => productId, productId => answer.GetValueOrDefault(productId) ?? []);

            await Task.WhenAll(prices.Select(price =>
                hybridCache.SetAsync(GetProductPriceCacheKey(wallet, price.Key), price.Value, SetProductPriceCacheOptions).AsTask()));

            return prices;
        }
    }

    // A price lives an hour in Redis but only minutes in process memory, so a price key deleted in Redis reaches
    // every service without a restart. Reads pass the same options: a value read from Redis with the defaults
    // would be copied into memory for the whole hour. A cache without a distributed level (a host without Redis) has
    // only that memory: there the price stays in it for the hour, or the payment system would be asked every few
    // minutes.
    private void SetProductPriceCacheOptions(FusionCacheEntryOptions options)
    {
        PriceCacheOptions.Apply(options, hybridCache.HasDistributedCache, _productPriceCacheDuration, _productPriceMemoryCacheDuration);
    }

    // Prices depend on the payment system, not on the portal: the key carries no tenant id, and one entry serves
    // every portal.
    private static string GetProductPriceCacheKey(bool wallet, string productId)
    {
        return $"billing-product-price-{wallet}-{productId}";
    }

    public async Task<Uri> GetAccountLinkAsync(int tenant, string backUrl)
    {
        var key = "accountlink_" + tenant;
        string url = null;
        if (billingClient.Configured)
        {
            try
            {
                url = await cacheProvider.GetMemoryCache().GetOrSetNotNullAsync(key,
                    async _ => await billingClient.GetAccountLinkAsync(await coreSettings.GetKeyAsync(tenant), backUrl),
                    _paymentLinkCacheDuration);
            }
            catch (Exception error)
            {
                LogError(error);
            }
        }

        return !string.IsNullOrEmpty(url) ? new Uri(url) : null;
    }

    /// <summary>
    /// The address of the hosted invoice page for the payment behind a top-up. Not cached, and failures are not
    /// caught: the caller tells a payment the billing service cannot find from a service that did not answer.
    /// </summary>
    public async Task<string> GetInvoiceLinkAsync(int tenantId, string paymentRef)
    {
        return await billingClient.GetInvoiceLinkAsync(await coreSettings.GetKeyAsync(tenantId), paymentRef);
    }

    /// <summary>
    /// Whether the portal has a wallet top-up the billing service has not closed yet. Not cached: the answer changes
    /// right after a top-up. Failures are not caught: the caller tells a portal billing does not know from a check
    /// that could not be made.
    /// </summary>
    public async Task<OpenDepositInfo> GetOpenDepositAsync(int tenantId)
    {
        return await billingClient.GetOpenDepositAsync(await coreSettings.GetKeyAsync(tenantId));
    }

    public async Task<Tariff> GetBillingInfoAsync(int? tenant = null, int? id = null)
    {
        await using var coreDbContext = await coreDbContextManager.CreateDbContextAsync();

        var r = await coreDbContext.TariffAsync(tenant, id);

        if (r == null)
        {
            return null;
        }

        var tariff = await CreateDefaultAsync(true);
        tariff.Id = r.Id;
        tariff.DueDate = RestoreMaxValueSentinel(r.Stamp);
        tariff.CustomerId = r.CustomerId;

        var quotas = await coreDbContext.QuotasAsync(r.TenantId, r.Id).ToListAsync();

        foreach (var q in quotas)
        {
            RestoreMaxValueSentinel(q);

            if (q is { Additional: true, State: QuotaState.Overdue })
            {
                tariff.OverdueQuotas ??= [];
                tariff.OverdueQuotas.Add(q);
            }
            else
            {
                tariff.Quotas.Add(q);
            }
        }

        if (tariff.Quotas.All(q => q.Additional))
        {
            await AddInitialQuotaAsync(tariff, tenant.Value);
        }

        return tariff;
    }

    private async Task<bool> SaveBillingInfoAsync(int tenant, Tariff tariffInfo)
    {
        var inserted = false;
        var currentTariff = await GetBillingInfoAsync(tenant);
        if (!tariffInfo.EqualsByParams(currentTariff))
        {
            try
            {
                await using var dbContext = await coreDbContextManager.CreateDbContextAsync();

                var efTariff = new DbTariff
                {
                    Id = tariffInfo.Id,
                    TenantId = tenant,
                    Stamp = TruncateToWholeSeconds(tariffInfo.DueDate),
                    CustomerId = tariffInfo.CustomerId,
                    CreateOn = DateTime.UtcNow
                };

                if (efTariff.Id == 0)
                {
                    efTariff.Id = -tenant;
                    tariffInfo.Id = efTariff.Id;
                }

                efTariff.CustomerId ??= "";
                efTariff = await dbContext.AddOrUpdateAsync(q => q.Tariffs, efTariff);

                foreach (var q in tariffInfo.Quotas)
                {
                    await dbContext.AddOrUpdateAsync(quota => quota.TariffRows, new DbTariffRow
                    {
                        TariffId = efTariff.Id,
                        Quota = q.Id,
                        Quantity = q.Quantity,
                        DueDate = q.DueDate.HasValue ? TruncateToWholeSeconds(q.DueDate.Value) : null,
                        NextQuantity = q.NextQuantity,
                        NextQuota = q.NextQuota,
                        TenantId = tenant
                    });
                }

                await dbContext.SaveChangesAsync();

                inserted = true;
            }
            catch (DbUpdateException)
            {

            }
        }

        if (inserted)
        {
            if (tenant != Tenant.DefaultTenant)
            {
                var t = await tenantService.GetTenantAsync(tenant);
                if (t != null)
                {
                    // update tenant.LastModified to flush cache in documents
                    await tenantService.SaveTenantAsync(coreSettings, t);
                }
            }

            await ClearCacheAsync(tenant);

            await NotifyTariffChangedAsync(tenant, currentTariff, tariffInfo);
        }

        return inserted;
    }

    // MySQL "datetime" columns have no fractional-second precision; DateTime.MaxValue's sub-second ticks
    // round up to the next (invalid, year 10000) day and get silently stored as a zero-date otherwise.
    private static DateTime TruncateToWholeSeconds(DateTime value)
    {
        return value.Equals(DateTime.MaxValue)
            ? value.Date.Add(new TimeSpan(value.Hour, value.Minute, value.Second))
            : value;
    }

    // Reverses TruncateToWholeSeconds on read, so a due date persisted as the "no expiration" sentinel
    // compares equal (via Quota.Equals) to the in-memory DateTime.MaxValue it originated from.
    private static DateTime RestoreMaxValueSentinel(DateTime value)
    {
        return value.Year < 9999 ? value : DateTime.MaxValue;
    }

    private static void RestoreMaxValueSentinel(Quota q)
    {
        if (q.DueDate.HasValue)
        {
            q.DueDate = RestoreMaxValueSentinel(q.DueDate.Value);
        }
    }

    public async Task<bool> UpdateNextQuantityAsync(int tenant, Tariff tariffInfo, int quotaId, int? nextQuantity, int? nextQuota = null)
    {
        try
        {
            if (nextQuantity is < 0)
            {
                return false;
            }

            // the only supported scheduled quota switch today is reverting from DocsCloudDevPack back to DocsCloud
            if (nextQuota is not null && (quotaId != (int)TenantWalletService.DocsCloudDevPack || nextQuota != (int)TenantWalletService.DocsCloud))
            {
                return false;
            }

            var currentTariff = await GetBillingInfoAsync(tenant);

            await using var dbContext = await coreDbContextManager.CreateDbContextAsync();

            var changed = false;

            foreach (var q in tariffInfo.Quotas)
            {
                if (q.Id == quotaId)
                {
                    q.NextQuantity = nextQuantity;
                    q.NextQuota = nextQuota;

                    await dbContext.AddOrUpdateAsync(quota => quota.TariffRows, new DbTariffRow
                    {
                        TariffId = tariffInfo.Id,
                        Quota = q.Id,
                        Quantity = q.Quantity,
                        DueDate = q.DueDate.HasValue ? TruncateToWholeSeconds(q.DueDate.Value) : null,
                        NextQuantity = nextQuantity,
                        NextQuota = nextQuota,
                        TenantId = tenant
                    });

                    changed = true;
                }
            }

            if (!changed)
            {
                return false;
            }

            await dbContext.SaveChangesAsync();

            await ClearCacheAsync(tenant);

            await NotifyTariffChangedAsync(tenant, currentTariff, tariffInfo);

            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }

    public async Task DeleteDefaultBillingInfoAsync()
    {
        const int tenant = Tenant.DefaultTenant;

        await using var coreDbContext = await coreDbContextManager.CreateDbContextAsync();
        await coreDbContext.DeleteTariffs(tenant);

        await ClearCacheAsync(tenant);

        await NotifyTariffChangedAsync(tenant, null, null);
    }


    // askBilling: the read already asks billing (a missed or refreshed tariff read with a request to the payment
    // system, each of its calculations), so in the grace period it may ask for the customer too; any other read decides
    // from the cached customer or the last answer of billing. refresh is passed to the first calculation only: a later
    // one follows a saved change of the tariff, which drops the cached customer, so it reads the customer from billing.
    private async Task<Tariff> CalculateTariffAsync(int tenantId, Tariff tariff, bool askBilling = false, bool refresh = false)
    {
        tariff.State = TariffState.Paid;

        if (tariff.Quotas.Count == 0)
        {
            await AddDefaultQuotaAsync(tariff);
        }

        var delay = 0;
        var setDelay = true;
        var lifetime = false;

        if (coreBaseSettings.Standalone)
        {
            foreach (var q in tariff.Quotas)
            {
                var quota = await quotaService.GetTenantQuotaAsync(q.Id);
                if (quota.Lifetime)
                {
                    lifetime = true;
                }
                if (quota.Trial)
                {
                    setDelay = false;
                }
            }
        }

        if (TrialEnabled)
        {
            var trial = await tariff.Quotas
                .ToAsyncEnumerable()
                .AnyAsync(async (q, _) => (await quotaService.GetTenantQuotaAsync(q.Id)).Trial);
            if (trial)
            {
                setDelay = false;
                tariff.State = TariffState.Trial;
                if (tariff.DueDate == DateTime.MinValue || tariff.DueDate == DateTime.MaxValue)
                {
                    var tenant = await tenantService.GetTenantAsync(tenantId);
                    if (tenant != null)
                    {
                        var fromDate = tenant.CreationDateTime < tenant.VersionChanged ? tenant.VersionChanged : tenant.CreationDateTime;
                        var trialPeriod = await GetPeriodAsync("TrialPeriod", DefaultTrialPeriod);
                        if (fromDate == DateTime.MinValue)
                        {
                            fromDate = DateTime.UtcNow.Date;
                        }

                        tariff.DueDate = trialPeriod != 0 ? fromDate.Date.AddDays(trialPeriod) : DateTime.MaxValue;
                    }
                    else
                    {
                        tariff.DueDate = DateTime.MaxValue;
                    }
                }
            }
        }

        if (setDelay && !lifetime)
        {
            delay = PaymentDelay;
        }

        if (tariff.DueDate != DateTime.MinValue && tariff.DueDate.Date < DateTime.UtcNow.Date && delay > 0)
        {
            tariff.State = TariffState.Delay;
            tariff.DelayDueDate = tariff.DueDate.Date.AddDays(delay);
        }

        if (tariff.DueDate == DateTime.MinValue ||
            tariff.DueDate != DateTime.MaxValue && tariff.DueDate.Date < DateTime.UtcNow.Date.AddDays(-delay))
        {
            tariff.State = lifetime ? TariffState.Paid : TariffState.NotPaid;
        }

        // A hosted portal whose customer pays by SEPA has its renewal charged before the money arrives, so its grace
        // period does not restrict it (Tariff.IsRestricted). Only a portal in the grace period asks for its customer.
        // The tariff may be the instance the cache shares with other requests: the flag is written once, after the
        // customer is known, so no reader sees it reset while the customer is read. The state above is still
        // assigned step by step on that instance, as before this flag existed.
        var delayedPaymentMethod = tariff.State == TariffState.Delay && !coreBaseSettings.Standalone
            && await IsDelayedPaymentMethodAsync(tenantId, askBilling, refresh);
        tariff.DelayedPaymentMethod = delayedPaymentMethod;

        return tariff;
    }

    private async Task<int> GetPeriodAsync(string key, int defaultValue)
    {
        var settings = await tenantService.GetTenantSettingsAsync(Tenant.DefaultTenant, key);

        return settings != null ? Convert.ToInt32(Encoding.UTF8.GetString(settings)) : defaultValue;
    }

    private async Task<Tariff> CreateDefaultAsync(bool empty = false)
    {
        var result = new Tariff
        {
            State = TariffState.Paid,
            DueDate = DateTime.MaxValue,
            DelayDueDate = DateTime.MaxValue,
            LicenseDate = DateTime.MaxValue,
            CustomerId = "",
            Quotas = []
        };

        if (!empty)
        {
            await AddDefaultQuotaAsync(result);
        }

        return result;
    }

    private async Task AddInitialQuotaAsync(Tariff tariff, int tenantId)
    {
        await using var coreDbContext = await coreDbContextManager.CreateDbContextAsync();

        var toAdd = await coreDbContext.QuotasAsync(tenantId, -tenantId).FirstOrDefaultAsync();

        if (toAdd != null)
        {
            RestoreMaxValueSentinel(toAdd);
            tariff.Quotas.Insert(0, toAdd);
        }
        else
        {
            await AddDefaultQuotaAsync(tariff);
        }
    }

    private async Task AddDefaultQuotaAsync(Tariff tariff)
    {
        var toAdd = await GetDefaultQuotaAsync();

        if (toAdd != null)
        {
            tariff.Quotas.Insert(0, new Quota(toAdd.TenantId, 1));
        }
    }

    private async Task<TenantQuota> GetDefaultQuotaAsync()
    {
        TenantQuota defaultQuota;
        var allQuotas = await quotaService.GetTenantQuotasAsync();

        if (paymentSettings.DefaultQuota.HasValue)
        {
            defaultQuota = allQuotas.FirstOrDefault(r => r.TenantId == paymentSettings.DefaultQuota.Value);
            if (defaultQuota != null)
            {
                return defaultQuota;
            }
        }

        defaultQuota = TrialEnabled ?
            allQuotas.FirstOrDefault(r => r.Trial && !r.Custom) :
            allQuotas.FirstOrDefault(r => coreBaseSettings.Standalone || r.Free && !r.Custom);

        return defaultQuota;
    }

    private static IEnumerable<string> MessagesOf(Exception error)
    {
        for (var current = error; current != null; current = current.InnerException)
        {
            yield return current.Message;
        }
    }

    private void LogError(Exception error, string tenantId = null)
    {
        if (error is BillingNotFoundException)
        {
            logger.DebugPaymentTenant(tenantId, error.Message);
        }
        else if (error is BillingNotConfiguredException or BillingLicenseTypeException)
        {
            logger.DebugBillingTenant(tenantId, error.Message);
        }
        else
        {
            if (logger.IsEnabled(LogLevel.Debug))
            {
                logger.ErrorBillingWithException(tenantId, error);
            }
            else
            {
                // No stack at this level, but the cause: the message of a payment client names only the call, and the
                // timeout, DNS or TLS failure behind it is in the inner exception.
                logger.ErrorBilling(tenantId, string.Join(" <- ", MessagesOf(error)));
            }
        }
    }

    /// <summary>
    /// Tells the open clients that the tariff changed, so a payment page or a trial banner reads it again, and sends the
    /// quota values the tariff sets (storage, paid users, rooms, and the free flag when it changed). The tariff of the
    /// default tenant is the one tariff of a self-hosted installation, shared by all its portals, so each of them is
    /// told. Best effort: the tariff is already written, and a failure here is only logged; a portal that cannot be told
    /// does not keep the others from being told.
    /// </summary>
    /// <remarks>
    /// Nothing here reads the tariff or the current tenant: the write may run under the lock of the tariff read, which a
    /// read here would wait on, and a background job that writes the tariff has no current tenant.
    /// </remarks>
    /// <param name="tenant">The tenant whose tariff was written.</param>
    /// <param name="currentTariff">The tariff before the write, if there was one.</param>
    /// <param name="tariff">The tariff as it is stored now; <c>null</c> when it was deleted.</param>
    private async Task NotifyTariffChangedAsync(int tenant, Tariff currentTariff, Tariff tariff)
    {
        // The default tariff of a hosted installation belongs to no portal
        if (tenant == Tenant.DefaultTenant && !coreBaseSettings.Standalone)
        {
            return;
        }

        QuotaSocketManager quotaSocketManager;
        List<int> portals;

        try
        {
            quotaSocketManager = serviceProvider.GetRequiredService<QuotaSocketManager>();

            portals = tenant != Tenant.DefaultTenant
                ? [tenant]
                : (await tenantService.GetTenantsAsync(default(DateTime))).Select(t => t.Id).ToList();
        }
        catch (Exception ex)
        {
            logger.WarningTariffChangedNotification(tenant, ex);
            return;
        }

        // The quota values are a second effect of their own: a quota that cannot be read does not keep the clients from
        // being told that the tariff changed. A deleted tariff has no quota until the next read creates one
        List<(string Feature, object Value)> features = [];
        if (tariff != null)
        {
            try
            {
                features = await GetQuotaFeaturesAsync(currentTariff, tariff);
            }
            catch (Exception ex)
            {
                logger.WarningTariffQuotaValues(tenant, ex);
            }
        }

        var (failedPortals, firstFailure) = await TariffChangeNotification.SendAsync(
            portals,
            features,
            portal => quotaSocketManager.ChangeTariffAsync(portal),
            (portal, feature, value) => quotaSocketManager.ChangeQuotaFeatureValueAsync(portal, feature, value));

        // The sends only queue the events; what becomes of them later is logged by SocketCluster and SocketPublishQueue.
        // What fails here is queueing an event (a value that does not serialize), the same for every portal, so one line
        // for all of them
        if (failedPortals > 0)
        {
            logger.WarningTariffChangedNotificationPortals(tenant, failedPortals, firstFailure);
        }
    }

    /// <summary>
    /// The quota values the clients show from the tariff: storage, paid users and rooms always, the free flag only when
    /// it differs from the tariff before the write.
    /// </summary>
    private async Task<List<(string Feature, object Value)>> GetQuotaFeaturesAsync(Tariff currentTariff, Tariff tariff)
    {
        var updatedQuota = await GetTenantQuotaFromTariffAsync(tariff);

        List<(string Feature, object Value)> features =
        [
            (updatedQuota.GetFeature<MaxTotalSizeFeature>().Name, updatedQuota.MaxTotalSize),
            (updatedQuota.GetFeature<CountPaidUserFeature>().Name, updatedQuota.CountRoomAdmin),
            (updatedQuota.GetFeature<CountRoomFeature>().Name, updatedQuota.CountRoom == int.MaxValue ? -1 : updatedQuota.CountRoom)
        ];

        if (currentTariff != null)
        {
            var currentQuota = await GetTenantQuotaFromTariffAsync(currentTariff);
            if (currentQuota.Free != updatedQuota.Free)
            {
                features.Add((updatedQuota.GetFeature<FreeFeature>().Name, updatedQuota.Free));
            }
        }

        return features;
    }

    private async Task<TenantQuota> GetTenantQuotaFromTariffAsync(Tariff tariff)
    {
        TenantQuota result = null;
        foreach (var tariffRow in tariff.Quotas)
        {
            var quota = await quotaService.GetTenantQuotaAsync(tariffRow.Id);

            quota *= tariffRow.Quantity;

            quota.DueDate = tariffRow.DueDate;

            result += quota;
        }

        return result;
    }

    public async Task<bool> IsFreeTariffAsync(Tariff tariff)
    {
        var freeTariff = await tariff.Quotas.ToAsyncEnumerable().FirstOrDefaultAsync(async (tariffRow, _) =>
        {
            var q = await quotaService.GetTenantQuotaAsync(tariffRow.Id);
            return q == null
                   || (TrialEnabled && q.Trial)
                   || q.Free
                   || q.NonProfit
                   || q.Custom;
        });

        return freeTariff != null;
    }

    public int GetPaymentDelay()
    {
        return PaymentDelay;
    }

    public bool IsConfigured()
    {
        return billingClient.Configured && accountingClient.Configured;
    }

    public async Task<CustomerInfo> GetCustomerInfoAsync(int tenantId, bool refresh = false)
    {
        var cacheKey = GetBillingCustomerCacheKey(tenantId);

        var customerInfo = refresh ? null : await GetFromCache<CustomerInfo>(cacheKey);

        if (customerInfo != null)
        {
            return customerInfo.IsDefault() ? null : customerInfo;
        }

        await using (await distributedLockProvider.TryAcquireLockAsync($"{cacheKey}_lock"))
        {
            customerInfo = refresh ? null : await GetFromCache<CustomerInfo>(cacheKey);

            if (customerInfo != null)
            {
                return customerInfo.IsDefault() ? null : customerInfo;
            }

            (customerInfo, _) = await AskCustomerInfoAsync(tenantId, cacheKey);
        }

        return customerInfo;
    }

    public async Task<(CustomerInfo Customer, bool Answered)> RefreshCustomerInfoAsync(int tenantId)
    {
        var cacheKey = GetBillingCustomerCacheKey(tenantId);
        (CustomerInfo Customer, bool Answered) read = (null, false);

        try
        {
            await using (await distributedLockProvider.TryAcquireLockAsync($"{cacheKey}_lock"))
            {
                read = await AskCustomerInfoAsync(tenantId, cacheKey);
            }
        }
        catch (Exception error)
        {
            // Without the lock billing was not asked, so it gave no answer. A lock that cannot be released fails after
            // the read, and an answer already given stands.
            LogError(error, tenantId.ToString());
        }

        return read;
    }

    /// <summary>
    /// Asks the billing service for the customer of the portal and caches what it said; run under the lock of the
    /// customer. Answered tells an answer, also the one that the portal is not a customer, from a failure, and once
    /// billing has answered, a cache that does not take the answer is logged and does not lose it.
    /// </summary>
    private async Task<(CustomerInfo Customer, bool Answered)> AskCustomerInfoAsync(int tenantId, string cacheKey)
    {
        if (!billingClient.Configured)
        {
            return (null, false);
        }

        CustomerInfo customerInfo = null;
        bool answered;

        try
        {
            var portalId = await coreSettings.GetKeyAsync(tenantId);
            customerInfo = await billingClient.GetCustomerInfoAsync(portalId);
            answered = true;
        }
        catch (Exception error)
        {
            // Billing answers "cannot find" for a portal that is not its customer: an answer, unlike a failure
            answered = error is BillingNotFoundException;
            LogError(error, tenantId.ToString());
        }

        if (!answered)
        {
            // A failure is no answer: a customer known from before stays in the cache for the rest of its time
            var known = await GetFromCache<CustomerInfo>(cacheKey);
            if (known == null || known.IsDefault())
            {
                await hybridCache.SetAsync(cacheKey, new CustomerInfo(), TimeSpan.FromMinutes(10));
            }

            return (null, false);
        }

        try
        {
            await hybridCache.SetAsync(cacheKey, customerInfo ?? new CustomerInfo(), TimeSpan.FromMinutes(10));
        }
        catch (Exception error)
        {
            LogError(error, tenantId.ToString());
        }

        // Only an answer of billing is remembered: after a failure the last answer keeps deciding the grace period
        await RememberDelayedPaymentMethodAsync(tenantId, customerInfo is { IsDelayedPaymentMethod: true });

        return (customerInfo, true);
    }

    private static readonly FusionCacheEntryOptions _delayedPaymentMethodReadOptions = new()
    {
        ReThrowDistributedCacheExceptions = true
    };

    internal static string GetDelayedPaymentMethodCacheKey(int tenantId)
    {
        return $"{tenantId}:billing:delayedpaymentmethod";
    }

    /// <summary>
    /// Whether the customer of the portal pays by a delayed payment method (SEPA). The customer known now decides: the
    /// one billing gives with <paramref name="askBilling"/>, otherwise the one in the cache of
    /// <see cref="GetCustomerInfoAsync"/> (10 minutes). Without a customer (billing failed, the entry expired, or the
    /// portal is not a customer) the last answer of billing decides, and with none the portal is taken as paying by
    /// card. Only a read that already asks billing passes <paramref name="askBilling"/>, so a read of a cached tariff
    /// never waits for billing or the lock of the customer. For the tariff computation, which must not fail because of
    /// the customer: a failure here is logged and gives the last answer, or false.
    /// </summary>
    internal async Task<bool> IsDelayedPaymentMethodAsync(int tenantId, bool askBilling = false, bool refresh = false)
    {
        if (!billingClient.Configured)
        {
            return false;
        }

        try
        {
            var customerInfo = askBilling
                ? await GetCustomerInfoAsync(tenantId, refresh)
                : await GetFromCache<CustomerInfo>(GetBillingCustomerCacheKey(tenantId));

            if (customerInfo is { } customer && !customer.IsDefault())
            {
                return customer.IsDelayedPaymentMethod;
            }
        }
        catch (Exception ex)
        {
            logger.WarningDelayedPaymentMethodRead(tenantId, ex);
        }

        return await GetFromCache<bool?>(GetDelayedPaymentMethodCacheKey(tenantId)) == true;
    }

    /// <summary>
    /// Keeps an answer of billing about a delayed payment method for the grace days plus one after the answer, and
    /// tells the clients of the portal to read the tariff again when it changed. It runs on every answer to
    /// <see cref="GetCustomerInfoAsync"/>, whatever the state of the tariff, so the event may also reach a portal that
    /// is not in the grace period; it is only a nudge to read again. An answer older than that no longer decides: a
    /// portal whose billing stopped answering before its grace period started is restricted once the answer expires.
    /// The tariff is not read here, as the call may run inside the tariff computation under the lock of the tariff
    /// read, so the event goes to the queue of portals that are not paid. When the earlier answer cannot be read, the
    /// clients are told once the new answer is kept: an extra nudge costs one tariff read, a missed one leaves them
    /// with a stale tariff. The read asks the distributed level to report its failure, which FusionCache otherwise
    /// takes for a missing value, that is for a card.
    /// </summary>
    private async Task RememberDelayedPaymentMethodAsync(int tenantId, bool delayed)
    {
        var key = GetDelayedPaymentMethodCacheKey(tenantId);
        bool? known = null;
        var knownRead = false;

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            known = await hybridCache.GetOrDefaultAsync<bool?>(key, options: _delayedPaymentMethodReadOptions, token: cts.Token);
            knownRead = true;
        }
        catch (Exception ex)
        {
            logger.WarningDelayedPaymentMethodKnownRead(tenantId, ex);
        }

        try
        {
            await hybridCache.SetAsync(key, delayed, GetDelayedPaymentMethodCacheDuration(PaymentDelay));

            if (knownRead && !DelayedPaymentMethodChanged(known, delayed))
            {
                return;
            }
        }
        catch (Exception ex)
        {
            logger.WarningDelayedPaymentMethodRemember(tenantId, ex);
            return;
        }

        try
        {
            await serviceProvider.GetRequiredService<QuotaSocketManager>().ChangeTariffAsync(tenantId);
        }
        catch (Exception ex)
        {
            logger.WarningTariffChangedNotification(tenantId, ex);
        }
    }

    /// <summary>
    /// How long the last answer about a delayed payment method is kept: the grace days plus one. The grace days are
    /// taken between 0 and <see cref="MaxDelayedPaymentMethodGraceDays"/>, so a misconfigured delay neither expires
    /// the answer at once nor overflows the duration.
    /// </summary>
    internal static TimeSpan GetDelayedPaymentMethodCacheDuration(int paymentDelay)
    {
        return TimeSpan.FromDays(Math.Clamp(paymentDelay, 0, MaxDelayedPaymentMethodGraceDays) + 1);
    }

    /// <summary>
    /// Whether a new answer of billing changes what the portal is taken to pay by: no earlier answer means card.
    /// </summary>
    internal static bool DelayedPaymentMethodChanged(bool? known, bool delayed)
    {
        return (known ?? false) != delayed;
    }

    /// <summary>
    /// Deposits funds: true when billing accepted the charge, also when the balance did not show it in time or could not
    /// be read, and false when billing declined it. A failed request or an unreadable answer is thrown as it came: the deposit may have
    /// been applied all the same, so the caller must not take it for a decline and charge again. It is not logged here: the
    /// caller reports it.
    /// </summary>
    public async Task<bool> TopUpDepositAsync(int tenantId, decimal amount, string currency, string customerParticipantName, string siteName, Dictionary<string, string> metadata = null, bool waitForChanges = false)
    {
        var (_, result, failure) = await TopUpDepositInternalAsync(tenantId, amount, currency, customerParticipantName, siteName, metadata, waitForChanges);

        if (failure != null)
        {
            ExceptionDispatchInfo.Throw(failure);
        }

        return result;
    }

    /// <summary>
    /// Deposits funds and reports whether the outcome could actually be confirmed.
    /// <see cref="TopUpOutcome.Unknown"/> means the billing response was lost (e.g. a timeout) or the
    /// balance did not reflect the change in time or could not be read - the deposit may or may not have been applied on the
    /// billing side, so callers must not blindly retry with a recomputed amount, or they risk depositing twice.
    /// Failure is the exception of the billing request, null when billing gave a readable answer. It is not logged here, so
    /// a caller that does not throw it on has to log it. <paramref name="walletAmountBefore"/> is the amount of the wallet a
    /// caller read just before, to work out the deposit: the poll compares with it instead of reading the balance again.
    /// </summary>
    private async Task<(TopUpOutcome Outcome, bool Result, Exception Failure)> TopUpDepositInternalAsync(int tenantId, decimal amount, string currency, string customerParticipantName, string siteName, Dictionary<string, string> metadata, bool waitForChanges, decimal? walletAmountBefore = null, CancellationToken cancellationToken = default)
    {
        var portalId = await coreSettings.GetKeyAsync(tenantId);

        decimal? oldBalanceAmount = null;

        if (waitForChanges && walletAmountBefore.HasValue)
        {
            oldBalanceAmount = walletAmountBefore;
        }
        else if (waitForChanges)
        {
            // null when the balance could not be read
            Exception readFailure;
            (oldBalanceAmount, readFailure) = await ReadWalletAmountAsync(portalId, currency, cancellationToken);

            if (readFailure != null)
            {
                logger.ErrorBillingWithException(tenantId.ToString(), readFailure);
            }
        }

        var cacheKey = GetAccountingBalanceCacheKey(tenantId);
        var result = false;
        TopUpOutcome outcome;
        Exception failure = null;

        // the last moment a cancelled caller sends nothing
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            result = await billingClient.TopUpDepositAsync(portalId, amount, currency, customerParticipantName, siteName, metadata);
            outcome = result ? TopUpOutcome.Confirmed : TopUpOutcome.Rejected;
        }
        catch (Exception error)
        {
            // not logged here: the caller throws it on or logs it
            outcome = TopUpOutcome.Unknown;
            failure = error;
        }

        if (!result || !waitForChanges)
        {
            await hybridCache.RemoveAsync(cacheKey);
            return (outcome, result, failure);
        }

        // The deposit is sent. A cancelled caller does not wait to learn whether it was applied: the poll is skipped or
        // cut short and the outcome is unknown. The deposit is reported all the same, so that the caller announces
        // it before it acts on the cancellation.
        var updated = false;
        Exception pollFailure = null;

        if (!oldBalanceAmount.HasValue)
        {
            // With no balance from before the deposit, no read can show it arrive: the poll is skipped.
            logger.ErrorBilling(tenantId.ToString(), "Balance value was not read before replenishment");
        }
        else if (!cancellationToken.IsCancellationRequested)
        {
            using var deadline = new CancellationTokenSource(_balancePollDeadline, timeProvider ?? TimeProvider.System);
            using var pollDeadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);

            var pipeline = resiliencePipelineProvider.GetPipeline<bool>(AccountingHttpClientExtension.BalanceResiliencePipelineName);

            try
            {
                updated = await pipeline.ExecuteAsync(async token =>
                {
                    var (newBalanceAmount, readFailure) = await ReadWalletAmountAsync(portalId, currency, token);
                    pollFailure ??= readFailure;

                    // Only a rise shows the deposit. A balance that could not be read (null, so the comparison is
                    // false) or that fell, as another payment took from it, would confirm a deposit that has not
                    // reached the wallet, and the caller would charge again.
                    return newBalanceAmount > oldBalanceAmount;
                }, pollDeadline.Token);
            }
            catch (OperationCanceledException) when (pollDeadline.IsCancellationRequested)
            {
                // the caller's deadline or the poll's own fell during the poll: the deposit stays unconfirmed
            }

            if (!updated)
            {
                if (pollFailure != null)
                {
                    // the first failed read of the poll, once
                    logger.ErrorBillingWithException(tenantId.ToString(), pollFailure);
                }

                logger.ErrorBilling(tenantId.ToString(), "Balance value is not updated after replenishment");
            }
        }

        // A failed read of the balance leaves an empty entry in the cache for ten minutes (a balance read is not cached
        // otherwise): it is removed, so the next read after the deposit asks the accounting service.
        await hybridCache.RemoveAsync(cacheKey);

        if (!updated)
        {
            // Billing reported success, but we could not confirm it against the balance in time:
            // treat as unknown rather than confirmed so the caller does not act as if it were final.
            outcome = TopUpOutcome.Unknown;
        }

        return (outcome, result, failure);
    }

    /// <summary>
    /// Tops the wallet up for what the wallet and the bonus lack of <paramref name="requiredAmount"/>, in up to five
    /// deposits, and reports whether they cover the amount then. Once a deposit was made and covers it,
    /// <paramref name="readAmountAgain"/>, when given, tells what is to be paid now: a top-up takes time, and a price or a
    /// rate may change meanwhile. A higher amount is topped up to once, in up to five deposits more. An amount that cannot be read again is
    /// taken as unchanged, and a deposit for the difference whose outcome is unknown leaves the wallet covered: the
    /// payment itself then decides. The token ends the poll of the balance after a deposit,
    /// and once it is cancelled no further deposit is begun. A cancellation the method sees before a deposit, or once a
    /// deposit and its announcement are done, throws <see cref="OperationCanceledException"/> without reading the
    /// balance again, also when that deposit covered the amount. One that falls during the reads after a deposit is
    /// seen only before the next deposit, so when none follows, the method reports what those reads gave. With
    /// <paramref name="allowTopUp"/> false the token is not checked. A deposit already sent is let finish and
    /// announced to the clients first, so a caller that stops it by a deadline does not know whether that deposit was
    /// applied, but the clients are told of it.
    /// </summary>
    public async Task<bool> EnsureWalletBalanceAsync(int tenantId, decimal requiredAmount, string currency, string customerParticipantName, string siteName, bool auto, Dictionary<string, string> metadata = null, bool allowTopUp = true, Func<CancellationToken, Task<decimal>> readAmountAgain = null, CancellationToken cancellationToken = default)
    {
        // The accounting service spends the bonus credits before the wallet money, a payment from the wallet for the
        // subscription included, so the portal can pay with both. Charges running meanwhile spend the bonus first, so
        // it is read again with the wallet after every top-up. A bonus that cannot be read before the first top-up
        // counts as none: the wallet is then topped up as if there were no bonus. A later read that fails keeps what
        // was known before, so a failed read never fires a deposit of its own after a confirmed one.
        var goodwillAmount = await GetGoodwillAmountAsync(tenantId, currency) ?? 0;
        var walletAmount = await FindWalletBalanceAmountAsync(tenantId, currency) ?? throw new ItemNotFoundException("Balance could not be found");

        // A delayed payment method accepts the deposit right away, but the money is credited only
        // once the transfer settles, so the balance cannot reflect it within this call and the top-up below would
        // charge the customer again on every attempt. Such wallets are topped up manually, and one without a valid
        // payment method has nothing to charge - only report whether what is already there covers the cost.
        if (!allowTopUp)
        {
            return IsCovered(requiredAmount);
        }

        var lastOutcome = await TopUpToAsync(requiredAmount);

        if (!IsCovered(requiredAmount))
        {
            return false;
        }

        // with nothing topped up no time has passed since the amount was worked out
        if (lastOutcome == null || readAmountAgain == null)
        {
            return true;
        }

        decimal amountNow;

        try
        {
            amountNow = await readAmountAgain(cancellationToken);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            logger.WarningAmountNotReadAgain(tenantId, currency, e);

            return true;
        }

        if (amountNow <= requiredAmount)
        {
            return true;
        }

        lastOutcome = await TopUpToAsync(amountNow);

        // A lost answer is no refusal: the wallet may hold the difference, and the payment is refused if it does not.
        return IsCovered(amountNow) || lastOutcome == TopUpOutcome.Unknown;

        bool IsCovered(decimal amount)
        {
            return walletAmount + goodwillAmount >= amount;
        }

        // The outcome of the last deposit, null when none was needed.
        async Task<TopUpOutcome?> TopUpToAsync(decimal amount)
        {
            TopUpOutcome? last = null;

            // The balance may be consumed concurrently, so the top-up is retried several times.
            for (var attempt = 0; attempt < MaxTopUpAttempts && !IsCovered(amount); attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var topUpAmount = Math.Ceiling((amount - walletAmount - goodwillAmount) * 100) / 100;

                // waitForChanges must stay true: TopUpOutcome.Unknown is the only early exit that stops this loop
                // from firing a second real deposit, and it can only be reported when the balance is polled. The poll
                // compares with the wallet amount the shortfall was worked out from: a read of its own just before the
                // charge that failed would leave it nothing to compare with, and the purchase would end at once, before
                // the money could show.
                var (outcome, toppedUp, failure) = await TopUpDepositInternalAsync(tenantId, topUpAmount, currency, customerParticipantName, siteName, metadata, true, walletAmount, cancellationToken);
                last = outcome;

                if (failure != null)
                {
                    logger.ErrorBillingWithException(tenantId.ToString(), failure);
                }

                if (toppedUp)
                {
                    // The money has moved, so a failure to tell the clients must not fail the purchase that waits for it:
                    // the purchase is funded by then.
                    try
                    {
                        var quotaSocketManager = serviceProvider.GetRequiredService<QuotaSocketManager>();
                        await quotaSocketManager.TopUpWallet(auto);
                    }
                    catch (Exception e)
                    {
                        // a client that misses the event reads the balance on its next request
                        logger.WarningWalletChangeNotSent(tenantId, e);
                    }
                }

                // A cancelled caller learns of it only now, once the deposit it may have made is announced: no further
                // read of the balance and no further deposit.
                cancellationToken.ThrowIfCancellationRequested();

                goodwillAmount = await GetGoodwillAmountAsync(tenantId, currency) ?? goodwillAmount;

                // the poll has seen a confirmed deposit in the wallet, so it counts also when the balance cannot be read now
                walletAmount = await FindWalletBalanceAmountAsync(tenantId, currency)
                    ?? (outcome == TopUpOutcome.Confirmed ? walletAmount + topUpAmount : walletAmount);

                if (outcome == TopUpOutcome.Unknown)
                {
                    // Whether this attempt actually succeeded on the billing side is unconfirmed. Retrying would
                    // recompute the shortfall and fire another real deposit, doubling it if the unconfirmed one
                    // did land - so stop here.
                    logger.ErrorBilling(tenantId.ToString(), "Top-up outcome is unknown, stopping retries to avoid a duplicate deposit");

                    break;
                }
            }

            return last;
        }
    }

    private enum TopUpOutcome
    {
        Confirmed,
        Rejected,
        Unknown
    }

    // The bonus in the given currency, 0 for a portal without one, or null when the goodwill account could not be read.
    private async Task<decimal?> GetGoodwillAmountAsync(int tenantId, string currency)
    {
        var (goodwill, known) = await ReadCustomerGoodwillAsync(tenantId);
        if (!known)
        {
            return null;
        }

        if (goodwill == null)
        {
            return 0;
        }

        // Only credits that have not ended pay: the accounting service may write an ended one off later. A negative
        // amount is no money to pay with, so it never raises the top-up above the shortfall of the wallet.
        return goodwill.SpendableAmount(currency, DateTime.UtcNow);
    }

    // null when the balance could not be read or the portal has no wallet
    private async Task<decimal?> FindWalletBalanceAmountAsync(int tenantId, string currency)
    {
        var balance = await GetCustomerBalanceAsync(tenantId, true);

        // A wallet without a sub-account in the currency is an empty one, so the bonus still counts and the shortfall
        // is topped up.
        return balance?.SubAccountAmount(currency);
    }

    /// <summary>
    /// The amount of the wallet in <paramref name="currency"/>, asked of the accounting service past the cache, for the
    /// poll of a deposit: 0 for a customer the service does not know yet, whose first deposit creates the wallet, and
    /// null with the failure when the balance could not be read. Not through <see cref="GetCustomerBalanceAsync"/>: it
    /// answers null for both, and keeps that answer for ten minutes. A cancellation of the token is thrown.
    /// </summary>
    private async Task<(decimal? Amount, Exception Failure)> ReadWalletAmountAsync(string portalId, string currency, CancellationToken cancellationToken)
    {
        if (!accountingClient.Configured)
        {
            return (null, null);
        }

        try
        {
            var balance = await accountingClient.GetCustomerBalanceAsync(portalId, cancellationToken);

            return (balance?.SubAccountAmount(currency) ?? 0, null);
        }
        catch (AccountingCustomerNotFoundException)
        {
            return (0, null);
        }
        catch (Exception error) when (error is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return (null, error);
        }
    }

    #region Accounting

    public async Task<bool?> HasPositiveBalanceAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        if (!accountingClient.Configured)
        {
            return false;
        }

        // Not through GetCustomerBalanceAsync: it answers null both for a portal without a wallet and for
        // a failed request, and a decision that may block a portal has to tell the two apart. It also
        // asks the service directly, past the cache, since the answer is only needed on a few days.
        try
        {
            var portalId = await coreSettings.GetKeyAsync(tenantId);
            var balance = await accountingClient.GetCustomerBalanceAsync(portalId, cancellationToken);

            return balance?.SubAccounts?.Any(s => s.Amount > 0) ?? false;
        }
        catch (AccountingCustomerNotFoundException)
        {
            return false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The caller gave up waiting: not knowing is the answer, and the caller says so.
            return null;
        }
        catch (Exception error)
        {
            LogError(error, tenantId.ToString());

            return null;
        }
    }

    public async Task<Balance> GetCustomerBalanceAsync(int tenantId, bool refresh = false)
    {
        if (!accountingClient.Configured)
        {
            return null;
        }

        var cacheKey = GetAccountingBalanceCacheKey(tenantId);

        if (refresh)
        {
            await hybridCache.RemoveAsync(cacheKey);
        }

        var balance = refresh ? null : await GetFromCache<Balance>(cacheKey);

        if (balance != null)
        {
            return balance.IsDefault() ? null : balance;
        }

        await using (await distributedLockProvider.TryAcquireLockAsync($"{cacheKey}_lock"))
        {
            balance = refresh ? null : await GetFromCache<Balance>(cacheKey);

            if (balance != null)
            {
                return balance.IsDefault() ? null : balance;
            }

            try
            {
                var portalId = await coreSettings.GetKeyAsync(tenantId);
                balance = await accountingClient.GetCustomerBalanceAsync(portalId);
            }
            catch (AccountingCustomerNotFoundException exception)
            {
                logger.DebugAccountingTenant(tenantId.ToString(), exception.Message);
                await hybridCache.SetAsync(cacheKey, new Balance(), TimeSpan.FromMinutes(10));
            }
            catch (Exception error)
            {
                LogError(error, tenantId.ToString());
                await hybridCache.SetAsync(cacheKey, new Balance(), TimeSpan.FromMinutes(10));
            }
        }

        return balance;
    }

    public async Task<Balance> ReadCustomerBalanceAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        if (!accountingClient.Configured)
        {
            return null;
        }

        try
        {
            var portalId = await coreSettings.GetKeyAsync(tenantId);

            return await accountingClient.GetCustomerBalanceAsync(portalId, cancellationToken);
        }
        catch (AccountingCustomerNotFoundException exception)
        {
            logger.DebugAccountingTenant(tenantId.ToString(), exception.Message);

            return null;
        }
    }

    public async Task<GoodwillBalance> GetCustomerGoodwillAsync(int tenantId)
    {
        return (await ReadCustomerGoodwillAsync(tenantId)).Goodwill;
    }

    public async Task<(GoodwillBalance Goodwill, bool Known)> ReadCustomerGoodwillAsync(int tenantId)
    {
        if (!accountingClient.Configured)
        {
            return (null, true);
        }

        try
        {
            var portalId = await coreSettings.GetKeyAsync(tenantId);

            return (await accountingClient.GetCustomerGoodwillAsync(portalId), true);
        }
        catch (AccountingCustomerNotFoundException exception)
        {
            logger.DebugAccountingTenant(tenantId.ToString(), exception.Message);

            return (null, true);
        }
        catch (Exception error)
        {
            LogError(error, tenantId.ToString());

            return (null, false);
        }
    }

    public async Task<Session> OpenCustomerSessionAsync(int tenantId, string serviceName, string externalRef, int quantity, int duration, string customerParticipantName)
    {
        var portalId = await coreSettings.GetKeyAsync(tenantId);
        return await accountingClient.OpenCustomerSessionAsync(portalId, serviceName, externalRef, quantity, duration, customerParticipantName);
    }

    public async Task<bool> CloseCustomerSessionAsync(int tenantId, long sessionId)
    {
        await accountingClient.CloseCustomerSessionAsync(sessionId);
        await hybridCache.RemoveAsync(GetAccountingBalanceCacheKey(tenantId));
        return true;
    }

    public async Task<Session> ExtendCustomerSessionAsync(int tenantId, long sessionId, int duration)
    {
        var session = await accountingClient.ExtendCustomerSessionAsync(sessionId, duration);
        await hybridCache.RemoveAsync(GetAccountingBalanceCacheKey(tenantId));
        return session;
    }

    public async Task<bool> CompleteCustomerSessionAsync(int tenantId, string serviceName, long sessionId, int quantity, string customerParticipantName, Dictionary<string, string> metadata = null)
    {
        var portalId = await coreSettings.GetKeyAsync(tenantId);
        await accountingClient.CompleteCustomerSessionAsync(portalId, serviceName, sessionId, quantity, customerParticipantName, metadata);
        await hybridCache.RemoveAsync(GetAccountingBalanceCacheKey(tenantId));
        return true;
    }

    public async Task<Report> GetCustomerOperationsAsync(int tenantId, OperationFilter filter)
    {
        try
        {
            var portalId = await coreSettings.GetKeyAsync(tenantId);

            return await accountingClient.GetCustomerOperationsAsync(portalId, filter);
        }
        catch (AccountingCustomerNotFoundException exception)
        {
            logger.DebugAccountingTenant(tenantId.ToString(), exception.Message);
        }
        catch (Exception error)
        {
            LogError(error, tenantId.ToString());
        }

        return null;
    }

    public async Task<List<CustomerMonthlyUsage>> GetCustomerMonthlyUsageAsync(int tenantId, MonthlyUsageFilter filter)
    {
        try
        {
            var portalId = await coreSettings.GetKeyAsync(tenantId);

            return await accountingClient.GetCustomerMonthlyUsageAsync(portalId, filter);
        }
        catch (Exception error)
        {
            LogError(error, tenantId.ToString());
            return null;
        }
    }

    public async Task<UsageReport> GetCustomerServiceUsageAsync(int tenantId, UsageFilter filter)
    {
        try
        {
            var portalId = await coreSettings.GetKeyAsync(tenantId);

            return await accountingClient.GetCustomerServiceUsageAsync(portalId, filter);
        }
        catch (Exception error)
        {
            LogError(error, tenantId.ToString());
            return null;
        }
    }

    /// <summary>
    /// Every page of operations in turn, <see cref="PagedFilter.Limit"/> per page; the requests are sent while the
    /// result is enumerated. Failures are not caught: the caller decides, and a report task fails instead of
    /// producing a silently truncated document.
    /// </summary>
    public async IAsyncEnumerable<Report> GetCustomerOperationPagesAsync(int tenantId, OperationFilter filter, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var portalId = await coreSettings.GetKeyAsync(tenantId);

        await foreach (var page in accountingClient.GetCustomerOperationPages(portalId, filter).AsPages().WithCancellation(cancellationToken))
        {
            yield return page;
        }
    }

    /// <summary>
    /// Every page of service usage records in turn, as in <see cref="GetCustomerOperationPagesAsync"/>.
    /// </summary>
    public async IAsyncEnumerable<UsageReport> GetCustomerServiceUsagePagesAsync(int tenantId, UsageFilter filter, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var portalId = await coreSettings.GetKeyAsync(tenantId);

        await foreach (var page in accountingClient.GetCustomerServiceUsagePages(portalId, filter).AsPages().WithCancellation(cancellationToken))
        {
            yield return page;
        }
    }

    /// <summary>
    /// A page of the balance top-ups of the portal, or null when the accounting service does not know the portal, so it
    /// has no wallet yet. Other failures are not caught: a page that could not be read must not be taken for a portal
    /// without top-ups.
    /// </summary>
    public async Task<DepositReport> GetCustomerDepositsAsync(int tenantId, DepositFilter filter)
    {
        var portalId = await coreSettings.GetKeyAsync(tenantId);

        try
        {
            return await accountingClient.GetCustomerDepositsAsync(portalId, filter);
        }
        catch (AccountingCustomerNotFoundException exception)
        {
            logger.DebugAccountingTenant(tenantId.ToString(), exception.Message);

            return null;
        }
    }

    /// <summary>
    /// The balance top-up of the portal with the given operation ID, or null when the portal has none with it. The
    /// accounting service looks top-ups up by filter only, so the pages of the given period are walked until the ID
    /// turns up; the period is always passed, as with every other accounting read, rather than left to the accounting
    /// service's default. Failures are not caught: a lookup that could not finish must not be taken for a missing
    /// top-up.
    /// </summary>
    public async Task<Deposit> FindCustomerDepositAsync(int tenantId, long depositId, DateTime utcStartDate, DateTime utcEndDate, CancellationToken cancellationToken = default)
    {
        var portalId = await coreSettings.GetKeyAsync(tenantId);

        var filter = new DepositFilter
        {
            UtcStartDate = utcStartDate,
            UtcEndDate = utcEndDate,
            Limit = 1000
        };

        await foreach (var deposit in accountingClient.GetCustomerDepositPages(portalId, filter).WithCancellation(cancellationToken))
        {
            if (deposit.Id == depositId)
            {
                return deposit;
            }
        }

        return null;
    }

    public async Task<List<Currency>> GetAllAccountingCurrenciesAsync()
    {
        return await accountingClient.GetAllCurrenciesAsync();
    }

    public List<string> GetSupportedAccountingCurrencies()
    {
        return accountingClient.GetSupportedCurrencies();
    }

    public async Task<List<string>> GetAccountingAccountCurrenciesAsync()
    {
        if (!accountingClient.Configured)
        {
            return null;
        }

        var currencies = await accountingClient.GetAllCurrenciesAsync();

        if (currencies == null || currencies.All(c => c.Usage == null))
        {
            return null;
        }

        // The default currency of the installation stays first: it is the currency of a new account wherever the
        // region gives none open for accounts.
        var defaultCurrency = GetSupportedAccountingCurrencies().First();

        return currencies
            .Where(c => c.Usage == AccountingCurrencyUsage.Accounts && c.Code != defaultCurrency)
            .Select(c => c.Code)
            .Prepend(defaultCurrency)
            .ToList();
    }

    public string GetAccountingWalletCurrency(Balance balance)
    {
        return string.IsNullOrEmpty(balance?.AccountCurrency) ? GetSupportedAccountingCurrencies().First() : balance.AccountCurrency;
    }

    public async Task<AccountingExchangeRate> GetAccountingExchangeRateAsync(string fromCurrency, string toCurrency)
    {
        if (string.Equals(fromCurrency, toCurrency, StringComparison.OrdinalIgnoreCase))
        {
            return new AccountingExchangeRate { FromCurrency = fromCurrency, ToCurrency = toCurrency, Rate = 1, RateWithoutMargin = 1 };
        }

        AccountingExchangeRate rate;

        try
        {
            rate = await accountingClient.GetExchangeRateAsync(fromCurrency, toCurrency);
        }
        catch (AccountingCurrencyUnknownException error)
        {
            LogError(error);

            return null;
        }

        // a rate of zero is what an answer without the field reads as: it is no rate to charge at
        if (rate is not { Rate: > 0 })
        {
            throw new PaymentServiceContractException(AccountingHttpClientExtension.ServiceName, "the exchange rate request", null, null);
        }

        return rate;
    }

    public async Task<List<ServicePriceInfo>> GetAccountingServicePricesAsync(string serviceName, bool active = false)
    {
        return await accountingClient.GetServicePricesAsync(serviceName, active);
    }

    /// <summary>
    /// Returns the service limit only when it is a limit on the service group and belongs to the tenant: the accounting
    /// service addresses a limit by its global ID, so the owner is checked against the account number of the tenant's
    /// customer, and a limit the customer has on another group is left to the operations of that group.
    /// </summary>
    public async Task<ServiceLimit> GetServiceLimitAsync(int tenantId, string groupName, int id)
    {
        ServiceLimit serviceLimit;
        try
        {
            serviceLimit = await accountingClient.GetServiceLimitAsync(id);
        }
        catch (AccountingException exception) when (exception is AccountingNotFoundException or AccountingCustomerNotFoundException)
        {
            logger.DebugAccountingTenant(tenantId.ToString(), exception.Message);
            return null;
        }

        if (serviceLimit == null || !string.Equals(serviceLimit.ServiceGroupName, groupName, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var accountNumber = await GetCustomerAccountNumberAsync(tenantId);
        if (accountNumber != serviceLimit.CustomerAccountNumber)
        {
            return null;
        }

        return serviceLimit;
    }

    // The account number of the tenant's customer, null when the portal is not a customer. The cached balance is empty
    // both for a portal that is not a customer and for a while after a failed read, so an empty one is read again
    // straight from the accounting service: a failure then surfaces as one instead of making an existing limit look
    // like one of another portal.
    private async Task<int?> GetCustomerAccountNumberAsync(int tenantId)
    {
        var balance = await GetCustomerBalanceAsync(tenantId);
        if (balance != null)
        {
            return balance.AccountNumber;
        }

        try
        {
            var portalId = await coreSettings.GetKeyAsync(tenantId);

            return (await accountingClient.GetCustomerBalanceAsync(portalId)).AccountNumber;
        }
        catch (AccountingCustomerNotFoundException exception)
        {
            logger.DebugAccountingTenant(tenantId.ToString(), exception.Message);
            return null;
        }
    }

    /// <summary>
    /// Returns the limit of the portal as a whole on the service group, with its spending in the current period, or
    /// null when none is set - including for a portal the accounting service does not know yet.
    /// </summary>
    public async Task<ServiceLimit> GetTotalServiceLimitAsync(int tenantId, string groupName)
    {
        var portalId = await coreSettings.GetKeyAsync(tenantId);

        try
        {
            return await accountingClient.GetTotalServiceLimitAsync(portalId, groupName, includeUsage: true);
        }
        catch (AccountingException exception) when (exception is AccountingNotFoundException or AccountingCustomerNotFoundException)
        {
            logger.DebugAccountingTenant(tenantId.ToString(), exception.Message);
            return null;
        }
    }

    /// <summary>
    /// Returns the limit for every user on the service group, or null when none is set - including for a portal the
    /// accounting service does not know yet. It carries no spending: that is counted per user and comes with
    /// <see cref="GetParticipantServiceLimitsAsync"/>.
    /// </summary>
    public async Task<ServiceLimit> GetGlobalServiceLimitAsync(int tenantId, string groupName)
    {
        var portalId = await coreSettings.GetKeyAsync(tenantId);

        try
        {
            return await accountingClient.GetGlobalServiceLimitAsync(portalId, groupName);
        }
        catch (AccountingException exception) when (exception is AccountingNotFoundException or AccountingCustomerNotFoundException)
        {
            logger.DebugAccountingTenant(tenantId.ToString(), exception.Message);
            return null;
        }
    }

    /// <summary>
    /// Returns a page of the limits in force for the users of the tenant on the service group. A portal the accounting
    /// service does not know yet has no limits, so it gets an empty page, as the accounting service answers when no limit
    /// is set.
    /// </summary>
    public async Task<ServiceLimitReport> GetParticipantServiceLimitsAsync(int tenantId, string groupName, ServiceLimitFilter filter)
    {
        var portalId = await coreSettings.GetKeyAsync(tenantId);

        try
        {
            return await accountingClient.GetParticipantServiceLimitsAsync(portalId, groupName, filter);
        }
        // AccountingNotFoundException is left to fail on purpose: with no limits this route answers an empty page, so a
        // 404 means a route the accounting service does not have, which must not be shown as "no limits".
        catch (AccountingCustomerNotFoundException exception)
        {
            logger.DebugAccountingTenant(tenantId.ToString(), exception.Message);

            return new ServiceLimitReport
            {
                Collection = [],
                Offset = filter?.Offset ?? 0,
                Limit = filter?.Limit ?? ParticipantServiceLimitsDefaultPageSize,
                CurrentPage = 1
            };
        }
    }

    /// <summary>
    /// The limit in force for each user of the tenant on the service group - the personal one, or else the one for every
    /// user - with its spending in the current period, read in full from the accounting service and cached for a few
    /// minutes. It backs per-user lists, which would otherwise ask the accounting service once per user. The service
    /// limit operations of this class drop the cache, but a change made outside the portal, and the spending, show up
    /// only when the cache expires. A user the accounting service has not met yet is not in it. Keyed by the user ID, so
    /// a list of users looks each one up instead of scanning the whole set, and holding only what the lists show, since
    /// the whole set goes to the distributed cache; a switched-off limit is left out. While the
    /// accounting service is slow or cannot be reached, the last list known is used. Empty when the accounting service is
    /// not configured or the portal is not its customer; null when the list cannot be read and none is known yet, since
    /// an empty list would claim that no user has a personal limit.
    /// </summary>
    public async Task<Dictionary<Guid, UserServiceLimit>> GetCachedParticipantServiceLimitsAsync(int tenantId, string groupName)
    {
        if (!accountingClient.Configured)
        {
            return [];
        }

        var version = await GetServiceLimitsCacheVersionAsync(tenantId, groupName);

        return await GetOrSetServiceLimitsAsync<Dictionary<Guid, UserServiceLimit>>(tenantId, GetParticipantServiceLimitsCacheKey(tenantId, groupName, version), async token =>
        {
            try
            {
                var portalId = await coreSettings.GetKeyAsync(tenantId);
                var filter = new ServiceLimitFilter { Limit = ParticipantServiceLimitsPageSize, IncludeUsage = true };

                var serviceLimits = new Dictionary<Guid, UserServiceLimit>();
                await foreach (var page in accountingClient.GetParticipantServiceLimitPages(portalId, groupName, filter).AsPages().WithCancellation(token))
                {
                    // The accounting service leaves switched-off limits out of this list; the check keeps a switched-off
                    // personal limit from hiding the limit for every user should one ever come back in it.
                    foreach (var serviceLimit in page.Collection ?? [])
                    {
                        if (serviceLimit.Enabled && Guid.TryParse(serviceLimit.Participant, out var userId))
                        {
                            serviceLimits.TryAdd(userId, serviceLimit.ToUserServiceLimit());
                        }
                    }
                }

                return serviceLimits;
            }
            catch (AccountingCustomerNotFoundException exception)
            {
                logger.DebugAccountingTenant(tenantId.ToString(), exception.Message);
                return [];
            }
        }, null);
    }

    /// <summary>
    /// The limit in force for the user on the service group: the user's personal limit, or else the one for every user,
    /// both from the caches of <see cref="GetCachedParticipantServiceLimitsAsync"/>. The personal limit and the one for
    /// every user found in the list of the users come with the user's spending; the one for every user applied to a
    /// user the accounting service has not met yet comes without it. Null when no limit applies to the user, and when
    /// the list of the users cannot be read: the user may have a personal limit then, so the one for every user is not
    /// shown in its place.
    /// </summary>
    public async Task<UserServiceLimit> GetCachedUserServiceLimitAsync(int tenantId, string groupName, Guid userId)
    {
        if (!accountingClient.Configured)
        {
            return null;
        }

        // A portal that is not a billing customer cannot have limits - the limit operations refuse it - so the lists of
        // its users do not ask the accounting service for it. Only what is cached decides: the billing service has no
        // short timeout, and every list of users and every sign-in would wait for it. With nothing cached, the limits
        // are read as usual, with the timeouts and fallbacks of their own caches.
        var customerInfo = await GetFromCache<CustomerInfo>(GetBillingCustomerCacheKey(tenantId));
        if (customerInfo != null && customerInfo.IsDefault())
        {
            return null;
        }

        var serviceLimits = await GetCachedParticipantServiceLimitsAsync(tenantId, groupName);
        if (serviceLimits == null)
        {
            return null;
        }

        if (serviceLimits.TryGetValue(userId, out var serviceLimit))
        {
            return serviceLimit;
        }

        var globalServiceLimit = await GetCachedGlobalServiceLimitAsync(tenantId, groupName);

        return globalServiceLimit is { Enabled: true } ? globalServiceLimit.ToUserServiceLimit() : null;
    }

    // The limit for every user, cached like the list of the users: a user missing from that list falls back to it.
    private async Task<ServiceLimit> GetCachedGlobalServiceLimitAsync(int tenantId, string groupName)
    {
        if (!accountingClient.Configured)
        {
            return null;
        }

        // A portal the accounting service does not know, or one without the limit, gets null from the read itself.
        var version = await GetServiceLimitsCacheVersionAsync(tenantId, groupName);

        return await GetOrSetServiceLimitsAsync<ServiceLimit>(tenantId, GetGlobalServiceLimitCacheKey(tenantId, groupName, version),
            _ => GetGlobalServiceLimitAsync(tenantId, groupName), null);
    }

    // The caches behind the user lists, which every page of users and every sign-in reads, so a slow or unreachable
    // accounting service must neither fail nor stall them. A read that fails or runs past the timeouts falls back to the
    // last value known; with none known yet, the lists get the fallback, kept for a minute so that every request does
    // not wait again. A 404 lands here too: a portal without limits gets an empty page, so a 404 means a route the
    // accounting service does not have, which has to be logged as an error rather than cached as "no limits".
    private async Task<T> GetOrSetServiceLimitsAsync<T>(int tenantId, string cacheKey, Func<CancellationToken, Task<T>> factory, T fallback)
    {
        try
        {
            return await hybridCache.GetOrSetAsync<T>(cacheKey, async (_, token) => await factory(token), opt => opt
                .SetDuration(_participantServiceLimitsCacheDuration)
                .SetFailSafe(true, _serviceLimitsFailSafeMaxDuration, _participantServiceLimitsFailureCacheDuration)
                .SetFactoryTimeouts(_serviceLimitsFactorySoftTimeout, _serviceLimitsFactoryHardTimeout));
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            LogError(error, tenantId.ToString());
            await hybridCache.SetAsync(cacheKey, fallback, _participantServiceLimitsFailureCacheDuration);

            return fallback;
        }
    }

    internal static string GetParticipantServiceLimitsCacheKey(int tenantId, string groupName, string version)
    {
        return $"{tenantId}:accounting:servicelimits:{groupName?.ToLowerInvariant()}:{version}:userlimits";
    }

    internal static string GetGlobalServiceLimitCacheKey(int tenantId, string groupName, string version)
    {
        return $"{tenantId}:accounting:servicelimits:{groupName?.ToLowerInvariant()}:{version}:global";
    }

    internal static string GetServiceLimitsCacheVersionKey(int tenantId, string groupName)
    {
        return $"{tenantId}:accounting:servicelimits:{groupName?.ToLowerInvariant()}:version";
    }

    // A change of the limits starts a new version of their caches instead of removing the entries. A read that began
    // before the change and ends after it - a timed-out one completes in the background - stores the old limits under
    // the old version, which nobody reads any more; with the entries removed it would put them back for minutes.
    private async Task<string> GetServiceLimitsCacheVersionAsync(int tenantId, string groupName)
    {
        return await hybridCache.GetOrSetAsync<string>(GetServiceLimitsCacheVersionKey(tenantId, groupName),
            (_, _) => Task.FromResult(Guid.NewGuid().ToString("N")), opt => opt.SetDuration(_serviceLimitsCacheVersionDuration));
    }

    private async Task ClearServiceLimitsCacheAsync(int tenantId, string groupName)
    {
        await hybridCache.SetAsync(GetServiceLimitsCacheVersionKey(tenantId, groupName), Guid.NewGuid().ToString("N"), _serviceLimitsCacheVersionDuration);
    }

    /// <summary>
    /// Creates the service limit. A portal the accounting service does not know yet - a billing customer whose wallet
    /// was never topped up - is refused as a missing customer, as a portal without billing is.
    /// </summary>
    public async Task<ServiceLimit> CreateServiceLimitAsync(int tenantId, string groupName, ServiceLimitScope scope, string customerParticipantName, decimal? amountValue, int? quantityValue, ServiceLimitPeriod period)
    {
        var portalId = await coreSettings.GetKeyAsync(tenantId);
        var serviceLimit = await ChangeServiceLimitsAsync(tenantId,
            () => accountingClient.CreateServiceLimitAsync(portalId, groupName, scope, customerParticipantName, amountValue, quantityValue, period));

        await ClearServiceLimitsCacheAsync(tenantId, groupName);

        return serviceLimit;
    }

    // The reads answer a portal the accounting service does not know as one without limits; a change has nothing to act
    // on there, so it is refused as a missing customer instead of failing as an error of the accounting service.
    private async Task<T> ChangeServiceLimitsAsync<T>(int tenantId, Func<Task<T>> change)
    {
        try
        {
            return await change();
        }
        catch (AccountingCustomerNotFoundException exception)
        {
            logger.DebugAccountingTenant(tenantId.ToString(), exception.Message);
            throw new ItemNotFoundException("Customer could not be found", exception);
        }
    }

    /// <summary>
    /// Updates the service limit only when it is a limit on the service group and belongs to the tenant; returns null
    /// otherwise.
    /// </summary>
    public async Task<ServiceLimit> UpdateServiceLimitAsync(int tenantId, string groupName, int id, decimal? amountValue, int? quantityValue, bool? enabled)
    {
        var serviceLimit = await GetServiceLimitAsync(tenantId, groupName, id);
        if (serviceLimit == null)
        {
            return null;
        }

        try
        {
            return await accountingClient.UpdateServiceLimitAsync(id, amountValue, quantityValue, enabled);
        }
        catch (AccountingNotFoundException exception)
        {
            // Deleted by a concurrent request between the owner check and the update. A threshold the accounting service
            // rejects is a mistake of the caller and is not caught here.
            logger.DebugAccountingTenant(tenantId.ToString(), exception.Message);
            return null;
        }
        finally
        {
            await ClearServiceLimitsCacheAsync(tenantId, serviceLimit.ServiceGroupName);
        }
    }

    public async Task<int> SetParticipantServiceLimitsAsync(int tenantId, string groupName, List<string> customerParticipantNames, decimal? amountValue, int? quantityValue, ServiceLimitPeriod period)
    {
        var portalId = await coreSettings.GetKeyAsync(tenantId);
        var count = await ChangeServiceLimitsAsync(tenantId,
            () => accountingClient.SetParticipantServiceLimitsAsync(portalId, groupName, customerParticipantNames, amountValue, quantityValue, period));

        await ClearServiceLimitsCacheAsync(tenantId, groupName);

        return count;
    }

    public async Task<int> DisableParticipantServiceLimitsAsync(int tenantId, string groupName)
    {
        var portalId = await coreSettings.GetKeyAsync(tenantId);
        var count = await ChangeServiceLimitsAsync(tenantId, () => accountingClient.DisableParticipantServiceLimitsAsync(portalId, groupName));

        await ClearServiceLimitsCacheAsync(tenantId, groupName);

        return count;
    }

    /// <summary>
    /// Deletes the service limit only when it is a limit on the service group and belongs to the tenant, and returns
    /// the limit as it was before the deletion; returns null when there is no such limit of the tenant.
    /// </summary>
    public async Task<ServiceLimit> DeleteServiceLimitAsync(int tenantId, string groupName, int id)
    {
        var serviceLimit = await GetServiceLimitAsync(tenantId, groupName, id);
        if (serviceLimit == null)
        {
            return null;
        }

        try
        {
            await accountingClient.DeleteServiceLimitAsync(id);
        }
        catch (AccountingException exception) when (exception is AccountingNotFoundException or AccountingCustomerNotFoundException)
        {
            // Deleted by a concurrent request between the owner check and the deletion.
            logger.DebugAccountingTenant(tenantId.ToString(), exception.Message);
            return null;
        }
        finally
        {
            await ClearServiceLimitsCacheAsync(tenantId, serviceLimit.ServiceGroupName);
        }

        return serviceLimit;
    }

    #endregion


    private TimeSpan GetCacheExpiration()
    {
        if (coreBaseSettings.Standalone && _cacheExpiration < _standaloneCacheExpiration)
        {
            _cacheExpiration = _cacheExpiration.Add(TimeSpan.FromSeconds(30));
        }
        return _cacheExpiration;
    }

    private async Task InsertToCache(int tenantId, Tariff tariff)
    {
        await hybridCache.SetAsync(GetTariffCacheKey(tenantId), tariff, GetCacheExpiration());
    }

    private async Task<T> GetFromCache<T>(string key)
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            return await hybridCache.GetOrDefaultAsync<T>(key, token: cts.Token);
        }
        catch (Exception e)
        {
            logger.ErrorWithException(e);
            return default;
        }

    }

    // How long the address of a payment page and of the customer's account page is kept
    private static readonly TimeSpan _paymentLinkCacheDuration = TimeSpan.FromMinutes(10);

    private void ResetCacheExpiration()
    {
        if (coreBaseSettings.Standalone)
        {
            _cacheExpiration = _defaultCacheExpiration;
        }
    }

    /// <summary>
    /// The rows of the tariff as the billing service lists the portal's payments now, read from it and not from the
    /// stored tariff. Unlike <see cref="GetTariffAsync"/>, which falls back on the stored tariff when the billing
    /// service does not answer, a failure of the request reaches the caller: a check that must not take "no answer"
    /// for "no payment" reads the rows here. An answer that the portal has no payments, the "cannot find" answer
    /// included, is an empty list. A payment the billing service has accepted but does not list yet is not seen.
    /// </summary>
    public async Task<List<Quota>> GetCurrentPaymentQuotasAsync(int tenantId)
    {
        PaymentLast[] currentPayments;

        try
        {
            // without the retry of a "cannot find" answer: it is a known answer here, and the caller holds a lock
            currentPayments = await billingClient.GetCurrentPaymentsAsync(await coreSettings.GetKeyAsync(tenantId), false);
        }
        catch (BillingNotFoundException)
        {
            // the billing service answered: it knows no payment of the portal
            return [];
        }

        var tenantQuotas = await quotaService.GetTenantQuotasAsync();
        var result = new List<Quota>(currentPayments.Length);

        foreach (var currentPayment in currentPayments)
        {
            var productId = currentPayment.ProductId.ToString();
            var quota = tenantQuotas.FirstOrDefault(q => q.ProductId == productId);

            // a product the catalogue does not hold is no row of the tariff
            if (quota != null)
            {
                result.Add(new Quota(quota.TenantId, currentPayment.Quantity, quota.Additional, quota.Wallet, quota.Wallet ? currentPayment.EndDate : null, null));
            }
        }

        return result;
    }
}
