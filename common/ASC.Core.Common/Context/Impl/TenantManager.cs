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

using Microsoft.AspNetCore.Builder;

namespace ASC.Core;

[Scope]
public class TenantManager(
    ITenantService tenantService,
    IQuotaService quotaService,
    IHttpContextAccessor httpContextAccessor,
    ITariffService tariffService,
    CoreBaseSettings coreBaseSettings,
    CoreSettings coreSettings,
    IDistributedLockProvider distributedLockProvider)
{
    private Tenant _currentTenant;
    public const string CouldNotResolveCurrentTenant = "Could not resolve current tenant :-(.";

    private const string CurrentTenant = "CURRENT_TENANT";

    private static readonly List<string> _thisCompAddresses = [];


    static TenantManager()
    {
        _thisCompAddresses.Add("localhost");
        _thisCompAddresses.Add(Dns.GetHostName().ToLowerInvariant());
        _thisCompAddresses.AddRange(Dns.GetHostAddresses("localhost").Select(a => a.ToString()));
        try
        {
            _thisCompAddresses.AddRange(Dns.GetHostAddresses(Dns.GetHostName()).Select(a => a.ToString()));
        }
        catch
        {
            // ignore
        }

        // Additional host names that should resolve to the default local tenant.
        // Consumed by dev setups that front the app with a friendly HTTPS host
        // (e.g. Aspire AppHost publishes docspace.dev.localhost on :443 → openresty → backend).
        var extraAliases = Environment.GetEnvironmentVariable("CORE__LOCAL_ADDRESSES");
        if (!string.IsNullOrWhiteSpace(extraAliases))
        {
            foreach (var alias in extraAliases.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                _thisCompAddresses.Add(alias.ToLowerInvariant());
            }
        }
    }


    public async Task<List<Tenant>> GetTenantsAsync(bool active = true)
    {
        return (await tenantService.GetTenantsAsync(default, active)).ToList();
    }

    public Task<IEnumerable<Tenant>> GetTenantsAsync(List<int> ids)
    {
        return tenantService.GetTenantsAsync(ids);
    }

    /// <summary>
    /// The ids of the portals in any of the given states, e.g. the active and the blocked ones the retention job walks.
    /// Only the ids: a caller walking many portals reads each one as it comes to it.
    /// </summary>
    public async Task<List<int>> GetTenantIdsByStatusAsync(params TenantStatus[] statuses)
    {
        return (await tenantService.GetTenantIdsByStatusAsync(statuses)).ToList();
    }

    public Task<Tenant> GetTenantAsync(int tenantId)
    {
        return tenantService.GetTenantAsync(tenantId);
    }

    public async Task<Tenant> GetTenantAsync(string domain, bool firstIfNotFoundForStandalone = true)
    {
        if (string.IsNullOrEmpty(domain))
        {
            return null;
        }

        Tenant t = null;
        if (_thisCompAddresses.Contains(domain, StringComparer.InvariantCultureIgnoreCase))
        {
            t = await tenantService.GetTenantAsync("localhost");
        }
        var isAlias = false;
        if (t == null)
        {
            var baseUrl = coreSettings.BaseDomain;
            if (!string.IsNullOrEmpty(baseUrl) && domain.EndsWith("." + baseUrl, StringComparison.InvariantCultureIgnoreCase))
            {
                isAlias = true;
                t = await tenantService.GetTenantAsync(domain[..(domain.Length - baseUrl.Length - 1)]);
            }
        }

        t ??= await tenantService.GetTenantAsync(domain);

        if (t == null && coreBaseSettings.Standalone && !isAlias && firstIfNotFoundForStandalone)
        {
            t = await tenantService.GetTenantForStandaloneWithoutAliasAsync(domain);
        }

        return t;
    }


    public async Task SetTenantVersionAsync(Tenant tenant, int version)
    {
        ArgumentNullException.ThrowIfNull(tenant);

        if (tenant.Version != version)
        {
            tenant.Version = version;
            await SaveTenantAsync(tenant);
        }
        else
        {
            throw new ArgumentException("This is current version already");
        }
    }

    public async Task<Tenant> SaveTenantAsync(Tenant tenant)
    {
        var newTenant = await tenantService.SaveTenantAsync(coreSettings, tenant);
        if (CallContext.GetData(CurrentTenant) is Tenant)
        {
            SetCurrentTenant(newTenant);
        }

        return newTenant;
    }

    public async Task<Tenant> RestoreTenantAsync(Tenant oldTenant, Tenant newTenant)
    {
        newTenant = await tenantService.RestoreTenantAsync(oldTenant, newTenant, coreSettings);
        SetCurrentTenant(newTenant);

        return newTenant;
    }

    public async Task RemoveTenantAsync(Tenant tenant, bool auto = false)
    {
        await tenantService.RemoveTenantAsync(tenant, auto);
    }

    public Task<Tenant> GetCurrentTenantAsync(bool throwIfNotFound, HttpContext context)
    {
        return _currentTenant != null ?
            Task.FromResult(_currentTenant) :
            GetCurrentTenantFromDbAsync(throwIfNotFound, context);
    }

    private async Task<Tenant> GetCurrentTenantFromDbAsync(bool throwIfNotFound, HttpContext context)
    {
        if (_currentTenant != null)
        {
            return _currentTenant;
        }

        Tenant tenant = null;

        if (context != null)
        {
            tenant = context.Items[CurrentTenant] as Tenant;
            if (tenant == null)
            {
                tenant = await GetTenantAsync(context.Request.Url().Host);
                context.Items[CurrentTenant] = tenant;
            }

            if (tenant == null)
            {
                string origin = context.Request.Headers.Origin;

                // a browser sends "Origin: null" from a sandboxed page: it names no portal
                if (Uri.TryCreate(origin, UriKind.Absolute, out var originUri))
                {
                    tenant = await GetTenantAsync(originUri.Host);
                    context.Items[CurrentTenant] = tenant;
                }
            }
        }

        if (tenant == null && throwIfNotFound)
        {
            throw new Exception(CouldNotResolveCurrentTenant);
        }

        _currentTenant = tenant;

        return tenant;
    }

    public int GetCurrentTenantId()
    {
        return GetCurrentTenant().Id;
    }


    public Tenant GetCurrentTenant(bool throwIfNotFound = true)
    {
        if (_currentTenant != null)
        {
            return _currentTenant;
        }

        if (throwIfNotFound)
        {
            throw new Exception(CouldNotResolveCurrentTenant);
        }

        return null;
    }

    private async Task<Tenant> GetTenantByOrigin(HttpContext context)
    {
        Tenant tenant = null;

        string origin = context.Request.Headers.Origin;

        // a browser sends "Origin: null" from a sandboxed page: it names no portal
        if (Uri.TryCreate(origin, UriKind.Absolute, out var originUri))
        {
            tenant = await GetTenantAsync(originUri.Host, firstIfNotFoundForStandalone: false);
        }

        return tenant;
    }

    /// <summary>
    /// The portal the <c>origin</c> query parameter names, or null. The editing service's calls come by one internal
    /// address for every portal of the installation and carry the portal's public address there. The parameter only
    /// selects among the portals: a host that is no portal's address selects none, and the request's own host decides.
    /// </summary>
    private async Task<Tenant> GetTenantByOriginQuery(HttpContext context)
    {
        var origin = context.Request.OriginQuery();

        return origin != null ? await GetTenantAsync(origin.Host, firstIfNotFoundForStandalone: false) : null;
    }

    public void SetCurrentTenant(Tenant tenant)
    {
        if (tenant != null)
        {
            _currentTenant = tenant;
            httpContextAccessor?.HttpContext?.Items[CurrentTenant] = tenant;

            CultureInfo.CurrentCulture = tenant.GetCulture();
            CultureInfo.CurrentUICulture = tenant.GetCulture();
        }
    }

    public async Task SetCurrentTenantAsync()
    {
        var context = httpContextAccessor?.HttpContext;
        Tenant tenant = null;
        if (context != null)
        {
            if (coreBaseSettings.Standalone)
            {
                tenant = await GetTenantByOrigin(context);
            }

            tenant ??= await GetTenantByOriginQuery(context);

            tenant ??= await GetTenantAsync(context.Request.Url().Host);

            if (tenant == null && !coreBaseSettings.Standalone)
            {
                tenant = await GetTenantByOrigin(context);
            }
        }

        SetCurrentTenant(tenant);
    }

    public async Task<Tenant> SetCurrentTenantAsync(int tenantId)
    {
        var result = await GetTenantAsync(tenantId);
        SetCurrentTenant(result);

        return result;
    }

    public async Task CheckTenantAddressAsync(string address)
    {
        await tenantService.ValidateDomainAsync(address);
    }

    public async Task<IEnumerable<TenantVersion>> GetTenantVersionsAsync()
    {
        return await tenantService.GetTenantVersionsAsync();
    }


    public async Task<List<TenantQuota>> GetTenantQuotasAsync()
    {
        return await GetTenantQuotasAsync(all: false, wallet: false);
    }

    public async Task<List<TenantQuota>> GetTenantQuotasAsync(bool all, bool? additional = null, bool? wallet = null)
    {
        return (await quotaService.GetTenantQuotasAsync())
            .Where(q => IsTenantQuotaVisible(q, all, additional, wallet))
            .OrderByDescending(q => q.TenantId)
            .ToList();

        static bool IsTenantQuotaVisible(TenantQuota q, bool all, bool? additional, bool? wallet)
        {
            if (q.TenantId >= 0)
            {
                return false;
            }

            if (!all && !q.Visible)
            {
                return false;
            }

            if (additional.HasValue && additional.Value != q.Additional)
            {
                return false;
            }

            if (wallet.HasValue && wallet.Value != q.Wallet)
            {
                return false;
            }

            return true;
        }
    }

    public async Task<TenantQuota> GetCurrentTenantQuotaAsync(bool refresh = false)
    {
        return await GetTenantQuotaAsync(GetCurrentTenantId(), refresh);
    }

    public async Task<TenantQuota> GetTenantQuotaAsync(int tenant, bool refresh = false)
    {
        var defaultQuota = await quotaService.GetTenantQuotaAsync(tenant) ?? await quotaService.GetTenantQuotaAsync(Tenant.DefaultTenant) ?? TenantQuota.Default;
        if (defaultQuota.TenantId != tenant && tariffService != null)
        {
            var tariff = await tariffService.GetTariffAsync(tenant, refresh: refresh);

            TenantQuota currentQuota = null;
            foreach (var tariffRow in tariff.Quotas)
            {
                var quota = await quotaService.GetTenantQuotaAsync(tariffRow.Id);

                quota *= tariffRow.Quantity;

                quota.DueDate = tariffRow.DueDate;

                currentQuota += quota;
            }

            return currentQuota;
        }

        return defaultQuota;
    }

    public async Task<Dictionary<string, Dictionary<string, decimal>>> GetProductPriceInfoAsync(bool all = false, bool wallet = false)
    {
        var quotas = (await GetTenantQuotasAsync(all: all, wallet: wallet))
            .Where(q => !string.IsNullOrEmpty(q.ProductId + q.ServiceName))
            .ToDictionary(q => q.GetPaymentId(), q => q.Name);

        var prices = await tariffService.GetProductPriceInfoAsync(wallet, [.. quotas.Keys]);
        var result = prices.ToDictionary(price => quotas.GetValueOrDefault(price.Key), price => price.Value);

        return result;
    }

    /// <summary>
    /// Returns the prices of the given products, as product id to currency code to unit price. All the products go
    /// to the payment services in one request.
    /// </summary>
    public async Task<Dictionary<string, Dictionary<string, decimal>>> GetProductPriceInfoAsync(List<string> productIds, bool wallet)
    {
        if (productIds.Count == 0)
        {
            return [];
        }

        return await tariffService.GetProductPriceInfoAsync(wallet, productIds);
    }

    public async Task<TenantQuota> SaveTenantQuotaAsync(TenantQuota quota)
    {
        quota = await quotaService.SaveTenantQuotaAsync(quota);

        return quota;
    }

    public async Task SetTenantQuotaRowAsync(TenantQuotaRow row, bool exchange)
    {
        await using (await distributedLockProvider.TryAcquireFairLockAsync($"quota_{row.TenantId}_{row.Path}_{row.UserId}"))
        {
            await quotaService.SetTenantQuotaRowAsync(row, exchange);
        }
    }

    /// <summary>
    /// Adds the counter of each row to its stored row: one transaction for all of them, and no lock, since the addition
    /// is one statement per row that the database applies whole. A row that is not stored yet goes the way of
    /// <see cref="SetTenantQuotaRowAsync"/>, whose lock keeps two first writes from adding the row twice.
    /// </summary>
    public async Task AddToTenantQuotaRowsAsync(IReadOnlyList<TenantQuotaRow> rows)
    {
        foreach (var row in await quotaService.AddToTenantQuotaRowsAsync(rows))
        {
            await SetTenantQuotaRowAsync(row, true);
        }
    }

    public async Task<List<TenantQuotaRow>> FindTenantQuotaRowsAsync(int tenantId)
    {
        return (await quotaService.FindTenantQuotaRowsAsync(tenantId)).ToList();
    }

    public void ValidateTenantName(string name)
    {
        tenantService.ValidateTenantName(name);
    }

    public async Task<bool> IsForbiddenDomainAsync(string domain)
    {
        return await tenantService.IsForbiddenDomainAsync(domain);
    }
}

