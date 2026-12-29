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
public class BillingClient(IOptions<PaymentConfiguration> configuration, IBillingApi billingApi)
{
    private const string OkAnswer = "ok";
    private const int StripePaymentSystemId = 9;
    private const int AccountingPaymentSystemId = 11;
    public const string MetadataDetails = "details";
    public const string MetadataType = "type";
    public const string MetadataModel = "model";
    public const string MetadataCost = "cost";
    public const string MetadataByok = "byok";
    public const string MetadataProvider = "provider";
    public const string MetadataAgentTitle = "agent_title";
    public const string MetadataAgentId = "agent_id";
    public const string MetadataSourceId = "source_id";
    public const string MetadataSourceType = "source_type";
    public const string MetadataSourceTitle = "source_title";
    public const string KnowledgeBaseSourceType = "KnowledgeBase";
    public const string MetadataTotalTokens = "total_tokens";
    public const string MetadataPromptTokens = "prompt_tokens";
    public const string MetadataCompletionTokens = "completion_tokens";
    public const string MetadataCachedTokens = "cached_tokens";
    public const string MetadataCacheWriteTokens = "cache_write_tokens";
    public const string MetadataReasoningTokens = "reasoning_tokens";
    public const string MetadataImageTokens = "image_tokens";

    public bool Configured { get => !string.IsNullOrEmpty(configuration.Value.Url); }

    public async Task<string> GetAccountLinkAsync(string portalId, string backUrl)
    {
        EnsureConfigured();

        var result = await billingApi.GetAccountLinkAsync(new GetAccountLinkRequestDto
        {
            PortalId = [portalId],
            BackRef = [backUrl]
        });

        return ReadJsonString(result, "POST /billing/GetAccountLink");
    }

    public async Task<string> GetInvoiceLinkAsync(string portalId, string paymentRef)
    {
        EnsureConfigured();

        var result = await billingApi.GetInvoiceLinkAsync(new GetInvoiceLinkRequestDto
        {
            PortalId = [portalId],
            PaymentRef = [paymentRef]
        });

        return ReadJsonString(result, "POST /billing/GetInvoiceLink");
    }

    public async Task<PaymentLast[]> GetCurrentPaymentsAsync(string portalId, bool refresh)
    {
        EnsureConfigured();

        var payments = await billingApi.GetActiveResourcesAsync(
            new BillingPortalRequestDto { PortalId = [portalId] }, refresh);

        if (!configuration.Value.Test)
        {
            payments = payments.Where(payment => payment.PaymentStatus != 4).ToArray();
        }

        return payments;
    }

    public async Task<IEnumerable<PaymentInfo>> GetPaymentsAsync(string portalId)
    {
        EnsureConfigured();

        return await billingApi.GetPaymentsAsync(new BillingPortalRequestDto { PortalId = [portalId] });
    }

    public async Task<string> GetPaymentUrlAsync(string portalId, IEnumerable<string> products,
        string affiliateId = null, string campaign = null, string currency = null,
        string language = null, string customerEmail = null, string quantity = null, string backUrl = null,
        string successUrl = null, string siteName = null, string accountCurrency = null)
    {
        EnsureConfigured();

        var requestDto = new GetPaymentUrlRequestDto
        {
            PortalId = [portalId],
            ProductId = Multi(products?.Distinct()),
            PaymentSystemId = [StripePaymentSystemId.ToString()],
            AffiliateId = Optional(affiliateId),
            Campaign = Optional(campaign),
            Currency = Optional(currency),
            Language = Optional(language),
            CustomerEmail = Optional(customerEmail),
            Quantity = Optional(quantity),
            // BackRef - redirect url after payment
            BackRef = Optional(successUrl),
            // ShopUrl - redirect url when canceling a purchase (back to the shop)
            ShopUrl = Optional(backUrl),
            SiteName = Optional(siteName),
            AccountCurrency = Optional(accountCurrency)
        };

        var result = await billingApi.GetSinglePaymentUrlAsync(requestDto);
        return ReadJsonString(result, "POST /billing/GetSinglePaymentUrl");
    }

