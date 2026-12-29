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

[Scope]
public class AccountingClient(IOptions<AccountingConfiguration> configuration, IFusionCacheProvider cacheProvider, IFusionCache hybridCache, IAccountingApi accountingApi)
{
    private static readonly TimeSpan _servicePricesCacheDuration = TimeSpan.FromHours(1);
    // The usage of a currency is switched in the accounting service when a currency opens for accounts, so
    // the list is kept an hour rather than a day.
    private static readonly TimeSpan _currenciesCacheDuration = TimeSpan.FromHours(1);

    // Prices are kept in Redis; the copy in process memory lives shorter, so a price key deleted in Redis
    // reaches every service within this time, without a restart.
    private static readonly TimeSpan _priceMemoryCacheDuration = TimeSpan.FromMinutes(5);
    private const string ApprovedServiceStatus = "Approved";
    private const string DefaultCurrencyCode = "USD";
    private const int ServicePageSize = 100;

    public bool Configured { get => !string.IsNullOrEmpty(configuration.Value.Url); }

    public async Task<Balance> GetCustomerBalanceAsync(string portalId, CancellationToken cancellationToken = default)
    {
        EnsureConfigured();

        return await accountingApi.GetCustomerBalanceAsync(portalId, cancellationToken);
    }

    public async Task<GoodwillBalance> GetCustomerGoodwillAsync(string portalId, CancellationToken cancellationToken = default)
    {
        EnsureConfigured();

        return await accountingApi.GetCustomerGoodwillAsync(portalId, cancellationToken);
    }

    public async Task<Session> OpenCustomerSessionAsync(string portalId, string serviceName, string externalRef,
        int quantity, int duration, string customerParticipantName = null)
    {
        EnsureConfigured();

        return await accountingApi.OpenCustomerSessionAsync(new SessionOpenOperation(portalId, serviceName, externalRef, quantity, duration,
            customerParticipantName));
    }

    public async Task CloseCustomerSessionAsync(long sessionId)
    {
        EnsureConfigured();

        await accountingApi.CloseCustomerSessionAsync(sessionId);
    }

    public async Task<Session> ExtendCustomerSessionAsync(long sessionId, int duration)
    {
        EnsureConfigured();

        return await accountingApi.ExtendCustomerSessionAsync(sessionId, new SessionExtendOperation(duration));
    }

    public async Task CompleteCustomerSessionAsync(string portalId, string serviceName, long sessionId, int quantity,
        string customerParticipantName, Dictionary<string, string> metadata = null)
    {
        EnsureConfigured();

        await accountingApi.CompleteCustomerSessionAsync(new SessionCompleteOperation(portalId, serviceName, sessionId, quantity,
            customerParticipantName, metadata));
    }

    public async Task<Report> GetCustomerOperationsAsync(string portalId, OperationFilter filter)
    {
        EnsureConfigured();

        return await accountingApi.GetCustomerOperationsAsync(portalId, filter);
    }

    public async Task<List<CustomerMonthlyUsage>> GetCustomerMonthlyUsageAsync(string portalId, MonthlyUsageFilter filter)
    {
        EnsureConfigured();

        return await accountingApi.GetCustomerMonthlyUsageAsync(portalId, filter);
    }

    public async Task<UsageReport> GetCustomerServiceUsageAsync(string portalId, UsageFilter filter)
    {
        EnsureConfigured();

        return await accountingApi.GetCustomerServiceUsageAsync(portalId, filter);
    }

    /// <summary>
    /// Every operation matching the filter, one page per request; the page size is <see cref="PagedFilter.Limit"/>,
    /// <see cref="PagedFilter.Offset"/> must stay unset. Requests are sent while the result is enumerated.
    /// </summary>
    /// <exception cref="ArgumentException"><see cref="PagedFilter.Offset"/> is set.</exception>
    public PagedEnumerable<Report, Operation> GetCustomerOperationPages(string portalId, OperationFilter filter)
    {
        EnsureConfigured();
        EnsureNoOffset(filter);

        return accountingApi.GetCustomerOperationPages(portalId, filter);
    }

    /// <summary>
    /// Every service usage record matching the filter, paged as in <see cref="GetCustomerOperationPages"/>.
    /// </summary>
    /// <exception cref="ArgumentException"><see cref="PagedFilter.Offset"/> is set.</exception>
    public PagedEnumerable<UsageReport, CustomerServiceUsage> GetCustomerServiceUsagePages(string portalId, UsageFilter filter)
    {
        EnsureConfigured();
        EnsureNoOffset(filter);

        return accountingApi.GetCustomerServiceUsagePages(portalId, filter);
    }

    public async Task<DepositReport> GetCustomerDepositsAsync(string portalId, DepositFilter filter)
    {
        EnsureConfigured();

        return await accountingApi.GetCustomerDepositsAsync(portalId, filter);
    }

    /// <summary>
    /// Every balance top-up matching the filter, paged as in <see cref="GetCustomerOperationPages"/>.
    /// </summary>
    /// <exception cref="ArgumentException"><see cref="PagedFilter.Offset"/> is set.</exception>
    public PagedEnumerable<DepositReport, Deposit> GetCustomerDepositPages(string portalId, DepositFilter filter)
    {
        EnsureConfigured();
        EnsureNoOffset(filter);

        return accountingApi.GetCustomerDepositPages(portalId, filter);
    }

    // The page offset travels in a query parameter of its own, so a filter offset would put a second "offset"
    // into every request and leave it to the accounting service which one wins.
    private static void EnsureNoOffset(PagedFilter filter)
    {
        if (filter?.Offset != null)
        {
            throw new ArgumentException($"{nameof(PagedFilter.Offset)} must be unset for the paged methods.", nameof(filter));
        }
    }

    public async Task<List<Currency>> GetAllCurrenciesAsync()
    {
        return await cacheProvider.GetMemoryCache().GetOrSetNotNullAsync(GetCurrenciesCacheKey(), async _ =>
        {
            EnsureConfigured();

            return await accountingApi.GetAllCurrenciesAsync();
        }, _currenciesCacheDuration);
    }

    // The currencies are those of the accounting service, the same for every portal: the key carries no tenant id.
    private static string GetCurrenciesCacheKey()
    {
        return "accounting-currencies";
    }

    /// <summary>
    /// The rate a charge from a customer account is converted at now from one currency to another. Throws
    /// <see cref="AccountingCurrencyUnknownException"/> when the accounting service does not know one of them. A rate it
    /// cannot give now, and a service older than this route, are failures of the service
    /// (<see cref="AccountingException.ServiceFailed"/>).
    /// </summary>
    public async Task<AccountingExchangeRate> GetExchangeRateAsync(string fromCurrency, string toCurrency)
    {
        EnsureConfigured();

        return await accountingApi.GetExchangeRateAsync(fromCurrency, toCurrency);
    }

    public List<string> GetSupportedCurrencies()
    {
        return configuration.Value.Currencies;
    }

    /// <summary>
    /// Returns the prices of the service. The accounting service addresses prices by service ID, so the name is
    /// resolved first; the result is not tenant-specific and is cached for all portals.
    /// </summary>
    public async Task<List<ServicePriceInfo>> GetServicePricesAsync(string serviceName, bool active = false)
    {
        EnsureConfigured();

        try
        {
            return await hybridCache.GetOrSetAsync<List<ServicePriceInfo>>(GetServicePricesCacheKey(serviceName, active), async (_, _) =>
            {
                var serviceInfo = await accountingApi.GetServiceInfoAsync(serviceName);
                if (serviceInfo == null)
                {
                    return [];
                }

                return await accountingApi.GetServicePricesAsync(serviceInfo.Id, active);
            }, opt => PriceCacheOptions.Apply(opt, hybridCache.HasDistributedCache, _servicePricesCacheDuration, _priceMemoryCacheDuration));
        }
        catch (SyntheticTimeoutException e)
        {
            // the cache stops waiting before the client does; for the caller the service gave no answer either way
            throw new AccountingException("The accounting service did not return the prices in time", e) { ServiceFailed = true };
        }
    }

    public async Task<ServiceLimit> GetServiceLimitAsync(int id)
    {
        EnsureConfigured();

        return await accountingApi.GetServiceLimitAsync(id);
    }

    /// <summary>
    /// The limit of the customer as a whole on the service group, with its spending in the current period when
    /// <paramref name="includeUsage"/> is set. Throws <see cref="AccountingNotFoundException"/> when there is none.
    /// </summary>
    public async Task<ServiceLimit> GetTotalServiceLimitAsync(string portalId, string groupName, bool includeUsage)
    {
        EnsureConfigured();

        return await accountingApi.GetTotalServiceLimitAsync(portalId, groupName, includeUsage);
    }

    /// <summary>
    /// The limit for every participant of the customer on the service group, without spending: that is counted per
    /// participant. Throws <see cref="AccountingNotFoundException"/> when there is none.
    /// </summary>
    public async Task<ServiceLimit> GetGlobalServiceLimitAsync(string portalId, string groupName)
    {
        EnsureConfigured();

        return await accountingApi.GetGlobalServiceLimitAsync(portalId, groupName);
    }

    public async Task<ServiceLimitReport> GetParticipantServiceLimitsAsync(string portalId, string groupName, ServiceLimitFilter filter)
    {
        EnsureConfigured();

        return await accountingApi.GetParticipantServiceLimitsAsync(portalId, groupName, filter);
    }

