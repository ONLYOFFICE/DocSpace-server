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

/// <summary>The <c>region:</c> prefix of a code and a refresh token: the region whose node issued them and alone can read them.</summary>
public static class TokenRegion
{
    public static string Join(string region, string token)
    {
        return region + ":" + token;
    }

    /// <summary>Splits a value that starts with a region name and a colon; a JWT or a value without a prefix is left alone.</summary>
    public static bool TrySplit(string value, out string region, out string token)
    {
        region = null;
        token = value;

        var index = string.IsNullOrEmpty(value) ? -1 : value.IndexOf(':');
        if (index < 1 || !IdentitySettings.IsRegionName(value[..index]))
        {
            return false;
        }

        region = value[..index].ToLowerInvariant();
        token = value[(index + 1)..];

        return true;
    }
}

/// <summary>Adds this node's region to a code and a refresh token once OpenIddict generated them.</summary>
public sealed class TokenRegionPrefixHandler(IdentitySettings settings) : IOpenIddictServerHandler<ProcessSignInContext>
{
    public static OpenIddictServerHandlerDescriptor Descriptor { get; } = OpenIddictServerHandlerDescriptor.CreateBuilder<ProcessSignInContext>()
        .UseSingletonHandler<TokenRegionPrefixHandler>()
        .SetOrder(OpenIddictServerHandlers.GenerateRefreshToken.Descriptor.Order + 1)
        .SetType(OpenIddictServerHandlerType.Custom)
        .Build();

    public ValueTask HandleAsync(ProcessSignInContext context)
    {
        if (!string.IsNullOrEmpty(context.AuthorizationCode))
        {
            context.AuthorizationCode = TokenRegion.Join(settings.Region, context.AuthorizationCode);
        }

        if (!string.IsNullOrEmpty(context.RefreshToken))
        {
            context.RefreshToken = TokenRegion.Join(settings.Region, context.RefreshToken);
        }

        return default;
    }
}

/// <summary>Removes the region prefix before OpenIddict reads a code or a refresh token.</summary>
public sealed class TokenRegionStripHandler :
    IOpenIddictServerHandler<ValidateTokenRequestContext>,
    IOpenIddictServerHandler<ValidateIntrospectionRequestContext>,
    IOpenIddictServerHandler<ValidateRevocationRequestContext>
{
    public static OpenIddictServerHandlerDescriptor TokenDescriptor { get; } = OpenIddictServerHandlerDescriptor.CreateBuilder<ValidateTokenRequestContext>()
        .UseSingletonHandler<TokenRegionStripHandler>().SetOrder(Order).SetType(OpenIddictServerHandlerType.Custom).Build();

    public static OpenIddictServerHandlerDescriptor IntrospectionDescriptor { get; } = OpenIddictServerHandlerDescriptor.CreateBuilder<ValidateIntrospectionRequestContext>()
        .UseSingletonHandler<TokenRegionStripHandler>().SetOrder(Order).SetType(OpenIddictServerHandlerType.Custom).Build();

    public static OpenIddictServerHandlerDescriptor RevocationDescriptor { get; } = OpenIddictServerHandlerDescriptor.CreateBuilder<ValidateRevocationRequestContext>()
        .UseSingletonHandler<TokenRegionStripHandler>().SetOrder(Order).SetType(OpenIddictServerHandlerType.Custom).Build();

    private const int Order = int.MinValue + 500;

    public ValueTask HandleAsync(ValidateTokenRequestContext context)
    {
        if (TokenRegion.TrySplit(context.Request.Code, out _, out var code))
        {
            context.Request.Code = code;
        }

        if (TokenRegion.TrySplit(context.Request.RefreshToken, out _, out var refreshToken))
        {
            context.Request.RefreshToken = refreshToken;
        }

        return default;
    }

    public ValueTask HandleAsync(ValidateIntrospectionRequestContext context)
    {
        if (TokenRegion.TrySplit(context.Request.Token, out _, out var token))
        {
            context.Request.Token = token;
        }

        return default;
    }

    public ValueTask HandleAsync(ValidateRevocationRequestContext context)
    {
        if (TokenRegion.TrySplit(context.Request.Token, out _, out var token))
        {
            context.Request.Token = token;
        }

        return default;
    }
}
