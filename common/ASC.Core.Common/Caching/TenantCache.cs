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

/// <summary>
/// The portals a process has read, kept in the "memory" cache for <see cref="_expiration"/> under each name a portal
/// is asked for by: its id, its alias, its own domain and any other name a caller asked for and got it (an IP address
/// of a standalone installation). A portal read under one name is kept under its id, alias and domain at once, so the
/// next read under another of them asks nothing and gets the same object. A portal that is not found is not kept: it
/// may be registered a moment later.
/// <see cref="ResetAsync"/> drops a portal under all its names here and, through the backplane, in the other
/// processes; in a standalone installation it drops every portal (<see cref="CacheExtention.GetTenantsTag"/>).
/// </summary>
[Singleton]
internal class TenantCache(IFusionCacheProvider cacheProvider, CoreBaseSettings coreBaseSettings)
{
    private static readonly TimeSpan _expiration = TimeSpan.FromMinutes(2);
    private readonly IFusionCache _cache = cacheProvider.GetMemoryCache();

    public static string GetTenantCacheKey(int id)
    {
        return id.ToString(CultureInfo.InvariantCulture) + "tenant";
    }

    // A name is what a portal is looked up by before its id is known, so the key carries the name alone.
    public static string GetTenantCacheKey(string name)
    {
        return "tenantname" + name;
    }

    public ValueTask<Tenant> GetOrLoadAsync(int id, Func<Task<Tenant>> load)
    {
        return GetOrLoadByKeyAsync(GetTenantCacheKey(id), load);
    }

    public ValueTask<Tenant> GetOrLoadAsync(string name, Func<Task<Tenant>> load)
    {
        return GetOrLoadByKeyAsync(GetTenantCacheKey(name), load);
    }

    public Tenant GetOrLoad(string name, Func<Tenant> load)
    {
        var key = GetTenantCacheKey(name);

        Func<FusionCacheFactoryExecutionContext<Tenant>, CancellationToken, Tenant> factory = (ctx, token) =>
        {
            var tenant = load();
            if (tenant == null)
            {
                ctx.Options.SetSkipMemoryCacheWrite();

                return null;
            }

            var tags = GetTags(tenant.Id);
            ctx.Tags = tags;

            foreach (var otherKey in GetOtherCacheKeys(tenant, key))
            {
                _cache.Set(otherKey, tenant, _expiration, tags, token);
            }

            return tenant;
        };

        return _cache.GetOrSet(key, factory, _expiration, token: CancellationToken.None);
    }

    public ValueTask ResetAsync(int tenantId)
    {
        return _cache.RemoveByTagAndNotifyAsync(GetTags(tenantId)[0]);
    }

    private ValueTask<Tenant> GetOrLoadByKeyAsync(string key, Func<Task<Tenant>> load)
    {
        return _cache.GetOrSetAsync<Tenant>(key, async (ctx, token) =>
        {
            var tenant = await load();
            if (tenant == null)
            {
                ctx.Options.SetSkipMemoryCacheWrite();

                return null;
            }

            var tags = GetTags(tenant.Id);
            ctx.Tags = tags;

            foreach (var otherKey in GetOtherCacheKeys(tenant, key))
            {
                await _cache.SetAsync(otherKey, tenant, _expiration, tags, token);
            }

            return tenant;
        }, _expiration);
    }

    private string[] GetTags(int tenantId)
    {
        return [coreBaseSettings.Standalone ? CacheExtention.GetTenantsTag() : CacheExtention.GetTenantTag(tenantId)];
    }

    private static IEnumerable<string> GetOtherCacheKeys(Tenant tenant, string key)
    {
        string[] keys =
        [
            GetTenantCacheKey(tenant.Id),
            GetTenantCacheKey(tenant.Alias),
            string.IsNullOrEmpty(tenant.MappedDomain) ? null : GetTenantCacheKey(tenant.MappedDomain)
        ];

        return keys.Where(k => k != null && k != key);
    }
}
