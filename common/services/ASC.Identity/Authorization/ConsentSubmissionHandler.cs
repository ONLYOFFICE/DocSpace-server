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
/// The consent form, <c>POST /oauth2/authorize</c>. The form names only the client, the <c>client_state</c> value
/// and the scopes the user agreed to; the handler reads the authorization request that value names and puts it in the
/// form's place, so OpenIddict checks that request again as it checked it when it first arrived. A request is answered
/// by one decision: <see cref="AuthorizeSignatureHandler"/> takes it once the user and the client are checked. As the Java service did, <c>openid</c> needs no consent: it is granted with any other scope.
/// </summary>
public sealed class ConsentSubmissionHandler(
    ConsentState consentState,
    IdentitySettings settings,
    IFusionCacheProvider cacheProvider,
    ILogger<ConsentSubmissionHandler> logger) : IOpenIddictServerHandler<ExtractAuthorizationRequestContext>
{
    public static OpenIddictServerHandlerDescriptor Descriptor { get; } = OpenIddictServerHandlerDescriptor.CreateBuilder<ExtractAuthorizationRequestContext>()
        .UseSingletonHandler<ConsentSubmissionHandler>()
        .SetOrder(OpenIddictServerAspNetCoreHandlers.ExtractGetOrPostRequest<ExtractAuthorizationRequestContext>.Descriptor.Order - 500)
        .SetType(OpenIddictServerHandlerType.Custom)
        .Build();

    public async ValueTask HandleAsync(ExtractAuthorizationRequestContext context)
    {
        var request = context.Transaction.GetHttpRequest() ?? throw new InvalidOperationException("The authorization request has no HTTP request.");

        if (!HttpMethods.IsPost(request.Method))
        {
            return;
        }

        if (!request.HasFormContentType)
        {
            context.Reject(Errors.InvalidRequest, "The consent is not a form.");

            return;
        }

        var form = await request.ReadFormAsync(request.HttpContext.RequestAborted);

        ConsentRequest pending;
        try
        {
            pending = await consentState.PeekAsync(form[Parameters.State], request.HttpContext.RequestAborted);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Each decision while the cache is down would write it: once a period per process.
            if (cacheProvider.TakeWarning(WarningMarks.GetWarningCacheKey(-1, "consentstatenotread", ""), WarningMarks.DependencyDown))
            {
                logger.WarningConsentStateNotRead(form[Parameters.ClientId], e);
            }
            Refuse(context, form, Errors.TemporarilyUnavailable, "The state cannot be read now.");

            return;
        }

        if (pending == null || pending.IssuedOn + settings.ConsentRequestLifetime < DateTime.UtcNow)
        {
            Refuse(context, form, Errors.InvalidRequest, "The state is not one of a pending authorization request.");

            return;
        }

        var parameters = QueryHelpers.ParseQuery(pending.Query);

        if (!string.Equals(form[Parameters.ClientId], parameters.GetValueOrDefault(Parameters.ClientId), StringComparison.Ordinal))
        {
            Refuse(context, form, Errors.InvalidRequest, "The state belongs to a request of another client.");

            return;
        }

        var granted = form[Parameters.Scope].SelectMany(s => (s ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)).Distinct(StringComparer.Ordinal).ToImmutableArray();
        var asked = parameters.GetValueOrDefault(Parameters.Scope).SelectMany(s => (s ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToHashSet(StringComparer.Ordinal);

        granted = AuthorizeService.WithOpenId(granted, asked);

        // A request without a scope asked for every scope of the client; OpenIddict checks the granted ones against those,
        // and the action adds openid when it is one of them: the client is not read yet.
        var askedForEveryScope = asked.Count == 0;
        var withinTheRequest = askedForEveryScope || asked.IsSupersetOf(granted);

        if (withinTheRequest && !granted.IsEmpty)
        {
            parameters[Parameters.Scope] = string.Join(' ', granted);
        }

        request.Form = new FormCollection(parameters);
        request.ContentType = "application/x-www-form-urlencoded";
        request.HttpContext.Items[AuthorizeFlow.ConsentItem] = new ConsentDecision(form[Parameters.State], pending, granted, withinTheRequest, askedForEveryScope);
    }

    // The request is not read yet: the refusal names the client of the form, so the login page can name it too.
    private static void Refuse(ExtractAuthorizationRequestContext context, IFormCollection form, string error, string description)
    {
        context.Request = new OpenIddictRequest { ClientId = form[Parameters.ClientId] };
        context.Reject(error, description);
    }
}

/// <summary>What the user decided on the consent page: the scopes they agreed to, none when they refused.</summary>
/// <param name="State">The <c>client_state</c> value that names the request.</param>
/// <param name="Request">The authorization request the decision answers.</param>
/// <param name="Scopes">The scopes of the form.</param>
/// <param name="WithinTheRequest">False when the form names a scope the request did not ask for.</param>
/// <param name="AskedForEveryScope">True when the request named no scope, and so asked for every scope of the client.</param>
public sealed record ConsentDecision(string State, ConsentRequest Request, ImmutableArray<string> Scopes, bool WithinTheRequest, bool AskedForEveryScope);
