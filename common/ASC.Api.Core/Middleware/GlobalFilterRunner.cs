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
/// Puts a request that no controller serves (the handshake of a socket) through the global filters of the API, the ones
/// in <see cref="MvcOptions.Filters"/>. A filter that decides by the portal, the user or the attributes of the action
/// guards such a request as it guards an action. One that decides by something else sees the request itself, not an
/// action: <see cref="TenantStatusFilter"/> lets some endings of the path through during maintenance, so the endpoint must
/// serve no path of the caller's choice; the authorization filter of MVC passes an endpoint that allows anonymous callers.
/// The authorization and the resource filters run, in the order MVC runs them; the action, result and exception filters
/// shape the answer of an action and have nothing to act on here.
/// </summary>
public class GlobalFilterRunner(IOptions<MvcOptions> options)
{
    /// <summary>
    /// Runs the filters for <paramref name="action"/>, whose <see cref="ActionDescriptor.EndpointMetadata"/> carries the
    /// attributes a controller action would have. Returns the result a filter refused the request with, not executed, or
    /// null when every filter let it through.
    /// </summary>
    public async Task<IActionResult> RunAsync(HttpContext httpContext, ActionDescriptor action)
    {
        var filters = options.Value.Filters
            .OrderBy(filter => (filter as IOrderedFilter)?.Order ?? 0)
            .Select(filter => filter is IFilterFactory factory ? factory.CreateInstance(httpContext.RequestServices) : filter)
            .ToList();
        var actionContext = new ActionContext(httpContext, httpContext.GetRouteData(), action);

        var authorization = new AuthorizationFilterContext(actionContext, filters);
        foreach (var filter in filters)
        {
            if (filter is IAsyncAuthorizationFilter asyncFilter)
            {
                await asyncFilter.OnAuthorizationAsync(authorization);
            }
            else if (filter is IAuthorizationFilter syncFilter)
            {
                syncFilter.OnAuthorization(authorization);
            }

            if (authorization.Result is not null)
            {
                return authorization.Result;
            }
        }

        var passed = false;
        var executing = new ResourceExecutingContext(actionContext, filters, []);
        await RunResourceFilterAsync(0);

        // A filter that neither sets a result nor calls the next one stops an action as well.
        return passed ? null : executing.Result ?? new ForbidResult();

        async Task<ResourceExecutedContext> RunResourceFilterAsync(int index)
        {
            var executed = new ResourceExecutedContext(actionContext, filters);
            if (index == filters.Count)
            {
                passed = true;
                return executed;
            }

            switch (filters[index])
            {
                case IAsyncResourceFilter asyncFilter:
                    await asyncFilter.OnResourceExecutionAsync(executing, () => RunResourceFilterAsync(index + 1));
                    return executed;

                case IResourceFilter syncFilter:
                    syncFilter.OnResourceExecuting(executing);
                    if (executing.Result is null)
                    {
                        syncFilter.OnResourceExecuted(await RunResourceFilterAsync(index + 1));
                    }
                    return executed;

                default:
                    return await RunResourceFilterAsync(index + 1);
            }
        }
    }
}