    /// <summary>
    /// The limit in force for every participant of the customer on the service group - the personal one, or else the
    /// one for every participant - one page per request; the page size is <see cref="ServiceLimitFilter.Limit"/>,
    /// <see cref="ServiceLimitFilter.Offset"/> must stay unset. Requests are sent while the result is enumerated.
    /// </summary>
    /// <exception cref="ArgumentException"><see cref="ServiceLimitFilter.Offset"/> is set.</exception>
    public PagedEnumerable<ServiceLimitReport, ServiceLimit> GetParticipantServiceLimitPages(string portalId, string groupName, ServiceLimitFilter filter)
    {
        EnsureConfigured();

        // The page offset travels in a query parameter of its own, as in EnsureNoOffset.
        if (filter?.Offset != null)
        {
            throw new ArgumentException($"{nameof(ServiceLimitFilter.Offset)} must be unset for the paged methods.", nameof(filter));
        }

        return accountingApi.GetParticipantServiceLimitPages(portalId, groupName, filter);
    }

    public async Task<ServiceLimit> CreateServiceLimitAsync(string portalId, string groupName, ServiceLimitScope scope, string customerParticipantName,
        decimal? amountValue, int? quantityValue, ServiceLimitPeriod period)
    {
        EnsureConfigured();

        return await accountingApi.CreateServiceLimitAsync(new ServiceLimitCreateOperation(portalId, groupName, scope, customerParticipantName,
            amountValue, quantityValue, period));
    }

    public async Task<ServiceLimit> UpdateServiceLimitAsync(int id, decimal? amountValue, int? quantityValue, bool? enabled)
    {
        EnsureConfigured();

        return await accountingApi.UpdateServiceLimitAsync(id, new ServiceLimitUpdateOperation(amountValue, quantityValue, enabled));
    }

    /// <summary>
    /// Sets the same personal limit for each of the participants, replacing the personal limits they already have and
    /// switching them on, and returns the number of limits set.
    /// </summary>
    public async Task<int> SetParticipantServiceLimitsAsync(string portalId, string groupName, List<string> customerParticipantNames,
        decimal? amountValue, int? quantityValue, ServiceLimitPeriod period)
    {
        EnsureConfigured();

        return await accountingApi.SetParticipantServiceLimitsAsync(new ServiceLimitParticipantSetOperation(portalId, groupName,
            customerParticipantNames, amountValue, quantityValue, period));
    }

    /// <summary>
    /// Switches off every personal limit of the participants of the customer on the service group, leaving the limit of
    /// the customer as a whole and the one for every participant as they are, and returns the number of limits switched
    /// off.
    /// </summary>
    public async Task<int> DisableParticipantServiceLimitsAsync(string portalId, string groupName)
    {
        EnsureConfigured();

        return await accountingApi.DisableParticipantServiceLimitsAsync(portalId, groupName);
    }

    public async Task DeleteServiceLimitAsync(int id)
    {
        EnsureConfigured();

        await accountingApi.DeleteServiceLimitAsync(id);
    }

    private static string GetServicePricesCacheKey(string serviceName, bool active)
    {
        return $"accounting-service-prices-{serviceName}-{active}";
    }

    /// <summary>
    /// Returns the unit prices of each named service, as service name to currency code to price: the base price in
    /// the currency of the service first, then its prices in force in other currencies, which an accounting service
    /// that keeps one price per service does not send; a service that is not among the approved ones,
    /// or has no price in force, is left out. All the names go in one request (one per
    /// page of the answer). Not cached here: the caller caches the price of every service on its own.
    /// </summary>
    public async Task<Dictionary<string, Dictionary<string, decimal>>> GetProductPriceInfoAsync(List<string> serviceNames)
    {
        EnsureConfigured();

        var result = new Dictionary<string, Dictionary<string, decimal>>();

        if (serviceNames.Count == 0)
        {
            return result;
        }

        var requested = serviceNames.ToHashSet();

        await foreach (var page in accountingApi.GetServicePages(ApprovedServiceStatus, requested, ServicePageSize).AsPages())
        {
            // An accounting service that does not filter by names yet answers with every approved service.
            foreach (var service in (page.Collection ?? []).Where(s => requested.Contains(s.Name)))
            {
                var baseCurrency = service.Currency?.Code ?? DefaultCurrencyCode;
                var prices = new Dictionary<string, decimal>();

                // Without a base price in force the service answers 0 and does not list one; a free service lists its
                // price of 0. A service that sends no list keeps one price, so its 0 is that price.
                if (service.PriceValue != 0 || service.Prices == null || service.Prices.Exists(p => p.CurrencyCode == baseCurrency))
                {
                    prices.Add(baseCurrency, service.PriceValue);
                }

                foreach (var price in (service.Prices ?? []).Where(p => !string.IsNullOrEmpty(p.CurrencyCode)))
                {
                    prices.TryAdd(price.CurrencyCode, price.PriceValue);
                }

                if (prices.Count > 0)
                {
                    result[service.Name] = prices;
                }
            }
        }

        return result;
    }

    private void EnsureConfigured()
    {
        if (!Configured)
        {
            throw new AccountingNotConfiguredException();
        }
    }
}

/// <summary>
/// The payment method status.
/// </summary>
public enum PaymentMethodStatus
{
    [Description("None")]
    None,
    [Description("Set")]
    Set,
    [Description("Expired")]
    Expired
}

/// <summary>
/// The operation filtering order type
/// </summary>
public enum OperationOrderType
{
    [Description("Descending")]
    Descending,
    [Description("Ascending")]
    Ascending
}

/// <summary>
/// The operation type
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum OperationType
{
    [Description("Unknown")]
    Unknown,
    [Description("ServicePayment")]
    ServicePayment,
    [Description("PackagePayment")]
    PackagePayment,
    [Description("AiServicePayment")]
    AiServicePayment,
    [Description("Deposit")]
    Deposit,
    [Description("ReceiveProviderInvoice")]
    ReceiveProviderInvoice,
    [Description("ProcessProviderInvoice")]
    ProcessProviderInvoice,
    [Description("WriteOffServiceProfit")]
    WriteOffServiceProfit,
    [Description("Profit")]
    Profit,
    [Description("PartnerAccrual")]
    PartnerAccrual,
    [Description("ProviderPayment")]
    ProviderPayment,
    [Description("PartnerPayment")]
    PartnerPayment,
    [Description("Refund")]
    Refund,
    [Description("BankDeposit")]
    BankDeposit,
    [Description("BankWithdrawal")]
    BankWithdrawal,
    /// <summary>
    /// Bonus money credited to the portal's goodwill account, by a promo code or by the service itself.
    /// </summary>
    [Description("Bonus money credited to the bonus balance, by a promo code or by the service itself")]
    GoodwillCredit,
    [Description("WriteOffProfit")]
    WriteOffProfit,
    [Description("WriteOffDifferenceCurrency")]
    WriteOffDifferenceCurrency,
    [Description("AiDebit")]
    AiDebit,
    [Description("AiCredit")]
    AiCredit,
    /// <summary>
    /// The unspent rest of a bonus credit written off the goodwill account when the credit expires.
    /// </summary>
    [Description("The unspent rest of a bonus credit written off when the credit expires")]
    GoodwillExpiration
}

/// <summary>
/// Reads <see cref="Operation.Type"/> from the accounting answer: a name this enum has (in any case) or a number it
/// defines reads as that member, and anything else - a name this enum does not know yet, an undefined number, a null -
/// reads as <see cref="OperationType.Unknown"/> instead of failing the whole page. The accounting service adds operation
/// types on its own schedule, and one new row must not hide the history of a portal. Writes the name. It is put on the
/// property of the accounting model only: everywhere else, the API requests of DocSpace among them, the enum keeps
/// <see cref="JsonStringEnumConverter"/>, which refuses a name it does not know.
/// </summary>
internal sealed class TolerantOperationTypeConverter : JsonConverter<OperationType>
{
    public override OperationType Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                // Only a member name matches; a number written as a string reads as Unknown.
                var text = reader.GetString();

                foreach (var name in Enum.GetNames<OperationType>())
                {
                    if (string.Equals(name, text, StringComparison.OrdinalIgnoreCase))
                    {
                        return Enum.Parse<OperationType>(name);
                    }
                }

                return OperationType.Unknown;

            case JsonTokenType.Number when reader.TryGetInt32(out var number) && Enum.IsDefined((OperationType)number):
                return (OperationType)number;

            case JsonTokenType.Number:
            case JsonTokenType.Null:
                return OperationType.Unknown;

            default:
                throw new JsonException($"Unexpected token {reader.TokenType} for {nameof(OperationType)}");
        }
    }

    public override void Write(Utf8JsonWriter writer, OperationType value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.ToString());
    }
}

/// <summary>
/// The operation status
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum OperationStatus
{
    [Description("Pending")]
    Pending,
    [Description("Completed")]
    Completed,
    [Description("Rejected")]
    Rejected,
    [Description("Canceled")]
    Canceled
}

// The accounting service decides the initiator by whether the top-up names a customer participant, and sends and
// filters it by name.
/// <summary>
/// Who started a wallet top-up: a portal user or the portal itself.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DepositInitiator
{
    /// <summary>
    /// A portal user started the top-up, including one made to pay for a purchase.
    /// </summary>
    [Description("Manual")]
    Manual,

    /// <summary>
    /// The portal topped up the wallet on its own, by the automatic top-up or to renew a subscription.
    /// </summary>
    [Description("Automatic")]
    Automatic
}

/// <summary>
/// Reads <see cref="DepositInitiator"/> from the accounting answer. The field is for display only, so anything but
/// the exact name of a member (in any case) reads as null instead of failing the whole page. The silence is
/// deliberate: a kind the accounting service adds later shows as no initiator until this enum learns it.
/// </summary>
internal sealed class TolerantDepositInitiatorConverter : JsonConverter<DepositInitiator?>
{
    public override DepositInitiator? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            // Enum.TryParse would also take numbers and comma lists ("Manual,Automatic"), so only a name matches.
            var text = reader.GetString();

