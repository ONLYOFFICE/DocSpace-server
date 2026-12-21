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

public interface ITariffService
{
    Task<Dictionary<string, Dictionary<string, decimal>>> GetProductPriceInfoAsync(bool wallet, List<string> productIds);
    Task<IEnumerable<PaymentInfo>> GetPaymentsAsync(int tenantId);
    Task<Tariff> GetTariffAsync(int tenantId, bool withRequestToPaymentSystem = true, bool refresh = false);
    Task<Uri> GetShoppingUriAsync(int tenant, string affiliateId, string currency = null, string language = null, string customerEmail = null, Dictionary<string, int> quantity = null, string backUrl = null, string successUrl = null, bool checkoutSetup = false, string siteName = null);
    Task<bool> UpdateNextQuantityAsync(int tenant, Tariff tariffInfo, int quotaId, int? nextQuantity, int? nextQuota = null);
    Task DeleteDefaultBillingInfoAsync();
    Task SetTariffAsync(int tenantId, Tariff tariff, List<TenantQuota> quotas = null);
    Task<Uri> GetAccountLinkAsync(int tenant, string backUrl);
    Task<bool> PaymentChangeAsync(int tenantId, Dictionary<string, int> quantity, ProductQuantityType productQuantityType, string currency, bool checkQuota, string customerParticipantName, Dictionary<string, string> metadata = null, bool throwIfFailure = false);
    Task<bool> IsSubscriptionExtendedAsync(int tenantId, string productId, DateTime previousDueDate);
    Task<PaymentCalculation> PaymentCalculateAsync(int tenantId, Dictionary<string, int> quantity, ProductQuantityType productQuantityType, string currency);
    Task<SubscriptionBalanceInfo> GetSubscriptionBalanceInfoAsync(int tenantId, string productId);
    Task<SubscriptionToWalletResult> SubscriptionBalanceToWalletAsync(int tenantId, string productId);

    /// <summary>
    /// Redeems a promo code for the portal and forgets a remembered failure to read the balance, so the next read asks
    /// the accounting service. Failures
    /// are not caught: a code the billing service refuses comes back as a <see cref="BillingPromoCodeException"/>.
    /// <paramref name="initiator"/> is the id of the user who redeems the code; <paramref name="siteName"/>, the portal
    /// domain, names the billing customer if the bonus creates it.
    /// </summary>
    Task<PromoCodeResult> ApplyPromoCodeAsync(int tenantId, string promoCode, string initiator, string siteName = null);
    Task<bool> SwitchSubscriptionAsync(int tenantId, string fromProductId, string toProductId, int quantity, string customerParticipantName, Dictionary<string, string> metadata = null);
    Task<PaymentCalculation> CalculateSwitchSubscriptionAsync(int tenantId, string fromProductId, string toProductId, int quantity);
    Task<bool> GetDocsCloudTrialAsync(int tenantId, DocsCloudTrialCustomer customer);
    int GetPaymentDelay();
    Task<Tariff> GetBillingInfoAsync(int? tenant = null, int? id = null);
    bool IsConfigured();
    Task<CustomerInfo> GetCustomerInfoAsync(int tenantId, bool refresh = false);
    Task<bool> TopUpDepositAsync(int tenantId, decimal amount, string currency, string customerParticipantName, string siteName, Dictionary<string, string> metadata = null, bool waitForChanges = false);
    Task<bool> EnsureWalletBalanceAsync(int tenantId, decimal requiredAmount, string currency, string customerParticipantName, string siteName, bool auto, Dictionary<string, string> metadata = null, bool allowTopUp = true, CancellationToken cancellationToken = default);

    Task<Balance> GetCustomerBalanceAsync(int tenantId, bool refresh = false);

    /// <summary>
    /// The goodwill balance of the portal with the goodwill credits not spent in full, read from the accounting
    /// service on every call; null when the portal is not a customer or the accounting service could not be read.
    /// </summary>
    Task<GoodwillBalance> GetCustomerGoodwillAsync(int tenantId);

    /// <summary>
    /// The goodwill balance of the portal, read from the accounting service on every call, and whether it is known.
    /// A portal that is not a customer, or an installation without an accounting service, has no bonus: null and
    /// known. A request that fails or an answer that cannot be read gives null and not known.
    /// </summary>
    Task<(GoodwillBalance Goodwill, bool Known)> ReadCustomerGoodwillAsync(int tenantId);

    /// <summary>
    /// The money of the portal for AI, read from the accounting service on every call; null when the portal is not a
    /// customer, the installation has no accounting service, or the accounting service does not keep the AI money of
    /// its customers apart (<see cref="AiBalance.Enabled"/>, or an older one without the route). A request that fails or
    /// an answer that cannot be read is thrown, so "off" is never confused with "unknown".
    /// </summary>
    Task<AiBalance> GetCustomerAiBalanceAsync(int tenantId);

    /// <summary>
    /// Sets what pays for AI after the AI wallet of the portal is spent, and returns the money for AI after the change.
    /// </summary>
    Task<AiBalance> UpdateCustomerAiFallbackAsync(int tenantId, AiFallback fallback);

