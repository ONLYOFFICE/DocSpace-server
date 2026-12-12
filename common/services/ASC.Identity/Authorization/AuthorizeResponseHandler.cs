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
/// The answer of an authorization request, before OpenIddict writes it. A refusal goes to the client when the
/// request names a redirect address the client registered, and to the login page with its error otherwise;
/// a caller that cannot follow redirects gets the target in a header.
/// </summary>
public sealed class AuthorizeResponseHandler(OpenIddictApplicationManager<OAuthApplication> applicationManager)
    : IOpenIddictServerHandler<ApplyAuthorizationResponseContext>
{
    // After OpenIddict attached the redirect address, the state and its issuer; before it writes the response.
    public static OpenIddictServerHandlerDescriptor Descriptor { get; } = OpenIddictServerHandlerDescriptor.CreateBuilder<ApplyAuthorizationResponseContext>()
        .UseScopedHandler<AuthorizeResponseHandler>()
        .SetOrder(OpenIddictServerHandlers.Authentication.AttachIssuer.Descriptor.Order + 500)
        .SetType(OpenIddictServerHandlerType.Custom)
        .Build();

    public async ValueTask HandleAsync(ApplyAuthorizationResponseContext context)
    {
        var request = context.Transaction.GetHttpRequest() ?? throw new InvalidOperationException("The authorization response has no HTTP request.");
        var response = request.HttpContext.Response;

        // The issuer of this server is internal, the same for every portal: a client has no use for it.
        context.Response.RemoveParameter(Parameters.Iss);

        // The client gets the error code alone, whoever refused: OpenIddict's texts and links describe this server.
        context.Response.RemoveParameter(Parameters.ErrorDescription);
        context.Response.RemoveParameter(Parameters.ErrorUri);

        var target = context.RedirectUri;
        var parameters = context.Response.GetParameters().Select(p => KeyValuePair.Create(p.Key, (string)p.Value));

        if (string.IsNullOrEmpty(target))
        {
            if (string.IsNullOrEmpty(context.Error))
            {
                return;
            }

            // OpenIddict keeps a request it refused while checking it away from the client. The client still gets
            // the error, as before, but only on an address it registered itself.
            target = await RegisteredRedirectUriAsync(context.Request, request.HttpContext.RequestAborted);

            if (target == null)
            {
                LoginPage.RedirectWithError(response, context.Request?.ClientId, context.Error);
                context.HandleRequest();

                return;
            }

            parameters = [KeyValuePair.Create(Parameters.Error, context.Error), KeyValuePair.Create(Parameters.State, context.Request.State)];
        }
        else if (!request.Headers.ContainsKey(AuthorizeFlow.DisableRedirectHeader))
        {
            return;
        }

        foreach (var (name, value) in parameters)
        {
            if (!string.IsNullOrEmpty(value))
            {
                target = QueryHelpers.AddQueryString(target, name, value);
            }
        }

        if (request.Headers.ContainsKey(AuthorizeFlow.DisableRedirectHeader))
        {
            response.StatusCode = StatusCodes.Status200OK;
            response.Headers[AuthorizeFlow.RedirectHeader] = target;
        }
        else
        {
            response.Redirect(target);
        }

        context.HandleRequest();
    }

    private async Task<string> RegisteredRedirectUriAsync(OpenIddictRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(request?.ClientId) || string.IsNullOrEmpty(request.RedirectUri))
        {
            return null;
        }

        var application = await applicationManager.FindByClientIdAsync(request.ClientId, cancellationToken);

        return application != null && await applicationManager.ValidateRedirectUriAsync(application, request.RedirectUri, cancellationToken)
            ? request.RedirectUri
            : null;
    }
}
