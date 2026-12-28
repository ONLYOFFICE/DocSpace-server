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

    /// <summary>
    /// The unit prices of one wallet service by currency code, from the cache of <see cref="GetProductPriceInfoAsync"/>
    /// or the payment service. Unlike that method it throws when the prices cannot be read, so an amount to pay is never
    /// worked out as if the service had no price in the currency. Empty when the service has no price; that answer is not
    /// taken from the cache, so a price set meanwhile is seen.
    /// </summary>
    Task<Dictionary<string, decimal>> ReadWalletServicePricesAsync(string priceId);

    /// <summary>
    /// The unit prices of <see cref="GetProductPriceInfoAsync"/>, with the failures of the payment services returned, not
    /// logged: the products of a service that failed are left out of the prices. The token ends the wait for the payment
    /// services: one that has not answered by then has failed, and the prices from the cache and of the other are returned.
    /// It throws when the token ends before the cache is read.
    /// </summary>
    Task<(Dictionary<string, Dictionary<string, decimal>> Prices, IReadOnlyList<Exception> Failures)> ReadProductPriceInfoAsync(bool wallet, List<string> productIds, CancellationToken cancellationToken = default);
    Task<IEnumerable<PaymentInfo>> GetPaymentsAsync(int tenantId);
    Task<Tariff> GetTariffAsync(int tenantId, bool withRequestToPaymentSystem = true, bool refresh = false);
    Task<Uri> GetShoppingUriAsync(int tenant, string affiliateId, string currency = null, string language = null, string customerEmail = null, Dictionary<string, int> quantity = null, string backUrl = null, string successUrl = null, bool checkoutSetup = false, string siteName = null, string accountCurrency = null);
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
    /// domain, names the billing customer if the bonus creates it; <paramref name="accountCurrency"/> is the
    /// currency the wallet account is kept in or would be opened in, which a billing service that does not know the
    /// parameter ignores.
    /// </summary>
    Task<PromoCodeResult> ApplyPromoCodeAsync(int tenantId, string promoCode, string initiator, string siteName = null, string accountCurrency = null);
    Task<bool> SwitchSubscriptionAsync(int tenantId, string fromProductId, string toProductId, int quantity, string customerParticipantName, Dictionary<string, string> metadata = null);
    Task<PaymentCalculation> CalculateSwitchSubscriptionAsync(int tenantId, string fromProductId, string toProductId, int quantity);
    Task<bool> GetDocsCloudTrialAsync(int tenantId, DocsCloudTrialCustomer customer);
    int GetPaymentDelay();
    Task<Tariff> GetBillingInfoAsync(int? tenant = null, int? id = null);
    bool IsConfigured();
    Task<CustomerInfo> GetCustomerInfoAsync(int tenantId, bool refresh = false);

    /// <summary>
    /// The billing customer of the portal, asked of the billing service past the cache, and whether billing answered.
    /// An answer that the portal is not its customer gives null and answered. Null and not answered is everything that
    /// leaves the customer unknown: a request that fails, an answer that cannot be read or holds no customer, a lock
    /// another read of the customer holds, or an installation without billing. A failure after the answer, of the cache
    /// or of the release of the lock, does not lose it. No failure is thrown; each is logged.
    /// </summary>
    Task<(CustomerInfo Customer, bool Answered)> RefreshCustomerInfoAsync(int tenantId);
    Task<bool> TopUpDepositAsync(int tenantId, decimal amount, string currency, string customerParticipantName, string siteName, Dictionary<string, string> metadata = null, bool waitForChanges = false);
    Task<bool> EnsureWalletBalanceAsync(int tenantId, decimal requiredAmount, string currency, string customerParticipantName, string siteName, bool auto, Dictionary<string, string> metadata = null, bool allowTopUp = true, Func<CancellationToken, Task<decimal>> readAmountAgain = null, CancellationToken cancellationToken = default);

    Task<Balance> GetCustomerBalanceAsync(int tenantId, bool refresh = false);

    /// <summary>
    /// The balance of the portal asked from the accounting service on every call, past the cache and without writing to
    /// it; null when the portal is not a customer or the installation has no accounting service. Unlike
    /// <see cref="GetCustomerBalanceAsync"/> it throws when the service fails or its answer cannot be read, so a
    /// decision about the currency of the account never takes a failure for a portal without one.
    /// </summary>
    Task<Balance> ReadCustomerBalanceAsync(int tenantId, CancellationToken cancellationToken = default);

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
    /// Whether money is left on the portal's wallet: true or false when the accounting service answered
    /// (a portal it does not know has no wallet, so false), null when it could not be asked or did not answer
    /// before <paramref name="cancellationToken"/> was cancelled. Only the money paid into the wallet counts, never
    /// the bonus credits of the goodwill account: the answer decides whether the customer's own money would be lost
    /// with the portal, and a bonus is a gift, not money the customer paid in. To know whether the portal can pay, which
    /// counts the bonus, see <see cref="EnsureWalletBalanceAsync"/>.
    /// </summary>
    Task<bool?> HasPositiveBalanceAsync(int tenantId, CancellationToken cancellationToken = default);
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

    /// <summary>
    /// The currencies a customer account may be opened in, as the accounting service marks them
    /// (<see cref="AccountingCurrencyUsage.Accounts"/>), the default currency of <see cref="GetSupportedAccountingCurrencies"/>
    /// first. Null when the accounting service does not mark its currencies or is not configured: then the setting
    /// <c>core:accounting:currencies</c> decides. Throws when the currencies cannot be read.
    /// </summary>
    Task<List<string>> GetAccountingAccountCurrenciesAsync();

    /// <summary>
    /// The currency the wallet of the portal is kept in: the currency of its account, or the default currency of the
    /// setting when the balance does not name one.
    /// </summary>
    string GetAccountingWalletCurrency(Balance balance);

    /// <summary>
    /// The rate a charge from the account is converted at now, above zero; 1 for the same currency, null when the
    /// accounting service does not know one of the two. Throws when the service fails, has no rate now or is older than
    /// the request, and when its answer cannot be used.
    /// </summary>
    Task<AccountingExchangeRate> GetAccountingExchangeRateAsync(string fromCurrency, string toCurrency);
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