    public async Task<CustomerInfo> GetCustomerInfoAsync(string portalId)
    {
        EnsureConfigured();

        var customerInfo = await billingApi.GetCustomerInfoAsync(new BillingPortalRequestDto { PortalId = [portalId] });

        // Billing says that a portal is not its customer with an error, so JSON that holds no customer says nothing about
        // the portal: a caller must not take it for a customer without a payment method.
        if (customerInfo == null || customerInfo.IsDefault())
        {
            throw new PaymentServiceContractException(BillingHttpClientExtension.ServiceName, "POST /billing/GetCustomerInfo", null,
                new JsonException("The answer holds no customer"));
        }

        return customerInfo;
    }

    public async Task<bool> TopUpDepositAsync(string portalId, decimal amount, string currency,
        string customerParticipantName, string siteName, Dictionary<string, string> metadata = null)
    {
        EnsureConfigured();

        var requestDto = new DepositRequestDto
        {
            PortalId = [portalId],
            Amount = [amount.ToString(CultureInfo.InvariantCulture)],
            Currency = [currency],
            CustomerParticipantName = Optional(customerParticipantName),
            SiteName = Optional(siteName),
            Metadata = Metadata(metadata)
        };

        var result = await billingApi.DepositAsync(requestDto);

        return IsOk(result, "POST /billing/Deposit");
    }

    /// <summary>
    /// Asks whether the portal has a wallet top-up that is not closed yet, so a manual top-up can warn about it.
    /// Not cached: the answer changes right after a top-up. Does not block <see cref="TopUpDepositAsync"/>.
    /// </summary>
    public async Task<OpenDepositInfo> GetOpenDepositAsync(string portalId)
    {
        EnsureConfigured();

        return await billingApi.GetOpenDepositAsync(new BillingPortalRequestDto { PortalId = [portalId] });
    }

    public async Task<bool> ChangePaymentAsync(string portalId, IEnumerable<string> products, IEnumerable<int> quantity,
        ProductQuantityType productQuantityType, string currency, string customerParticipantName,
        Dictionary<string, string> metadata = null)
    {
        EnsureConfigured();

        var requestDto = new ChangeSubscriptionRequestDto
        {
            PortalId = [portalId],
            ProductId = Multi(products),
            ProductQty = Multi(quantity?.Select(q => q.ToString())),
            ProductQuantityType = [((int)productQuantityType).ToString()],
            Currency = [currency],
            CustomerParticipantName = Optional(customerParticipantName),
            Metadata = Metadata(metadata)
        };

        return await billingApi.ChangeSubscriptionAsync(requestDto);
    }

    public async Task<bool> SwitchSubscriptionAsync(string portalId, string fromProductId, string toProductId,
        int quantity, string customerParticipantName, Dictionary<string, string> metadata = null)
    {
        EnsureConfigured();

        var requestDto = new SwitchSubscriptionRequestDto
        {
            PortalId = [portalId],
            FromProductId = [fromProductId],
            ToProductId = [toProductId],
            ProductQty = [quantity.ToString()],
            CustomerParticipantName = Optional(customerParticipantName),
            Metadata = Metadata(metadata)
        };

        return await billingApi.SwitchSubscriptionAsync(requestDto);
    }

    public async Task<PaymentCalculation> CalculateSwitchSubscriptionAsync(string portalId, string fromProductId,
        string toProductId, int quantity)
    {
        EnsureConfigured();

        var requestDto = new CalculateSwitchSubscriptionRequestDto
        {
            PortalId = [portalId],
            FromProductId = [fromProductId],
            ToProductId = [toProductId],
            ProductQty = [quantity.ToString()]
        };

        return await billingApi.CalculateSwitchSubscriptionAsync(requestDto);
    }

    public async Task<PaymentCalculation> CalculatePaymentAsync(string portalId, IEnumerable<string> products,
        IEnumerable<int> quantity, ProductQuantityType productQuantityType, string currency)
    {
        EnsureConfigured();

        var requestDto = new CalculateSubscriptionRequestDto
        {
            PortalId = [portalId],
            ProductId = Multi(products),
            ProductQty = Multi(quantity?.Select(q => q.ToString())),
            ProductQuantityType = [((int)productQuantityType).ToString()],
            Currency = [currency]
        };

        return await billingApi.CalculateSubscriptionAsync(requestDto);
    }