    /// <summary>
    /// Moves the portal's own money from the wallet to the AI wallet. Every call is a new transfer: after a failure
    /// whose outcome is unknown, read the balance before calling again.
    /// </summary>
    Task<AiTransferResult> TopUpAiWalletAsync(int tenantId, decimal amount, string customerParticipantName);

    /// <summary>
    /// Moves the portal's own money from the AI wallet back to the wallet, as <see cref="TopUpAiWalletAsync"/> does the
    /// other way.
    /// </summary>
    Task<AiTransferResult> WithdrawFromAiWalletAsync(int tenantId, decimal amount, string customerParticipantName);

    /// <summary>
    /// Whether money is left on the portal's wallet or its AI wallet: true or false when the accounting service answered
    /// (a portal it does not know has no wallet, so false), null when it could not be asked or a read did not answer
    /// within <paramref name="readTimeout"/>. The wallet is read first, and the AI wallet, with a wait of its own, only
    /// when the wallet is empty. While the accounting service keeps no AI money apart (no group of AI services is
    /// chosen there), it shows no AI wallet, and money left on one is not seen. Only the customer's own money counts,
    /// never an AI quota, which ends with its period, nor the bonus credits of the goodwill account: the answer decides
    /// whether the customer's own money would be lost with the portal, and a bonus is a gift, not money the customer
    /// paid in. To know whether the portal can pay, which counts the bonus, see <see cref="EnsureWalletBalanceAsync"/>.
    /// </summary>
    Task<bool?> HasPositiveBalanceAsync(int tenantId, TimeSpan readTimeout);
    Task<Session> OpenCustomerSessionAsync(int tenantId, string serviceName, string externalRef, int quantity, int duration, string customerParticipantName);
    Task<bool> CloseCustomerSessionAsync(int tenantId, long sessionId);
    Task<Session> ExtendCustomerSessionAsync(int tenantId, long sessionId, int duration);
    Task<bool> CompleteCustomerSessionAsync(int tenantId, string serviceName, long sessionId, int quantity, string customerParticipantName, Dictionary<string, string> metadata = null);

    Task<Report> GetCustomerOperationsAsync(int tenantId, OperationFilter filter);
    Task<List<CustomerMonthlyUsage>> GetCustomerMonthlyUsageAsync(int tenantId, MonthlyUsageFilter filter);
    Task<UsageReport> GetCustomerServiceUsageAsync(int tenantId, UsageFilter filter);
    IAsyncEnumerable<Report> GetCustomerOperationPagesAsync(int tenantId, OperationFilter filter, CancellationToken cancellationToken = default);
    IAsyncEnumerable<UsageReport> GetCustomerServiceUsagePagesAsync(int tenantId, UsageFilter filter, CancellationToken cancellationToken = default);
    Task<DepositReport> GetCustomerDepositsAsync(int tenantId, DepositFilter filter);
    Task<Deposit> FindCustomerDepositAsync(int tenantId, long depositId, DateTime utcStartDate, DateTime utcEndDate, CancellationToken cancellationToken = default);
    Task<string> GetInvoiceLinkAsync(int tenantId, string paymentRef);
    Task<OpenDepositInfo> GetOpenDepositAsync(int tenantId);
    Task<List<Currency>> GetAllAccountingCurrenciesAsync();
    List<string> GetSupportedAccountingCurrencies();
    Task<List<ServicePriceInfo>> GetAccountingServicePricesAsync(string serviceName, bool active = false);
    Task<ServiceLimit> GetServiceLimitAsync(int tenantId, string groupName, int id);
    Task<ServiceLimit> GetTotalServiceLimitAsync(int tenantId, string groupName);
    Task<ServiceLimit> GetGlobalServiceLimitAsync(int tenantId, string groupName);
    Task<ServiceLimitReport> GetParticipantServiceLimitsAsync(int tenantId, string groupName, ServiceLimitFilter filter);
    Task<Dictionary<Guid, UserServiceLimit>> GetCachedParticipantServiceLimitsAsync(int tenantId, string groupName);
    Task<UserServiceLimit> GetCachedUserServiceLimitAsync(int tenantId, string groupName, Guid userId);
    Task<ServiceLimit> CreateServiceLimitAsync(int tenantId, string groupName, ServiceLimitScope scope, string customerParticipantName, decimal? amountValue, int? quantityValue, ServiceLimitPeriod period);
    Task<ServiceLimit> UpdateServiceLimitAsync(int tenantId, string groupName, int id, decimal? amountValue, int? quantityValue, bool? enabled);
    Task<int> SetParticipantServiceLimitsAsync(int tenantId, string groupName, List<string> customerParticipantNames, decimal? amountValue, int? quantityValue, ServiceLimitPeriod period);
    Task<int> DisableParticipantServiceLimitsAsync(int tenantId, string groupName);
    Task<ServiceLimit> DeleteServiceLimitAsync(int tenantId, string groupName, int id);

    Task<bool> IsFreeTariffAsync(Tariff tariff);
    Task<List<Quota>> GetCurrentPaymentQuotasAsync(int tenantId);
}
