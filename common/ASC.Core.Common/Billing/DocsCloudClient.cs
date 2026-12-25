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
public class DocsCloudClient(
    IOptions<DocsCloudConfiguration> configuration,
    IDocsCloudApi docsCloudApi,
    IFusionCache hybridCache,
    ILogger<DocsCloudClient> logger)
{
    // Volatile data (usage-derived) is cached briefly; the tenant and its configuration change rarely, so they are cached longer.
    private static readonly TimeSpan _shortCacheExpiration = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan _longCacheExpiration = TimeSpan.FromHours(1);

    public bool Configured { get => !string.IsNullOrEmpty(configuration.Value.Url); }

    public async Task<DocsCloudTenant> GetTenantAsync(string portalId, bool refresh = false)
    {
        EnsureConfigured();

        var key = GetTenantCacheKey(portalId);

        var tenant = refresh ? null : await GetFromCache<DocsCloudTenant>(key);
        if (tenant != null)
        {
            return tenant.IsDefault() ? null : tenant;
        }

        try
        {
            tenant = await docsCloudApi.GetTenantAsync(portalId);
            await hybridCache.SetAsync(key, tenant, _longCacheExpiration);
        }
        catch (DocsCloudNotFoundException)
        {
            await hybridCache.SetAsync(key, new DocsCloudTenant(), _shortCacheExpiration);
        }

        return tenant;
    }

    public async Task<DocsCloudTenantInfo> GetTenantInfoAsync(string portalId, bool refresh = false)
    {
        EnsureConfigured();

        var key = GetTenantInfoCacheKey(portalId);

        var info = refresh ? null : await GetFromCache<DocsCloudTenantInfo>(key);
        if (info != null)
        {
            return info;
        }

        info = await docsCloudApi.GetTenantInfoAsync(portalId);
        await hybridCache.SetAsync(key, info, _shortCacheExpiration);

        return info;
    }

    public async Task<DocsCloudConfig> GetTenantConfigAsync(string portalId, bool refresh = false)
    {
        EnsureConfigured();

        var key = GetTenantConfigCacheKey(portalId);

        var config = refresh ? null : await GetFromCache<DocsCloudConfig>(key);
        if (config != null)
        {
            return config;
        }

        config = await docsCloudApi.GetTenantConfigAsync(portalId);
        await hybridCache.SetAsync(key, config, _longCacheExpiration);

        return config;
    }

    public async Task<DocsCloudConfig> UpdateTenantConfigAsync(string portalId, DocsCloudConfig config)
    {
        EnsureConfigured();

        var result = await docsCloudApi.UpdateTenantConfigAsync(portalId, config);

        await hybridCache.RemoveAsync(GetTenantConfigCacheKey(portalId));

        return result;
    }

    public async Task<DocsCloudQuota> GetTenantQuotaAsync(string portalId, bool refresh = false)
    {
        EnsureConfigured();

        var key = GetTenantQuotaCacheKey(portalId);

        var quota = refresh ? null : await GetFromCache<DocsCloudQuota>(key);
        if (quota != null)
        {
            return quota;
        }

        quota = await docsCloudApi.GetTenantQuotaAsync(portalId);
        await hybridCache.SetAsync(key, quota, _shortCacheExpiration);

        return quota;
    }

    public async Task<DocsCloudUsage> GetTenantUsageAsync(string portalId, bool refresh = false)
    {
        EnsureConfigured();

        var key = GetTenantUsageCacheKey(portalId);

        var usage = refresh ? null : await GetFromCache<DocsCloudUsage>(key);
        if (usage != null)
        {
            return usage;
        }

        usage = await docsCloudApi.GetTenantUsageAsync(portalId);
        await hybridCache.SetAsync(key, usage, _shortCacheExpiration);

        return usage;
    }

    /// <summary>
    /// Drops the cached tenant so the next read reflects a just-changed subscription (e.g. a started trial or a
    /// Docs Connect/Docs Connect Dev Pack purchase).
    /// </summary>
    public async Task ClearCacheAsync(string portalId)
    {
        await hybridCache.RemoveAsync(GetTenantCacheKey(portalId));
        await hybridCache.RemoveAsync(GetTenantInfoCacheKey(portalId));
        await hybridCache.RemoveAsync(GetTenantConfigCacheKey(portalId));
        await hybridCache.RemoveAsync(GetTenantQuotaCacheKey(portalId));
        await hybridCache.RemoveAsync(GetTenantUsageCacheKey(portalId));
    }

    private static string GetTenantCacheKey(string portalId) => $"docscloud:{portalId}:tenant";
    private static string GetTenantInfoCacheKey(string portalId) => $"docscloud:{portalId}:tenant:info";
    private static string GetTenantConfigCacheKey(string portalId) => $"docscloud:{portalId}:tenant:config";
    private static string GetTenantQuotaCacheKey(string portalId) => $"docscloud:{portalId}:tenant:quota";
    private static string GetTenantUsageCacheKey(string portalId) => $"docscloud:{portalId}:tenant:usage";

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

    private void EnsureConfigured()
    {
        if (!Configured)
        {
            throw new DocsCloudNotConfiguredException();
        }
    }
}