            foreach (var name in Enum.GetNames<DepositInitiator>())
            {
                if (string.Equals(name, text, StringComparison.OrdinalIgnoreCase))
                {
                    return Enum.Parse<DepositInitiator>(name);
                }
            }

            return null;
        }

        reader.Skip();

        return null;
    }

    // Deposit is only ever read from the accounting answer; the serializer writes a null itself.
    public override void Write(Utf8JsonWriter writer, DepositInitiator? value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value!.Value.ToString());
    }
}

public class DateRangeFilter
{
    /// <summary>
    /// The start date of the period to filter from (inclusive).
    /// </summary>
    [AliasAs("startDate")]
    [Query(Format = "o")]
    public DateTime? UtcStartDate { get; init; }

    /// <summary>
    /// The end date of the period to filter until (inclusive).
    /// </summary>
    [AliasAs("endDate")]
    [Query(Format = "o")]
    public DateTime? UtcEndDate { get; init; }
}

public class PagedFilter : DateRangeFilter
{
    /// <summary>
    /// The number of items to skip before starting to return results. Used for pagination.
    /// </summary>
    /// <remarks>
    /// For a single page only. Leave it unset for the paged methods (<see cref="AccountingClient.GetCustomerOperationPages"/>,
    /// <see cref="AccountingClient.GetCustomerServiceUsagePages"/>): they send the offset in a parameter of their own.
    /// </remarks>
    public int? Offset { get; set; }

    /// <summary>
    /// The maximum number of items to return in the response.
    /// </summary>
    /// <remarks>For the paged methods this is the page size of every request.</remarks>
    public int? Limit { get; set; }

    // The API documents a metadata pair with an empty or blank value as ignored. Query binding turns such a value
    // into null, which the request leaves out, but a JSON body (the usage report) keeps it, so it is dropped here
    // for every caller.
    protected static Dictionary<string, string> WithoutBlankValues(Dictionary<string, string> metadata)
    {
        return metadata?
            .Where(pair => !string.IsNullOrWhiteSpace(pair.Value))
            .ToDictionary(pair => pair.Key, pair => pair.Value, metadata.Comparer);
    }

    /// <summary>
    /// The field to order by.
    /// </summary>
    public string OrderBy
    {
        get;
        init => field = value?.Trim();
    }

    /// <summary>
    /// Order direction: ASC or DESC.
    /// </summary>
    /// <remarks>
    /// Descending is the server-side default, so it is normalized to <c>null</c> here:
    /// an explicit Descending and an unspecified value produce the same request (no orderType param).
    /// </remarks>
    public OperationOrderType? OrderType
    {
        get;
        init => field = value is OperationOrderType.Descending ? null : value;
    }
}

/// <summary>
/// Represents an object for filtering the list of customer operations.
/// </summary>
public class OperationFilter : PagedFilter
{
    /// <summary>
    /// The service name list.
    /// </summary>
    [Query(CollectionFormat.Multi)]
    public List<string> ServiceName { get; init; }

    /// <summary>
    /// Unique name of customer participant to filter by.
    /// </summary>
    public string ParticipantName
    {
        get;
        init => field = value?.Trim();
    }
    /// <summary>
    /// Whether to include credit operations.
    /// </summary>
    public bool? Credit { get; init; }
    /// <summary>
    /// Whether to include debit operations.
    /// </summary>
    public bool? Debit { get; init; }
    /// <summary>
    /// The operation type to filter by.
    /// </summary>
    [AliasAs("operationTypes")]
    public OperationType? Type { get; init; }
    /// <summary>
    /// The operation status to filter by.
    /// </summary>
    public OperationStatus? Status { get; init; }
}

/// <summary>
/// Represents an object for filtering the list of monthly usage statistics.
/// </summary>
public class MonthlyUsageFilter : DateRangeFilter
{
    /// <summary>
    /// The time zone the accounting service splits the usage into months by, sent as the timeZone query parameter.
    /// </summary>
    public string TimeZone { get; init; }
}

/// <summary>
/// The filter for customer service usage statistics.
/// </summary>
public class UsageFilter : PagedFilter
{
    /// <summary>
    /// The service name list.
    /// </summary>
    [Query(CollectionFormat.Multi)]
    public List<string> ServiceName { get; init; }
    /// <summary>
    /// Unique name of customer participant to filter by.
    /// </summary>
    public string ParticipantName
    {
        get;
        init => field = value?.Trim();
    }
    /// <summary>
    /// The operation status to filter by.
    /// </summary>
    public OperationStatus? Status { get; init; }
    /// <summary>
    /// Metadata key-value pairs to filter by. A pair with an empty or blank value is dropped.
    /// </summary>
    public Dictionary<string, string> Metadata
    {
        get;
        init => field = WithoutBlankValues(value);
    }
}

/// <summary>
/// The filter for customer balance top-ups.
/// </summary>
public class DepositFilter : PagedFilter
{
    /// <summary>
    /// The operation status to filter by.
    /// </summary>
    public OperationStatus? Status { get; init; }

    /// <summary>
    /// Who started the top-up, to filter by.
    /// </summary>
    public DepositInitiator? Initiator { get; init; }

    /// <summary>
    /// Metadata key-value pairs to filter by: a top-up matches when its metadata contains all of them. A pair with
    /// an empty or blank value is dropped.
    /// </summary>
    public Dictionary<string, string> Metadata
    {
        get;
        init => field = WithoutBlankValues(value);
    }
}

/// <summary>
/// The customer information.
/// </summary>
public class CustomerInfo
{
    /// <summary>
    /// The portal ID.
    /// </summary>
    public string PortalId { get; init; }

    /// <summary>
    /// The customer's payment method.
    /// </summary>
    public PaymentMethodStatus PaymentMethodStatus { get; init; }

    /// <summary>
    /// The payment method type, e.g. "card".
    /// </summary>
    public string PaymentMethodType { get; init; }

    /// <summary>
    /// Indicates whether the payment method is delayed, i.e. a deposit is accepted immediately but the money
    /// reaches the wallet only once the transfer settles. Such a wallet cannot be topped up automatically.
    /// </summary>
    public bool IsDelayedPaymentMethod { get; init; }

    /// <summary>
    /// The email address of the customer.
    /// </summary>
    public string Email { get; init; }

    public bool IsDefault()
    {
        return PortalId == null && PaymentMethodStatus == PaymentMethodStatus.None && Email == null;
    }
}

/// <summary>
/// Represents a balance with an account number and a list of sub-accounts.
/// </summary>
public class Balance
{
    /// <summary>
    /// The account number.
    /// </summary>
    /// <example>12345</example>
    public int AccountNumber { get; init; }
    /// <summary>
    /// The sub-account number.
    /// </summary>
    /// <example>12345</example>
    public int SubAccountNumber { get; init; }
    /// <summary>
    /// The account name.
    /// </summary>
    /// <example>account name</example>
    public string AccountName { get; init; }
    /// <summary>
    /// The account currency.
    /// </summary>
    /// <example>"USD"</example>
    public string AccountCurrency { get; init; }
    /// <summary>
    /// A list of sub-accounts.
    /// </summary>
    /// <example>[{"currency": "USD", "amount": 1500.75}]</example>
    public List<SubAccount> SubAccounts { get; init; }
    /// <summary>
    /// The most recent credit transaction applied to the account.
    /// </summary>
    /// <example>{"Date": "2024-01-15T10:30:00Z", "currency": "USD", "amount": 1500.75}</example>
    /// {
    ///   "date": "2024-01-01T00:00:00Z",
    ///   "currency": "USD",
    ///   "amount": 1500.75
    /// }
    public TransactionInfo LastCredit { get; init; }

    public bool IsDefault()
    {
        return AccountNumber == 0 && SubAccounts == null;
    }

    /// <summary>
    /// The amount of the sub-account in <paramref name="currency"/>, or 0 when the account has none in it: a customer who
    /// has linked a card but never topped up the wallet has no wallet sub-account, also with a bonus credited.
    /// </summary>
    public decimal SubAccountAmount(string currency)
    {
        return SubAccounts?.FirstOrDefault(x => x.Currency == currency)?.Amount ?? 0;
    }
}

/// <summary>
/// The currency an amount is expressed in.
/// </summary>
public class CurrencyCode
{
    /// <summary>
    /// The three-character ISO 4217 currency symbol.
    /// </summary>
    /// <example>"USD"</example>
    public string Currency { get; init; }
}

/// <summary>
/// An amount of money together with its currency.
/// </summary>
public class CurrencyAmount : CurrencyCode
{
    /// <summary>
    /// The amount in the specified currency.
    /// </summary>
    /// <example>1500.75</example>
    public decimal Amount { get; init; }
}

public class CurrencyTotalAmount : CurrencyCode
{
    /// <summary>
    /// The total amount in the specified currency.
    /// </summary>
    /// <example>1500.75</example>
    public decimal TotalAmount { get; init; }

    /// <summary>
    /// What the same operations took from the customer account, in the currency of the account; null from an
    /// accounting service that does not send it.
    /// </summary>
    /// <example>1500.75</example>
    public decimal? AccountAmount { get; init; }

    /// <summary>
    /// The currency of the account <see cref="AccountAmount"/> is in.
    /// </summary>
    /// <example>"USD"</example>
    public string AccountCurrency { get; init; }
}

/// <summary>
/// Represents information about the transaction applied to an account.
/// </summary>
public class TransactionInfo : CurrencyAmount
{
    /// <summary>
    /// The date and time when the credit transaction occurred.
    /// </summary>
    /// <example>2024-01-15T10:30:00Z</example>
    public DateTime Date { get; init; }
}

/// <summary>
/// Represents a sub-account with a specific currency and balance.
/// </summary>
public class SubAccount : CurrencyAmount
{
}

