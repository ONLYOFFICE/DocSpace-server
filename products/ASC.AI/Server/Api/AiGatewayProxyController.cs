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

namespace ASC.AI.Api;

[Scope]
[ApiEndpoint("ai")]
[ApiExplorerSettings(IgnoreApi = true)]
[AiFeature]
[DisableResponseWrapper]
[DisableFormValueModelBinding]
public class AiGatewayProxyController(
    IHttpClientFactory httpClientFactory,
    AiGateway aiGateway,
    ProfileStorageService profileStorageService,
    UserManager userManager,
    AuthContext authContext) : ControllerBase
{
    private static readonly HashSet<string> _allowedPaths =
    [
        with(StringComparer.OrdinalIgnoreCase),
        "models",
        "chat/completions",
        "images/generations",
        "images/edits",
        "search",
        "contents"
    ];

    private static readonly string[] _forwardedHeaders = ["x-session-id"];

    [HttpGet("gateway/{*path}")]
    [HttpPost("gateway/{*path}")]
    public async Task<IActionResult> ProxyRequest([FromRoute] string path)
    {
        await AssertNotGuestAsync();

        if (!IsPathAllowed(path))
        {
            return NotFound();
        }

        if (!HasValidContentType(Request))
        {
            return BadRequest();
        }

        var key = await IssueKeyAsync(() => aiGateway.GetKeyAsync(path == "models"));

        return await ForwardAsync(path, key);
    }

    [HttpGet("gateway/byok/{profileId:guid}/{*path}")]
    [HttpPost("gateway/byok/{profileId:guid}/{*path}")]
    public async Task<IActionResult> ProxyByokRequest([FromRoute] Guid profileId, [FromRoute] string path)
    {
        await AssertNotGuestAsync();

        if (!IsPathAllowed(path))
        {
            return NotFound();
        }

        if (!HasValidContentType(Request))
        {
            return BadRequest();
        }

        var credentials = await profileStorageService.ReadByokCredentialsAsync(profileId);
        var key = await IssueKeyAsync(() => aiGateway.GetByokKeyAsync(credentials.Provider, profileId, credentials.Key));

        return await ForwardAsync(path, key);
    }

    private async Task AssertNotGuestAsync()
    {
        var userType = await userManager.GetUserTypeAsync(authContext.CurrentAccount.ID);
        if (userType is EmployeeType.Guest)
        {
            throw new SecurityException();
        }
    }

    private static async Task<string> IssueKeyAsync(Func<Task<string>> issue)
    {
        try
        {
            return await issue();
        }
        catch (AiServiceDisabledException)
        {
            throw new CustomHttpException(HttpStatusCode.Forbidden, FilesCommonResource.ErrorMessage_AiServicesDisabled);
        }
    }

    private async Task<IActionResult> ForwardAsync(string path, string key)
    {
        if (path == "models" && !string.IsNullOrEmpty(key))
        {
            path = "customer/models";
        }

#pragma warning disable CA2000
        var client = httpClientFactory.CreateClient();
#pragma warning restore CA2000

        client.Timeout = Timeout.InfiniteTimeSpan;

        var baseUrl = aiGateway.Url;
        client.BaseAddress = new Uri(baseUrl.EndsWith('/') ? baseUrl : baseUrl + '/');

        var uri = path;
        if (!string.IsNullOrEmpty(Request.QueryString.Value))
        {
            uri += Request.QueryString.Value;
        }

        using var request = new HttpRequestMessage(new HttpMethod(Request.Method), uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);

        foreach (var header in _forwardedHeaders)
        {
            if (Request.Headers.TryGetValue(header, out var values))
            {
                request.Headers.TryAddWithoutValidation(header, (IEnumerable<string>)values);
            }
        }

        request.Content = CreateContent(Request);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Request.HttpContext.RequestAborted);
        cts.CancelAfter(aiGateway.ResponseTimeout);

        var upstreamResponse = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cts.Token);

        HttpContext.Response.RegisterForDispose(upstreamResponse);

        CopyStatusAndHeaders(upstreamResponse, Response);

        if (upstreamResponse.Content.Headers.ContentType?.MediaType is "text/event-stream")
        {
            cts.CancelAfter(Timeout.InfiniteTimeSpan);
        }

        await using var upstream = await upstreamResponse.Content.ReadAsStreamAsync(cts.Token);
        await upstream.CopyToAsync(Response.Body, cts.Token);
        await Response.Body.FlushAsync(cts.Token);
        await Response.CompleteAsync();

        return new EmptyResult();
    }

    /// <summary>
    /// The status, the type and the length of the gateway's answer. An answer without a <c>Content-Type</c> is relayed
    /// without one: the chat service then tells an event stream from JSON by the text, which a made-up type would prevent.
    /// </summary>
    public static void CopyStatusAndHeaders(HttpResponseMessage upstreamResponse, HttpResponse response)
    {
        response.StatusCode = (int)upstreamResponse.StatusCode;
        response.ContentType = upstreamResponse.Content.Headers.ContentType?.ToString();
        response.ContentLength = upstreamResponse.Content.Headers.ContentLength;
    }

    /// <summary>
    /// False for a request whose body has a content type that does not parse. Asked before the key of the gateway is, so
    /// that a request which cannot be sent issues none.
    /// </summary>
    public static bool HasValidContentType(HttpRequest request)
    {
        return request.ContentLength is not > 0 || MediaTypeHeaderValue.TryParse(ContentTypeOf(request), out _);
    }

    /// <summary>
    /// The body the gateway gets: the bytes of the request under its own content type, <c>application/json</c> when it
    /// names none, and nothing when the request declares no length.
    /// </summary>
    public static HttpContent? CreateContent(HttpRequest request)
    {
        if (request.ContentLength is not > 0)
        {
            return null;
        }

        var content = new StreamContent(request.Body);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse(ContentTypeOf(request));

        return content;
    }

    private static string ContentTypeOf(HttpRequest request) => request.ContentType ?? "application/json";

    /// <summary>Whether the proxy relays the path to the gateway; the others answer 404.</summary>
    public static bool IsPathAllowed(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        var normalized = path.Trim().Trim('/');

        if (normalized.Contains("..") || normalized.Contains('%'))
        {
            return false;
        }

        return _allowedPaths.Contains(normalized);
    }
}