/// <summary>
/// Represents a Docs Connect tenant of a portal.
/// </summary>
public class DocsCloudTenant
{
    /// <summary>
    /// The external ID of the dedicated resource the tenant is hosted on.
    /// </summary>
    /// <example>12345</example>
    public int DedicatedResourceExId { get; init; }

    /// <summary>
    /// The tenant alias.
    /// </summary>
    /// <example>my-portal</example>
    public string Alias { get; init; }

    /// <summary>
    /// The tenant name.
    /// </summary>
    /// <example>My Portal</example>
    public string Name { get; init; }

    /// <summary>
    /// The date and time when the tenant was last modified.
    /// </summary>
    /// <example>2024-01-15T10:30:00Z</example>
    public DateTime ModifiedDate { get; init; }

    /// <summary>
    /// The customer ID.
    /// </summary>
    /// <example>CustomerId</example>
    public string CustomerId { get; init; }

    /// <summary>
    /// The customer name.
    /// </summary>
    /// <example>CustomerName</example>
    public string CustomerName { get; init; }

    /// <summary>
    /// The date and time when the tenant subscription ends.
    /// </summary>
    /// <example>2024-01-15T10:30:00Z</example>
    public DateTime EndDate { get; init; }

    /// <summary>
    /// The resource type.
    /// </summary>
    /// <example>1</example>
    public int ResourceType { get; init; }

    /// <summary>
    /// Whether the tenant is active (the end date is in the future).
    /// </summary>
    /// <example>false</example>
    public bool IsActive { get; init; }

    /// <summary>
    /// The tenant address.
    /// </summary>
    /// <example>https://my-portal.onlyoffice.com</example>
    public string Address { get; init; }

    /// <summary>
    /// The tenant payment information.
    /// </summary>
    public DocsCloudPayment Payment { get; init; }

    public bool IsDefault()
    {
        return Alias == null || Address == null;
    }
}

/// <summary>
/// Represents the payment information of a Docs Connect tenant.
/// </summary>
public class DocsCloudPayment
{
    /// <summary>
    /// The cart ID.
    /// </summary>
    /// <example>CartId</example>
    public string CartId { get; init; }

    /// <summary>
    /// The product ID.
    /// </summary>
    /// <example>12345</example>
    public int ProductId { get; init; }

    /// <summary>
    /// The payment status.
    /// </summary>
    /// <example>1</example>
    public int Status { get; init; }

    /// <summary>
    /// The interval unit.
    /// </summary>
    /// <example>1</example>
    public int IntervalUnit { get; init; }

    /// <summary>
    /// Whether the payment interval is yearly.
    /// </summary>
    /// <example>false</example>
    public bool IsYear { get; init; }

    /// <summary>
    /// Whether the payment is prepaid.
    /// </summary>
    /// <example>false</example>
    public bool IsPrepaid { get; init; }

    /// <summary>
    /// The quantity.
    /// </summary>
    /// <example>10</example>
    public int Quantity { get; init; }

    /// <summary>
    /// The three-character ISO 4217 currency symbol of the payment.
    /// </summary>
    /// <example>USD</example>
    public string Currency { get; init; }
}

/// <summary>
/// Represents the configuration of a Docs Connect tenant.
/// </summary>
public class DocsCloudConfig
{
    /// <summary>
    /// The tenant name.
    /// </summary>
    /// <example>My Portal</example>
    [StringLength(255)]
    public string TenantName { get; init; }

    /// <summary>
    /// The security configuration.
    /// </summary>
    public DocsCloudSecurityConfig Security { get; init; }

    /// <summary>
    /// The server configuration.
    /// </summary>
    public DocsCloudServerConfig Server { get; init; }

