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

/// <summary>Keeps the portal of the user for the access token: the claim that names it does not reach that token.</summary>
public sealed class TokenPortalHandler : IOpenIddictServerHandler<ProcessSignInContext>
{
    public static OpenIddictServerHandlerDescriptor Descriptor { get; } = OpenIddictServerHandlerDescriptor.CreateBuilder<ProcessSignInContext>()
        .UseSingletonHandler<TokenPortalHandler>()
        .SetOrder(int.MinValue + 1000)
        .SetType(OpenIddictServerHandlerType.Custom)
        .Build();

    public ValueTask HandleAsync(ProcessSignInContext context)
    {
        var portal = context.Principal?.GetClaim(AuthorizeFlow.PortalClaim);

        if (!string.IsNullOrEmpty(portal))
        {
            context.Transaction.Properties[AuthorizeFlow.PortalProperty] = portal;
        }

        return default;
    }
}

/// <summary>
/// The access token as the portal API reads it: issued in the name of the user's portal, whatever host the
/// request came to, and with the scopes as an array. The identity token has the portal as its issuer and its audience,
/// as in the Java service; it does not carry the portal, client and region claims of the access token.
/// </summary>
public sealed class AccessTokenHandler : IOpenIddictServerHandler<GenerateTokenContext>
{
    /// <summary>What follows the portal's address in the issuer of an access token and of the discovery document.</summary>
    public const string IssuerPath = "/oauth2";

    public static OpenIddictServerHandlerDescriptor Descriptor { get; } = OpenIddictServerHandlerDescriptor.CreateBuilder<GenerateTokenContext>()
        .UseSingletonHandler<AccessTokenHandler>()
        .SetOrder(OpenIddictServerHandlers.Protection.GenerateIdentityModelToken.Descriptor.Order - 1)
        .SetType(OpenIddictServerHandlerType.Custom)
        .Build();

    public ValueTask HandleAsync(GenerateTokenContext context)
    {
        if (context.TokenType is not (TokenTypeIdentifiers.AccessToken or TokenTypeIdentifiers.IdentityToken))
        {
            return default;
        }

        var portalUrl = context.Transaction.Properties.TryGetValue(AuthorizeFlow.PortalProperty, out var portal) ? portal as string : null;
        if (portalUrl != null)
        {
            context.SecurityTokenDescriptor.Issuer = portalUrl.TrimEnd('/') + IssuerPath;
        }

        if (context.TokenType == TokenTypeIdentifiers.IdentityToken)
        {
            if (portalUrl != null)
            {
                // In the descriptor's claims the audience wins over the client OpenIddict names.
                context.SecurityTokenDescriptor.Claims ??= new Dictionary<string, object>();
                context.SecurityTokenDescriptor.Claims[Claims.Audience] = portalUrl;
            }

            return default;
        }

        context.SecurityTokenDescriptor.Claims ??= new Dictionary<string, object>();
        context.SecurityTokenDescriptor.Claims[Claims.Scope] = context.Principal.GetScopes().Where(s => s != Scopes.OfflineAccess).ToArray();

        return default;
    }
}

/// <summary>The token response names the scopes the user granted; <c>offline_access</c> is the service's own.</summary>
public sealed class TokenResponseHandler : IOpenIddictServerHandler<ApplyTokenResponseContext>
{
    public static OpenIddictServerHandlerDescriptor Descriptor { get; } = OpenIddictServerHandlerDescriptor.CreateBuilder<ApplyTokenResponseContext>()
        .UseSingletonHandler<TokenResponseHandler>()
        .SetOrder(int.MinValue + 1000)
        .SetType(OpenIddictServerHandlerType.Custom)
        .Build();

    public ValueTask HandleAsync(ApplyTokenResponseContext context)
    {
        // As on the authorization endpoint: the code alone, OpenIddict's texts and links describe this server.
        context.Response.RemoveParameter(Parameters.ErrorDescription);
        context.Response.RemoveParameter(Parameters.ErrorUri);

        if (!string.IsNullOrEmpty(context.Response.Scope))
        {
            var scopes = context.Response.Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(s => s != Scopes.OfflineAccess).ToList();
            context.Response.Scope = scopes.Count == 0 ? null : string.Join(' ', scopes);
        }

        return default;
    }
}