    public async Task<Dictionary<string, Dictionary<string, decimal>>> GetProductPriceInfoAsync(bool wallet,
        List<string> productIds)
    {
        ArgumentNullException.ThrowIfNull(productIds);

        EnsureConfigured();

        var paymentSystemId = wallet ? AccountingPaymentSystemId : StripePaymentSystemId;

        var requestDto = new GetProductsPricesRequestDto
        {
            ProductId = Multi(productIds),
            PaymentSystemId = [paymentSystemId.ToString()]
        };

        var prices = await billingApi.GetProductsPricesAsync(requestDto);

        if (prices.TryGetValue(paymentSystemId, out var pricesPaymentSystem))
        {
            return productIds.Select(productId =>
                {
                    if (pricesPaymentSystem.TryGetValue(productId, out var pricesByProduct))
                    {
                        return new { ProductId = productId, Prices = pricesByProduct };
                    }

                    return new { ProductId = productId, Prices = new Dictionary<string, decimal>() };
                })
                .ToDictionary(e => e.ProductId, e => e.Prices);
        }

        return [];
    }

    public async Task<SubscriptionBalanceInfo> GetSubscriptionBalanceInfoAsync(string portalId, string productId)
    {
        EnsureConfigured();

        return await billingApi.GetSubscriptionBalanceInfoAsync(
            new BillingProductRequestDto { PortalId = [portalId], ProductId = [productId] });
    }

    public async Task<SubscriptionToWalletResult> SubscriptionBalanceToWalletAsync(string portalId, string productId)
    {
        EnsureConfigured();

        return await billingApi.SubscriptionBalanceToWalletAsync(
            new BillingProductRequestDto { PortalId = [portalId], ProductId = [productId] });
    }

    /// <summary>
    /// Redeems a promo code for the portal; the billing service credits its bonus to the customer, at once or later,
    /// and returns what it credits. A code it refuses comes back as a <see cref="BillingPromoCodeException"/>.
    /// </summary>
    /// <param name="portalId">The portal the code is redeemed for.</param>
    /// <param name="promoCode">The promo code as the user entered it.</param>
    /// <param name="initiator">The id of the user who redeems the code.</param>
    /// <param name="siteName">The portal domain; it names the billing customer if the bonus creates it.</param>
    /// <param name="accountCurrency">The currency the wallet account of the portal is kept in or would be opened in.</param>
    public async Task<PromoCodeResult> ApplyPromoCodeAsync(string portalId, string promoCode, string initiator, string siteName = null, string accountCurrency = null)
    {
        EnsureConfigured();

        var requestDto = new PromoCodeRequestDto
        {
            PortalId = [portalId],
            Code = [promoCode],
            Initiator = Optional(initiator),
            SiteName = Optional(siteName),
            AccountCurrency = Optional(accountCurrency)
        };

        return await billingApi.ApplyPromoCodeAsync(requestDto);
    }

    // Returns the answer of billing with the decision, so the caller can name its refusal.
    public async Task<(bool Granted, string Answer)> GetDocsCloudTrialAsync(string portalId, DocsCloudTrialCustomer customer)
    {
        EnsureConfigured();

        var requestDto = new GetDocsCloudTrialRequestDto
        {
            PortalId = [portalId],
            Email = Optional(customer?.Email),
            PortalLink = Optional(customer?.PortalLink),
            Name = Optional(customer?.Name),
            Phone = Optional(customer?.Phone),
            LanguageCode = Optional(customer?.LanguageCode),
            AffiliateId = Optional(customer?.AffiliateId)
        };

        var result = await billingApi.GetDocsCloudTrialAsync(requestDto);

        var answer = ReadAnswer(result, "POST /billing/getwdocstrial");

        return (answer == OkAnswer, answer);
    }

    // A deposit and a trial are answered with the JSON string "ok" when billing did what was asked; another string is
    // its refusal. An answer that is no JSON string at all - a proxy's page, a JSON null - says nothing about the
    // outcome, and the request may well have been applied, so it is a contract failure, never false: a caller retrying
    // after a refusal could pay twice.
    private static bool IsOk(string answer, string operation)
    {
        return ReadAnswer(answer, operation) == OkAnswer;
    }

    private static string ReadAnswer(string answer, string operation)
    {
        return ReadJsonString(answer, operation)
            ?? throw new PaymentServiceContractException(BillingHttpClientExtension.ServiceName, operation, null,
                new JsonException("The answer is null, not a JSON string"));
    }

    // The links come back as a JSON string the client reads itself, past the deserialization factory of Refit, so an
    // answer that is not one is turned into the same contract failure here. The operation is the route of the call.
    private static string ReadJsonString(string answer, string operation)
    {
        try
        {
            return JsonSerializer.Deserialize<string>(answer);
        }
        catch (JsonException exception)
        {
            throw new PaymentServiceContractException(BillingHttpClientExtension.ServiceName, operation, null, exception);
        }
    }

