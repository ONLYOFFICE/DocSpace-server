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

namespace ASC.AI.Core.WebSearch;

/// <summary>
/// Reads the full text of a web page through the web-search provider of the current portal, as the current user, by
/// the internal route of the AI chat service, <c>POST {ai:chat:url}/internal/web-search/crawl</c>.
/// </summary>
/// <remarks>
/// <para>
/// The AI chat service owns the providers (Exa, ONLYOFFICE), their keys and the billing metadata; this client only
/// carries the call. The user is presented by an auth cookie made for them and sent in <c>Authorization</c>, which
/// the AI chat service forwards to the AI service. That service finds the portal by the <c>Origin</c> and
/// <c>X-Forwarded-Host</c> of the portal's own address, as it does for a browser behind the router.
/// </para>
/// <para>
/// Every answer of the service is a <see cref="WebCrawlResult"/>; an answer that is neither a result nor a refusal
/// the route documents (a timeout, a dropped connection, another status, a body that does not parse) is
/// <see cref="WebCrawlResult.Unavailable"/>, never a refusal. The call throws only when its token is cancelled, or
/// when the portal's cookie settings or address cannot be read before the request.
/// </para>
/// </remarks>
[Scope]
public class WebCrawlClient(
    IHttpClientFactory httpClientFactory,
    AiChatServiceAddress serviceAddress,
    TenantManager tenantManager,
    AuthContext authContext,
    CookieStorage cookieStorage,
    BaseCommonLinkUtility commonLinkUtility)
{
    /// <summary>The standard client without cookies: one handler serves every portal of the process.</summary>
    public const string HttpClientName = "customHttpClientNoCookie";

    /// <summary>The route, relative to <c>ai:chat:url</c>.</summary>
    public const string CrawlPath = "internal/web-search/crawl";

    /// <summary>The largest answer read, in bytes; a longer one is <see cref="WebCrawlResult.Unavailable"/>.</summary>
    public const int MaxResponseBytes = 16 * 1024 * 1024;

    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>
    /// The pages the provider read for <paramref name="url"/>, or why there are none. The address is not checked here:
    /// the AI chat service refuses one it does not take with 400, <see cref="WebCrawlResult.Invalid"/>.
    /// </summary>
    /// <param name="url">The address of the page.</param>
    /// <param name="source">What the request is charged to in the ONLYOFFICE billing; none when null.</param>
    /// <param name="cancellationToken">Cancels the call; its cancellation is the one failure that throws.</param>
    public async Task<WebCrawlResult> CrawlAsync(string url, WebCrawlSource? source = null, CancellationToken cancellationToken = default)
    {
        if (serviceAddress.Url is null)
        {
            return new WebCrawlResult.Unavailable($"{AiChatServiceAddress.ConfigurationKey} is not set");
        }

        var tenant = tenantManager.GetCurrentTenant(throwIfNotFound: false);
        var account = authContext.CurrentAccount;

        if (tenant is null || !account.IsAuthenticated)
        {
            return new WebCrawlResult.Forbidden();
        }

        var cookie = await cookieStorage.EncryptCookieAsync(tenant.Id, account.ID, 0);
        var portal = new Uri(commonLinkUtility.ServerRootPath);

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(serviceAddress.Url, CrawlPath));
        request.Headers.TryAddWithoutValidation("Authorization", cookie);
        request.Headers.TryAddWithoutValidation("Origin", portal.GetLeftPart(UriPartial.Authority));
        request.Headers.TryAddWithoutValidation("X-Forwarded-Host", portal.Authority);
        request.Headers.TryAddWithoutValidation("X-Forwarded-Proto", portal.Scheme);
        request.Content = JsonContent.Create(new CrawlRequest(url, source), options: _options);

        using var client = httpClientFactory.CreateClient(HttpClientName);
        client.MaxResponseContentBufferSize = MaxResponseBytes;

        try
        {
            using var response = await client.SendAsync(request, cancellationToken);

            return await InterpretAsync(response, cancellationToken);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            return new WebCrawlResult.Unavailable("the AI chat service did not answer in time", exception);
        }
        catch (HttpRequestException exception)
        {
            return new WebCrawlResult.Unavailable("the AI chat service could not be reached or its answer could not be read", exception);
        }
    }

    private static async Task<WebCrawlResult> InterpretAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var status = response.StatusCode;

        switch (status)
        {
            case HttpStatusCode.OK:
                return await ReadAsync<CrawlResponse>(response.Content, cancellationToken) is { Data: { } data }
                    ? new WebCrawlResult.Ok([.. data.OfType<CrawlPage>().Select(page => new WebPage(page.Url, page.Title, page.Text))])
                    : Unreadable(status);
            case HttpStatusCode.BadRequest:
                return new WebCrawlResult.Invalid();
            case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden:
                return new WebCrawlResult.Forbidden();
            case HttpStatusCode.Conflict:
                return new WebCrawlResult.NotConfigured();
            case HttpStatusCode.BadGateway:
                return await ReadAsync<ProviderFailure>(response.Content, cancellationToken) is { } failure && ErrorText(failure.Error) is { } error
                    ? new WebCrawlResult.ProviderFailed(error, failure.Message)
                    : Unreadable(status);
            default:
                return new WebCrawlResult.Unavailable($"the AI chat service answered {(int)status}");
        }
    }

    private static string? ErrorText(JsonElement error)
    {
        return error.ValueKind switch
        {
            JsonValueKind.String => error.GetString(),
            JsonValueKind.Number => error.GetRawText(),
            _ => null
        };
    }

    private static WebCrawlResult.Unavailable Unreadable(HttpStatusCode status)
    {
        return new WebCrawlResult.Unavailable($"the answer {(int)status} of the AI chat service could not be read");
    }

    private static async Task<T?> ReadAsync<T>(HttpContent content, CancellationToken cancellationToken) where T : class
    {
        await using var body = await content.ReadAsStreamAsync(cancellationToken);

        try
        {
            return await JsonSerializer.DeserializeAsync<T>(body, _options, cancellationToken);
        }
        catch (JsonException)
        {
            // The caller answers Unavailable for an unreadable body; the text of the body is not kept.
            return null;
        }
    }

    private sealed record CrawlRequest(string Url, WebCrawlSource? Source);

    private sealed record CrawlResponse(List<CrawlPage?>? Data);

    private sealed record CrawlPage(string? Url, string? Title, string? Text);

    private sealed record ProviderFailure(JsonElement Error, string? Message);
}

