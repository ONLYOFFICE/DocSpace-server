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

namespace ASC.Identity.Api;

/// <summary>The authorization and token endpoints of the OAuth 2.0 flow.</summary>
[Route("oauth2")]
[AllowAnonymous]
[DisableResponseWrapper]
public class AuthorizationController(
    OpenIddictApplicationManager<OAuthApplication> applicationManager,
    AuthorizeService authorizeService) : ControllerBase
{
    /// <summary>Start an authorization</summary>
    /// <remarks>
    /// Starts the authorization code flow for a registered app. The user's browser calls it, not the app's server.
    /// Anyone can call it without signing in. A user without a signature is redirected to the portal's login page. A
    /// signed-in user without a consent to the scopes is redirected to the consent page. After a consent, the browser
    /// gets a code at the app's redirect address. A request without a scope asks for every scope of the app. The call
    /// changes data. Each granted request issues a new code, so you can repeat it. With the `X-Disable-Redirect`
    /// header, a redirect to the app's address comes as 200 with the target in `X-Redirect-URI`. The login page is
    /// still reached by a 302.
    /// </remarks>
    /// <path>oauth2/authorize</path>
    /// <requiresAuthorization>false</requiresAuthorization>
    [HttpGet("authorize")]
    [SwaggerResponse(200, "Only with the `X-Disable-Redirect` header, instead of a redirect to the app's address: the target is in the `X-Redirect-URI` header, the body is empty")]
    [SwaggerResponse(302, "To the app's redirect address with `code` and `state`, or with `error`; to the login page for the sign-in, for the consent, or with an `error` key")]
    public async Task<IActionResult> AuthorizeOAuth()
    {
        var request = HttpContext.GetOpenIddictServerRequest() ?? throw new InvalidOperationException("The authorization request was not read by OpenIddict.");
        var caller = HttpContext.Items[AuthorizeFlow.CallerItem] as SignatureCaller ?? throw new InvalidOperationException("The authorization request has no caller.");

        var application = await applicationManager.FindByClientIdAsync(request.ClientId, HttpContext.RequestAborted);
        var scopes = await authorizeService.ScopesAsync(request, application);
        var consent = await authorizeService.FindConsentAsync(caller, application, scopes);

        if (consent == null)
        {
            AuthorizeFlow.AppendCookie(Response, AuthorizeFlow.ClientStateCookie, authorizeService.ProtectRequest(Request, caller));

            return Redirect(LoginPage.Url(Request, request.ClientId));
        }

        var authorization = await authorizeService.CreateAdHocAuthorizationAsync(caller, application, scopes, HttpContext.RequestAborted);

        return SignIn(authorizeService.CreatePrincipal(caller, request.ClientId, scopes, authorization), OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    /// <summary>Submit the consent decision</summary>
    /// <remarks>
    /// Answers the consent page of an authorization request. The portal's consent page posts it, not the app. Requires
    /// the portal's signature of the user who made the request. Without it, the call redirects to the login page
    /// instead of an error. Send the `client_state` cookie value as `state` and one `scope` field per agreed scope. A
    /// form without a scope refuses the request. The app then gets `access_denied` on its redirect address. The call
    /// changes data. It stores an agreement per user and app. Later requests for the same scopes skip the consent page.
    /// You can repeat it while the consent request lasts, one hour by default. Each submission issues a new code. After
    /// that, a repeat redirects to the login page. With the `X-Disable-Redirect` header, a redirect to the app's
    /// address comes as 200 with the target in `X-Redirect-URI`.
    /// </remarks>
    /// <path>oauth2/authorize</path>
    /// <requiresAuthorization>false</requiresAuthorization>
    [HttpPost("authorize")]
    [Consumes("multipart/form-data", "application/x-www-form-urlencoded")]
    [SwaggerResponse(200, "Only with the `X-Disable-Redirect` header, instead of a redirect to the app's address: the target is in the `X-Redirect-URI` header, the body is empty")]
    [SwaggerResponse(302, "To the app's redirect address with `code` and `state`, or with `error`; to the login page with an `error` key")]
    public async Task<IActionResult> SubmitConsent([FromForm] SubmitConsentRequestDto inDto)
    {
        _ = inDto;
        var request = HttpContext.GetOpenIddictServerRequest() ?? throw new InvalidOperationException("The authorization request was not read by OpenIddict.");
        var caller = HttpContext.Items[AuthorizeFlow.CallerItem] as SignatureCaller ?? throw new InvalidOperationException("The authorization request has no caller.");
        var decision = HttpContext.Items[AuthorizeFlow.ConsentItem] as ConsentDecision ?? throw new InvalidOperationException("The authorization request has no consent decision.");

        if (decision.Scopes.IsEmpty || !decision.WithinTheRequest)
        {
            return Refuse(decision.Scopes.IsEmpty ? Errors.AccessDenied : Errors.InvalidScope);
        }

        var application = await applicationManager.FindByClientIdAsync(request.ClientId, HttpContext.RequestAborted);
        await authorizeService.StoreConsentAsync(caller, application, decision.Scopes, HttpContext.RequestAborted);
        var authorization = await authorizeService.CreateAdHocAuthorizationAsync(caller, application, decision.Scopes, HttpContext.RequestAborted);

        return SignIn(authorizeService.CreatePrincipal(caller, request.ClientId, decision.Scopes, authorization), OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    /// <summary>Exchange a grant for tokens</summary>
    /// <remarks>
    /// Issues an access token for one of three grants. With `authorization_code`, send the code and the redirect
    /// address that obtained it. With `refresh_token`, send the refresh token. The answer carries a new refresh token.
    /// By default, a refresh token lasts 60 days. With `personal_access_token`, send the scopes and the portal's
    /// signature of a user. That grant returns no refresh token. Anyone can call it without signing in. Send the app's
    /// secret with every grant. An app registered with PKCE can send the code verifier instead. Its tokens are then
    /// renewed without the secret. Tokens obtained with the secret are renewed only with it. The call changes data. Do
    /// not repeat it with the same code or refresh token. A repeated call returns 400. When the app that obtained them
    /// repeats a code or a refresh token, every token of that grant ends. A refresh token sent again less than half a
    /// second after its first use may still work. The call returns 400 for a grant that is unknown, expired, used, or
    /// not allowed. For an unknown or disabled app or a wrong secret, the call returns 401. If the region that issued
    /// the code does not answer, the call returns 502.
    /// </remarks>
    /// <path>oauth2/token</path>
    /// <requiresAuthorization>false</requiresAuthorization>
    [HttpPost("token")]
    [Consumes("application/x-www-form-urlencoded")]
    [SwaggerResponse(200, "The tokens", typeof(TokenResponseDto))]
    [SwaggerResponse(400, "The grant is not valid: `invalid_grant` for a code or refresh token that is unknown, expired or used; `invalid_request`, `invalid_scope`, `unauthorized_client`, `access_denied` otherwise")]
    [SwaggerResponse(401, "`invalid_client`: the app is unknown or disabled, or its secret does not match")]
    [SwaggerResponse(502, "The region that issued the code or the refresh token did not answer, or failed; the code is not spent")]
    public async Task<IActionResult> ExchangeToken([FromForm] ExchangeTokenRequestDto inDto)
    {
        _ = inDto;
        var request = HttpContext.GetOpenIddictServerRequest() ?? throw new InvalidOperationException("The token request was not read by OpenIddict.");

        if (request.GrantType == ClientService.PersonalAccessTokenGrant)
        {
            return await DeveloperToken(request);
        }

        var granted = await HttpContext.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        var principal = granted.Principal ?? throw new InvalidOperationException("The grant carries no principal.");
        var withoutSecret = HttpContext.Features.Get<OpenIddictServerAspNetCoreFeature>()?.Transaction?.Properties.ContainsKey(AuthorizeFlow.WithoutSecretProperty) == true;

        if (request.IsAuthorizationCodeGrantType())
        {
            principal.SetClaim(AuthorizeFlow.WithoutSecretClaim, withoutSecret ? "1" : null);
        }
        else if (withoutSecret && !principal.HasClaim(AuthorizeFlow.WithoutSecretClaim))
        {
            // Tokens obtained with the secret are renewed with the secret.
            return Refuse(Errors.InvalidClient);
        }

        return SignIn(principal, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    /// <summary>Read the user of a token</summary>
    /// <remarks>
    /// Returns what an access token says about its user. Send the token as `Authorization: Bearer`. Anyone holding the
    /// token can call it. The answer names the user, the portal, and the app the token was issued for. It also lists
    /// the granted scopes. The call is read-only. If the token is expired, revoked, or not issued here, the call
    /// returns 401. The call `POST oauth2/userinfo` gives the same answer.
    /// </remarks>
    /// <path>oauth2/userinfo</path>
    /// <requiresAuthorization>false</requiresAuthorization>
    [HttpGet("userinfo")]
    [SwaggerResponse(200, "The claims of the token", typeof(UserInfoDto))]
    [SwaggerResponse(401, "The access token is missing or not valid")]
    public Task<IActionResult> GetUserInfo()
    {
        return UserInfo();
    }

    /// <summary>Read the user of a token by POST</summary>
    /// <remarks>
    /// Returns what an access token says about its user, for a caller that cannot send GET. Send the token as
    /// `Authorization: Bearer`. Anyone holding the token can call it. The call is read-only. If the token is expired,
    /// revoked, or not issued here, the call returns 401. The answer is the one of `GET oauth2/userinfo`.
    /// </remarks>
    /// <path>oauth2/userinfo</path>
    /// <requiresAuthorization>false</requiresAuthorization>
    [HttpPost("userinfo")]
    [SwaggerResponse(200, "The claims of the token", typeof(UserInfoDto))]
    [SwaggerResponse(401, "The access token is missing or not valid")]
    public Task<IActionResult> PostUserInfo()
    {
        return UserInfo();
    }

    // Every value comes from the claims of the token, so the answer is built here.
    private async Task<IActionResult> UserInfo()
    {
        var granted = await HttpContext.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        var principal = granted.Principal ?? throw new InvalidOperationException("The access token carries no principal.");
        var portal = principal.GetAudiences().FirstOrDefault();

        return Ok(new UserInfoDto
        {
            Subject = principal.GetClaim(Claims.Subject),
            Issuer = portal == null ? null : portal.TrimEnd('/') + AccessTokenHandler.IssuerPath,
            Audience = portal,
            TenantId = long.TryParse(principal.GetClaim(AuthorizeFlow.TenantClaim), NumberStyles.None, CultureInfo.InvariantCulture, out var tenantId) ? tenantId : null,
            ClientId = principal.GetClaim(AuthorizeFlow.ClientClaim),
            Scope = [.. principal.GetScopes()]
        });
    }

    private async Task<IActionResult> DeveloperToken(OpenIddictRequest request)
    {
        var scopes = request.GetScopes();

        if (scopes.IsDefaultOrEmpty)
        {
            return Refuse(Errors.InvalidRequest);
        }

        var signature = await HttpContext.AuthenticateAsync(SignatureDefaults.AuthenticationScheme);
        var caller = signature.Principal.GetSignatureCaller();

        if (!signature.Succeeded || caller == null)
        {
            return Refuse(Errors.UnauthorizedClient);
        }

        if (caller.Role == SignatureRole.Guest)
        {
            return Refuse(Errors.AccessDenied);
        }

        HttpContext.Items[AuthorizeFlow.CallerItem] = caller;

        var application = await applicationManager.FindByClientIdAsync(request.ClientId, HttpContext.RequestAborted);
        var authorization = await authorizeService.CreateAdHocAuthorizationAsync(caller, application, scopes, HttpContext.RequestAborted);

        return SignIn(authorizeService.CreatePrincipal(caller, request.ClientId, scopes, authorization, renewable: false), OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    private ForbidResult Refuse(string error)
    {
        return Forbid(
            new AuthenticationProperties(new Dictionary<string, string> { [OpenIddictServerAspNetCoreConstants.Properties.Error] = error }),
            OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }
}