/// <summary>
/// The goodwill balance of a customer: the goodwill account with its sub-accounts, and the goodwill credits on it not
/// spent in full.
/// </summary>
public class GoodwillBalance : Balance
{
    /// <summary>
    /// The goodwill credits not spent in full, in the order they are spent. One whose end has passed may stay here until
    /// the accounting service writes it off.
    /// </summary>
    public List<GoodwillLot> Lots { get; init; }

    /// <summary>
    /// The bonus the portal can pay with in <paramref name="currency"/> at <paramref name="utcNow"/>: the rest of the
    /// credits in that currency whose end is later than <paramref name="utcNow"/> or that never end, at most the
    /// sub-account amount, and never below zero. The accounting service may write an ended credit off only later, so
    /// the sub-account alone can still hold money it will not spend. Without <see cref="Lots"/> in the answer there is
    /// no end to compare, and the sub-account amount counts. An end without an offset is read as UTC, as the accounting
    /// service gives its times.
    /// </summary>
    public decimal SpendableAmount(string currency, DateTime utcNow)
    {
        var account = Math.Max(SubAccountAmount(currency), 0);

        if (Lots == null)
        {
            return account;
        }

        var lots = Lots
            .Where(lot => lot.Currency == currency && (lot.ExpiresAt == null || BillingTime.AsUtc(lot.ExpiresAt.Value) > utcNow))
            .Sum(lot => Math.Max(lot.Remaining, 0));

        return Math.Min(account, lots);
    }

    /// <summary>
    /// Whether a purchase from the wallet in <paramref name="currency"/> has anything to be paid with: a wallet
    /// sub-account in that currency, whatever its amount, or a bonus in it that has not ended at
    /// <paramref name="utcNow"/>. A customer who has never topped up the wallet has no wallet sub-account, also with a
    /// bonus credited; the accounting service spends the bonus on the purchase all the same. When the bonus could not be
    /// read (<paramref name="goodwillUnknown"/>), the answer is true: an unknown bonus is not a refusal, and billing
    /// decides whether the purchase is paid.
    /// </summary>
    public static bool CanPayFromWallet(Balance wallet, GoodwillBalance goodwill, bool goodwillUnknown, string currency, DateTime utcNow)
    {
        return wallet?.SubAccounts?.Any(x => x.Currency == currency) == true
            || goodwillUnknown
            || goodwill?.SpendableAmount(currency, utcNow) > 0;
    }

}

/// <summary>
/// A goodwill credit not spent in full. <see cref="CurrencyAmount.Amount"/> is the credited amount and
/// <see cref="TransactionInfo.Date"/> the date of the credit.
/// </summary>
public class GoodwillLot : TransactionInfo
{
    /// <summary>
    /// The ID of the goodwill credit operation.
    /// </summary>
    public long OperationId { get; init; }

    /// <summary>
    /// The part of the credited amount left to spend.
    /// </summary>
    public decimal Remaining { get; init; }

    /// <summary>
    /// The moment the rest of the credit expires, or <c>null</c> for a credit that never expires.
    /// </summary>
    public DateTime? ExpiresAt { get; init; }
}

/// <summary>
/// Represents a session with reserved amount and currency.
/// </summary>
public class Session
{
    /// <summary>
    /// Unique identifier of the session.
    /// </summary>
    public long SessionId { get; init; }

    /// <summary>
    /// Amount reserved for the session.
    /// </summary>
    public decimal ReservedAmount { get; init; }

    /// <summary>
    /// The three-character ISO 4217 currency symbol of the reserved amount.
    /// </summary>
    public string Currency { get; init; }

    /// <summary>
    /// The expiration date of the session.
    /// </summary>
    public DateTime Expire { get; init; }
}

/// <summary>
/// Represents service information.
/// </summary>
public class ServiceInfo
{
    /// <summary>
    /// The service ID.
    /// </summary>
    public int Id { get; init; }

    /// <summary>
    /// The price value.
    /// </summary>
    public decimal PriceValue { get; init; }

    /// <summary>
    /// The currency ID.
    /// </summary>
    public int CurrencyId { get; init; }

    /// <summary>
    /// The currency of the price value.
    /// </summary>
    public Currency Currency { get; init; }

    /// <summary>
    /// The name.
    /// </summary>
    public string Name { get; init; }

    /// <summary>
    /// The account number.
    /// </summary>
    public int AccountNumber { get; init; }

    /// <summary>
    /// The service period.
    /// </summary>
    public PriceTimeUnit ServicePeriod { get; init; }

    /// <summary>
    /// The prices in force, one per currency, the base price first; null from an accounting service that keeps one
    /// price per service. A customer whose account is in one of these currencies buys at that price.
    /// </summary>
    public List<ServiceCurrencyPrice> Prices { get; init; }
}

/// <summary>
/// The price of a service in force in one currency.
/// </summary>
public class ServiceCurrencyPrice
{
    /// <summary>The currency ID.</summary>
    public int CurrencyId { get; init; }

    /// <summary>The currency code (USD, EUR).</summary>
    public string CurrencyCode { get; init; }

    /// <summary>The price of one unit in this currency.</summary>
    public decimal PriceValue { get; init; }

    /// <summary>The time period the price is for.</summary>
    public PriceTimeUnit ServicePeriod { get; init; }
}

/// <summary>
/// A unit of time of the accounting service: the time unit a price is bound to, and the calendar period a service
/// limit is reset with. Numbered as the accounting service numbers it.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PriceTimeUnit
{
    /// <summary>
    /// No time unit: a price charged per use rather than per period, or a limit with no calendar period.
    /// </summary>
    [Description("None")]
    None = 1,

    /// <summary>One hour.</summary>
    [Description("Hour")]
    Hour = 2,

    /// <summary>One day.</summary>
    [Description("Day")]
    Day = 3,

    /// <summary>One week.</summary>
    [Description("Week")]
    Week = 4,

    /// <summary>One month.</summary>
    [Description("Month")]
    Month = 5,

    /// <summary>One year.</summary>
    [Description("Year")]
    Year = 6,

    /// <summary>Three years.</summary>
    [Description("ThreeYears")]
    ThreeYears = 7,

    /// <summary>One minute.</summary>
    [Description("Minute")]
    Minute = 8
}

/// <summary>
/// The price status.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PriceStatus
{
    [Description("Draft")]
    Draft,
    [Description("Approved")]
    Approved,
    [Description("Rejected")]
    Rejected
}

/// <summary>
/// Represents a price of the service.
/// </summary>
public class ServicePriceInfo
{
    /// <summary>
    /// The price unique identifier.
    /// </summary>
    /// <example>12345</example>
    public int Id { get; init; }

    /// <summary>
    /// The account number.
    /// </summary>
    /// <example>1010</example>
    public int AccountNumber { get; init; }

    /// <summary>
    /// The service ID.
    /// </summary>
    /// <example>12345</example>
    public int ServiceId { get; init; }

    /// <summary>
    /// The ID of the currency of the price; 0 from an accounting service that keeps all the prices of a service in
    /// the currency of the service.
    /// </summary>
    /// <example>1</example>
    public int CurrencyId { get; init; }

    /// <summary>
    /// The time unit the price is bound to.
    /// </summary>
    /// <example>None</example>
    public PriceTimeUnit TimeUnit { get; init; }

    /// <summary>
    /// The cost price.
    /// </summary>
    /// <example>1500.75</example>
    public decimal CostPrice { get; init; }

    /// <summary>
    /// The extra charge added to the cost price.
    /// </summary>
    /// <example>1500.75</example>
    public decimal ExtraCharge { get; init; }

    /// <summary>
    /// The resulting service price.
    /// </summary>
    /// <example>1500.75</example>
    public decimal ServicePrice { get; init; }

    /// <summary>
    /// The period the price is effective in.
    /// </summary>
    public TimeBound TimeBound { get; init; }

    /// <summary>
    /// The price status.
    /// </summary>
    /// <example>Draft</example>
    public PriceStatus Status { get; init; }

    /// <summary>
    /// The date and time when the price was created.
    /// </summary>
    /// <example>2024-01-15T10:30:00Z</example>
    public DateTime Created { get; init; }
}

/// <summary>
/// Represents the period the price is effective in.
/// </summary>
public class TimeBound
{
    /// <summary>
    /// The date and time when the period starts.
    /// </summary>
    /// <example>2024-01-15T10:30:00Z</example>
    public DateTime StartDate { get; init; }

    /// <summary>
    /// The date and time when the period ends.
    /// </summary>
    /// <example>2024-01-15T10:30:00Z</example>
    public DateTime? EndDate { get; init; }
}

public class BaseReport<T>
{
    /// <summary>
    /// Collection of report items.
    /// </summary>
    public List<T> Collection { get; init; }

    /// <summary>
    /// Offset of the report data.
    /// </summary>
    public int Offset { get; init; }

    /// <summary>
    /// Limit of the report data.
    /// </summary>
    public int Limit { get; init; }

    /// <summary>
    /// Total number of pages in the report.
    /// </summary>
    public int TotalPage { get; init; }

    /// <summary>
    /// Current page number of the report.
    /// </summary>
    public int CurrentPage { get; init; }

    /// <summary>
    /// Total quantity of records in the report.
    /// </summary>
    public int TotalQuantity { get; init; }
}

