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

namespace ASC.Identity.Extensions;

/// <summary>
/// Takes the portal API's global filters off the actions of this service, and off no other: the monolith hosts
/// them next to every other API. The filters decide by the portal of the request host and by the portal session,
/// and the service has neither: its caller and portal come from the signature, which only the portal API issues,
/// behind those filters. The filter that requires an authenticated caller stays.
/// </summary>
public sealed class PortalFilterRemover : IActionDescriptorProvider
{
    internal static readonly Type[] PortalFilters =
    [
        typeof(TenantStatusFilter),
        typeof(PaymentFilter),
        typeof(AiFeatureFilter),
        typeof(IpSecurityFilter),
        typeof(ProductSecurityFilter),
        typeof(ApiKeyScopesFilter)
    ];

    /// <summary>After the controller actions are built (-1000).</summary>
    public int Order => 0;

    public void OnProvidersExecuting(ActionDescriptorProviderContext context)
    {
    }

    public void OnProvidersExecuted(ActionDescriptorProviderContext context)
    {
        var assembly = typeof(PortalFilterRemover).Assembly;

        foreach (var action in context.Results.OfType<ControllerActionDescriptor>().Where(a => a.ControllerTypeInfo.Assembly == assembly))
        {
            foreach (var filter in action.FilterDescriptors.Where(f => f.Filter is TypeFilterAttribute t && PortalFilters.Contains(t.ImplementationType)).ToList())
            {
                action.FilterDescriptors.Remove(filter);
            }
        }
    }
}