/// <summary>What a crawl is charged to in the ONLYOFFICE billing, sent as the request's metadata.</summary>
/// <param name="Id">The id of the source, such as a room.</param>
/// <param name="Type">Its kind; none when null.</param>
/// <param name="Title">Its title; none when null.</param>
public sealed record WebCrawlSource(string Id, string? Type = null, string? Title = null);

/// <summary>A page the provider read. Each field is null when the provider's answer left it out.</summary>
public sealed record WebPage(string? Url, string? Title, string? Text);

/// <summary>The outcome of <see cref="WebCrawlClient.CrawlAsync"/>.</summary>
public abstract record WebCrawlResult
{
    private WebCrawlResult()
    {
    }

    /// <summary>200: the pages the provider read, in its order; a null element of its answer is left out.</summary>
    public sealed record Ok(IReadOnlyList<WebPage> Pages) : WebCrawlResult;

    /// <summary>409: the portal has no web-search provider.</summary>
    public sealed record NotConfigured : WebCrawlResult;

    /// <summary>
    /// 401 or 403: the AI chat service or the AI service did not accept the user (AI off for the portal, a guest, a
    /// cookie of another portal); also, without a request, when there is no current portal or signed-in user to send.
    /// </summary>
    public sealed record Forbidden : WebCrawlResult;

    /// <summary>502: the provider failed; its error (text or code) and message, as the AI chat service gave them.</summary>
    public sealed record ProviderFailed(string Error, string? Message) : WebCrawlResult;

    /// <summary>400: the AI chat service refused the request body, a defect of the calling code.</summary>
    public sealed record Invalid : WebCrawlResult;

    /// <summary>
    /// The outcome is unknown: <c>ai:chat:url</c> is not set, the service could not be reached or did not answer in
    /// time, it answered another status, or its answer could not be read or was longer than
    /// <see cref="WebCrawlClient.MaxResponseBytes"/>. The caller decides whether to log the exception.
    /// </summary>
    public sealed record Unavailable(string Reason, Exception? Exception = null) : WebCrawlResult;
}