/// <summary>
/// Represents a report containing a collection of operations.
/// </summary>
public class Report : BaseReport<Operation>
{
    public async Task<Dictionary<string, string>> GetParticipantDisplayNamesAsync(DisplayUserSettingsHelper displayUserSettingsHelper, bool withHtmlEncode)
    {
        var participantDisplayNames = new Dictionary<string, string>();

        foreach (var operation in Collection)
        {
            if (string.IsNullOrEmpty(operation.ParticipantName) || participantDisplayNames.ContainsKey(operation.ParticipantName))
            {
                continue;
            }

            if (Guid.TryParse(operation.ParticipantName, out var userId))
            {
                var participantDisplayName = await displayUserSettingsHelper.GetFullUserNameAsync(userId, withHtmlEncode, false);
                participantDisplayNames.Add(operation.ParticipantName, participantDisplayName);
            }
        }

        return participantDisplayNames;
    }
}

/// <summary>
/// Aggregated customer spending for a single calendar month.
/// </summary>
public class CustomerMonthlyUsage : CurrencyTotalAmount
{
    /// <summary>
    /// Calendar year (e.g. 2025).
    /// </summary>
    public int Year { get; init; }

    /// <summary>
    /// Calendar month (1-12).
    /// </summary>
    public int Month { get; init; }

    /// <summary>
    /// Number of individual purchase operations in this month.
    /// </summary>
    public int OperationCount { get; init; }
}

/// <summary>
/// Aggregated customer usage statistics for a service over a period.
/// </summary>
public class CustomerServiceUsage : CurrencyTotalAmount
{
    /// <summary>
    /// Name of the service.
    /// </summary>
    public string Service { get; init; }

    /// <summary>
    /// Unit of measurement for the service (e.g. requests, GB, hours).
    /// </summary>
    public string ServiceUnit { get; init; }

    /// <summary>
    /// Total number of units consumed.
    /// </summary>
    public int TotalQuantity { get; init; }

    /// <summary>
    /// Number of individual purchase operations.
    /// </summary>
    public int OperationCount { get; init; }

    /// <summary>
    /// The total amount split by the sub-accounts of the customer it was taken from.
    /// </summary>
    public List<OperationSource> Sources { get; init; }
}

/// <summary>
/// Represents a paged report of customer service usage statistics.
/// </summary>
public class UsageReport : BaseReport<CustomerServiceUsage>
{
}

/// <summary>
/// Represents a page of the accounting service catalog.
/// </summary>
public class ServiceReport : BaseReport<ServiceInfo>
{
}

/// <summary>
/// Represents a paged report of customer balance top-ups.
/// </summary>
public class DepositReport : BaseReport<Deposit>
{
}

/// <summary>
/// Represents a customer balance top-up with the reference of the payment behind it.
/// </summary>
public class Deposit
{
    /// <summary>
    /// The operation ID.
    /// </summary>
    public long Id { get; init; }

    /// <summary>
    /// The date of the top-up.
    /// </summary>
    public DateTime Date { get; init; }

    /// <summary>
    /// The top-up amount.
    /// </summary>
    public decimal Sum { get; init; }

    /// <summary>
    /// The three-character ISO 4217 currency symbol of the amount.
    /// </summary>
    public string Currency { get; init; }

    /// <summary>
    /// The operation status.
    /// </summary>
    public OperationStatus Status { get; init; }

    /// <summary>
    /// The name of the bank (payment system) that received the payment.
    /// </summary>
    public string BankName { get; init; }

    /// <summary>
    /// The external payment reference passed with the top-up.
    /// </summary>
    /// <remarks>A Stripe payment intent (<c>pi_…</c>) or invoice (<c>in_…</c>) has an invoice behind it.</remarks>
    public string PaymentRef { get; init; }

    /// <summary>
    /// Who started the top-up; null when the accounting service did not say or sent a value this version does not know.
    /// </summary>
    [JsonConverter(typeof(TolerantDepositInitiatorConverter))]
    public DepositInitiator? Initiator { get; init; }

    /// <summary>
    /// The additional metadata of the top-up.
    /// </summary>
    public Dictionary<string, string> Metadata { get; init; }

    /// <summary>
    /// Whether the billing service can give an invoice link for the payment behind the top-up.
    /// </summary>
    [JsonIgnore]
    public bool HasInvoice
    {
        get => PaymentRef != null &&
               (PaymentRef.StartsWith("pi_", StringComparison.Ordinal) || PaymentRef.StartsWith("in_", StringComparison.Ordinal));
    }
}

/// <summary>
/// Represents an operation.
/// </summary>
public class Operation
{
    /// <summary>
    /// Date of the operation.
    /// </summary>
    /// <example>2024-01-15T10:30:00Z</example>
    public DateTime Date { get; set; }

    /// <summary>
    /// Service related to the operation.
    /// </summary>
    /// <example>backup</example>
    public string Service { get; set; }

    /// <summary>
    /// Brief description of the operation.
    /// </summary>
    /// <example>Backup</example>
    public string Description { get; set; }

    /// <summary>
    /// Brief details of the operation.
    /// </summary>
    /// <example>Automatic backup</example>
    public string Details { get; set; }

    /// <summary>
    /// Unit of the service.
    /// </summary>
    /// <example>GB</example>
    public string ServiceUnit { get; set; }

    /// <summary>
    /// Quantity of the service used.
    /// </summary>
    /// <example>1</example>
    public int Quantity { get; set; }

    /// <summary>
    /// The three-character ISO 4217 currency symbol of the operation.
    /// </summary>
    /// <example>USD</example>
    public string Currency { get; set; }

    /// <summary>
    /// Credit amount of the operation.
    /// </summary>
    /// <example>1500.75</example>
    public decimal Credit { get; set; }

    /// <summary>
    /// Debit amount of the operation.
    /// </summary>
    /// <example>1500.75</example>
    public decimal Debit { get; set; }

    /// <summary>
    /// Original name of the participant.
    /// </summary>
    /// <example>My Own Corporation</example>
    public string ParticipantName { get; set; }

    /// <summary>
    /// Type of the operation; Unknown for a type this version does not know.
    /// </summary>
    /// <example>Unknown</example>
    [JsonConverter(typeof(TolerantOperationTypeConverter))]
    public OperationType Type { get; set; }

    /// <summary>
    /// Display name of the participant.
    /// </summary>
    /// <example>My Own Corporation</example>
    public string ParticipantDisplayName { get; set; }

    /// <summary>
    /// Id of the entity the AI operation was performed on.
    /// </summary>
    /// <example>123</example>
    public string SourceId { get; set; }

    /// <summary>
    /// Type of the entity the AI operation was performed on: Agent, File, Folder, Room, Form or KnowledgeBase.
    /// </summary>
    /// <example>Agent</example>
    public string SourceType { get; set; }

    /// <summary>
    /// Name of the entity the AI operation was performed on.
    /// </summary>
    /// <example>My AI Agent</example>
    public string SourceTitle { get; set; }

    /// <summary>
    /// Tokens consumed by the AI operation, broken down by kind.
    /// </summary>
    public OperationTokenUsage TokenUsage { get; set; }

    /// <summary>
    /// The amount of the operation split by the sub-accounts of the customer it was taken from or put on.
    /// </summary>
    public List<OperationSource> Sources { get; set; }

    /// <summary>
    /// Metadata of the operation.
    /// </summary>
    /// <example>{}</example>
    public Dictionary<string, string> Metadata { get; set; }
}

/// <summary>
/// The part of an amount - of an operation, or of a usage total - that falls on one sub-account of the customer.
/// </summary>
public class OperationSource
{
    /// <summary>
    /// The number of the sub-account the accounting service keeps the bonuses of a customer on.
    /// </summary>
    public const int BonusSubAccount = 53;

    /// <summary>
    /// The sub-account of the customer: 0 for the money paid into the wallet, <see cref="BonusSubAccount"/> for bonuses.
    /// </summary>
    public int SubAccount { get; init; }

    /// <summary>
    /// The part of the amount on the sub-account.
    /// </summary>
    public decimal Amount { get; init; }

    /// <summary>
    /// Whether the part fell on the bonuses rather than on the money paid into the wallet.
    /// </summary>
    [JsonIgnore]
    public bool IsBonus
    {
        get => SubAccount == BonusSubAccount;
    }

    /// <summary>
    /// The part of an amount that fell on the bonuses, as a magnitude whatever sign the accounting service gives it;
    /// 0 when <paramref name="sources"/> is null or has no bonus part.
    /// </summary>
    public static decimal BonusAmountOf(IEnumerable<OperationSource> sources)
    {
        return Math.Abs(sources?.Where(x => x.IsBonus).Sum(x => x.Amount) ?? 0);
    }

    /// <summary>
    /// The bonus part of a movement split by its direction, as the operations report shows it next to the credit and
    /// the debit: the bonus part goes to each side above 0, and a side of 0 gets 0. A movement of the accounting
    /// service is either a credit or a debit, so one side gets it; the product owner confirmed this for the bonus.
    /// </summary>
    public static (decimal Credit, decimal Debit) BonusPartsOf(decimal credit, decimal debit, IEnumerable<OperationSource> sources)
    {
        var bonusAmount = BonusAmountOf(sources);

        return (credit > 0 ? bonusAmount : 0, debit > 0 ? bonusAmount : 0);
    }
}

/// <summary>
/// Tokens an AI operation consumed, as recorded in the operation metadata. A kind the provider did not report is `0`.
/// </summary>
public class OperationTokenUsage
{
    /// <summary>
    /// All tokens of the request: prompt plus completion.
    /// </summary>
    /// <example>20747</example>
    public long TotalTokens { get; set; }

    /// <summary>
    /// Tokens sent to the model, cached ones included.
    /// </summary>
    /// <example>19332</example>
    public long PromptTokens { get; set; }

    /// <summary>
    /// Tokens the model generated, reasoning ones included.
    /// </summary>
    /// <example>1415</example>
    public long CompletionTokens { get; set; }

    /// <summary>
    /// Part of the prompt tokens read from the provider cache.
    /// </summary>
    /// <example>19226</example>
    public long CachedTokens { get; set; }

