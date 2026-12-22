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

namespace ASC.Identity.Authorization;

/// <summary>The names the authorization request shares with the login page and with its callers.</summary>
public static class AuthorizeFlow
{
    /// <summary>The page's own copy of the authorization URL, base64url: after the sign-in it sends the browser back there.</summary>
    public const string RedirectAuthorizationCookie = "x-redirect-authorization-uri";

    /// <summary>What the consent page sends back as <c>state</c> when the user decides.</summary>
    public const string ClientStateCookie = "client_state";

    /// <summary>A caller that cannot follow redirects sends this header and reads the target from <see cref="RedirectHeader"/>.</summary>
    public const string DisableRedirectHeader = "X-Disable-Redirect";
    public const string RedirectHeader = "X-Redirect-URI";

    public const string MissingClientIdError = "missing_client_id_error";
    public const string MissingSignatureError = "missing_asc_signature_error";
    public const string ClientNotFoundError = "client_not_found_error";
    public const string SomethingWentWrongError = "something_went_wrong_error";

    // The browser keeps the page's copy of the authorization URL as long as the Java service told it to.
    public static readonly TimeSpan CookieLifetime = TimeSpan.FromDays(3650);

    /// <summary>The claims of a code besides the standard ones; the portal address is kept out of the access token.</summary>
    public const string TenantClaim = "tid";
    public const string ClientClaim = "cid";
    public const string RegionClaim = "region";
    public const string PortalClaim = "tenant_url";

    internal const string CallerItem = "identity:authorize:caller";
    internal const string ConsentItem = "identity:authorize:consent";
    internal const string PortalProperty = "identity:token:portal";
    internal const string WithoutSecretProperty = "identity:token:without-secret";

    /// <summary>On the tokens of a code exchanged without the client's secret: they are renewed without it too.</summary>
    public const string WithoutSecretClaim = "csec";

    /// <summary>
    /// The headers the Java service put on its answer to a signed authorization request, here on the answers the endpoint
    /// gives once it extracts the request.
    /// </summary>
    public static void SetSecurityHeaders(HttpResponse response)
    {
        response.Headers.XContentTypeOptions = "nosniff";
        response.Headers.XFrameOptions = "DENY";
        response.Headers.XXSSProtection = "1; mode=block";
        response.Headers.StrictTransportSecurity = "max-age=31536000; includeSubDomains";
        response.Headers.ContentSecurityPolicy = "default-src 'self'";
        response.Headers["Referrer-Policy"] = "no-referrer";
    }

    /// <summary>
    /// Sets a cookie for the login page with the value as it is. The page's script reads both cookies raw, so the
    /// value must not be percent-encoded, and it cannot be HttpOnly.
    /// </summary>
    public static void AppendCookie(HttpResponse response, string name, string value, TimeSpan maxAge)
    {
        response.Headers.Append(HeaderNames.SetCookie, new SetCookieHeaderValue(name, value) { Path = "/", MaxAge = maxAge }.ToString());
    }
}

/// <summary>The portal's login page as the target of a redirect.</summary>
public static partial class LoginPage
{
    /// <summary>The login page of the request's host; a client id that is not a UUID is left out, an error key is optional.</summary>
    public static string Url(HttpRequest request, string clientId, string error = null)
    {
        var url = QueryHelpers.AddQueryString($"{request.Scheme}://{request.Host}/login", "type", "oauth2");

        if (clientId != null && ClientIdPattern().IsMatch(clientId))
        {
            url = QueryHelpers.AddQueryString(url, Parameters.ClientId, clientId);
        }

        return error == null ? url : QueryHelpers.AddQueryString(url, Parameters.Error, error);
    }

    /// <summary>Sends the browser to the login page with an error key; the target is also in <see cref="AuthorizeFlow.RedirectHeader"/>.</summary>
    public static void RedirectWithError(HttpResponse response, string clientId, string error)
    {
        var url = Url(response.HttpContext.Request, clientId, error);

        response.Headers[AuthorizeFlow.RedirectHeader] = url;
        response.Redirect(url);
    }

    [GeneratedRegex("^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$")]
    private static partial Regex ClientIdPattern();
}
