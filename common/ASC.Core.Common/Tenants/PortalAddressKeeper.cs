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

namespace ASC.Core.Tenants;

/// <summary>
/// Keeps the addresses a portal without a domain of its own is opened by, from the requests of its owner: the
/// addresses its links may be built from (<see cref="PortalLinkAddress"/>). Only a self-hosted installation has
/// such portals. An address is taken from a request signed by the owner's session and from the request that starts
/// one (a sign-in, the setup wizard), not from a request signed by a key or a token.
/// </summary>
[Scope]
public class PortalAddressKeeper(
    TenantManager tenantManager,
    CoreBaseSettings coreBaseSettings,
    CoreSettings coreSettings,
    IServiceProvider serviceProvider,
    ILogger<PortalAddressKeeper> logger)
{
    /// <summary>
    /// Keeps the address of the request when <paramref name="userId"/> is the owner of the current portal. A
    /// failure is logged and does not fail the request: it does not depend on the address being kept.
    /// </summary>
    public async Task RememberAsync(HttpContext context, Guid userId)
    {
        if (context == null || !coreBaseSettings.Standalone || !PortalLinkAddress.IsSessionRequest(context.Request))
        {
            return;
        }

        var tenant = tenantManager.GetCurrentTenant(false);

        if (tenant == null ||
            userId != tenant.OwnerId ||
            PortalLinkAddress.HasOwnHost(tenant.GetTenantDomain(coreSettings, false), tenant.MappedDomain))
        {
            return;
        }

        try
        {
            var settingsManager = serviceProvider.GetRequiredService<SettingsManager>();
            var settings = await settingsManager.LoadAsync<TenantPortalAddressSettings>(tenant.Id);
            var addresses = PortalLinkAddress.Remember(settings.Addresses, context.Request.Headers.Origin, context.Request.Url());

            // two requests of the owner at once may each write a list without the other's address; the one that
            // is lost is added by the next request from it. A save that failed is logged by SettingsManager, and
            // the list of the request stays as it was read
            if (addresses != null && await settingsManager.SaveAsync(new TenantPortalAddressSettings { Addresses = addresses }, tenant.Id))
            {
                context.Items[PortalLinkAddress.KnownAddressesItem] = new KnownPortalAddresses(tenant.Id, addresses);
            }
        }
        catch (Exception e)
        {
            logger.WarningPortalAddressNotSaved(tenant.Id, e);
        }
    }
}