    /// <summary>
    /// Part of the prompt tokens written to the provider cache.
    /// </summary>
    /// <example>104</example>
    public long CacheWriteTokens { get; set; }

    /// <summary>
    /// Part of the completion tokens the model spent on reasoning.
    /// </summary>
    /// <example>68</example>
    public long ReasoningTokens { get; set; }

    /// <summary>
    /// Tokens spent on images.
    /// </summary>
    /// <example>0</example>
    public long ImageTokens { get; set; }
}

/// <summary>
/// Represents a currency.
/// </summary>
public class Currency
{
    /// <summary>
    /// The currency unique identifier.
    /// </summary>
    /// <example>12345</example>
    public int Id { get; init; }

    /// <summary>
    /// The three-character ISO 4217 currency symbol.
    /// </summary>
    /// <example>USD</example>
    public string Code { get; init; }

    /// <summary>
    /// The currency symbol.
    /// </summary>
    /// <example>$</example>
    public string Symbol { get; init; }

    /// <summary>
    /// What the accounting service lets the currency be used for: `None`, `Prices` or `Accounts`, see
    /// <see cref="AccountingCurrencyUsage"/>; null from an accounting service that does not say.
    /// </summary>
    /// <example>Accounts</example>
    public string Usage { get; init; }
}

/// <summary>
/// The values of <see cref="Currency.Usage"/>. Kept as strings, so a value added later does not stop the list from
/// being read.
/// </summary>
public static class AccountingCurrencyUsage
{
    /// <summary>Listed only: neither prices nor customer accounts in it.</summary>
    public const string None = "None";

    /// <summary>Prices of services may be in it; customer accounts are not opened in it yet.</summary>
    public const string Prices = "Prices";

    /// <summary>Customer accounts may be opened in it.</summary>
    public const string Accounts = "Accounts";
}

/// <summary>
/// The exchange rate a charge from a customer account in another currency is converted at now.
/// </summary>
public class AccountingExchangeRate
{
    /// <summary>The code of the currency converted from.</summary>
    public string FromCurrency { get; init; }

    /// <summary>The code of the currency converted to.</summary>
    public string ToCurrency { get; init; }

    /// <summary>Units of the target currency one unit of the source currency is charged at, with the exchange margin.</summary>
    public decimal Rate { get; init; }

    /// <summary>The same rate without the exchange margin.</summary>
    public decimal RateWithoutMargin { get; init; }

    /// <summary>The time the rate may change after; null when the currencies are the same.</summary>
    public DateTime? ValidUntil { get; init; }
}

/// <summary>
/// The field the service limits in force for the portal users are sorted by.
/// </summary>
public enum ServiceLimitOrderBy
{
    /// <summary>
    /// The participant the limit is set for.
    /// </summary>
    [Description("Participant")]
    Participant,

    /// <summary>
    /// The date and time the limit was created.
    /// </summary>
    [Description("Created")]
    Created
}

/// <summary>
/// The paging and ordering of the service limits in force for the portal users.
/// </summary>
public class ServiceLimitFilter
{
    /// <summary>
    /// The number of items to skip before starting to return results. Used for pagination.
    /// </summary>
    public int? Offset { get; init; }

    /// <summary>
    /// The maximum number of items to return in the response.
    /// </summary>
    public int? Limit { get; init; }

    /// <summary>
    /// The field to order by.
    /// </summary>
    public ServiceLimitOrderBy? OrderBy { get; init; }

    /// <summary>
    /// Order direction: ASC or DESC.
    /// </summary>
    /// <remarks>
    /// Descending is the server-side default, so it is normalized to <c>null</c> here:
    /// an explicit Descending and an unspecified value produce the same request (no orderType param).
    /// </remarks>
    public OperationOrderType? OrderType
    {
        get;
        init => field = value is OperationOrderType.Descending ? null : value;
    }

    /// <summary>
    /// Whether every limit comes with its spending in the current period. The accounting service attaches it when
    /// this is omitted.
    /// </summary>
    public bool? IncludeUsage { get; init; }
}

/// <summary>
/// The service groups the accounting service keeps spending limits for. A limit is always set on a group, never on a
/// single service of it.
/// </summary>
public static class ServiceLimitGroups
{
    /// <summary>
    /// The AI services of the portal as one group: AI tools and AI search.
    /// </summary>
    public const string AiServices = "ai-services";
}

/// <summary>
/// Whom a service limit applies to. Numbered as the accounting service numbers it.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ServiceLimitScope
{
    /// <summary>
    /// The portal as a whole: the spending of every user counts towards one ceiling. Checked in addition to the
    /// limits of the users.
    /// </summary>
    [Description("Total")]
    Total = 1,

    /// <summary>
    /// Every user separately, the same ceiling for each: applies to a user who has no personal limit in force.
    /// </summary>
    [Description("Global")]
    Global = 2,

    /// <summary>
    /// One user: a personal limit that applies to this user instead of the one for every user.
    /// </summary>
    [Description("Custom")]
    Custom = 3
}

/// <summary>
/// The window a service limit counts the spending over, in UTC. The windows are calendar-aligned rather than rolling,
/// except for a lifetime limit, which never resets. Numbered as the accounting service numbers it.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ServiceLimitPeriod
{
    /// <summary>
    /// The current day, from 00:00 to 23:59:59 UTC.
    /// </summary>
    [Description("Day")]
    Day = 1,

    /// <summary>
    /// The current ISO week, from Monday.
    /// </summary>
    [Description("Week")]
    Week = 2,

    /// <summary>
    /// The current calendar month.
    /// </summary>
    [Description("Month")]
    Month = 3,

    /// <summary>
    /// From the moment the limit was created, never reset; spending before that moment does not count.
    /// </summary>
    [Description("Lifetime")]
    Lifetime = 4
}

/// <summary>
/// A spending limit on a service group, set for the portal as a whole, for every user, or for one user.
/// </summary>
public class ServiceLimit
{
    /// <summary>
    /// The service limit ID.
    /// </summary>
    /// <example>42</example>
    public int Id { get; init; }

    /// <summary>
    /// The limited service group.
    /// </summary>
    /// <example>ai-services</example>
    public string ServiceGroupName { get; init; }

    /// <summary>
    /// The number of the billing account of the portal the limit belongs to.
    /// </summary>
    /// <example>12345</example>
    public int CustomerAccountNumber { get; init; }

    /// <summary>
    /// Whom the limit applies to.
    /// </summary>
    /// <example>Custom</example>
    public ServiceLimitScope Scope { get; init; }

    /// <summary>
    /// The participant the limit applies to: the user of a personal limit, or, in the list of participants, the user a
    /// limit for every user applies to. Null for a limit of the portal as a whole, and for a limit for every user read
    /// on its own.
    /// </summary>
    /// <example>3f2504e0-4f89-11d3-9a0c-0305e82c3301</example>
    public string Participant { get; init; }

    /// <summary>
    /// The most money the group may cost per period, in `currency`; null when the limit has no money threshold.
    /// </summary>
    /// <example>50</example>
    public decimal? AmountValue { get; init; }

    /// <summary>
    /// The currency of `amountValue`; null when the limit has no money threshold.
    /// </summary>
    /// <example>USD</example>
    public string Currency { get; init; }

    /// <summary>
    /// The largest quantity the group may consume per period, in `serviceUnit`; null when the limit has no quantity
    /// threshold.
    /// </summary>
    /// <example>1000</example>
    public int? QuantityValue { get; init; }

    /// <summary>
    /// The unit of `quantityValue`; null when the limit has no quantity threshold.
    /// </summary>
    /// <example>request</example>
    public string ServiceUnit { get; init; }

    /// <summary>
    /// The window the thresholds apply to.
    /// </summary>
    /// <example>Day</example>
    public ServiceLimitPeriod Period { get; init; }

    /// <summary>
    /// The moment a lifetime limit counts from; null for the other periods.
    /// </summary>
    /// <example>2026-10-01T09:12:00Z</example>
    public DateTime? UsageFrom { get; init; }

    /// <summary>
    /// Whether the limit is in force.
    /// </summary>
    /// <example>true</example>
    public bool Enabled { get; init; }

    /// <summary>
    /// The date and time when the limit was created.
    /// </summary>
    /// <example>2026-09-01T10:30:00Z</example>
    public DateTime Created { get; init; }

    /// <summary>
    /// The date and time when the limit was last changed.
    /// </summary>
    /// <example>2026-09-15T08:00:00Z</example>
    public DateTime Modified { get; init; }

    /// <summary>
    /// The spending in the current period; filled only by the reads that are asked for it.
    /// </summary>
    public ServiceLimitUsage Usage { get; init; }
}

/// <summary>
/// What has been spent against a service limit in its current period, and what is left.
/// </summary>
public class ServiceLimitUsage
{
    /// <summary>
    /// The start of the current period, in UTC.
    /// </summary>
    /// <example>2026-10-01T00:00:00Z</example>
    public DateTime PeriodStart { get; init; }

    /// <summary>
    /// The end of the current period, in UTC; null for a lifetime limit, which never resets.
    /// </summary>
    /// <example>2026-10-01T23:59:59Z</example>
    public DateTime? PeriodEnd { get; init; }

    /// <summary>
    /// The money charged in the current period.
    /// </summary>
    /// <example>12.5</example>
    public decimal AmountConsumed { get; init; }

    /// <summary>
    /// The money still available: the threshold less what was charged and what is reserved, never below zero; null
    /// when the limit has no money threshold.
    /// </summary>
    /// <example>37.5</example>
    public decimal? AmountAvailable { get; init; }

    /// <summary>
    /// The units consumed in the current period.
    /// </summary>
    /// <example>250</example>
    public int QuantityConsumed { get; init; }

