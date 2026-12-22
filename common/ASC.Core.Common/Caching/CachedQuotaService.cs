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

namespace ASC.Core.Caching;

[Scope(typeof(IQuotaService))]
internal class CachedQuotaService() : IQuotaService
{
    private readonly DbQuotaService _service;
    private readonly IFusionCache _cache;
    private readonly GeolocationHelper _geolocationHelper;
    private readonly bool _quotaCacheEnabled;
    private readonly TimeSpan _cacheExpiration = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan _quotasLockTimeout = TimeSpan.FromSeconds(30);

    private const string KeyQuota = "quota";
    private const string KeyQuotaRows = "quotarows";

    public CachedQuotaService(DbQuotaService service, IFusionCacheProvider cacheProvider, GeolocationHelper geolocationHelper, IConfiguration configuration) : this()
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _geolocationHelper = geolocationHelper;
        _cache = cacheProvider.GetMemoryCache();

        if (configuration["core:enable-quota-cache"] == null)
        {
            _quotaCacheEnabled = true;
        }
        else
        {
            _quotaCacheEnabled = !bool.TryParse(configuration["core:enable-quota-cache"], out var enabled) || enabled;
        }
    }

    public async Task<IEnumerable<TenantQuota>> GetTenantQuotasAsync()
    {
        if (!_quotaCacheEnabled)
        {
            return await _service.GetTenantQuotasAsync();
        }

        var geoKey = (await _geolocationHelper.GetIPGeolocationFromHttpContextAsync()).Key;

        // Mapping the list prices it through the payment services, so concurrent misses wait for one build instead
        // of each pricing the list again. The factory must never read the quota list itself: the wait for the key
        // would then never end, and the lock timeout is what turns such a cycle into a second build instead of a hang.
        return await _cache.GetOrSetAsync<IEnumerable<TenantQuota>>(KeyQuota + geoKey, async (ctx, _) =>
        {
            var result = await _service.GetTenantQuotasAsync();
            ctx.Tags = [CacheExtention.GetTenantQuotaTag(geoKey)];
            return ctx.Modified(result);
        }, opt =>
        {
            opt.Duration = _cacheExpiration;
            opt.LockTimeout = _quotasLockTimeout;
        });
    }

    public async Task<TenantQuota> GetTenantQuotaAsync(int id)
    {
        return (await GetTenantQuotasAsync()).SingleOrDefault(q => q.TenantId == id);
    }

    public async Task<TenantQuota> SaveTenantQuotaAsync(TenantQuota quota)
    {
        var q = await _service.SaveTenantQuotaAsync(quota);

        var tag = CacheExtention.GetTenantQuotaTag((await _geolocationHelper.GetIPGeolocationFromHttpContextAsync()).Key);
        await _cache.RemoveByTagAndNotifyAsync(tag);

        return q;
    }

    public Task RemoveTenantQuotaAsync(int id)
    {
        throw new NotImplementedException();
    }

    public async Task SetTenantQuotaRowAsync(TenantQuotaRow row, bool exchange)
    {
        await _service.SetTenantQuotaRowAsync(row, exchange);

        // One tenant-wide tag on every cached row list, whatever it contained. Tagging lists by the paths of
        // their rows left a list cached while the tenant had no rows yet (fresh portal) with no tags at all,
        // so no invalidation could ever reach it — that only went unnoticed while factory fills still
        // broadcast backplane evictions to the other services.
        await _cache.RemoveByTagAndNotifyAsync(CacheExtention.GetTenantQuotaRowsTag(row.TenantId));
    }

    public async Task<List<TenantQuotaRow>> AddToTenantQuotaRowsAsync(IReadOnlyList<TenantQuotaRow> rows)
    {
        var notStored = await _service.AddToTenantQuotaRowsAsync(rows);

        // the same tenant-wide tag as SetTenantQuotaRowAsync, once per tenant of the rows
        foreach (var tenantId in rows.Select(r => r.TenantId).Distinct())
        {
            await _cache.RemoveByTagAndNotifyAsync(CacheExtention.GetTenantQuotaRowsTag(tenantId));
        }

        return notStored;
    }

    public async Task<IEnumerable<TenantQuotaRow>> FindTenantQuotaRowsAsync(int tenantId)
    {
        var key = GetKey(tenantId);

        var result = await _cache.GetOrSetAsync<IEnumerable<TenantQuotaRow>>(key, async (ctx, token) =>
        {
            var result = await _service.FindTenantQuotaRowsAsync(tenantId);
            ctx.Tags = [CacheExtention.GetTenantQuotaRowsTag(tenantId)];
            return ctx.Modified(result);
        }, _cacheExpiration);

        return result;
    }

    public async Task<IEnumerable<TenantQuotaRow>> FindUserQuotaRowsAsync(int tenantId, Guid userId)
    {
        var key = GetKey(tenantId, userId);

        var result = await _cache.GetOrSetAsync<IEnumerable<TenantQuotaRow>>(key, async (ctx, token) =>
        {
            var result = await _service.FindUserQuotaRowsAsync(tenantId, userId);
            ctx.Tags = [CacheExtention.GetTenantQuotaRowsTag(tenantId)];
            return ctx.Modified(result);
        }, _cacheExpiration);

        return result;
    }

    private static string GetKey(int tenant)
    {
        return KeyQuotaRows + tenant;
    }

    private static string GetKey(int tenant, Guid userId)
    {
        return KeyQuotaRows + tenant + userId;
    }
}