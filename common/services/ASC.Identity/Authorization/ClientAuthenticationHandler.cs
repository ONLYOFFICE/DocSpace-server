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
/// Who the client of a token, introspection or revocation request is. Every client has a secret; one registered
/// with PKCE may leave it out when it proves the code with its verifier, when it renews the tokens of that
/// exchange and when it revokes a token. Introspection also answers without a client: the portal API asks so.
/// Stands in place of OpenIddict's own checks of the client type and secret, which know no client that is both.
/// </summary>
public sealed class ClientAuthenticationHandler(OpenIddictApplicationManager<OAuthApplication> applicationManager) : IOpenIddictServerHandler<ProcessAuthenticationContext>
{
    public static OpenIddictServerHandlerDescriptor Descriptor { get; } = OpenIddictServerHandlerDescriptor.CreateBuilder<ProcessAuthenticationContext>()
        .UseScopedHandler<ClientAuthenticationHandler>()
        .SetOrder(OpenIddictServerHandlers.ValidateClientType.Descriptor.Order)
        .SetType(OpenIddictServerHandlerType.Custom)
        .Build();

    public async ValueTask HandleAsync(ProcessAuthenticationContext context)
    {
        var endpoint = context.EndpointType;

        if (endpoint is not (OpenIddictServerEndpointType.Token or OpenIddictServerEndpointType.Introspection or OpenIddictServerEndpointType.Revocation))
        {
            return;
        }

        var request = context.Request;

        if (endpoint == OpenIddictServerEndpointType.Introspection && string.IsNullOrEmpty(request.ClientId))
        {
            return;
        }

        var application = string.IsNullOrEmpty(request.ClientId) ? null : await applicationManager.FindByClientIdAsync(request.ClientId, context.CancellationToken);

        if (application is not { Enabled: true })
        {
            context.Reject(Errors.InvalidClient);

            return;
        }

        if (!string.IsNullOrEmpty(request.ClientSecret))
        {
            if (!await applicationManager.ValidateClientSecretAsync(application, request.ClientSecret, context.CancellationToken))
            {
                context.Reject(Errors.InvalidClient);
            }

            return;
        }

        // Whether the refresh token came from an exchange without a secret is known only once it is read: the action checks it.
        var withoutSecret = application.AllowPkce && endpoint switch
        {
            OpenIddictServerEndpointType.Token => request.IsAuthorizationCodeGrantType() && !string.IsNullOrEmpty(request.CodeVerifier) || request.IsRefreshTokenGrantType(),
            OpenIddictServerEndpointType.Revocation => true,
            _ => false
        };

        if (!withoutSecret)
        {
            context.Reject(Errors.InvalidClient);

            return;
        }

        context.Transaction.Properties[AuthorizeFlow.WithoutSecretProperty] = true;
    }
}

/// <summary>
/// Reports a token, introspection or revocation request whose client is not found to <see cref="RemovedClientCleaner"/>.
/// Runs before OpenIddict's own check of the client id, which refuses such a request first. Only the DynamoDB store keeps
/// the grants of a client under its client id; with the database store the handler does nothing.
/// </summary>
public sealed class RemovedClientLookupHandler(
    OpenIddictApplicationManager<OAuthApplication> applicationManager,
    RemovedClientCleaner cleaner,
    IdentitySettings settings) : IOpenIddictServerHandler<ProcessAuthenticationContext>
{
    public static OpenIddictServerHandlerDescriptor Descriptor { get; } = OpenIddictServerHandlerDescriptor.CreateBuilder<ProcessAuthenticationContext>()
        .UseScopedHandler<RemovedClientLookupHandler>()
        .SetOrder(OpenIddictServerHandlers.ValidateClientId.Descriptor.Order - 1)
        .SetType(OpenIddictServerHandlerType.Custom)
        .Build();

    public async ValueTask HandleAsync(ProcessAuthenticationContext context)
    {
        var clientId = context.Request.ClientId;
        if (settings.ClientStore != ClientStoreKind.DynamoDb
            || string.IsNullOrEmpty(clientId)
            || context.EndpointType is not (OpenIddictServerEndpointType.Token or OpenIddictServerEndpointType.Introspection or OpenIddictServerEndpointType.Revocation))
        {
            return;
        }

        // The lookup that follows in OpenIddict's check reads the same cached item.
        if (await applicationManager.FindByClientIdAsync(clientId, context.CancellationToken) == null)
        {
            cleaner.ReportClientId(clientId);
        }
    }
}