    /// <summary>
    /// The WOPI configuration.
    /// </summary>
    public DocsCloudWopiConfig Wopi { get; set; }

    /// <summary>
    /// The IP filter configuration.
    /// </summary>
    public DocsCloudIpFilterConfig IpFilter { get; set; }

    /// <summary>
    /// The file conversion limits.
    /// </summary>
    public DocsCloudConverterConfig Converter { get; init; }
}

/// <summary>
/// Represents the security configuration of a Docs Connect tenant.
/// </summary>
public class DocsCloudSecurityConfig
{
    /// <summary>
    /// The security secret.
    /// </summary>
    /// <example>abc123</example>
    [StringLength(255)]
    public string Secret { get; init; }

    /// <summary>
    /// The security header name.
    /// </summary>
    /// <example>Authorization</example>
    [StringLength(255)]
    public string Header { get; init; }
}

/// <summary>
/// Represents the server configuration of a Docs Connect tenant.
/// </summary>
public class DocsCloudServerConfig
{
    /// <summary>
    /// Whether anonymous access is supported.
    /// </summary>
    /// <example>false</example>
    public bool IsAnonymousSupport { get; init; }

    /// <summary>
    /// The maximum file size in bytes.
    /// </summary>
    /// <example>104857600</example>
    // The operand type must match the property: the int overload of Range converts the value with Convert.ToInt32,
    // which overflows (rather than reporting a validation error) on anything above int.MaxValue.
    [Range(typeof(long), "0", "209715200")]
    public long FileSizeLimit { get; init; }
}

/// <summary>
/// Represents the WOPI configuration of a Docs Connect tenant.
/// </summary>
public class DocsCloudWopiConfig
{
    /// <summary>
    /// Whether WOPI is enabled.
    /// </summary>
    /// <example>false</example>
    public bool Enable { get; init; }
}

/// <summary>
/// Represents the IP filter configuration of a Docs Connect tenant.
/// </summary>
public class DocsCloudIpFilterConfig
{
    /// <summary>
    /// The IP filter rules.
    /// </summary>
    /// <example>[{"address": "127.0.0.1", "allowed": true}]</example>
    public List<DocsCloudIpFilterRule> Rules { get; set; }
}

/// <summary>
/// Represents the IP filter rule of a Docs Connect tenant.
/// </summary>
public class DocsCloudIpFilterRule
{
    /// <summary>
    /// The IP address.
    /// </summary>
    /// <example>127.0.0.1</example>
    // A length cap only: the field also carries ranges and CIDR notation, so the format is DocsCloud's to judge.
    [StringLength(255)]
    public string Address { get; init; }

    /// <summary>
    /// Whether the IP address is allowed.
    /// </summary>
    /// <example>true</example>
    public bool Allowed { get; init; }
}

/// <summary>
/// Represents the file conversion limits of a Docs Connect tenant.
/// </summary>
public class DocsCloudConverterConfig
{
    /// <summary>
    /// The size, in bytes, of the largest file the editor downloads to open or convert.
    /// </summary>
    /// <example>209715200</example>
    public long? MaxDownloadBytes { get; init; }

    /// <summary>
    /// The limits on the unpacked size of an Office Open XML file, by kind of file.
    /// </summary>
    public DocsCloudInputLimitsConfig InputLimits { get; init; }
}

/// <summary>
/// Represents the limits on the unpacked size of a file that a Docs Connect tenant opens, by kind of file.
/// </summary>
public class DocsCloudInputLimitsConfig
{
    /// <summary>
    /// The largest unpacked size, in bytes, of a text document (docx and its variants). An Office file is a compressed archive, so this is more than the size of the file itself.
    /// </summary>
    /// <example>104857600</example>
    public long? Document { get; init; }

    /// <summary>
    /// The largest unpacked size, in bytes, of a spreadsheet (xlsx and its variants). An Office file is a compressed archive, so this is more than the size of the file itself.
    /// </summary>
    /// <example>524288000</example>
    public long? Spreadsheet { get; init; }

    /// <summary>
    /// The largest unpacked size, in bytes, of a presentation (pptx and its variants). An Office file is a compressed archive, so this is more than the size of the file itself.
    /// </summary>
    /// <example>104857600</example>
    public long? Presentation { get; init; }

    /// <summary>
    /// The largest unpacked size, in bytes, of a diagram (vsdx and its variants). An Office file is a compressed archive, so this is more than the size of the file itself.
    /// </summary>
    /// <example>104857600</example>
    public long? Diagram { get; init; }
}