    /// <summary>
    /// The units still available, never below zero; null when the limit has no quantity threshold.
    /// </summary>
    /// <example>750</example>
    public int? QuantityAvailable { get; init; }
}

/// <summary>
/// Represents a paged list of the service limits in force for the portal users.
/// </summary>
public class ServiceLimitReport : BaseReport<ServiceLimit>
{
}

public record ServiceLimitCreateOperation(
    string CustomerName,
    string ServiceGroupName,
    ServiceLimitScope Scope,
    string CustomerParticipantName,
    decimal? AmountValue,
    int? QuantityValue,
    ServiceLimitPeriod Period);

public record ServiceLimitUpdateOperation(
    decimal? AmountValue,
    int? QuantityValue,
    bool? Enabled);

public record ServiceLimitParticipantSetOperation(
    string CustomerName,
    string ServiceGroupName,
    List<string> CustomerParticipantNames,
    decimal? AmountValue,
    int? QuantityValue,
    ServiceLimitPeriod Period);

public record SessionOpenOperation(
    string CustomerName,
    string ServiceName,
    string ExternalRef,
    int Quantity,
    int Duration,
    string CustomerParticipantName);

public record SessionExtendOperation(int Duration);

public record SessionCompleteOperation(
    string CustomerName,
    string ServiceName,
    long SessionId,
    int Quantity,
    string CustomerParticipantName,
    Dictionary<string, string> Metadata);

public static class AccountingHttpClientExtension
{
    /// <summary>How the service is named in the exceptions of its client.</summary>
    internal const string ServiceName = "Accounting";

    private const string ResiliencePipelineName = "accountingResiliencePipeline";
    internal const string BalanceResiliencePipelineName = "balanceResiliencePipeline";

    public static void AddAccountingHttpClient(this IServiceCollection services, IConfiguration configuration)
    {
        var accountingSettingsSection = configuration.GetSection("core:accounting");
        var accountingSettings = accountingSettingsSection.Get<AccountingConfiguration>();
        services.Configure<AccountingConfiguration>(accountingSettingsSection);

        services.AddTransient<AccountingAuthHandler>();

        var refitSettings = new RefitSettings
        {
            ContentSerializer = new SystemTextJsonContentSerializer(new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
            }),
            UrlParameterKeyFormatter = new CamelCaseUrlParameterKeyFormatter(),
            ExceptionFactory = CreateExceptionAsync,
            TransportExceptionFactory = CreateTransportException,
            DeserializationExceptionFactory = CreateDeserializationExceptionAsync,
            UrlParameterFormatterMap = {
                // The accounting service expects lowercase boolean query values ("true"/"false"); Refit's default
                // formatter renders them as "True"/"False". Everything else keeps the default formatting.
                [typeof(bool)] = new LowerCaseBooleanFormatter()
            }
        };

        services
            .AddRefitGeneratedClient<IAccountingApi>(refitSettings)
            .ConfigureHttpClient((sp, client) =>
            {
                var url = accountingSettings?.Url;

                if (!string.IsNullOrEmpty(url))
                {
                    client.BaseAddress = new Uri(url);
                }

                client.Timeout = TimeSpan.FromMilliseconds(60000);
            })
            .AddHttpMessageHandler<AccountingAuthHandler>()
            .SetHandlerLifetime(TimeSpan.FromMinutes(5))
            .AddResilienceHandler(ResiliencePipelineName, builder =>
            {
                builder.AddRetry(new RetryStrategyOptions<HttpResponseMessage>
                {
                    MaxRetryAttempts = 2,
                    Delay = TimeSpan.FromSeconds(1),
                    BackoffType = DelayBackoffType.Exponential,
                    ShouldHandle = async args =>
                    {
                        // Retry only idempotent GET requests on a non-success response. POST/PUT are never retried to
                        // avoid duplicating accounting operations (payments, sessions); transient errors that require
                        // stronger retries (e.g. balance refresh after a deposit) are handled by the balance pipeline.
                        var response = args.Outcome.Result;
                        if (response is null || response.IsSuccessStatusCode || response.RequestMessage?.Method != HttpMethod.Get)
                        {
                            return false;
                        }

                        // A missing service limit is a definitive result ("no limit is set"), so its 404 is not retried.
                        if (response.StatusCode == HttpStatusCode.NotFound && IsServiceLimitRequest(response.RequestMessage))
                        {
                            return false;
                        }

                        // A 400 is the accounting service's answer about the request or the state it found, so asking
                        // again at once is not worth it. An exchange rate it does not have now comes as a 400 too: that
                        // one is a failure for the caller, and the renewal asks for it again on a later run.
                        if (response.StatusCode == HttpStatusCode.BadRequest)
                        {
                            return false;
                        }

                        // "Customer not found" is a definitive result as well (see IsCustomerNotFound). Every other 404
                        // of a GET is retried.
                        if (response.StatusCode == HttpStatusCode.NotFound)
                        {
                            var content = await response.Content.ReadAsStringAsync();
                            return !IsCustomerNotFound(response.StatusCode, ReadProblem(content));
                        }

                        return true;
                    }
                });
            });