    private void EnsureConfigured()
    {
        if (!Configured)
        {
            throw new BillingNotConfiguredException("Billing service is not configured");
        }
    }

    // Wraps a single optional value into the multimap array shape, returning null (so the field is omitted)
    // when the value is absent - reproducing the original "add the key only when it has a value" behavior.
    private static List<string> Optional(string value)
    {
        return string.IsNullOrEmpty(value) ? null : [value];
    }

    // Materializes a multi-value field, returning null (omitted) for an empty or absent collection.
    private static List<string> Multi(IEnumerable<string> values)
    {
        var list = values?.ToList();
        return list is { Count: > 0 } ? list : null;
    }

    // Serializes operation metadata into the single JSON-object-string element the billing service expects,
    // or null when there is no metadata.
    private static List<string> Metadata(Dictionary<string, string> metadata)
    {
        return metadata == null ? null : [JsonSerializer.Serialize(metadata)];
    }
}

// Strongly-typed request bodies for IBillingApi. Every value is a List<string> to preserve the billing
// multimap wire format (each field is an array of string values); null fields are omitted from the
// serialized body by the JsonIgnoreCondition.WhenWritingNull setting in AddBillingHttpClient.

/// <summary>
/// Base billing request scoped to a single portal.
/// </summary>
public class BillingPortalRequestDto
{
    public List<string> PortalId { get; set; }
}

/// <summary>
/// The customer details sent to the billing service along with a Docs Connect trial request.
/// Empty values are omitted from the request.
/// </summary>
/// <param name="Email">The e-mail of the user who starts the trial.</param>
/// <param name="PortalLink">The absolute address of the portal.</param>
/// <param name="Name">The display name of the user who starts the trial.</param>
/// <param name="Phone">The mobile phone of the user who starts the trial.</param>
/// <param name="LanguageCode">The two-letter ISO 639-1 code of the request language.</param>
/// <param name="AffiliateId">The affiliate identifier the portal was registered with.</param>
public record DocsCloudTrialCustomer(
    string Email,
    string PortalLink,
    string Name,
    string Phone,
    string LanguageCode,
    string AffiliateId);

/// <summary>A Docs Connect trial request carrying the customer details.</summary>
public class GetDocsCloudTrialRequestDto : BillingPortalRequestDto
{
    public List<string> Email { get; set; }
    public List<string> PortalLink { get; set; }
    public List<string> Name { get; set; }
    public List<string> Phone { get; set; }
    public List<string> LanguageCode { get; set; }
    public List<string> AffiliateId { get; set; }
}

/// <summary>A portal-scoped request that targets a single product.</summary>
public class BillingProductRequestDto : BillingPortalRequestDto
{
    public List<string> ProductId { get; set; }
}

/// <summary>Request for the customer account management link.</summary>
public class GetAccountLinkRequestDto : BillingPortalRequestDto
{
    public List<string> BackRef { get; set; }
}

/// <summary>Request for the hosted page of the invoice behind a payment.</summary>
public class GetInvoiceLinkRequestDto : BillingPortalRequestDto
{
    /// <summary>The payment reference of the top-up: a Stripe payment intent (<c>pi_…</c>) or invoice (<c>in_…</c>).</summary>
    public List<string> PaymentRef { get; set; }
}

/// <summary>Request for a single Stripe payment (checkout) URL.</summary>
public class GetPaymentUrlRequestDto : BillingPortalRequestDto
{
    public List<string> ProductId { get; set; }
    public List<string> PaymentSystemId { get; set; }
    public List<string> AffiliateId { get; set; }

    /// <summary>The marketing campaign identifier. The billing service expects the lowercase <c>campaign</c> key.</summary>
    [JsonPropertyName("campaign")]
    public List<string> Campaign { get; set; }

    public List<string> Currency { get; set; }
    public List<string> Language { get; set; }
    public List<string> CustomerEmail { get; set; }
    public List<string> Quantity { get; set; }

    /// <summary>The redirect URL after a successful payment.</summary>
    public List<string> BackRef { get; set; }

    /// <summary>The redirect URL when the purchase is cancelled (back to the shop).</summary>
    public List<string> ShopUrl { get; set; }

    /// <summary>The portal domain; the billing customer created when the payment method is saved is named by it.</summary>
    public List<string> SiteName { get; set; }