public class TenantMiddleware(RequestDelegate next)
{
    public async Task Invoke(HttpContext context, TenantManager tenantManager, CoreBaseSettings coreBaseSettings, CoreSettings coreSettings)
    {
        await tenantManager.SetCurrentTenantAsync();

        // A portal of a self-hosted installation without a domain of its own tells its address from a Host that the
        // sender of a request chose by the addresses its owner opened it by. They are read here, before any link is
        // built, because the links are built by synchronous code (BaseCommonLinkUtility.ServerRootPath).
        var tenant = coreBaseSettings.Standalone ? tenantManager.GetCurrentTenant(false) : null;
        if (tenant != null && !PortalLinkAddress.HasOwnHost(tenant.GetTenantDomain(coreSettings, false), tenant.MappedDomain))
        {
            var settings = await context.RequestServices.GetRequiredService<SettingsManager>().LoadAsync<TenantPortalAddressSettings>(tenant.Id);
            context.Items[PortalLinkAddress.KnownAddressesItem] = new KnownPortalAddresses(tenant.Id, settings.Addresses);
        }

        await next.Invoke(context);
    }
}

public static class TenantMiddlewareExtensions
{
    public static IApplicationBuilder UseTenantMiddleware(this IApplicationBuilder builder)
    {
        return builder.UseMiddleware<TenantMiddleware>();
    }
}