/// <summary>
/// Represents the usage statistics of a Docs Connect tenant.
/// </summary>
public class DocsCloudUsage
{
    /// <summary>
    /// The date and time the usage statistics are counted from.
    /// </summary>
    /// <example>2024-01-15T10:30:00Z</example>
    public DateTime Since { get; init; }

    /// <summary>
    /// The number of active users.
    /// </summary>
    /// <example>10</example>
    public int ActiveCount { get; init; }
}

/// <summary>
/// Represents the license and server information of a Docs Connect tenant, with usage statistics for the current period.
/// </summary>
public class DocsCloudTenantInfo
{
    /// <summary>
    /// The license information.
    /// </summary>
    public DocsCloudLicenseInfo License { get; init; }

    /// <summary>
    /// The Docs Connect server information.
    /// </summary>
    public DocsCloudServerInfo Server { get; init; }

    /// <summary>
    /// The user limits of the license.
    /// </summary>
    public DocsCloudUsersLimit UsersLimit { get; init; }

    /// <summary>
    /// The usage statistics for the current period.
    /// </summary>
    public DocsCloudStats Stats { get; init; }
}

/// <summary>
/// Represents the license information of a Docs Connect tenant.
/// </summary>
public class DocsCloudLicenseInfo
{
    /// <summary>
    /// The date and time until which the license is valid.
    /// </summary>
    /// <example>2024-01-15T10:30:00Z</example>
    public DateTime Valid { get; init; }

    /// <summary>
    /// Whether the license is a trial.
    /// </summary>
    /// <example>false</example>
    public bool Trial { get; set; }

    /// <summary>
    /// The license build date.
    /// </summary>
    /// <example>2024-01-15T10:30:00Z</example>
    public DateTime BuildDate { get; init; }
}

/// <summary>
/// Represents the Docs Connect server information.
/// </summary>
public class DocsCloudServerInfo
{
    /// <summary>
    /// The server version.
    /// </summary>
    /// <example>8.0.0</example>
    public string Version { get; init; }

    /// <summary>
    /// The server package type ("Open Source", "Enterprise Edition" or "Developer Edition").
    /// </summary>
    /// <example>Enterprise Edition</example>
    public string PackageType { get; init; }

    /// <summary>
    /// The server build date.
    /// </summary>
    /// <example>2024-01-15T10:30:00Z</example>
    public DateTime Date { get; init; }
}

/// <summary>
/// Represents the user limits of a Docs Connect license.
/// </summary>
public class DocsCloudUsersLimit
{
    /// <summary>
    /// The maximum number of users who can edit documents.
    /// </summary>
    /// <example>100</example>
    public int Edit { get; init; }

    /// <summary>
    /// The maximum number of users who can view documents.
    /// </summary>
    /// <example>100</example>
    public int View { get; init; }
}

/// <summary>
/// Represents the usage statistics of a Docs Connect tenant for the current period.
/// </summary>
public class DocsCloudStats
{
    /// <summary>
    /// The length of the statistics period in days.
    /// </summary>
    /// <example>30</example>
    public int PeriodDay { get; init; }

    /// <summary>
    /// The statistics for editor users.
    /// </summary>
    public DocsCloudUserStats Editor { get; init; }

    /// <summary>
    /// The statistics for viewer users.
    /// </summary>
    public DocsCloudUserStats Viewer { get; init; }
}

/// <summary>
/// Represents the usage statistics of a single Docs Connect user category (editor or viewer).
/// </summary>
public class DocsCloudUserStats
{
    /// <summary>
    /// The number of active users.
    /// </summary>
    /// <example>10</example>
    public int Active { get; init; }

    /// <summary>
    /// The number of internal users.
    /// </summary>
    /// <example>8</example>
    public int Internal { get; init; }

    /// <summary>
    /// The number of external users.
    /// </summary>
    /// <example>2</example>
    public int External { get; init; }

    /// <summary>
    /// The number of remaining users before the limit is reached.
    /// </summary>
    /// <example>90</example>
    public int Remaining { get; init; }

    /// <summary>
    /// Whether the number of remaining users is critically low.
    /// </summary>
    /// <example>false</example>
    public bool CriticalRemaining { get; init; }
}

/// <summary>
/// Represents the current user quota of a Docs Connect tenant.
/// </summary>
public class DocsCloudQuota
{
    /// <summary>
    /// The editor users.
    /// </summary>
    /// <example>[{"userid": "00000000-0000-0000-0000-000000000000", "expire": "2024-01-15T10:30:00Z"}]</example>
    public List<DocsCloudQuotaUser> Users { get; init; }

