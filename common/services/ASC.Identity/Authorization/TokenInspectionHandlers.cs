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

/// <summary>
/// An access token names the user's portal as its issuer, not this server (<see cref="AccessTokenHandler"/>),
/// so OpenIddict would not take it back at introspection, revocation and userinfo. The signature and the stored
/// entry still decide; the issuer has only to be one this service writes.
/// </summary>
public sealed class AccessTokenIssuerHandler : IOpenIddictServerHandler<ValidateTokenContext>
{
    public static OpenIddictServerHandlerDescriptor Descriptor { get; } = OpenIddictServerHandlerDescriptor.CreateBuilder<ValidateTokenContext>()
        .UseSingletonHandler<AccessTokenIssuerHandler>()
        .SetOrder(OpenIddictServerHandlers.Protection.ValidateIdentityModelToken.Descriptor.Order - 1)
        .SetType(OpenIddictServerHandlerType.Custom)
        .Build();

    public ValueTask HandleAsync(ValidateTokenContext context)
    {
        var parameters = context.TokenValidationParameters;

        if (parameters == null)
        {
            return default;
        }

        var own = parameters.ValidIssuers?.ToList() ?? [];

        if (!string.IsNullOrEmpty(parameters.ValidIssuer))
        {
            own.Add(parameters.ValidIssuer);
        }

        parameters.IssuerValidator = (issuer, _, _) =>
            own.Contains(issuer, StringComparer.Ordinal) || IsPortalIssuer(issuer)
                ? issuer
                : throw new SecurityTokenInvalidIssuerException("The issuer is not a portal of this service.") { InvalidIssuer = issuer };

        return default;
    }

    public static bool IsPortalIssuer(string issuer)
    {
        return issuer != null
            && issuer.EndsWith(AccessTokenHandler.IssuerPath, StringComparison.Ordinal)
            && Uri.TryCreate(issuer, UriKind.Absolute, out var uri)
            && uri.Scheme is "http" or "https";
    }
}

/// <summary>The introspection answer speaks of the token as the token speaks of itself: its portal as the issuer, its portal id and client.</summary>
public sealed class IntrospectionHandler : IOpenIddictServerHandler<HandleIntrospectionRequestContext>
{
    public static OpenIddictServerHandlerDescriptor Descriptor { get; } = OpenIddictServerHandlerDescriptor.CreateBuilder<HandleIntrospectionRequestContext>()
        .UseSingletonHandler<IntrospectionHandler>()
        .SetOrder(int.MaxValue - 1000)
        .SetType(OpenIddictServerHandlerType.Custom)
        .Build();

    public ValueTask HandleAsync(HandleIntrospectionRequestContext context)
    {
        var principal = context.GenericTokenPrincipal;
        var portal = principal?.GetAudiences().FirstOrDefault();

        if (principal == null || !principal.HasTokenType(TokenTypeIdentifiers.AccessToken) || string.IsNullOrEmpty(portal))
        {
            return default;
        }

        context.Issuer = new Uri(portal.TrimEnd('/') + AccessTokenHandler.IssuerPath);

        if (long.TryParse(principal.GetClaim(AuthorizeFlow.TenantClaim), NumberStyles.None, CultureInfo.InvariantCulture, out var tenantId))
        {
            context.Claims[AuthorizeFlow.TenantClaim] = tenantId;
        }

        var clientId = principal.GetClaim(AuthorizeFlow.ClientClaim);

        if (!string.IsNullOrEmpty(clientId))
        {
            context.Claims[AuthorizeFlow.ClientClaim] = clientId;
        }

        return default;
    }
}

/// <summary>
/// The discovery document for the host it was asked on: the portal API of that host reads the key set and the
/// introspection address from it and expects the issuer its tokens carry.
/// </summary>
public sealed class DiscoveryHandler(OpenIddictScopeManager<OAuthScope> scopeManager, IFusionCacheProvider cacheProvider) : IOpenIddictServerHandler<HandleConfigurationRequestContext>
{
    // The portal API asks for the document on each request with a token; the scopes change only with a release.
    private static readonly TimeSpan _scopesDuration = TimeSpan.FromMinutes(10);

    public static OpenIddictServerHandlerDescriptor Descriptor { get; } = OpenIddictServerHandlerDescriptor.CreateBuilder<HandleConfigurationRequestContext>()
        .UseScopedHandler<DiscoveryHandler>()
        .SetOrder(int.MaxValue - 1000)
        .SetType(OpenIddictServerHandlerType.Custom)
        .Build();

    public async ValueTask HandleAsync(HandleConfigurationRequestContext context)
    {
        if (context.BaseUri != null)
        {
            context.Issuer = new Uri(context.BaseUri.AbsoluteUri.TrimEnd('/') + AccessTokenHandler.IssuerPath);
        }

        context.Scopes.Clear();
        context.Scopes.UnionWith(await cacheProvider.GetMemoryCache().GetOrSetAsync<string[]>(
            GetScopesCacheKey(),
            async (_, cancellationToken) => await scopeManager.ListAsync(count: null, offset: null, cancellationToken).Select(scope => scope.Name).ToArrayAsync(cancellationToken),
            options => options.SetDuration(_scopesDuration),
            context.CancellationToken));

        Replace(context.TokenEndpointAuthenticationMethods, ClientAuthenticationMethods.ClientSecretPost, ClientAuthenticationMethods.None);
        Replace(context.IntrospectionEndpointAuthenticationMethods, ClientAuthenticationMethods.ClientSecretPost);
        Replace(context.RevocationEndpointAuthenticationMethods, ClientAuthenticationMethods.ClientSecretPost, ClientAuthenticationMethods.None);
    }

    // One value per installation, under the tenant -1 (caching.md).
    public static string GetScopesCacheKey()
    {
        return "-1identityscopes";
    }

    private static void Replace(ISet<string> set, params string[] values)
    {
        set.Clear();
        set.UnionWith(values);
    }
}
