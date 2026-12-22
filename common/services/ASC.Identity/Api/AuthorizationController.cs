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
[SelfAuthenticated]
[DisableResponseWrapper]
public class AuthorizationController(
    OpenIddictApplicationManager<OAuthApplication> applicationManager,
    AuthorizeService authorizeService,
    ConsentState consentState,
    IdentitySettings settings,
    ILogger<AuthorizationController> logger) : ControllerBase
{
    // Every request writes them while a store is down: one line a minute per process.
    private static readonly WarningThrottle _notAnswered = new();
    private static readonly WarningThrottle _notRestored = new();

    /// <summary>Start an authorization</summary>
    /// <remarks>
    /// Starts the authorization code flow for a registered app. The user's browser calls it, not the app's server.
    /// Anyone can call it without signing in. A user without a signature is redirected to the portal's login page. A
    /// signed-in user without a consent is redirected to the consent page. The `openid` scope needs no consent.
    /// After a consent, the code comes in the query of the app's redirect address. The `response_mode` is ignored.
    /// With `prompt=none`, an `openid` request never shows the consent page. Without a consent, the app then gets
    /// `consent_required`. If the service cannot read or store the request, the app gets `server_error`. A request
    /// without a scope asks for every scope of the app. The call changes data. Each granted request issues a new
    /// code, so you can repeat it. With the `X-Disable-Redirect` header, a redirect to the app comes as 200. The
    /// target is then in `X-Redirect-URI`. The login page is still reached by a 302.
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

        ImmutableArray<string> scopes;
        OAuthAuthorization authorization;

        try
        {
            var application = await applicationManager.FindByClientIdAsync(request.ClientId, HttpContext.RequestAborted);
            scopes = await authorizeService.ScopesAsync(request, application);
            if (!await authorizeService.HasConsentedAsync(caller, application, scopes))
            {
                if (AuthorizeService.RefusesTheConsentPage(request, scopes))
                {
                    return Refuse(Errors.ConsentRequired);
                }

                var state = await authorizeService.SaveRequestAsync(Request, caller, HttpContext.RequestAborted);
                AuthorizeFlow.AppendCookie(Response, AuthorizeFlow.ClientStateCookie, state, settings.ConsentRequestLifetime);

                return Redirect(LoginPage.Url(Request, request.ClientId));
            }

            authorization = await authorizeService.CreateAdHocAuthorizationAsync(caller, application, scopes, HttpContext.RequestAborted);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return ServerError(request.ClientId, e);
        }

        return SignIn(authorizeService.CreatePrincipal(caller, request.ClientId, scopes, authorization), OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    /// <summary>Submit the consent decision</summary>
    /// <remarks>
    /// Answers the consent page of an authorization request. The portal's consent page posts it, not the app. Requires
    /// the portal's signature of the user who made the request. Without it, the call redirects to the login page
    /// instead of an error. Send the `client_state` cookie value as `state` and one `scope` field per agreed scope. A
    /// form without a scope refuses the request. The app then gets `access_denied` on its redirect address. The call
    /// changes data. It stores an agreement per user and app. Later requests for the same scopes skip the consent page.
    /// Each consent request is answered once, within one hour by default. A repeat or a later decision redirects to
    /// the login page. If the service cannot store the decision, the app gets `server_error` on its redirect address.
    /// When the service can, it puts the request back, and the decision can be sent again while the request lives. With
    /// the `X-Disable-Redirect` header, a redirect to the app's address comes as 200 with the target in `X-Redirect-URI`.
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

        ImmutableArray<string> scopes;
        OAuthAuthorization authorization;

        try
        {
            var application = await applicationManager.FindByClientIdAsync(request.ClientId, HttpContext.RequestAborted);
            scopes = await authorizeService.GrantedScopesAsync(decision, application);
            await authorizeService.StoreConsentAsync(caller, application, scopes, HttpContext.RequestAborted);
            authorization = await authorizeService.CreateAdHocAuthorizationAsync(caller, application, scopes, HttpContext.RequestAborted);
        }
        catch (Exception e)
        {
            // The decision took the request and did not answer it: put back, it answers a decision sent again.
            await RestoreRequestAsync(request.ClientId, decision);

            if (e is OperationCanceledException)
            {
                throw;
            }

            return ServerError(request.ClientId, e);
        }

        return SignIn(authorizeService.CreatePrincipal(caller, request.ClientId, scopes, authorization), OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    /// <summary>Exchange a grant for tokens</summary>
    /// <remarks>
    /// Issues an access token for one of three grants. With `authorization_code`, send the code and the redirect
    /// address that obtained it. With `refresh_token`, send the refresh token. The answer carries a new refresh token.
    /// By default, a refresh token lasts 60 days. With `personal_access_token`, send the scopes and the portal's
    /// signature of a user. That grant returns no refresh token. Anyone can call it without signing in. Send the app's
    /// secret with every grant. An app registered with PKCE can send the code verifier instead. Its tokens are then
    /// renewed without the secret. Tokens obtained with the secret are renewed only with it. The call changes data. Do
    /// not repeat it with the same code or refresh token. A repeated call returns 400. A code sent again with the app's
    /// secret or code verifier ends every token of that code. A refresh token sent again ends nothing. The call
    /// returns 400 for a grant that is unknown, expired, used, or not allowed. For an unknown or disabled app or a
    /// wrong secret, the call returns 401. If the region that issued the code does not answer, the call returns 502. The code may be spent
    /// there all the same. Start the authorization again rather than send the code again.
    /// </remarks>
    /// <path>oauth2/token</path>
    /// <requiresAuthorization>false</requiresAuthorization>
    [HttpPost("token")]
    [Consumes("application/x-www-form-urlencoded")]
    [SwaggerResponse(200, "The tokens", typeof(TokenResponseDto))]
    [SwaggerResponse(400, "The grant is not valid: `invalid_grant` for a code or refresh token that is unknown, expired or used; `invalid_request`, `invalid_scope`, `unauthorized_client`, `access_denied` otherwise")]
    [SwaggerResponse(401, "`invalid_client`: the app is unknown or disabled, or its secret does not match")]
    [SwaggerResponse(502, "The region that issued the code or the refresh token did not answer, or failed; the code may be spent there all the same")]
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
    /// Returns the claims of an access token granted the `openid` scope. Send the token as `Authorization: Bearer`.
    /// Anyone holding the token can call it. The answer names the user, the portal, the region and the app of the
    /// token. It also gives the granted scopes and the token's times. The call is read-only. If the token is expired,
    /// revoked, or not issued here, the call returns 401. A token without `openid` gets 403. The call
    /// `POST oauth2/userinfo` gives the same answer.
    /// </remarks>
    /// <path>oauth2/userinfo</path>
    /// <requiresAuthorization>false</requiresAuthorization>
    [HttpGet("userinfo")]
    [SwaggerResponse(200, "The claims of the token", typeof(UserInfoDto))]
    [SwaggerResponse(401, "The access token is missing or not valid")]
    [SwaggerResponse(403, "The token was not granted the `openid` scope: `insufficient_scope`")]
    public Task<IActionResult> GetUserInfo()
    {
        return UserInfo();
    }

    /// <summary>Read the user of a token by POST</summary>
    /// <remarks>
    /// Returns what an access token says about its user, for a caller that cannot send GET. Send the token as
    /// `Authorization: Bearer`. Anyone holding the token can call it. The call is read-only. If the token is expired,
    /// revoked, or not issued here, the call returns 401. A token without `openid` gets 403. The answer is the one of
    /// `GET oauth2/userinfo`.
    /// </remarks>
    /// <path>oauth2/userinfo</path>
    /// <requiresAuthorization>false</requiresAuthorization>
    [HttpPost("userinfo")]
    [SwaggerResponse(200, "The claims of the token", typeof(UserInfoDto))]
    [SwaggerResponse(401, "The access token is missing or not valid")]
    [SwaggerResponse(403, "The token was not granted the `openid` scope: `insufficient_scope`")]
    public Task<IActionResult> PostUserInfo()
    {
        return UserInfo();
    }

    // As the Java service: the claims of the token as it was issued, read from the token OpenIddict has just validated;
    // the oi_ claims are OpenIddict's own.
    private async Task<IActionResult> UserInfo()
    {
        var granted = await HttpContext.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        var principal = granted.Principal ?? throw new InvalidOperationException("The access token carries no principal.");

        if (!principal.HasScope(Scopes.OpenId))
        {
            return Refuse(Errors.InsufficientScope);
        }

        var token = new JsonWebToken(HttpContext.GetOpenIddictServerRequest()?.AccessToken ?? throw new InvalidOperationException("The userinfo request has no access token."));

        return Ok(new UserInfoDto
        {
            Subject = token.Subject,
            Issuer = token.Issuer,
            Audience = [.. token.Audiences],
            TenantId = token.TryGetPayloadValue<long>(AuthorizeFlow.TenantClaim, out var tenantId) ? tenantId : null,
            ClientId = token.TryGetPayloadValue<string>(AuthorizeFlow.ClientClaim, out var clientId) ? clientId : null,
            OAuthClientId = token.TryGetPayloadValue<string>(Claims.ClientId, out var oauthClientId) ? oauthClientId : null,
            Region = token.TryGetPayloadValue<string>(AuthorizeFlow.RegionClaim, out var region) ? region : null,
            Scope = token.TryGetPayloadValue<List<string>>(Claims.Scope, out var scopes) ? scopes : [],
            ExpiresAt = token.TryGetPayloadValue<long>(JwtRegisteredClaimNames.Exp, out var exp) ? exp : null,
            IssuedAt = token.TryGetPayloadValue<long>(JwtRegisteredClaimNames.Iat, out var iat) ? iat : null,
            Id = token.Id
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

    // The request passed OpenIddict's checks, so the refusal goes to the redirect address they accepted, with the state.
    private ForbidResult ServerError(string clientId, Exception exception)
    {
        if (_notAnswered.ShouldLog())
        {
            logger.ErrorAuthorizationNotAnswered(clientId, exception);
        }

        return Refuse(Errors.ServerError);
    }

    private async Task RestoreRequestAsync(string clientId, ConsentDecision decision)
    {
        try
        {
            // The token of the request may be the one that ended the decision.
            await consentState.RestoreAsync(decision.State, decision.Request, CancellationToken.None);
        }
        catch (Exception e)
        {
            if (_notRestored.ShouldLog())
            {
                logger.WarningConsentStateNotRestored(clientId, e);
            }
        }
    }

    private ForbidResult Refuse(string error)
    {
        return Forbid(
            new AuthenticationProperties(new Dictionary<string, string> { [OpenIddictServerAspNetCoreConstants.Properties.Error] = error }),
            OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }
}
