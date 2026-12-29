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

namespace ASC.Api.Core.Middleware;

/// <summary>
/// Serves a request signed in by the session cookie, of a method other than GET, HEAD, OPTIONS and TRACE, only when a
/// page of the portal, a program or an origin that CORS allows credentials sent it.
/// </summary>
/// <remarks>
/// A request with an <c>Authorization</c> header is served as before: the server rendering of the client passes the
/// browser's headers on together with that header, and pages of other sites call the API with a token or with Basic
/// credentials. A request with neither <c>Sec-Fetch-Site</c> nor <c>Origin</c> is taken for a program. With <c>Origin</c>
/// alone the hosts are compared, not the ports: a page of another port of the portal's host passes.
/// </remarks>
public class CrossSiteRequestMiddleware(RequestDelegate next)
{
    public async Task Invoke(HttpContext context, AuthContext authContext, TenantManager tenantManager)
    {
        if (authContext.IsAuthenticated
            && !IsReading(context.Request.Method)
            && string.IsNullOrEmpty(context.Request.Headers.Authorization)
            && IsFromAnotherSite(context.Request, tenantManager)
            && !await IsAllowedByCorsAsync(context))
        {
            throw new SecurityException($"The request to {context.Request.Host} comes from another site: {context.Request.Headers.Origin}");
        }

        await next.Invoke(context);
    }

    private static bool IsReading(string method)
    {
        return HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method) || HttpMethods.IsTrace(method);
    }

    private static bool IsFromAnotherSite(HttpRequest request, TenantManager tenantManager)
    {
        var fetchSite = request.Headers["Sec-Fetch-Site"].ToString();

        if (fetchSite.Length > 0)
        {
            return fetchSite is not ("same-origin" or "none");
        }

        return !string.IsNullOrEmpty(request.Headers.Origin) && !tenantManager.IsPortalOrigin(request);
    }

    private static async Task<bool> IsAllowedByCorsAsync(HttpContext context)
    {
        var policyProvider = context.RequestServices.GetRequiredService<ICorsPolicyProvider>();
        var policy = await policyProvider.GetPolicyAsync(context, CorsPoliciesEnums.DynamicCorsPolicyName);

        return policy is { SupportsCredentials: true } && policy.IsOriginAllowed(context.Request.Headers.Origin.ToString());
    }
}

public static class CrossSiteRequestMiddlewareExtensions
{
    public static IApplicationBuilder UseCrossSiteRequestMiddleware(this IApplicationBuilder builder)
    {
        return builder.UseMiddleware<CrossSiteRequestMiddleware>();
    }
}