        services.AddResiliencePipeline<string, bool>(BalanceResiliencePipelineName, pipelineBuilder =>
        {
            pipelineBuilder.AddRetry(new RetryStrategyOptions<bool>
            {
                MaxRetryAttempts = 15,
                Delay = TimeSpan.FromSeconds(1),
                BackoffType = DelayBackoffType.Constant,
                ShouldHandle = new PredicateBuilder<bool>().HandleResult(result => !result)
            });
        });
    }

    // An answer that is not the JSON the call expects (a proxy's HTML page, a changed contract) is no refusal of the
    // service, so it leaves the AccountingException hierarchy the callers handle as one - see PaymentServiceContractException.
    private static ValueTask<Exception> CreateDeserializationExceptionAsync(HttpResponseMessage response, Exception exception)
    {
        return PaymentServiceContractException.FromResponse(ServiceName, response, exception);
    }

    // ExceptionFactory only sees HTTP responses. A transport failure (DNS, connect, TLS, timeout) would otherwise
    // surface as Refit.ApiRequestException and escape the AccountingException hierarchy the callers catch.
    private static Exception CreateTransportException(HttpRequestMessage request, Exception exception, CancellationToken cancellationToken)
    {
        // A caller-requested cancellation is not a service failure - let it propagate unchanged.
        if (exception is OperationCanceledException && cancellationToken.IsCancellationRequested)
        {
            return exception;
        }

        // The route template, not the address: the address names the internal host and the portal key, and the message
        // reaches the logs and the client of the API. What went wrong stays in the inner exception.
        return new AccountingTransportException($"Accounting request {PaymentServiceOperation.Of(request)} failed", exception);
    }
    // Maps non-success responses to the domain exceptions the callers expect (payment required / customer not found /
    // resource not found), and wraps any other failure into AccountingException with the status code and response body.
    private static async ValueTask<Exception> CreateExceptionAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
        {
            return null;
        }

        if (response.StatusCode == HttpStatusCode.PaymentRequired)
        {
            return new AccountingPaymentRequiredException();
        }

        var content = await response.Content.ReadAsStringAsync();
        var problem = ReadProblem(content);
        var detail = problem.Reason;
        var serviceLimitRequest = IsServiceLimitRequest(response.RequestMessage);

        // A missing customer only: a "not found" of something else - a service that is not approved, a service group, a
        // limit - is reported with its own reason.
        if (IsCustomerNotFound(response.StatusCode, problem))
        {
            return new AccountingCustomerNotFoundException();
        }

        // A service the accounting service does not sell now: it is a draft, rejected, or not there at all. The portal
        // can neither open a session for it nor buy it, whatever its balance is.
        if (response.StatusCode == HttpStatusCode.BadRequest && problem.Code == ServiceNotFoundCode)
        {
            // Without a reason in the answer, the body itself is not shown to the caller.
            return problem.Detail == null
                ? new AccountingServiceNotFoundException()
                : new AccountingServiceNotFoundException($"The service is not available: {problem.Detail}");
        }

        if (IsExchangeRateRequest(response.RequestMessage))
        {
            return CreateExchangeRateException(response.StatusCode, problem);
        }

        // A 404 that names a service group the accounting service does not have is a gap in its setup, not a missing
        // limit, and is reported as the bad request the older routes answered with 400.
        if (response.StatusCode == HttpStatusCode.NotFound && serviceLimitRequest && IsServiceGroupNotFound(detail))
        {
            return new AccountingBadRequestException(detail);
        }

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return new AccountingNotFoundException($"Accounting resource not found {content}");
        }

        // A limit that does not exist is a 404 (taken above) or, from the older PUT serviceLimit with the id in the body,
        // a 400 "Service limit '...' not found". Both mean the same, and only this one 400 must not be confused with a
        // threshold the accounting service rejects.
        if (response.StatusCode == HttpStatusCode.BadRequest && serviceLimitRequest && IsServiceLimitNotFound(detail))
        {
            return new AccountingNotFoundException($"Accounting resource not found {content}");
        }

        // A charge or a reservation refused by a spending limit; a 403 without this title means our API client lacks
        // the access level, which stays a plain failure.
        if (response.StatusCode == HttpStatusCode.Forbidden && content.Contains(ServiceLimitExceededTitle, StringComparison.OrdinalIgnoreCase))
        {
            // The reason reaches the portal's admins (the 402 of a paid operation, the letter about a deleted backup
            // schedule), so a body without one is not passed on in its place.
            return new AccountingServiceLimitExceededException(problem.Detail ?? ServiceLimitExceededTitle);
        }

        // A second limit of the same scope or for the same user; elsewhere a 409 stays a plain failure, as before.
        if (response.StatusCode == HttpStatusCode.Conflict && serviceLimitRequest)
        {
            return new AccountingConflictException(detail);
        }

        // The service limit operations pass values the portal user chose, so their 400 explains a mistake of that user
        // (a quantity threshold for services with different units, a missing threshold) or a gap in the setup of the
        // accounting service (a missing service group). Elsewhere a 400 is our bug.
        if (response.StatusCode == HttpStatusCode.BadRequest && serviceLimitRequest)
        {
            return new AccountingBadRequestException(detail);
        }

        // A server error is a failure of the accounting service itself; any other status answers a request of ours.
        return new AccountingException($"Accounting request failed with status code {response.StatusCode} {content}")
        {
            ServiceFailed = (int)response.StatusCode >= 500,
            RequestRefused = response.StatusCode == HttpStatusCode.BadRequest
        };
    }

    // The failures of the exchange rate route. The texts do not carry the body of the answer: they reach the client of the
    // API.
    private static AccountingException CreateExchangeRateException(HttpStatusCode status, AccountingProblem problem)
    {
        return (status, problem.Code) switch
        {
            (HttpStatusCode.BadRequest, ExchangeRateUnavailableCode) =>
                new AccountingException("The accounting service has no exchange rate now, repeat the request later") { ServiceFailed = true },
            (HttpStatusCode.BadRequest, BadRequestCode) => new AccountingCurrencyUnknownException(),
            // The route is missing, not the rate: the service is older than the route. It then takes the name of the route
            // for the ID of a currency and answers with a validation error; the request itself always names both currencies.
            (HttpStatusCode.NotFound, _) or (HttpStatusCode.BadRequest, ValidationErrorCode) =>
                new AccountingException("The accounting service does not give exchange rates") { ServiceFailed = true },
            _ => new AccountingException($"The exchange rate request failed with status code {status}")
            {
                ServiceFailed = (int)status >= 500,
                RequestRefused = status == HttpStatusCode.BadRequest
            }
        };
    }

    private const string ServiceLimitExceededTitle = "Service limit exceeded";

    private static readonly JsonSerializerOptions _problemJsonOptions = new() { PropertyNameCaseInsensitive = true };

    // The error body of the accounting service, read once. Detail is the reason the body gives, null when it gives
    // none; Reason falls back to the text of the body.
    private sealed record AccountingProblem(string Code, string Detail, string Content)
    {
        public string Reason => Detail ?? Content;
    }

    // The fields are taken as they come, so a value of an unexpected kind is skipped and the others are still read.
    private sealed class AccountingProblemBody
    {
        public JsonElement Code { get; set; }
        public JsonElement Detail { get; set; }
        public JsonElement Errors { get; set; }
    }

    // The accounting service answers errors as ProblemDetails, the reason in "detail" and, on some routes, a "code";
    // validation errors come in the ASP.NET format with an "errors" object instead.
    private static AccountingProblem ReadProblem(string content)
    {
        try
        {
            var body = JsonSerializer.Deserialize<AccountingProblemBody>(content, _problemJsonOptions);

            if (body != null)
            {
                var code = body.Code.ValueKind == JsonValueKind.String ? body.Code.GetString() : null;

                return new AccountingProblem(code, ReadDetail(body), content);
            }
        }
        catch (JsonException)
        {
            // Not a JSON object (a plain text, a proxy's page, an array): the body carries no code and no reason.
        }

        return new AccountingProblem(null, null, content);
    }

    private static string ReadDetail(AccountingProblemBody body)
    {
        if (body.Detail.ValueKind == JsonValueKind.String)
        {
            return body.Detail.GetString();
        }

        if (body.Errors.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var messages = string.Join(" ", body.Errors.EnumerateObject()
            .SelectMany(error => error.Value.ValueKind == JsonValueKind.Array ? error.Value.EnumerateArray() : Enumerable.Empty<JsonElement>())
            .Where(message => message.ValueKind == JsonValueKind.String)
            .Select(message => message.GetString()));

        return messages.Length > 0 ? messages : null;
    }

    // Both /serviceLimit itself (create) and every path below it.
    private static bool IsServiceLimitRequest(HttpRequestMessage request)
    {
        var path = request?.RequestUri?.AbsolutePath;

        return path != null &&
               (path.EndsWith("/serviceLimit", StringComparison.OrdinalIgnoreCase) ||
                path.Contains("/serviceLimit/", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsExchangeRateRequest(HttpRequestMessage request)
    {
        return request?.RequestUri?.AbsolutePath.EndsWith("/currency/exchange-rate", StringComparison.OrdinalIgnoreCase) == true;
    }

    private static bool IsServiceLimitNotFound(string detail)
    {
        return detail.StartsWith("Service limit", StringComparison.OrdinalIgnoreCase) &&
               detail.Contains("not found", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsServiceGroupNotFound(string detail)
    {
        return detail.StartsWith("Service group", StringComparison.OrdinalIgnoreCase) &&
               detail.Contains("not found", StringComparison.OrdinalIgnoreCase);
    }

    private const string CustomerNotFoundCode = "customer_not_found";
    private const string ServiceNotFoundCode = "service_not_found";
    private const string ExchangeRateUnavailableCode = "exchange_rate_unavailable";
    private const string BadRequestCode = "bad_request";
    private const string ValidationErrorCode = "validation_error";

    // The accounting service marks a missing customer with the code "customer_not_found" on the payment and session
    // routes; its other routes and older versions only name the customer in the detail ("Customer '...' not found").
    // A 400 "Service account '...' not found" (a service that is not approved) is not a missing customer.
    private static bool IsCustomerNotFound(HttpStatusCode status, AccountingProblem problem)
    {
        if (status is not (HttpStatusCode.BadRequest or HttpStatusCode.NotFound))
        {
            return false;
        }

        return problem.Code == CustomerNotFoundCode || IsCustomerNotFoundDetail(problem.Reason);
    }

    private static bool IsCustomerNotFoundDetail(string detail)
    {
        return detail.StartsWith("Customer", StringComparison.OrdinalIgnoreCase) &&
               detail.Contains("not found", StringComparison.OrdinalIgnoreCase);
    }

    // Registered in UrlParameterFormatterMap for bool only, so nullable and non-nullable booleans in both
    // scalar parameters and flattened query objects render as "true"/"false".
    private sealed class LowerCaseBooleanFormatter : IUrlParameterFormatter
    {
        public string Format(object parameterValue, ICustomAttributeProvider attributeProvider, Type type)
        {
            return parameterValue is bool boolValue ? (boolValue ? "true" : "false") : parameterValue?.ToString();
        }
    }
}

public class AccountingException : Exception
{
    public AccountingException(string message) : base(message)
    {
    }

    public AccountingException(string message, Exception inner) : base(message, inner)
    {
    }

    /// <summary>
    /// The service gave no answer (no connection, TLS, timeout), answered with a server error, or has no price or
    /// exchange rate now: the failure is on the side of the accounting service, not of the request, and the API reports it
    /// as 502. False for every other failure.
    /// </summary>
    public bool ServiceFailed { get; init; }

    /// <summary>
    /// The service answered 400 and the answer names neither a missing customer nor another known reason: it refuses
    /// the request as it was sent. False for every other failure, a 408 or a 429 among them.
    /// </summary>
    public bool RequestRefused { get; init; }

    /// <summary>
    /// Whether this failure is to be logged, with <paramref name="serviceFailures"/> the throttle of the failures of the
    /// service itself (<see cref="ServiceFailed"/>): those are a failure of the service, not of one request, so the
    /// throttle lets one through per interval. Any other failure answers one request and is logged every time; it does not
    /// touch the throttle, so it never hides the start of a failure of the service.
    /// </summary>
    public bool ShouldLog(WarningThrottle serviceFailures)
    {
        return !ServiceFailed || serviceFailures.ShouldLog();
    }
}

/// <summary>
/// The accounting service gave no answer (DNS, connect, TLS, timeout).
/// </summary>
public class AccountingTransportException : AccountingException
{
    public AccountingTransportException(string message, Exception inner) : base(message, inner)
    {
        ServiceFailed = true;
    }
}

/// <summary>
/// The accounting service does not know one of the currencies an exchange rate was asked between.
/// </summary>
public class AccountingCurrencyUnknownException(string message = "The accounting service does not know the currency") : AccountingException(message);

public class AccountingNotConfiguredException(string message = "Accounting service is not configured") : AccountingException(message);

public class AccountingPaymentRequiredException(string message = "Payment required") : AccountingException(message);

public class AccountingCustomerNotFoundException(string message = "Customer not found") : AccountingException(message);

/// <summary>
/// The accounting service answered 400 with the code <c>service_not_found</c>: the service is a draft, rejected or
/// unknown there, so nothing can be charged to it. The portal still has its customer and its balance.
/// </summary>
public class AccountingServiceNotFoundException(string message = "The service is not available") : AccountingException(message);

/// <summary>
/// The accounting service answered 404: the requested resource (e.g. a service limit) does not exist.
/// </summary>
public class AccountingNotFoundException(string message = "Resource not found") : AccountingException(message);

/// <summary>
/// The accounting service refused a charge or a reservation because a spending limit has no room left for it. The
/// wallet may well have the money; a wallet without it is <see cref="AccountingPaymentRequiredException"/>.
/// </summary>
public class AccountingServiceLimitExceededException(string message) : AccountingException(message);

/// <summary>
/// The accounting service answered 409: what was to be created exists already, e.g. a second limit of the same scope.
/// </summary>
public class AccountingConflictException(string message) : AccountingException(message);

/// <summary>
/// The accounting service rejected a service limit request as invalid; the message says why.
/// </summary>
public class AccountingBadRequestException(string message) : AccountingException(message);