    /// <summary>
    /// The currency the wallet account of the portal is kept in or would be opened in; sent by the payment method
    /// setup only. A billing service that does not know it ignores it.
    /// </summary>
    public List<string> AccountCurrency { get; set; }
}

/// <summary>Request to top up the customer wallet (deposit).</summary>
public class DepositRequestDto : BillingPortalRequestDto
{
    public List<string> Amount { get; set; }
    public List<string> Currency { get; set; }
    public List<string> CustomerParticipantName { get; set; }
    public List<string> SiteName { get; set; }

    /// <summary>Operation metadata serialized as a single JSON object string.</summary>
    public List<string> Metadata { get; set; }
}

/// <summary>Request to redeem a promo code for the portal.</summary>
public class PromoCodeRequestDto : BillingPortalRequestDto
{
    /// <summary>The promo code as the user entered it, without surrounding spaces.</summary>
    public List<string> Code { get; set; }

    /// <summary>The id of the user who redeems the code.</summary>
    public List<string> Initiator { get; set; }

    /// <summary>The portal domain; it names the billing customer if the bonus creates it.</summary>
    public List<string> SiteName { get; set; }

    /// <summary>
    /// The currency the wallet account of the portal is kept in or would be opened in, for a bonus with an amount per
    /// currency. A billing service that does not know it ignores it.
    /// </summary>
    public List<string> AccountCurrency { get; set; }
}

/// <summary>Request to change (up/downgrade) the current subscription quantities.</summary>
public class ChangeSubscriptionRequestDto : BillingPortalRequestDto
{
    public List<string> ProductId { get; set; }
    public List<string> ProductQty { get; set; }
    public List<string> ProductQuantityType { get; set; }
    public List<string> Currency { get; set; }
    public List<string> CustomerParticipantName { get; set; }

    /// <summary>Operation metadata serialized as a single JSON object string.</summary>
    public List<string> Metadata { get; set; }
}

/// <summary>Request to estimate the cost of a subscription change.</summary>
public class CalculateSubscriptionRequestDto : BillingPortalRequestDto
{
    public List<string> ProductId { get; set; }
    public List<string> ProductQty { get; set; }
    public List<string> ProductQuantityType { get; set; }
    public List<string> Currency { get; set; }
}

/// <summary>Request to switch the subscription from one product to another.</summary>
public class SwitchSubscriptionRequestDto : BillingPortalRequestDto
{
    public List<string> FromProductId { get; set; }
    public List<string> ToProductId { get; set; }
    public List<string> ProductQty { get; set; }
    public List<string> CustomerParticipantName { get; set; }

    /// <summary>Operation metadata serialized as a single JSON object string.</summary>
    public List<string> Metadata { get; set; }
}

/// <summary>Request to estimate the cost of a subscription switch.</summary>
public class CalculateSwitchSubscriptionRequestDto : BillingPortalRequestDto
{
    public List<string> FromProductId { get; set; }
    public List<string> ToProductId { get; set; }
    public List<string> ProductQty { get; set; }
}

/// <summary>
/// Request for product prices. This endpoint is not portal-scoped, so it intentionally does not
/// derive from <see cref="BillingPortalRequestDto"/> and carries no <c>PortalId</c>.
/// </summary>
public class GetProductsPricesRequestDto
{
    public List<string> ProductId { get; set; }
    public List<string> PaymentSystemId { get; set; }
}

public static class BillingHttpClientExtension
{
    /// <summary>How the service is named in the exceptions of its client.</summary>
    internal const string ServiceName = "Billing";

    private const string ResiliencePipelineName = "billingResiliencePipeline";
    internal const string RetryOptionKey = "billingRetryEnabled";

    private const string ErrorMarker = "{\"Message\":\"error";
    private const string NotFoundMarker = "{\"Message\":\"error: cannot find ";
    private const string PromoCodeErrorMarker = "{\"Message\":\"error: promo_";

    // A failure of the billing service itself, reported in the shape of a refusal: whether the code was redeemed and the
    // bonus credited is unknown, so it is no refusal.
    private const string PromoCodeFailedReason = "promo_failed";

