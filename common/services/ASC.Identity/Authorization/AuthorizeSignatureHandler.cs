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
/// The first step of an authorization request, before OpenIddict checks its parameters: who asks and for which
/// client. A request that fails here goes to the login page with an error key, whatever else is wrong with it.
/// </summary>
public sealed class AuthorizeSignatureHandler(
    OpenIddictApplicationManager<OAuthApplication> applicationManager,
    RemovedClientCleaner cleaner,
    ConsentState consentState,
    IFusionCacheProvider cacheProvider,
    ILogger<AuthorizeSignatureHandler> logger)
    : IOpenIddictServerHandler<ValidateAuthorizationRequestContext>
{
    public static OpenIddictServerHandlerDescriptor Descriptor { get; } = OpenIddictServerHandlerDescriptor.CreateBuilder<ValidateAuthorizationRequestContext>()
        .UseScopedHandler<AuthorizeSignatureHandler>()
        .SetOrder(int.MinValue + 1000)
        .SetType(OpenIddictServerHandlerType.Custom)
        .Build();

    public async ValueTask HandleAsync(ValidateAuthorizationRequestContext context)
    {
        var request = context.Transaction.GetHttpRequest() ?? throw new InvalidOperationException("The authorization request has no HTTP request.");
        var http = request.HttpContext;
        var clientId = context.ClientId;

        if (string.IsNullOrWhiteSpace(clientId))
        {
            Refuse(context, http, clientId, AuthorizeFlow.MissingClientIdError);

            return;
        }

        var decision = http.Items[AuthorizeFlow.ConsentItem] as ConsentDecision;

        // A consent form has no URL to come back to; the cookie keeps the one of the request it answers.
        if (decision == null)
        {
            AuthorizeFlow.AppendCookie(
                http.Response,
                AuthorizeFlow.RedirectAuthorizationCookie,
                Convert.ToBase64String(Encoding.UTF8.GetBytes(request.GetDisplayUrl())).Replace('+', '-').Replace('/', '_'),
                AuthorizeFlow.CookieLifetime);
        }

        var signature = await http.AuthenticateAsync(SignatureDefaults.AuthenticationScheme);
        var caller = signature.Principal.GetSignatureCaller();

        if (!signature.Succeeded || caller == null)
        {
            Refuse(context, http, clientId, signature.None ? AuthorizeFlow.MissingSignatureError : AuthorizeFlow.SomethingWentWrongError);

            return;
        }

        // The state was issued to one user of one portal; nobody else decides for them.
        if (decision != null && (decision.Request.UserId != caller.UserId || decision.Request.TenantId != caller.TenantId))
        {
            Refuse(context, http, clientId, AuthorizeFlow.SomethingWentWrongError);

            return;
        }

        OAuthApplication application;

        try
        {
            application = await applicationManager.FindByClientIdAsync(clientId, http.RequestAborted);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Every request writes it while the store is down: once a period per process, whatever client id it names.
            if (cacheProvider.TakeWarning(WarningMarks.GetWarningCacheKey(-1, "authorizeclient", ""), WarningMarks.DependencyDown))
            {
                logger.ErrorAuthorizeClient(clientId, e);
            }
            Refuse(context, http, clientId, AuthorizeFlow.SomethingWentWrongError);

            return;
        }

        // A client of any portal may ask, as long as it is enabled and open to other portals' users.
        if (application is not { Enabled: true, IsPublic: true })
        {
            if (application == null)
            {
                cleaner.ReportClientId(clientId);
            }

            Refuse(context, http, clientId, AuthorizeFlow.ClientNotFoundError);

            return;
        }

        // Only a decision that passed the checks above spends the state.
        if (decision != null)
        {
            ConsentRequest taken;
            try
            {
                taken = await consentState.TakeAsync(decision.State, http.RequestAborted);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // Another decision holds the state, or the lock or the cache did not answer: the state is not known to be spent.
                if (cacheProvider.TakeWarning(WarningMarks.GetWarningCacheKey(-1, "consentstatenottaken", ""), WarningMarks.DependencyDown))
                {
                    logger.WarningConsentStateNotTaken(clientId, e);
                }
                Refuse(context, http, clientId, Errors.TemporarilyUnavailable);

                return;
            }

            if (taken == null)
            {
                Refuse(context, http, clientId, Errors.InvalidRequest);

                return;
            }
        }

        http.Items[AuthorizeFlow.CallerItem] = caller;
    }

    private static void Refuse(ValidateAuthorizationRequestContext context, HttpContext http, string clientId, string error)
    {
        LoginPage.RedirectWithError(http.Response, clientId, error);
        context.HandleRequest();
    }
}
