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
/// and the scopes the user agreed to; the handler puts the authorization request that value carries in its place,
/// so OpenIddict checks that request again as it checked it when it first arrived.
/// </summary>
public sealed class ConsentSubmissionHandler(ConsentState consentState, IdentitySettings settings) : IOpenIddictServerHandler<ExtractAuthorizationRequestContext>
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
        var pending = consentState.Unprotect(form[Parameters.State]);

        if (pending == null || pending.IssuedOn + settings.ConsentRequestLifetime < DateTime.UtcNow)
        {
            context.Reject(Errors.InvalidRequest, "The state is not one of a pending authorization request.");

            return;
        }

        var parameters = QueryHelpers.ParseQuery(pending.Query);

        if (!string.Equals(form[Parameters.ClientId], parameters.GetValueOrDefault(Parameters.ClientId), StringComparison.Ordinal))
        {
            context.Reject(Errors.InvalidRequest, "The state belongs to a request of another client.");

            return;
        }

        var granted = form[Parameters.Scope].SelectMany(s => (s ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)).Distinct(StringComparer.Ordinal).ToImmutableArray();
        var asked = parameters.GetValueOrDefault(Parameters.Scope).SelectMany(s => (s ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToHashSet(StringComparer.Ordinal);

        // A request without a scope asked for every scope of the client; OpenIddict checks the granted ones against those.
        var withinTheRequest = asked.Count == 0 || asked.IsSupersetOf(granted);

        if (withinTheRequest && !granted.IsEmpty)
        {
            parameters[Parameters.Scope] = string.Join(' ', granted);
        }

        request.Form = new FormCollection(parameters);
        request.ContentType = "application/x-www-form-urlencoded";
        request.HttpContext.Items[AuthorizeFlow.ConsentItem] = new ConsentDecision(pending, granted, withinTheRequest);
    }
}

/// <summary>What the user decided on the consent page: the scopes they agreed to, none when they refused.</summary>
/// <param name="Request">The authorization request the decision answers.</param>
/// <param name="Scopes">The scopes of the form.</param>
/// <param name="WithinTheRequest">False when the form names a scope the request did not ask for.</param>
public sealed record ConsentDecision(ConsentRequest Request, ImmutableArray<string> Scopes, bool WithinTheRequest);
