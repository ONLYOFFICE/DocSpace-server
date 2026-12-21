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

using System.Text.Json.Nodes;

using ASC.Core.Common.Identity;

using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.Extensions.Caching.Memory;

namespace ASC.Api.Core.Cors;

public class DynamicCorsPolicyProvider(
    IOptions<CorsOptions> options,
    IHttpClientFactory httpClientFactory,
    IdentityClient identityClient,
    CommonLinkUtility linkUtility,
    SetupInfo setupInfo,
    IMemoryCache memoryCache,
    ILogger<DynamicCorsPolicyProvider> logger) : ICorsPolicyProvider
{
    private readonly CorsOptions _options = options.Value;

    // What the Java service answered on these paths: any origin, method and header, no credentials, a preflight kept
    // for an hour.
    private static readonly CorsPolicy _oauthEndpointsPolicy = new CorsPolicyBuilder()
        .AllowAnyOrigin()
        .AllowAnyMethod()
        .AllowAnyHeader()
        .SetPreflightMaxAge(TimeSpan.FromHours(1))
        .Build();

    private string ApiBaseUrl
    {
        get
        {
            var apiBaseUrl = setupInfo.WebApiBaseUrl;
            if (Uri.IsWellFormedUriString(apiBaseUrl, UriKind.Relative))
            {
                apiBaseUrl = linkUtility.GetFullAbsolutePath(apiBaseUrl);
            }

            return apiBaseUrl;
        }
    }

    public async Task<CorsPolicy> GetPolicyAsync(HttpContext context, string policyName)
    {
        ArgumentNullException.ThrowIfNull(context);

        var policy = _options.GetPolicy(policyName ?? _options.DefaultPolicyName);

        if (policy is null)
        {
            return policy;
        }

        if (IsOAuthEndpoint(context.Request.Path))
        {
            return _oauthEndpointsPolicy;
        }

        var accessToken = context.Request.Headers.Authorization.ToString();

        if (string.IsNullOrEmpty(accessToken) || accessToken.IndexOf("Bearer", 0, StringComparison.Ordinal) == -1 || accessToken == "Bearer")
        {
            return policy;
        }

        accessToken = accessToken.Trim();
        accessToken = accessToken["Bearer ".Length..].Trim();

        var jwtHandler = new JwtSecurityTokenHandler();

        if (!jwtHandler.CanReadToken(accessToken))
        {
            return policy;
        }

        var origins = await GetOriginsFromOAuth2AppAsync(accessToken);

        if (origins == null || !origins.Any())
        {
            return policy;
        }

        return BuildOAuthPolicy(policy, origins);
    }

    /// <summary>
    /// The endpoints of the OAuth protocol, which the identity service alone serves. A browser app of any origin calls
    /// them, and the token of such a call belongs to any user of the app: the origins are not read from the app, which
    /// answers only its creator and the portal's administrators. Of the /.well-known paths only the two metadata
    /// documents of the identity service are such endpoints.
    /// </summary>
    public static bool IsOAuthEndpoint(PathString path)
    {
        return path.StartsWithSegments("/oauth2")
            || path.Equals("/.well-known/openid-configuration", StringComparison.OrdinalIgnoreCase)
            || path.Equals("/.well-known/oauth-authorization-server", StringComparison.OrdinalIgnoreCase);
    }

    private static CorsPolicy BuildOAuthPolicy(CorsPolicy basePolicy, IEnumerable<string> oauthOrigins)
    {
        var builder = new CorsPolicyBuilder();

        builder.WithOrigins(oauthOrigins.ToArray())
            .SetIsOriginAllowedToAllowWildcardSubdomains();

        if (basePolicy.AllowAnyHeader)
        {
            builder.AllowAnyHeader();
        }
        else if (basePolicy.Headers.Count > 0)
        {
            builder.WithHeaders(basePolicy.Headers.ToArray());
        }

        if (basePolicy.AllowAnyMethod)
        {
            builder.AllowAnyMethod();
        }
        else if (basePolicy.Methods.Count > 0)
        {
            builder.WithMethods(basePolicy.Methods.ToArray());
        }

        if (basePolicy.ExposedHeaders.Count > 0)
        {
            builder.WithExposedHeaders(basePolicy.ExposedHeaders.ToArray());
        }

        if (basePolicy.SupportsCredentials)
        {
            builder.AllowCredentials();
        }

        if (basePolicy.PreflightMaxAge.HasValue)
        {
            builder.SetPreflightMaxAge(basePolicy.PreflightMaxAge.Value);
        }

        return builder.Build();
    }

    private async Task<IEnumerable<string>> GetOriginsFromOAuth2AppAsync(string accessToken)
    {
        var token = new JwtSecurityToken(accessToken);

        var subject = token.Subject;

        if (!Guid.TryParse(subject, out var userId))
        {
            return [];
        }

        var cidClaim = token.Claims.SingleOrDefault(c => string.Equals(c.Type, "cid", StringComparison.OrdinalIgnoreCase));

        if (cidClaim is null || !Guid.TryParse(cidClaim.Value, out var clientId))
        {
            return [];
        }

        var origins = memoryCache.Get<IEnumerable<string>>(clientId);

        if (origins is null)
        {
            using var httpClient = httpClientFactory.CreateClient();

            var requestUri = new Uri($"{ApiBaseUrl}clients/{clientId}");

            var jwtToken = await identityClient.GenerateJwtTokenAsync(null, userId);

            httpClient.DefaultRequestHeaders.Add("x-signature", $"{jwtToken}");

            var httpResponse = await httpClient.GetStringAsync(requestUri);

            var responseNode = JsonNode.Parse(httpResponse)!;

            origins = responseNode["allowed_origins"]?.AsArray().Select(x => x.GetValue<string>()).ToList() ?? [];

            memoryCache.Set(clientId, origins, TimeSpan.FromMinutes(15));
        }

        logger.DebugGetOriginsFromOAuth2App(clientId, origins);

        return origins;
    }
}