    // The reason codes of a refused promo code: promo_ and lower-case words.
    private static readonly Regex _promoCodeReason = new("promo_[a-z_]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static void AddBillingHttpClient(this IServiceCollection services, IConfiguration configuration)
    {
        var paymentSettingsSection = configuration.GetSection("core:payment");
        var paymentSettings = paymentSettingsSection.Get<PaymentConfiguration>();
        services.Configure<PaymentConfiguration>(paymentSettingsSection);

        services.AddTransient<BillingAuthHandler>();

        services
            .AddRefitGeneratedClient<IBillingApi>(new RefitSettings
            {
                ContentSerializer = new SystemTextJsonContentSerializer(new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    // Optional request fields are modelled as nullable List<string> properties; omit them from the
                    // body when null so the wire format matches the original "add the key only when it has a value".
                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
                }),
                ExceptionFactory = CreateExceptionAsync,
                TransportExceptionFactory = CreateTransportException,
                DeserializationExceptionFactory = CreateDeserializationExceptionAsync
            })
            .ConfigureHttpClient((_, client) =>
            {
                var url = paymentSettings?.Url;

                if (!string.IsNullOrEmpty(url))
                {
                    client.BaseAddress = new Uri(url);
                }

                client.Timeout = TimeSpan.FromMilliseconds(60000);
            })
            .AddHttpMessageHandler<BillingAuthHandler>()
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
                        // Only requests that explicitly opt in via [Property(RetryOptionKey)] are retried
                        // (GetActiveResources with refresh) - and only on the "cannot find" response a freshly
                        // created portal produces until the billing service learns about it.
                        var response = args.Outcome.Result;
                        if (response?.RequestMessage is null ||
                            !response.RequestMessage.Options.TryGetValue(new HttpRequestOptionsKey<bool>(RetryOptionKey), out var retryEnabled) ||
                            !retryEnabled)
                        {
                            return false;
                        }

                        var content = await response.Content.ReadAsStringAsync();
                        return content.Contains(NotFoundMarker);
                    }
                });
            });
    }

    // An answer that is not the JSON the call expects (a proxy's HTML page, a changed contract) is no refusal of the
    // service, so it leaves the BillingException hierarchy the callers handle as one - see PaymentServiceContractException.
    private static ValueTask<Exception> CreateDeserializationExceptionAsync(HttpResponseMessage response, Exception exception)
    {
        return PaymentServiceContractException.FromResponse(ServiceName, response, exception);
    }

    // ExceptionFactory only sees HTTP responses. A transport failure (DNS, connect, TLS, timeout) would otherwise
    // surface as Refit.ApiRequestException and escape the BillingException hierarchy the callers catch.
    private static Exception CreateTransportException(HttpRequestMessage request, Exception exception, CancellationToken cancellationToken)
    {
        // A caller-requested cancellation is not a service failure - let it propagate unchanged.
        if (exception is OperationCanceledException && cancellationToken.IsCancellationRequested)
        {
            return exception;
        }

        // The route template, not the address: the address names the internal host and the portal key, and the message
        // reaches the logs and the client of the API. What went wrong stays in the inner exception.
        return new BillingTransportException($"Billing request {PaymentServiceOperation.Of(request)} failed", exception);
    }
    // The billing service reports errors as 200 OK with a '{"Message":"error...' body, so the content is inspected
    // for every response, not only for non-success status codes.
    private static async ValueTask<Exception> CreateExceptionAsync(HttpResponseMessage response)
    {
        var content = await response.Content.ReadAsStringAsync();

        if (string.IsNullOrEmpty(content))
        {
            // an empty answer under a status that leaves the outcome unknown is a failure of the service all the same
            return new BillingNotConfiguredException("Billing response is null") { ServiceFailed = !IsAnswerStatus(response.StatusCode) };
        }

        // Only a successful answer refuses a code: a failing status or promo_failed leaves the outcome unknown, and it stays
        // an ordinary billing failure below.
        if (response.IsSuccessStatusCode &&
            content.StartsWith(PromoCodeErrorMarker, StringComparison.OrdinalIgnoreCase) &&
            GetPromoCodeReason(content) is { } reason &&
            reason != PromoCodeFailedReason)
        {
            return new BillingPromoCodeException(reason);
        }

        // Callers take "cannot find" as an answer (no customer, no payments, no invoice). Billing gives it with 200 OK;
        // a 4xx is still billing's answer about the request, but under a 5xx, a timeout (408) or a rate limit (429) the
        // outcome is unknown, so the same body is an ordinary billing failure there.
        if (content.StartsWith(ErrorMarker, StringComparison.OrdinalIgnoreCase))
        {
            return IsAnswerStatus(response.StatusCode) && content.Contains(NotFoundMarker)
                ? new BillingNotFoundException(content)
                : new BillingException(content) { ServiceFailed = !IsAnswerStatus(response.StatusCode) };
        }

        if (!response.IsSuccessStatusCode)
        {
            return new BillingException($"Billing request failed with status code {response.StatusCode} {content}")
            {
                ServiceFailed = !IsAnswerStatus(response.StatusCode)
            };
        }

        return null;
    }

    // Whether a status carries billing's answer about the request rather than an unknown outcome.
    internal static bool IsAnswerStatus(HttpStatusCode status)
    {
        return (int)status < 500 && status is not (HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests);
    }

    // A refused promo code is answered as {"Message":"error: promo_not_found"}, possibly with the reason in "Code" as well.
    // Only the reason code itself is returned, never the rest of the body: it reaches the client of the API as the
    // message. Null when the body names no reason, or does not parse: a body cut short may have named promo_failed, so
    // what it would have said is unknown and is no refusal.
    private static string GetPromoCodeReason(string content)
    {
        string text = null;

        try
        {
            using var document = JsonDocument.Parse(content);
            var root = document.RootElement;

            if (root.TryGetProperty("Code", out var code) && code.ValueKind == JsonValueKind.String)
            {
                text = code.GetString();
            }
            else if (root.TryGetProperty("Message", out var message) && message.ValueKind == JsonValueKind.String)
            {
                text = message.GetString();
            }
        }
        catch (JsonException)
        {
            return null;
        }

        var match = text is null ? Match.Empty : _promoCodeReason.Match(text);

        return match.Success ? match.Value : null;
    }
}

