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

namespace ASC.Web.Api.Core;

[Scope]
public class PaymentHelper(
    ITariffService tariffService,
    IQuotaService quotaService,
    UserManager userManager,
    SecurityContext securityContext,
    TenantManager tenantManager,
    SettingsManager settingsManager,
    MessageService messageService,
    QuotaSocketManager quotaSocketManager,
    AiGateway aiGateway,
    ByokKeyStorage byokKeyStorage,
    DocsCloudClient docsCloudClient,
    CoreSettings coreSettings,
    ITenantQuotaFeatureStat<MaxTotalSizeFeature, long> maxTotalSizeStatistic,
    TenantWalletSettingsConfig walletSettingsConfig,
    ILogger<PaymentHelper> logger)
{
    // The answer to a top-up whose charge failed in billing: the caller cannot tell whether it was made.
    internal const string TopUpOutcomeUnknownMessage = "The billing service did not complete the top-up. The payment method may have been charged: check the balance before you repeat the top-up.";

    // The page size the accounting service applies when none is asked for.
    private const int DefaultUsagePageSize = 25;

    // The page size the usage totals are read with when they are merged; a portal has far fewer services than this.
    private const int UsageReadPageSize = 1000;

    // The digits after the point the accounting service keeps; it refuses a transfer with more.
    private const int AiTransferPrecision = 10;

    public void DemandConfigured()
    {
        if (!tariffService.IsConfigured())
        {
            throw new InvalidOperationException("Tariff service is not configured");
        }
    }

    public void DemandAiGatewayConfiguration()
    {
        if (!tariffService.IsConfigured() || !aiGateway.Configured)
        {
            throw new InvalidOperationException("Tariff service or AI gateway is not configured");
        }
    }

    public async Task DemandAiEnabledAsync()
    {
        if (!await aiGateway.IsAiEnabledAsync())
        {
            throw new InvalidOperationException("AI Tools service is not enabled for the portal");
        }
    }

    public async Task DemandAdminAsync()
    {
        if (!await userManager.IsDocSpaceAdminAsync(securityContext.CurrentAccount.ID))
        {
            throw new SecurityException();
        }
    }

    private async Task<CustomerInfo> GetCustomerInfoRequiredAsync(int tenantId, bool refresh = false)
    {
        var customerInfo = await tariffService.GetCustomerInfoAsync(tenantId, refresh);
        if (customerInfo == null)
        {
            throw new ItemNotFoundException("Customer could not be found");
        }

        return customerInfo;
    }

    public async Task DemandPayerAsync(CustomerInfo customerInfo)
    {
        if (!await IsPayerAsync(customerInfo))
        {
            throw new SecurityException("Access denied: insufficient permissions for this payment operation");
        }
    }

    public async Task DemandPayerOrOwnerAsync(Tenant tenant, CustomerInfo customerInfo)
    {
        if (!await IsPayerOrOwnerAsync(tenant, customerInfo))
        {
            throw new SecurityException("Access denied: insufficient permissions for this payment operation");
        }
    }

    public async Task<bool> IsPayerOrOwnerAsync(Tenant tenant, CustomerInfo customerInfo)
    {
        return securityContext.CurrentAccount.ID == tenant.OwnerId || await IsPayerAsync(customerInfo);
    }

    /// <summary>
    /// Ensures that the tariff service is configured, the customer exists and the current user is the payer.
    /// </summary>
    /// <returns>The customer information of the current tenant.</returns>
    public async Task<CustomerInfo> DemandCustomerPayerAsync(int tenantId, bool refresh = false)
    {
        DemandConfigured();

        var customerInfo = await GetCustomerInfoRequiredAsync(tenantId, refresh);

        await DemandPayerAsync(customerInfo);

        return customerInfo;
    }

    /// <summary>
    /// Ensures that the tariff service is configured, the current user has administrator rights and the customer exists.
    /// </summary>
    /// <returns>The tenant ID of the validated customer.</returns>
    public async Task<int> EnsureCustomerAndAdminRightsAsync(bool refresh = false)
    {
        DemandConfigured();

        await DemandAdminAsync();

        var tenantId = tenantManager.GetCurrentTenantId();

        await GetCustomerInfoRequiredAsync(tenantId, refresh);

        return tenantId;
    }

    /// <summary>
    /// Ensures that the tariff service is configured and the current user has administrator rights, to read the AI money
    /// of the portal. The customer is not asked for: the accounting service, which keeps the AI money, says itself when
    /// it does not know the portal, and <see cref="ITariffService.GetCustomerInfoAsync"/> takes a failure of the billing
    /// service for "not a customer".
    /// </summary>
    /// <returns>The tenant ID of the current portal.</returns>
    public async Task<int> EnsureAiMoneyReadRightsAsync()
    {
        DemandConfigured();

        await DemandAdminAsync();

        return tenantManager.GetCurrentTenantId();
    }

    /// <summary>
    /// Ensures that the tariff service is configured, the customer exists and the current user is the payer, to move the
    /// AI money of the portal or to change what pays for AI: as every operation that moves money, it is the payer's.
    /// </summary>
    /// <returns>The tenant ID of the current portal.</returns>
    public async Task<int> EnsureAiMoneyPayerAsync()
    {
        var tenantId = tenantManager.GetCurrentTenantId();

        await DemandCustomerPayerAsync(tenantId);

        return tenantId;
    }

    public async Task<string> GetCurrentSubscriptionProductIdAsync(int tenantId)
    {
        return (await GetCurrentSubscriptionQuotaAsync(tenantId)).ProductId;
    }

    /// <summary>
    /// Resolves the quota of the plan the portal currently pays for through a provider subscription.
    /// </summary>
    /// <exception cref="BillingException">Thrown when the plan is not paid.</exception>
    /// <exception cref="ItemNotFoundException">Thrown when the tariff has no plan.</exception>
    /// <exception cref="ArgumentException">Thrown when the plan is a wallet product or has no product identifier.</exception>
    public async Task<TenantQuota> GetCurrentSubscriptionQuotaAsync(int tenantId)
    {
        var tariff = await tariffService.GetTariffAsync(tenantId);

        if (tariff.State == TariffState.Trial || tariff.IsRestricted)
        {
            throw new BillingException("Tariff is not paid");
        }

        var mainQuotaRow = tariff.Quotas.FirstOrDefault(q => !q.Additional);
        if (mainQuotaRow == null)
        {
            throw new ItemNotFoundException("Subscription could not be found");
        }

        // Resolve the TenantQuota for the authoritative Wallet flag and ProductId
        var quota = await quotaService.GetTenantQuotaAsync(mainQuotaRow.Id);
        if (quota == null || quota.Wallet || string.IsNullOrEmpty(quota.ProductId))
        {
            throw new ArgumentException("Invalid product");
        }

        return quota;
    }

    /// <summary>
    /// Resolves the tenant quota for the given product name, optionally requiring a specific wallet flag.
    /// </summary>
    /// <exception cref="ArgumentException">Thrown when no matching product quota is found or its wallet flag does not match.</exception>
    public async Task<TenantQuota> GetQuotaByProductNameAsync(string productName, bool? wallet = null)
    {
        var quota = (await quotaService.GetTenantQuotasAsync())
            .FirstOrDefault(q => !string.IsNullOrEmpty(q.ProductId) && q.Name == productName);

        if (quota == null || (wallet.HasValue && quota.Wallet != wallet.Value))
        {
            throw new ArgumentException("Invalid product");
        }

        return quota;
    }

    /// <summary>
    /// Demands that a purchase from the wallet in the given currency (defaults to the first supported accounting
    /// currency) has something to be paid with: a wallet sub-account or a bonus that has not ended. The bonus is read
    /// only when the wallet has no sub-account in the currency. A bonus that could not be read lets the purchase go on,
    /// and billing decides. With <paramref name="bonusPays"/> false, for a purchase bonuses do not pay for, only a wallet
    /// sub-account counts.
    /// </summary>
    /// <exception cref="ItemNotFoundException">Thrown when the balance cannot be read, or the portal is known to have neither.</exception>
    public async Task DemandWalletOrBonusAsync(int tenantId, string currency = null, bool refresh = false, bool bonusPays = true)
    {
        var balance = await tariffService.GetCustomerBalanceAsync(tenantId, refresh);
        if (balance == null)
        {
            throw new ItemNotFoundException("Balance could not be found");
        }

        currency ??= tariffService.GetSupportedAccountingCurrencies().First();

        if (GoodwillBalance.CanPayFromWallet(balance, null, goodwillUnknown: false, currency, DateTime.UtcNow))
        {
            return;
        }

        if (!bonusPays)
        {
            throw new ItemNotFoundException("Subaccount could not be found");
        }

        var (goodwill, known) = await tariffService.ReadCustomerGoodwillAsync(tenantId);

        if (!GoodwillBalance.CanPayFromWallet(balance, goodwill, goodwillUnknown: !known, currency, DateTime.UtcNow))
        {
            throw new ItemNotFoundException("Subaccount could not be found");
        }
    }

    /// <summary>
    /// Validates the provided service names against the tenant wallet quotas and returns the corrected service names.
    /// </summary>
    /// <exception cref="ItemNotFoundException">Thrown when a quota with the corresponding service name is hidden or not found in the database.</exception>
    public async Task<List<string>> GetCorrectServiceNamesAsync(List<string> serviceNames)
    {
        if (serviceNames is not { Count: > 0 })
        {
            return serviceNames;
        }

        var quotaList = (await tenantManager.GetTenantQuotasAsync(all: false, wallet: true)).ToList();

        var correctedList = new List<string>();
        foreach (var serviceName in serviceNames.Where(serviceName => !string.IsNullOrEmpty(serviceName)))
        {
            // The accounting service names are lower case; the quota match below ignores case as well.
            var lowerServiceName = serviceName.ToLowerInvariant();

            // A BYOK service has no quota of its own: it is checked as its AI service.
            if (WalletServiceDescriptionManager.IsByokService(lowerServiceName))
            {
                _ = CheckWalletServiceName(quotaList, WalletServiceDescriptionManager.GetBaseServiceName(lowerServiceName));
                correctedList.Add(lowerServiceName);
                continue;
            }

            var (_, correctServiceName) = CheckWalletServiceName(quotaList, serviceName);
            correctedList.Add(correctServiceName);
        }

        return correctedList;
    }

    /// <summary>
    /// One page of the service usage matching the filter, with the BYOK consumption of an AI service added into the
    /// total of that service. Every total is read first and the page is cut here: a BYOK total and the total of its AI
    /// service may lie on different pages of the accounting service. <see cref="PagedFilter.Offset"/> and
    /// <see cref="PagedFilter.Limit"/> of the filter select the page of the merged totals.
    /// </summary>
    public async Task<UsageReport> GetServiceUsageWithByokMergedAsync(int tenantId, UsageFilter filter)
    {
        var offset = filter.Offset is > 0 ? filter.Offset.Value : 0;
        var limit = filter.Limit is > 0 ? filter.Limit.Value : DefaultUsagePageSize;

        // The page walk sends the offset in a parameter of its own and reads with a page size of its own.
        filter.Offset = null;
        filter.Limit = UsageReadPageSize;

        var records = new List<CustomerServiceUsage>();

        try
        {
            await foreach (var page in tariffService.GetCustomerServiceUsagePagesAsync(tenantId, filter))
            {
                records.AddRange(page?.Collection ?? []);
            }
        }
        catch (AccountingCustomerNotFoundException)
        {
            return null;
        }

        // Kept in the order the accounting service sorted them in, by the first total of each service.
        var merged = records
            .GroupBy(r => (Service: WalletServiceDescriptionManager.GetBaseServiceName(r.Service), r.Currency))
            .Select(g => new CustomerServiceUsage
            {
                Service = g.Key.Service,
                ServiceUnit = (g.FirstOrDefault(r => r.Service == g.Key.Service) ?? g.First()).ServiceUnit,
                Currency = g.Key.Currency,
                TotalQuantity = g.Sum(r => r.TotalQuantity),
                TotalAmount = g.Sum(r => r.TotalAmount),
                OperationCount = g.Sum(r => r.OperationCount),
                Sources = MergeSources(g)
            })
            .ToList();

        return new UsageReport
        {
            Collection = merged.Skip(offset).Take(limit).ToList(),
            Offset = offset,
            Limit = limit,
            TotalQuantity = merged.Count,
            TotalPage = (merged.Count + limit - 1) / limit,
            CurrentPage = offset / limit + 1
        };
    }

    // The split of the merged total by sub-account: the parts of every total added up per sub-account. A total
    // reported without the split leaves the merged one without it too, since a partial split would not add up to it.
    private static List<OperationSource> MergeSources(IEnumerable<CustomerServiceUsage> records)
    {
        var all = records.ToList();

        if (all.Exists(r => r.Sources == null))
        {
            return null;
        }

        return all
            .SelectMany(r => r.Sources)
            .GroupBy(s => s.SubAccount)
            .Select(g => new OperationSource { SubAccount = g.Key, Amount = g.Sum(s => s.Amount) })
            .ToList();
    }

    /// <summary>
    /// Returns all the active wallet services (quotas) of the current tenant: the active additional quotas
    /// from the tariff (e.g. disk-storage, docscloud), plus the services enabled manually via the wallet
    /// service settings (e.g. backup, ai-tools, ai-search).
    /// </summary>
    public async Task<List<ActiveServiceDto>> GetActiveServicesAsync(int tenantId)
    {
        var tariff = await tariffService.GetTariffAsync(tenantId);
        var quotaDefinitions = (await quotaService.GetTenantQuotasAsync()).ToDictionary(q => q.TenantId);
        var enabledServices = (await settingsManager.LoadAsync<TenantWalletServiceSettings>()).EnabledServices ?? [];
        var aiAccessEnabled = await aiGateway.IsAiAccessEnabledAsync();

        var result = new List<ActiveServiceDto>();
        var addedIds = new HashSet<int>();

        foreach (var quota in tariff.Quotas.Where(q => q.Additional && q.State == QuotaState.Active))
        {
            if (!addedIds.Add(quota.Id) || !quotaDefinitions.TryGetValue(quota.Id, out var definition))
            {
                continue;
            }

            // DocsCloudTrial is not a wallet service, but it must be displayed.
            if (!quota.Wallet && definition.DocsCloud == 0)
            {
                continue;
            }

            result.Add(await ToActiveServiceDtoAsync(definition, quota.Quantity, tenantId));
        }

        foreach (var service in enabledServices)
        {
            if (!aiAccessEnabled && IsAiService(service))
            {
                continue;
            }

            var id = (int)service;

            if (!addedIds.Add(id) || !quotaDefinitions.TryGetValue(id, out var definition))
            {
                continue;
            }

            result.Add(await ToActiveServiceDtoAsync(definition, null, tenantId));
        }

        return result;
    }

    public async Task<bool> PaymentChangeAsync(int tenantId, Dictionary<string, int> quantity, ProductQuantityType productQuantityType, string currency, bool checkQuota, string customerParticipantName, bool throwIfFailure = false)
    {
        var result = await tariffService.PaymentChangeAsync(tenantId, quantity, productQuantityType, currency, checkQuota, customerParticipantName, null, throwIfFailure);

        if (result)
        {
            messageService.Send(MessageAction.CustomerSubscriptionUpdated, string.Join(", ", quantity.Select(q => $"{q.Key} {q.Value}")));
        }

        return result;
    }

    public async Task<bool> UpdateNextQuantityAsync(int tenantId, Tariff tariff, int quotaId, int? nextQuantity, string productName, int? nextQuota = null)
    {
        var updated = await tariffService.UpdateNextQuantityAsync(tenantId, tariff, quotaId, nextQuantity, nextQuota);

        if (updated)
        {
            messageService.Send(MessageAction.CustomerSubscriptionUpdated, $"{productName} {nextQuantity}");
        }

        return updated;
    }

    public async Task<bool> TopUpDepositAsync(int tenantId, decimal amount, string currency, string customerParticipantName, string siteName, bool waitForChanges)
    {
        bool result;

        try
        {
            result = await tariffService.TopUpDepositAsync(tenantId, amount, currency, customerParticipantName, siteName, null, waitForChanges);
        }
        catch (BillingException e)
        {
            // The exception handler of the API logs a 402 as information, without the stack, and the customer may have been
            // charged. Other failures of the charge are left to it: it logs them as critical.
            logger.ErrorTopUpOutcomeUnknown(tenantId, e);

            // The message of the billing failure holds the status and the body billing answered with, which are not for
            // the caller: it gets a fixed text, and the failure stays inside for the log.
            throw new BillingException(TopUpOutcomeUnknownMessage, e);
        }

        if (result)
        {
            messageService.Send(MessageAction.CustomerWalletToppedUp, BillingAudit.Amount(amount, currency));

            // waitForChanges doubles as "the balance already reflects this deposit". With a delayed payment
            // method it does not: the deposit is accepted but the money is credited only once the
            // transfer settles, so pushing a refresh would just show the old value.
            if (waitForChanges)
            {
                await NotifyWalletChangedAsync(tenantId);
            }

            // The customer is charged by now: a failure to save the settings must not answer an error, or the caller would
            // charge again.
            try
            {
                await EnsureLowBalanceThresholdAsync(waitForChanges);
            }
            catch (Exception e)
            {
                logger.WarningLowBalanceThresholdNotSaved(tenantId, e);
            }
        }

        return result;
    }

    /// <summary>
    /// The wallet balance below which a low-balance notification is sent, sourced from config (not user-configurable).
    /// </summary>
    public int GetDefaultLowBalanceThreshold()
    {
        return walletSettingsConfig.LowBalanceThreshold;
    }

    // stamps a non-default TenantWalletSettings row for tenants without auto top-up configured, so the low-balance
    // poller (which only scans persisted wallet-settings rows) can discover them without scanning every active tenant
    private async Task EnsureLowBalanceThresholdAsync(bool balanceUpdated)
    {
        var settings = await settingsManager.LoadAsync<TenantWalletSettings>();
        if (settings.Enabled)
        {
            return;
        }

        settings.LowBalanceThreshold = GetDefaultLowBalanceThreshold();

        // Re-arm the notification only once the balance has actually risen; for a delayed payment method it
        // has not moved yet, so clearing the flag would re-send the low-balance email minutes after a
        // successful top-up. The threshold itself is stamped either way so the poller keeps watching.
        if (balanceUpdated)
        {
            settings.LowBalanceNotified = false;
        }

        await settingsManager.SaveAsync(settings);
    }

    public async Task<SubscriptionToWalletResult> SubscriptionBalanceToWalletAsync(int tenantId, string productId)
    {
        var transfer = await tariffService.SubscriptionBalanceToWalletAsync(tenantId, productId);
        if (transfer == null)
        {
            throw new BillingException("Failed to move the subscription balance to the wallet");
        }

        messageService.Send(MessageAction.SubscriptionBalanceMovedToWallet, BillingAudit.Amount(transfer.Amount, transfer.Currency));

        await NotifyWalletChangedAsync(tenantId);

        return transfer;
    }

    /// <summary>
    /// Redeems a promo code for the portal, records it in the audit trail and, once the bonus is credited, tells the
    /// portal clients that the balance changed.
    /// </summary>
    /// <exception cref="ArgumentException">The billing service refused the code; the message is its reason code, such
    /// as <c>promo_not_found</c>, for the client to show its own text.</exception>
    public async Task<PromoCodeResult> ApplyPromoCodeAsync(int tenantId, string promoCode, string initiator, string siteName = null)
    {
        PromoCodeResult result;

        try
        {
            result = await tariffService.ApplyPromoCodeAsync(tenantId, promoCode, initiator, siteName);
        }
        catch (BillingPromoCodeException e)
        {
            throw new ArgumentException(e.Code, e);
        }

        // The code itself stays out of the audit trail: anyone who reads the trail could redeem a reusable one.
        messageService.Send(MessageAction.CustomerPromoCodeApplied, BillingAudit.Amount(result.Amount, result.Currency));

        // A pending bonus is not on the balance yet, so there is nothing new for the clients to read.
        if (result.IsCredited)
        {
            await NotifyWalletChangedAsync(tenantId);
        }

        return result;
    }

    /// <summary>
    /// Moves money of the portal from the wallet to the AI wallet, or back when <paramref name="back"/> is true, records
    /// it in the audit trail and tells the portal clients that the balance changed.
    /// </summary>
    /// <exception cref="ItemNotFoundException">The portal has no AI wallet, or lost it before the transfer.</exception>
    public async Task<AiTransferResult> TransferAiWalletAsync(int tenantId, decimal amount, string customerParticipantName, bool back)
    {
        if (decimal.Round(amount, AiTransferPrecision) != amount)
        {
            throw new ArgumentException("Invalid amount");
        }

        await GetAiBalanceRequiredAsync(tenantId);

        var result = await ChangeAiMoneyAsync(tenantId, () => back
            ? tariffService.WithdrawFromAiWalletAsync(tenantId, amount, customerParticipantName)
            : tariffService.TopUpAiWalletAsync(tenantId, amount, customerParticipantName));

        messageService.Send(back ? MessageAction.CustomerAiWalletReturned : MessageAction.CustomerAiWalletToppedUp,
            BillingAudit.Amount(result.Amount, result.Currency));

        await NotifyWalletChangedAsync(tenantId);

        return result;
    }

    /// <summary>
    /// Sets what pays for AI after the AI wallet of the portal is spent. A setting the portal already has is neither
    /// sent nor recorded.
    /// </summary>
    /// <exception cref="ItemNotFoundException">The portal has no AI wallet.</exception>
    public async Task<AiBalance> UpdateAiFallbackAsync(int tenantId, AiFallback fallback)
    {
        var balance = await GetAiBalanceRequiredAsync(tenantId);

        if (balance.Fallback == fallback)
        {
            return balance;
        }

        balance = await ChangeAiMoneyAsync(tenantId, () => tariffService.UpdateCustomerAiFallbackAsync(tenantId, fallback));

        // One action per setting, so the trail names the setting in the language of its reader, not by its value.
        messageService.Send(fallback == AiFallback.Stop ? MessageAction.CustomerAiFallbackSetToStop : MessageAction.CustomerAiFallbackSetToWallet);

        // The setting is a part of the AI balance the clients read, so they are told to read the money again.
        await NotifyWalletChangedAsync(tenantId);

        return balance;
    }

    /// <summary>
    /// The money of the portal for AI, or null when the portal has no AI wallet.
    /// </summary>
    public async Task<AiBalance> GetAiBalanceAsync(int tenantId)
    {
        return await tariffService.GetCustomerAiBalanceAsync(tenantId);
    }

    private async Task<AiBalance> GetAiBalanceRequiredAsync(int tenantId)
    {
        return await GetAiBalanceAsync(tenantId) ?? throw AiWalletNotFound();
    }

    private async Task<T> ChangeAiMoneyAsync<T>(int tenantId, Func<Task<T>> change)
    {
        try
        {
            return await change();
        }
        catch (Exception e) when (e is AccountingCustomerNotFoundException or AccountingNotFoundException)
        {
            throw AiWalletNotFound();
        }
        catch (AccountingException e) when (e.RequestRefused)
        {
            // The AI money may have been switched off since it was read above: then the answer is 404, as before the call.
            // A read that fails here says nothing about the refusal, which stays the answer.
            if (await IsAiWalletGoneAsync(tenantId))
            {
                throw AiWalletNotFound();
            }

            throw;
        }
    }

    private async Task<bool> IsAiWalletGoneAsync(int tenantId)
    {
        try
        {
            return await GetAiBalanceAsync(tenantId) == null;
        }
        catch (Exception e)
        {
            logger.WarningAiWalletNotReadAfterRefusal(tenantId, e);

            return false;
        }
    }

    private static ItemNotFoundException AiWalletNotFound()
    {
        return new ItemNotFoundException("AI wallet could not be found");
    }

    // Tells the portal clients that the wallet changed. The money has moved by then, so a failure to tell them must not
    // turn the request into an error: the caller would retry an operation that already took effect.
    private async Task NotifyWalletChangedAsync(int tenantId)
    {
        try
        {
            await quotaSocketManager.TopUpWallet(false);
        }
        catch (Exception e)
        {
            logger.WarningWalletChangeNotSent(tenantId, e);
        }
    }

    public async Task<bool> SwitchSubscriptionAsync(int tenantId, string fromProductId, string toProductId, int quantity, string customerParticipantName, string toProductName)
    {
        var result = await tariffService.SwitchSubscriptionAsync(tenantId, fromProductId, toProductId, quantity, customerParticipantName);

        if (result)
        {
            messageService.Send(MessageAction.CustomerSubscriptionUpdated, $"{toProductName} {quantity}");
        }

        return result;
    }

    public async Task<bool> GetDocsCloudTrialAsync(int tenantId, string quotaName, DocsCloudTrialCustomer customer)
    {
        var result = await tariffService.GetDocsCloudTrialAsync(tenantId, customer);

        if (result)
        {
            messageService.Send(MessageAction.CustomerSubscriptionUpdated, quotaName);
        }

        return result;
    }


    private static bool IsAiService(TenantWalletService service)
    {
        return service is TenantWalletService.AITools or TenantWalletService.AISearch;
    }

    public async Task<TenantWalletServiceSettings> ChangeWalletServiceStateAsync(TenantWalletService service, bool enabled)
    {
        var settings = await settingsManager.LoadAsync<TenantWalletServiceSettings>();

        settings.EnabledServices ??= [];

        if (enabled && !settings.EnabledServices.Contains(service))
        {
            if (IsAiService(service) && !await aiGateway.IsAiAccessEnabledAsync())
            {
                throw new InvalidOperationException("AI is disabled for the portal");
            }

            if (service == TenantWalletService.AISearch && !settings.EnabledServices.Contains(TenantWalletService.AITools))
            {
                throw new InvalidOperationException("AI Tools service must be enabled before Search");
            }

            settings.EnabledServices.Add(service);
        }

        if (!enabled && settings.EnabledServices.Contains(service))
        {
            settings.EnabledServices.Remove(service);

            if (service == TenantWalletService.AITools && settings.EnabledServices.Contains(TenantWalletService.AISearch))
            {
                settings.EnabledServices.Remove(TenantWalletService.AISearch);
            }
        }

        if (settings.EnabledServices.Count == 0)
        {
            settings.EnabledServices = null;
        }

        var result = await settingsManager.SaveAsync(settings);

        if (!result)
        {
            throw new InvalidOperationException("Failed to save tenant wallet service settings");
        }

        messageService.Send(MessageAction.CustomerWalletServicesSettingsUpdated, service.ToStringFast());

        if (service == TenantWalletService.AITools)
        {
            await quotaSocketManager.ChangeAiConfigAsync();
        }

        return settings;
    }

    public async Task<AiPricesDto> GetAiPricesAsync()
    {
        var aiPrices = await aiGateway.GetPricesAsync();
        var byokProviders = (await byokKeyStorage.ReadAllAsync(tenantManager.GetCurrentTenantId()))
            .ToDictionary(k => k.Id, k => k.Provider);

        var chat = aiPrices.Chat.Select(m =>
        {
            var (provider, byok) = SelectProvider(m);

            return new AiEntryPricingDto<AiChatPriceDto>
            {
                Id = m.Id,
                Image = AiModelImages.Get(m.OwnedBy),
                Alias = m.Alias,
                Provider = provider.Name,
                Price = new AiChatPriceDto
                {
                    Prompt = provider.Price.Prompt,
                    Completion = provider.Price.Completion,
                    PromptCacheRead = provider.Price.PromptCacheRead,
                    PromptCacheWrite = provider.Price.PromptCacheWrite,
                    PromptCacheWrite1H = provider.Price.PromptCacheWrite1H
                },
                Link = provider.Link,
                Byok = byok
            };
        }).ToList();

        var embeddingImage = AiModelImages.Get("embedding");

        var embedding = aiPrices.Embedding.Select(e =>
        {
            var (provider, byok) = SelectProvider(e);

            return new AiEntryPricingDto<AiEmbeddingPriceDto>
            {
                Id = e.Id,
                Alias = e.Alias,
                Provider = provider.Name,
                Image = embeddingImage,
                Price = new AiEmbeddingPriceDto { Prompt = provider.Price.Prompt },
                Link = provider.Link,
                Byok = byok
            };
        }).ToList();

        var image = aiPrices.Image.Select(m =>
        {
            var (provider, byok) = SelectProvider(m);

            return new AiEntryPricingDto<AiImagePriceDto>
            {
                Id = m.Id,
                Image = AiModelImages.Get(m.OwnedBy),
                Alias = m.Alias,
                Provider = provider.Name,
                Price = new AiImagePriceDto
                {
                    Prompt = provider.Price.Prompt,
                    Completion = provider.Price.Completion,
                    Image = provider.Price.Image
                },
                Link = provider.Link,
                Byok = byok
            };
        }).ToList();

        var search = aiPrices.Search.Select(s => new AiEntryPricingDto<decimal>
        {
            Id = s.Id,
            Alias = Resource.ResourceManager.GetString($"AccountingCustomerOperationServiceDesc_{s.Id}"),
            Image = AiModelImages.Get(s.Id),
            Provider = s.Provider,
            Price = s.Price,
            Link = s.Link
        }).ToList();

        return new AiPricesDto
        {
            Chat = chat,
            Embedding = embedding,
            Image = image,
            WebSearch = search,
            Currency = aiPrices.Currency.Map()
        };

        (AiProviderPricing<TPrice> Provider, bool Byok) SelectProvider<TPrice>(AiModelPricing<TPrice> model)
        {
            var builtIn = model.Providers.First(p => p.BuiltIn);

            if (!byokProviders.TryGetValue(model.RevisionId, out var byokProvider))
            {
                return (builtIn, false);
            }

            var provider = model.Providers.FirstOrDefault(p => !p.BuiltIn && p.Id == byokProvider);
            if (provider is not null)
            {
                return (provider, true);
            }

            logger.WarningByokProviderNotPriced(model.RevisionId, byokProvider);

            return (builtIn, true);
        }
    }

    public async Task<RestrictedModelsResponse> SetRestrictedAiModelsAsync(HashSet<string> models)
    {
        var result = await aiGateway.SetRestrictedModelsAsync(models);

        messageService.Send(MessageAction.CustomerWalletServicesSettingsUpdated, string.Join(", ", models));

        return result;
    }

    public async Task<DocsCloudConfig> UpdateTenantConfigAsync(string portalId, DocsCloudConfig docsCloudConfig)
    {
        var result = await docsCloudClient.UpdateTenantConfigAsync(portalId, docsCloudConfig);

        messageService.Send(MessageAction.DocsCloudConfigUpdated);

        return result;
    }

    private async Task<ActiveServiceDto> ToActiveServiceDtoAsync(TenantQuota definition, int? quantity, int tenantId)
    {
        var isDocsCloud = definition.DocsCloud > 0;

        var service = string.IsNullOrEmpty(definition.ServiceName)
            ? (isDocsCloud ? "docscloud" : definition.Name)
            : definition.ServiceName;

        var (serviceName, title, serviceUnit) = WalletServiceDescriptionManager.GetServiceTitleAndUom(service, []);

        var dto = new ActiveServiceDto
        {
            Service = serviceName,
            ServiceUnit = serviceUnit,
            Title = title,
            Subscription = !string.IsNullOrEmpty(definition.ProductId)
        };

        if (!dto.Subscription)
        {
            return dto;
        }

        if (isDocsCloud)
        {
            if (!docsCloudClient.Configured)
            {
                return dto;
            }

            var portalId = await coreSettings.GetKeyAsync(tenantId);
            var info = await docsCloudClient.GetTenantInfoAsync(portalId);

            dto.Limit = info?.UsersLimit?.Edit;
            dto.Used = info?.Stats?.Editor?.Active;
        }
        else if (definition.TenantId == (int)TenantWalletService.Storage && quantity.HasValue)
        {
            // definition.MaxTotalSize is the storage granted by a single purchased unit (e.g. 1 GB in bytes);
            // multiplying it by the purchased quantity gives the number of bytes the disk-storage add-on
            // contributes to the tenant's combined MaxTotalSize (see also MaxTotalSizeChecker).
            var perUnitBytes = definition.MaxTotalSize;

            if (perUnitBytes > 0)
            {
                var limitBytes = perUnitBytes * quantity.Value;
                var currentQuota = await tenantManager.GetCurrentTenantQuotaAsync();
                var usedBytes = await maxTotalSizeStatistic.GetValueAsync();
                var usedBytesForStorage = Math.Max(usedBytes - (currentQuota.MaxTotalSize - limitBytes), 0);

                dto.Limit = quantity;
                dto.Used = (int)(usedBytesForStorage / perUnitBytes);
            }
        }

        return dto;
    }

    private async Task<bool> IsPayerAsync(CustomerInfo customerInfo)
    {
        var payer = await userManager.GetUserByEmailAsync(customerInfo?.Email);

        return payer.Id != ASC.Core.Users.Constants.LostUser.Id && securityContext.CurrentAccount.ID == payer.Id;
    }

    /// <summary>
    /// Validates the service name and returns the corresponding tenant wallet service with the correct service name
    /// </summary>
    /// <remarks>
    /// Checks if the provided service name matches any tenant quota service name and verifies that the corresponding tenant ID is a valid TenantWalletService enum value.
    /// </remarks>
    /// <param name="quotaList">The tenant wallet quotas to validate against</param>
    /// <param name="serviceName">The service name to validate</param>
    /// <return>The corresponding TenantWalletService enum value and correct service name</return>
    /// <exception cref="ItemNotFoundException">Thrown when the quota with the corresponding service name is hidden or not found in the database.</exception>
    private static (TenantWalletService, string) CheckWalletServiceName(List<TenantQuota> quotaList, string serviceName)
    {
        var selectedQuota = quotaList.FirstOrDefault(x =>
            x.ServiceName.Equals(serviceName, StringComparison.InvariantCultureIgnoreCase));

        // for testing purposes
        if (selectedQuota == null)
        {
            serviceName += "-1-hour";
            selectedQuota = quotaList.FirstOrDefault(x =>
                x.ServiceName.Equals(serviceName, StringComparison.InvariantCultureIgnoreCase));
        }

        if (selectedQuota != null && Enum.IsDefined(typeof(TenantWalletService), selectedQuota.TenantId))
        {
            return ((TenantWalletService)selectedQuota.TenantId, serviceName);
        }

        throw new ItemNotFoundException("Service could not be found");
    }
}