    /// <summary>
    /// The viewer users.
    /// </summary>
    /// <example>[{"userid": "00000000-0000-0000-0000-000000000000", "expire": "2024-01-15T10:30:00Z"}]</example>
    public List<DocsCloudQuotaUser> UsersView { get; init; }
}

/// <summary>
/// Represents a single user entry of a Docs Connect quota.
/// </summary>
public class DocsCloudQuotaUser
{
    /// <summary>
    /// The user ID.
    /// </summary>
    /// <example>00000000-0000-0000-0000-000000000000</example>
    public string UserId { get; init; }

    /// <summary>
    /// The expiration date of the user.
    /// </summary>
    /// <example>2024-01-15T10:30:00Z</example>
    public string Expire { get; init; }
}

public static class DocsCloudHttpClientExtension
{
    /// <summary>How the service is named in the exceptions of its client.</summary>
    internal const string ServiceName = "DocsCloud";

    private const string ResiliencePipelineName = "docsCloudResiliencePipeline";

    /// <summary>How <see cref="PaymentServiceOperation"/> names <see cref="IDocsCloudApi.UpdateTenantConfigAsync"/>.</summary>
    private const string UpdateTenantConfigOperation = "PUT /tenant/config";

    public static void AddDocsCloudHttpClient(this IServiceCollection services, IConfiguration configuration)
    {
        var docsCloudSettingsSection = configuration.GetSection("core:docscloud");
        var docsCloudSettings = docsCloudSettingsSection.Get<DocsCloudConfiguration>();
        services.Configure<DocsCloudConfiguration>(docsCloudSettingsSection);

        services.AddTransient<DocsCloudAuthHandler>();

        services
            .AddRefitGeneratedClient<IDocsCloudApi>(new RefitSettings
            {
                ContentSerializer = new SystemTextJsonContentSerializer(new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
                }),
                ExceptionFactory = CreateExceptionAsync,
                TransportExceptionFactory = CreateTransportException,
                DeserializationExceptionFactory = CreateDeserializationExceptionAsync
            })
            .ConfigureHttpClient((sp, client) =>
            {
                var url = docsCloudSettings?.Url;

                if (!string.IsNullOrEmpty(url))
                {
                    client.BaseAddress = new Uri(url);
                }

                client.Timeout = TimeSpan.FromMilliseconds(60000);
            })
            .AddHttpMessageHandler<DocsCloudAuthHandler>()
            .SetHandlerLifetime(TimeSpan.FromMinutes(5))
            .AddResilienceHandler(ResiliencePipelineName, builder =>
            {
                builder.AddRetry(new RetryStrategyOptions<HttpResponseMessage>
                {
                    MaxRetryAttempts = 2,
                    Delay = TimeSpan.FromSeconds(1),
                    BackoffType = DelayBackoffType.Exponential,
                    ShouldHandle = args =>
                    {
                        // Retry only idempotent GET requests on a non-success response. POST is never retried to avoid
                        // duplicating mutations (e.g. tenant config updates). Definitive client errors (not found,
                        // forbidden, bad request) won't change on retry, so they are not retried either.
                        var response = args.Outcome.Result;
                        if (response is null || response.IsSuccessStatusCode || response.RequestMessage?.Method != HttpMethod.Get)
                        {
                            return ValueTask.FromResult(false);
                        }

                        var retry = response.StatusCode is not (HttpStatusCode.NotFound or HttpStatusCode.Forbidden or HttpStatusCode.BadRequest);

                        return ValueTask.FromResult(retry);
                    }
                });
            });
    }

    // An answer that is not the JSON the call expects (a proxy's HTML page, a changed contract) is no refusal of the
    // service, so it leaves the DocsCloudException hierarchy the callers handle as one - see PaymentServiceContractException.
    private static ValueTask<Exception> CreateDeserializationExceptionAsync(HttpResponseMessage response, Exception exception)
    {
        return PaymentServiceContractException.FromResponse(ServiceName, response, exception);
    }

    // ExceptionFactory only sees HTTP responses. A transport failure (DNS, connect, TLS, timeout) would otherwise
    // surface as Refit.ApiRequestException and escape the DocsCloudException hierarchy the callers catch.
    private static Exception CreateTransportException(HttpRequestMessage request, Exception exception, CancellationToken cancellationToken)
    {
        // A caller-requested cancellation is not a service failure - let it propagate unchanged.
        if (exception is OperationCanceledException && cancellationToken.IsCancellationRequested)
        {
            return exception;
        }

        // The route template, not the address: the address names the internal host and the portal key, and the message
        // reaches the logs and the client of the API. What went wrong stays in the inner exception.
        return new DocsCloudException($"DocsCloud request {PaymentServiceOperation.Of(request)} failed", exception) { ServiceFailed = true };
    }
    // Maps non-success responses to the domain exceptions the callers expect (resource not found, authorization
    // failed, a refused tenant configuration), and wraps any other failure into DocsCloudException with the status
    // code and response body.
    private static async ValueTask<Exception> CreateExceptionAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
        {
            return null;
        }

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return new DocsCloudNotFoundException();
        }

        if (response.StatusCode == HttpStatusCode.Forbidden)
        {
            return new DocsCloudForbiddenException();
        }

        var content = await response.Content.ReadAsStringAsync();

        // The configuration carries values the portal admin chose, and some of their bounds are settings of DocsCloud
        // (the maximum of a converter limit), so its 400 to the update explains a mistake of the caller. Elsewhere a
        // 400 answers a request of ours and stays a plain failure.
        if (response.StatusCode == HttpStatusCode.BadRequest && PaymentServiceOperation.Of(response.RequestMessage) == UpdateTenantConfigOperation)
        {
            // The whole answer goes into the inner exception: the API logs its message and does not show it.
            return DocsCloudBadRequestException.Of(
                content,
                response.Content.Headers.ContentType?.MediaType,
                new DocsCloudException($"DocsCloud request failed with status code {response.StatusCode} {content}"));
        }

        // A server error is a failure of DocsCloud itself; any other status answers a request of ours.
        return new DocsCloudException($"DocsCloud request failed with status code {response.StatusCode} {content}")
        {
            ServiceFailed = (int)response.StatusCode >= 500
        };
    }
}

