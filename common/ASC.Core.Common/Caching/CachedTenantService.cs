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

[Scope(typeof(ITenantService))]
internal class CachedTenantService : ITenantService
{
    private readonly DbTenantService _service;
    private readonly TenantCache _tenantCache;
    private static readonly TimeSpan _settingsExpiration = TimeSpan.FromMinutes(2);
    private const float SettingsEagerRefreshThreshold = 0.5f;
    private readonly IFusionCache _fusionCache;

    public CachedTenantService(DbTenantService service, TenantCache tenantCache, IFusionCacheProvider cacheProvider)
    {
        _fusionCache = cacheProvider.GetMemoryCache();
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _tenantCache = tenantCache;
    }

    public async Task ValidateDomainAsync(string domain)
    {
        await _service.ValidateDomainAsync(domain);
    }

    public async Task<bool> IsForbiddenDomainAsync(string domain)
    {
        return await _service.IsForbiddenDomainAsync(domain);
    }

    public void ValidateTenantName(string name)
    {
        _service.ValidateTenantName(name);
    }

    public async Task<IEnumerable<Tenant>> GetTenantsAsync(string login, string passwordHash)
    {
        return await _service.GetTenantsAsync(login, passwordHash);
    }

    public async Task<IEnumerable<Tenant>> GetTenantsAsync(DateTime from, bool active = true)
    {
        return await _service.GetTenantsAsync(from, active);
    }

    public async Task<IEnumerable<Tenant>> GetTenantsAsync(List<int> ids)
    {
        return await _service.GetTenantsAsync(ids);
    }

    public async Task<IEnumerable<int>> GetTenantIdsByStatusAsync(IEnumerable<TenantStatus> statuses)
    {
        return await _service.GetTenantIdsByStatusAsync(statuses);
    }

    public async Task<Tenant> RestoreTenantAsync(Tenant oldTenant, Tenant newTenant, CoreSettings coreSettings)
    {
        newTenant = await _service.RestoreTenantAsync(oldTenant, newTenant, coreSettings);
        await _tenantCache.ResetAsync(oldTenant.Id);
        await _tenantCache.ResetAsync(newTenant.Id);
        return newTenant;
    }

    public async Task<Tenant> GetTenantAsync(int id)
    {
        return await _tenantCache.GetOrLoadAsync(id, () => _service.GetTenantAsync(id));
    }

    public async Task<Tenant> GetTenantAsync(string domain)
    {
        // the cache has no entry for no name, and the service answers such a request itself
        return string.IsNullOrEmpty(domain)
            ? await _service.GetTenantAsync(domain)
            : await _tenantCache.GetOrLoadAsync(domain, () => _service.GetTenantAsync(domain));
    }

    public async Task<Tenant> GetTenantForStandaloneWithoutAliasAsync(string ip)
    {
        return string.IsNullOrEmpty(ip)
            ? await _service.GetTenantForStandaloneWithoutAliasAsync(ip)
            : await _tenantCache.GetOrLoadAsync(ip, () => _service.GetTenantForStandaloneWithoutAliasAsync(ip));
    }

    public async Task<Tenant> SaveTenantAsync(CoreSettings coreSettings, Tenant tenant)
    {
        tenant = await _service.SaveTenantAsync(coreSettings, tenant);
        await _tenantCache.ResetAsync(tenant.Id);

        return tenant;
    }

    public async Task<Tenant> RegisterTenantAsync(CoreSettings coreSettings, Tenant tenant, UserInfo owner, string ownerPasswordHash)
    {
        tenant = await _service.RegisterTenantAsync(coreSettings, tenant, owner, ownerPasswordHash);
        return tenant;
    }

    public async Task RemoveTenantAsync(Tenant tenant, bool auto = false)
    {
        await _service.RemoveTenantAsync(tenant, auto);
        await _tenantCache.ResetAsync(tenant.Id);
    }

    public async Task PermanentlyRemoveTenantAsync(int id)
    {
        await _service.PermanentlyRemoveTenantAsync(id);
        await _tenantCache.ResetAsync(id);
    }

    public async Task<IEnumerable<TenantVersion>> GetTenantVersionsAsync()
    {
        return await _service.GetTenantVersionsAsync();
    }