public class BillingException : Exception
{
    public BillingException(string message) : base(message)
    {
    }

    public BillingException(string message, Exception inner) : base(message, inner)
    {
    }

    /// <summary>
    /// The service gave no answer (no connection, TLS, timeout) or answered with a status that leaves the outcome
    /// unknown (a 5xx, 408 or 429): a failure of the billing service, not an answer about the request. False for every
    /// other failure.
    /// </summary>
    public bool ServiceFailed { get; init; }

    /// <summary>
    /// Whether this failure is to be logged, with <paramref name="serviceFailures"/> the throttle of the failures of the
    /// service itself (<see cref="ServiceFailed"/>), which lets one through per interval. Any other failure answers one
    /// request and is logged every time; it does not touch the throttle, so it never hides the start of a failure of the
    /// service.
    /// </summary>
    public bool ShouldLog(WarningThrottle serviceFailures)
    {
        return !ServiceFailed || serviceFailures.ShouldLog();
    }
}

public class BillingNotFoundException(string message) : BillingException(message);

/// <summary>
/// The billing service refused a promo code; <see cref="Code"/> says why, e.g. <c>promo_not_found</c>.
/// </summary>
public class BillingPromoCodeException(string code) : BillingException($"Promo code refused: {code}")
{
    public string Code { get; } = code;
}

/// <summary>
/// The billing service gave no answer (DNS, connect, TLS, timeout). Unlike an error response, this does not
/// mean the request was rejected: a request that timed out may still have been applied on the billing side.
/// </summary>
public class BillingTransportException : BillingException
{
    public BillingTransportException(string message, Exception inner) : base(message, inner)
    {
        ServiceFailed = true;
    }
}

/// <summary>
/// The accounting service does not know the currency of a price or the currency of the wallet, so what the wallet would
/// be charged is not known. It is an answer, not a failure: there is nothing to wait for.
/// </summary>
public class WalletCurrencyNotConvertedException(string fromCurrency, string toCurrency)
    : BillingException($"The accounting service does not know {fromCurrency} or {toCurrency}");

/// <summary>
/// A wallet service has no price in force now, so what the wallet would be charged is not known. The price is set in the
/// accounting service, so it counts as a failure of that service, worth repeating once the price is there.
/// </summary>
public class WalletServiceNotPricedException : AccountingException
{
    public WalletServiceNotPricedException(string priceId) : base($"The wallet service {priceId} has no price now")
    {
        ServiceFailed = true;
    }
}

public class BillingLicenseTypeException(string message) : BillingException(message);

public class BillingNotConfiguredException : BillingException
{
    public BillingNotConfiguredException(string message) : base(message)
    {
    }

    public BillingNotConfiguredException(string message, Exception inner) : base(message, inner)
    {
    }
}
