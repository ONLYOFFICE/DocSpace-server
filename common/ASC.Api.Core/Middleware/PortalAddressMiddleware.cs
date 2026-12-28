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
/// Keeps the addresses a portal without a domain of its own was opened by, from the requests of its owner: the
/// addresses its links may be built from (<see cref="PortalLinkAddress"/>). Only a self-hosted installation has such
/// portals, and only their owner's requests read the stored list here.
/// </summary>
public class PortalAddressMiddleware(RequestDelegate next)
{
    public async Task Invoke(
        HttpContext context,
        TenantManager tenantManager,
        AuthContext authContext,
        CoreBaseSettings coreBaseSettings,
        CoreSettings coreSettings,
        ILogger<PortalAddressMiddleware> logger)
    {
        if (coreBaseSettings.Standalone && authContext.IsAuthenticated)
        {
            var tenant = tenantManager.GetCurrentTenant(false);

            if (tenant != null &&
                authContext.CurrentAccount.ID == tenant.OwnerId &&
                !PortalLinkAddress.HasOwnHost(tenant.GetTenantDomain(coreSettings, false), tenant.MappedDomain))
            {
                try
                {
                    var settingsManager = context.RequestServices.GetRequiredService<SettingsManager>();
                    var settings = await settingsManager.LoadAsync<TenantPortalAddressSettings>(tenant.Id);
                    var addresses = PortalLinkAddress.Remember(settings.Addresses, context.Request.Headers.Origin, context.Request.Url());

                    if (addresses != null)
                    {
                        // two requests of the owner at once may each write a list without the other's address;
                        // the one that is lost is added by the next request from it
                        if (await settingsManager.SaveAsync(new TenantPortalAddressSettings { Addresses = addresses }, tenant.Id))
                        {
                            context.Items[PortalLinkAddress.KnownAddressesItem] = new KnownPortalAddresses(tenant.Id, addresses);
                        }

                        // a save that failed is logged by SettingsManager; the list of the request stays as it was read
                    }
                }
                catch (Exception e)
                {
                    // a failed read; the request itself does not depend on the address being kept
                    logger.WarningPortalAddressNotSaved(tenant.Id, e);
                }
            }
        }

        await next.Invoke(context);
    }
}

public static class PortalAddressMiddlewareExtensions
{
    public static IApplicationBuilder UsePortalAddressMiddleware(this IApplicationBuilder builder)
    {
        return builder.UseMiddleware<PortalAddressMiddleware>();
    }
}