public class DocsCloudException : Exception
{
    public DocsCloudException(string message) : base(message)
    {
    }

    public DocsCloudException(string message, Exception inner) : base(message, inner)
    {
    }

    /// <summary>
    /// The service gave no answer (no connection, TLS, timeout) or answered with a server error: the failure is on the
    /// side of DocsCloud, not of the request, and the API reports it as 502. False for every other failure.
    /// </summary>
    public bool ServiceFailed { get; init; }
}

public class DocsCloudNotConfiguredException(string message = "DocsCloud service is not configured") : DocsCloudException(message);

public class DocsCloudNotFoundException(string message = "DocsCloud resource not found") : DocsCloudException(message);

public class DocsCloudForbiddenException(string message = "DocsCloud authorization failed") : DocsCloudException(message);

/// <summary>
/// DocsCloud refused the tenant configuration as invalid; the API reports it as 400, with the answer of DocsCloud in
/// the message when that answer is plain text.
/// </summary>
public class DocsCloudBadRequestException(string message, Exception inner = null) : DocsCloudException(message, inner)
{
    /// <summary>The answer of DocsCloud is shown to the caller, so no more of it than this many characters.</summary>
    internal const int MaxAnswerLength = 512;

    private const string PlainText = "text/plain";

    /// <summary>
    /// Whether the message carries the reason DocsCloud gave. Without one the answer was not the text DocsCloud writes
    /// for a refused value, so the request itself may be what it could not read.
    /// </summary>
    public bool HasReason { get; private init; }

    internal static DocsCloudBadRequestException Of(string answer, string mediaType, Exception inner)
    {
        answer = answer?.Trim() ?? "";

        // DocsCloud names a refused value in a text/plain body, and such a body is taken for its reason. An answer of
        // another type, or one that starts like JSON or markup, can be the problem details of a request it could not
        // bind or a page of a proxy, which name types and hosts, so it is not passed on.
        if (!string.Equals(mediaType, PlainText, StringComparison.OrdinalIgnoreCase)
            || answer.Length == 0
            || answer[0] is '{' or '[' or '<' or '"')
        {
            return new DocsCloudBadRequestException("Docs Connect refused the configuration", inner);
        }

        if (answer.Length > MaxAnswerLength)
        {
            answer = answer[..MaxAnswerLength];
        }

        return new DocsCloudBadRequestException($"Docs Connect refused the configuration: {answer}", inner) { HasReason = true };
    }
}
