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

namespace ASC.Web.Api.Tests.Tests._08_OAuth2;

/// <summary>
/// Shared plumbing for the identity (OAuth2) suites. The identity service authenticates a request
/// by the <c>x-signature</c> JWT that Web.Api issues at <c>GET /api/2.0/security/oauth2/token</c>
/// for the signed-in user — the identity side's own tests pass it as a cookie, the TS suite as a
/// header, so <see cref="ApplySignatureAsync"/> sets both on <c>_identityClient</c> and on the client of the
/// authorization flow, whose oauth2/* endpoints read the same signature.
/// </summary>
public abstract class OAuth2TestBase(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    /// <summary>A minimal valid PNG data URI — the identity service validates the logo format.</summary>
    protected const string OAuthLogo =
        "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";

    /// <summary>
    /// Signs <paramref name="user"/> (the owner when null) in on <c>_webApiClient</c> and returns
    /// the identity signature JWT issued for them.
    /// </summary>
    protected async Task<string> GetSignatureAsync(User? user = null)
    {
        await _webApiClient.Authenticate(user ?? Owner);

        return (await _oauth2Api.GenerateJwtTokenAsync(TestContext.Current.CancellationToken)).Response;
    }

    /// <summary>
    /// Puts the caller's signature JWT onto <c>_identityClient</c> — as the <c>x-signature</c>
    /// header and as the same-named cookie — so every typed identity call after this acts as
    /// <paramref name="user"/> (the owner when null).
    /// </summary>
    protected async Task ApplySignatureAsync(User? user = null)
    {
        ApplySignature(await GetSignatureAsync(user));
    }

    /// <summary>
    /// Applies a raw signature value, as the header, the cookie or both; pass null to strip the identity auth entirely.
    /// </summary>
    protected void ApplySignature(string? signature, bool inHeader = true, bool inCookie = true)
    {
        SetSignature(_identityClient, signature, inHeader, inCookie);
        SetSignature(FlowClient, signature, inHeader, inCookie);
    }

    private static void SetSignature(HttpClient client, string? signature, bool inHeader, bool inCookie)
    {
        client.DefaultRequestHeaders.Remove("x-signature");
        client.DefaultRequestHeaders.Remove("Cookie");

        if (signature is null)
        {
            return;
        }

        if (inHeader)
        {
            client.DefaultRequestHeaders.TryAddWithoutValidation("x-signature", signature);
        }

        if (inCookie)
        {
            client.DefaultRequestHeaders.TryAddWithoutValidation("Cookie", $"x-signature={signature}");
        }
    }

    /// <summary>
    /// Creates an OAuth2 client as the identity the current signature belongs to and returns its id —
    /// the shared Arrange step, mirroring the TS suite's <c>createOAuthClient</c> helper.
    /// </summary>
    protected async Task<string> CreateOAuthClientAsync(string name = "Autotest OAuth Client")
    {
        var response = await _clientManagementApi.CreateClientAsync(
            NewClientRequest(name), TestContext.Current.CancellationToken);

        return response.ClientId;
    }

    /// <summary>A valid create-client payload with the TS suite's default field values.</summary>
    protected static CreateClientRequest NewClientRequest(string name = "Autotest OAuth Client")
    {
        return new CreateClientRequest(
            name: name,
            logo: OAuthLogo,
            websiteUrl: "https://example.com",
            termsUrl: "https://example.com/terms",
            policyUrl: "https://example.com/policy",
            redirectUris: [RedirectUri],
            allowedOrigins: ["https://example.com"],
            logoutRedirectUri: "https://example.com/logout",
            scopes: [DefaultScope]);
    }

    /// <summary>The redirect address <see cref="NewClientRequest"/> registers.</summary>
    protected const string RedirectUri = "https://example.com/callback";

    /// <summary>The scope <see cref="NewClientRequest"/> registers.</summary>
    protected const string DefaultScope = "accounts.self:read";

    /// <summary>The identity service's oauth2/* endpoints; a redirect is returned, not followed.</summary>
    protected HttpClient FlowClient => Clients.IdentityFlowHttpClient;

    protected DocSpace.API.SDK.Api.OAuth20.AuthorizationApi FlowApi => Clients.OAuth2FlowApi;

    /// <summary>A client the owner registers for <paramref name="scopes"/> (<see cref="DefaultScope"/> without any), with its secret.</summary>
    protected async Task<ClientResponse> CreateFlowClientAsync(params string[] scopes)
    {
        await ApplySignatureAsync(Owner);
        var request = NewClientRequest();

        if (scopes.Length > 0)
        {
            request.Scopes = [.. scopes];
        }

        return await _clientManagementApi.CreateClientAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>Starts the authorization code flow as the signed caller.</summary>
    protected async Task<ApiResponse<object>> AuthorizeAsync(string clientId, string scope = DefaultScope)
    {
        return await FlowApi.AuthorizeOAuthWithHttpInfoAsync("code", clientId, RedirectUri, scope, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Agrees to <paramref name="scopes"/> as the consent page does. The typed call sends one <c>scope</c> field; the page
    /// sends one per scope, so several go through a raw form.
    /// </summary>
    protected async Task<(HttpStatusCode Status, string Location)> ConsentAsync(string clientId, string state, params string[] scopes)
    {
        if (scopes.Length <= 1)
        {
            var response = await FlowApi.SubmitConsentWithHttpInfoAsync(clientId, state, scopes.Length == 0 ? DefaultScope : scopes[0], TestContext.Current.CancellationToken);

            return (response.StatusCode, LocationOf(response));
        }

        using var form = new MultipartFormDataContent { { new StringContent(clientId), "client_id" }, { new StringContent(state), "state" } };
        foreach (var scope in scopes)
        {
            form.Add(new StringContent(scope), "scope");
        }

        using var raw = await FlowClient.PostAsync("oauth2/authorize", form, TestContext.Current.CancellationToken);

        return (raw.StatusCode, raw.Headers.Location?.OriginalString ?? "");
    }

    /// <summary>A code of <paramref name="clientId"/> for the signed caller, through the consent page.</summary>
    protected async Task<string> CodeAsync(string clientId, params string[] scopes)
    {
        var started = await AuthorizeAsync(clientId, scopes.Length == 0 ? DefaultScope : string.Join(' ', scopes));
        var (_, location) = await ConsentAsync(clientId, ClientStateOf(started), scopes);

        return QueryOf(location)["code"] ?? throw new InvalidOperationException($"The consent did not give a code: {location}");
    }

    /// <summary>The tokens of a code exchange for the signed caller.</summary>
    protected async Task<ExchangeToken200Response> TokensAsync(ClientResponse client, params string[] scopes)
    {
        var code = await CodeAsync(client.ClientId, scopes);

        return await FlowApi.ExchangeTokenAsync("authorization_code", code, RedirectUri, client.ClientId, client.ClientSecret, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// A raw token request, for the grants the typed <c>ExchangeToken</c> cannot send: it has no <c>refresh_token</c> and no
    /// <c>scope</c> parameter, an SDK defect.
    /// </summary>
    protected async Task<HttpResponseMessage> TokenAsync(Dictionary<string, string> fields, HttpClient? client = null)
    {
        using var content = new FormUrlEncodedContent(fields);

        return await (client ?? FlowClient).PostAsync("oauth2/token", content, TestContext.Current.CancellationToken);
    }

    protected static Dictionary<string, string> RefreshGrant(ClientResponse client, string refreshToken)
    {
        return new() { ["grant_type"] = "refresh_token", ["refresh_token"] = refreshToken, ["client_id"] = client.ClientId, ["client_secret"] = client.ClientSecret };
    }

    protected static async Task<JsonElement> JsonOf(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var json = JsonDocument.Parse(body);

        return json.RootElement.Clone();
    }

    protected static string LocationOf(ApiResponse<object> response)
    {
        return response.Headers.TryGetValue("Location", out var values) ? values.Single() : "";
    }

    protected static NameValueCollection QueryOf(string location)
    {
        return HttpUtility.ParseQueryString(new Uri(location).Query);
    }

    /// <summary>The <c>client_state</c> cookie the authorization request sets for the consent page.</summary>
    protected static string ClientStateOf(ApiResponse<object> response)
    {
        var cookies = response.Headers.TryGetValue("Set-Cookie", out var values) ? values : [];
        var cookie = cookies.SelectMany(v => v.Split("client_state=").Skip(1)).FirstOrDefault()
            ?? throw new InvalidOperationException("The authorization request set no client_state cookie.");

        return cookie.Split(';')[0];
    }

    /// <summary>Signs the owner in and returns the address of the portal their signature names.</summary>
    protected async Task<string> SignInAsync()
    {
        var signature = await GetSignatureAsync(Owner);
        ApplySignature(signature);

        return PayloadOf(signature).GetProperty("tenant_url").GetString()!;
    }

    /// <summary>The one audience of a token, written as a string or as an array of one.</summary>
    protected static string? AudienceOf(JsonElement claims)
    {
        var audience = claims.GetProperty("aud");

        return audience.ValueKind == JsonValueKind.Array ? audience.EnumerateArray().Single().GetString() : audience.GetString();
    }

    /// <summary>The claims of a JWT, read without checking its signature.</summary>
    protected static JsonElement PayloadOf(string jwt)
    {
        return JwtPart(jwt, 1);
    }

    protected static JsonElement HeaderOf(string jwt)
    {
        return JwtPart(jwt, 0);
    }

    private static JsonElement JwtPart(string jwt, int index)
    {
        var part = jwt.Split('.')[index].Replace('-', '+').Replace('_', '/');
        part = part.PadRight(part.Length + (4 - part.Length % 4) % 4, '=');
        using var json = JsonDocument.Parse(Convert.FromBase64String(part));

        return json.RootElement.Clone();
    }
}