    public async Task<byte[]> GetTenantSettingsAsync(int tenant, string key)
    {
        var cacheKey = GetCacheKey(tenant, key);

        var data = await _fusionCache.GetOrSetAsync<byte[]>(cacheKey, async (ctx, token) =>
        {
            var data = await _service.GetTenantSettingsAsync(tenant, key);

            return ctx.Modified(data);
        }, ApplySettingsOptions, [CacheExtention.GetTenantSettingsTag(tenant, key)]);

        return data == null ? null : data.Length == 0 ? null : data;
    }

    public byte[] GetTenantSettings(int tenant, string key)
    {
        var cacheKey = GetCacheKey(tenant, key);
        var data = _fusionCache.GetOrSet<byte[]>(cacheKey, (ctx, token) =>
        {
            var data = _service.GetTenantSettings(tenant, key);

            return ctx.Modified(data);
        }, ApplySettingsOptions, [CacheExtention.GetTenantSettingsTag(tenant, key)]);

        return data == null ? null : data.Length == 0 ? null : data;
    }

    /// <summary>
    /// The options of a cached setting. A setting is read synchronously on the path of every request: the domain of
    /// the portal for the log, the address of the server in the links of a file. When its entry runs out, one reader
    /// reads the database under the lock of the key and the others wait for that lock, each on its thread; while the
    /// connection pool is busy that read waits for a connection, and the requests that hold the connections cannot go
    /// on, because no thread is free for them. So an entry that is in use is read again in the background once
    /// <see cref="SettingsEagerRefreshThreshold"/> of its life has passed, and its readers keep the value they have.
    /// A save drops the entry through <see cref="DropSavedSettingAsync"/>, which such a background read cannot undo.
    /// </summary>
    internal static void ApplySettingsOptions(FusionCacheEntryOptions options)
    {
        options.SetDuration(_settingsExpiration).SetEagerRefresh(SettingsEagerRefreshThreshold);
    }

    public async Task SetTenantSettingsAsync(int tenant, string key, byte[] data)
    {
        await _service.SetTenantSettingsAsync(tenant, key, data);

        await DropSavedSettingAsync(_fusionCache, GetCacheKey(tenant, key), CacheExtention.GetTenantSettingsTag(tenant, key), () => _service.GetTenantSettingsAsync(tenant, key));
    }

    /// <summary>
    /// Drops the cached copies of a setting that has just been saved. The background read of an entry in use
    /// (<see cref="ApplySettingsOptions"/>) can have taken the row before the save and end after the removal, and
    /// the cache keeps what such a read took. So the setting is read once more here: that read waits for a
    /// background read that runs, and when the value it gets is not the one it has read itself after the save, the
    /// entry is dropped again. Only one read of a key runs at a time, so none that began before the save is left
    /// then. A failure of that read is left to the next reader. This holds for the process that saves; in another
    /// process a background read that runs while the notification of the removal arrives can still keep the value
    /// from before the save until its entry is read again in the background or runs out
    /// (TenantSettingsCacheRefreshTests: FusionCache_ARemoveByTagOfAnotherProcessWhileABackgroundReadRuns_ThatReadLeavesWhatItTook).
    /// </summary>
    internal static async Task DropSavedSettingAsync(IFusionCache cache, string cacheKey, string tag, Func<Task<byte[]>> readAfterTheSave)
    {
        await cache.RemoveByTagAndNotifyAsync(tag);

        var readHere = false;
        try
        {
            await cache.GetOrSetAsync<byte[]>(cacheKey, async (ctx, _) =>
            {
                readHere = true;

                return ctx.Modified(await readAfterTheSave());
            }, ApplySettingsOptions, [tag]);
        }
        catch (Exception)
        {
            // The setting is saved and its entry dropped, so the save does not fail on this read: the next reader
            // reads the row itself and reports what it gets.
        }

        if (!readHere)
        {
            await cache.RemoveByTagAndNotifyAsync(tag);
        }
    }

    private string GetCacheKey(int tenant, string key)
    {
        return $"settings/{tenant}/{key.ToLowerInvariant()}";
    }
}
