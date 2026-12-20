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

namespace ASC.Common.Caching;

public static class CacheExtention
{
    private static readonly TimeSpan _notNullLockTimeout = TimeSpan.FromSeconds(1);

    public static IFusionCache GetMemoryCache(this IFusionCacheProvider cacheProvider)
    {
        return cacheProvider.GetCache("memory");
    }

    /// <summary>
    /// Reads the entry of <paramref name="key"/> or fills it with what <paramref name="factory"/> returns, and keeps
    /// nothing when that is null: the next read asks the factory again. For a value whose absence is not an answer
    /// worth keeping (a service that did not answer, a row that is not written yet). A call waits a second at most for
    /// another call that is filling the same key and then asks the factory by itself: calls for a value nobody gets
    /// do not wait one behind another, each for the factory of the one before it.
    /// </summary>
    public static ValueTask<T> GetOrSetNotNullAsync<T>(this IFusionCache cache, string key, Func<CancellationToken, Task<T>> factory, TimeSpan duration, CancellationToken token = default) where T : class
    {
        return cache.GetOrSetAsync<T>(key, async (ctx, ct) =>
        {
            var value = await factory(ct);
            if (value == null)
            {
                ctx.Options.SetSkipMemoryCacheWrite().SetSkipDistributedCacheWrite(true, true);
            }

            return value;
        }, options =>
        {
            options.Duration = duration;
            options.LockTimeout = _notNullLockTimeout;
        }, token: token);
    }

    /// <summary>
    /// Reads a value that several processes write to the default cache (an attempt counter, a one-time mark). With a
    /// distributed level the value is read there and not from a copy in the memory of this process, which a write of
    /// another process would leave stale; without one (<c>Redis:Enabled=false</c>) it is read from memory, where only
    /// the process that wrote it sees it. When the level fails, the value is read from the memory of this process too,
    /// where <see cref="SetSharedAsync"/> keeps it meanwhile: a counter goes on counting per process, and is not read
    /// as absent.
    /// </summary>
    public static async ValueTask<MaybeValue<T>> TryGetSharedAsync<T>(this IFusionCache cache, string key, CancellationToken token = default)
    {
        if (!cache.HasDistributedCache)
        {
            return await cache.TryGetAsync<T>(key, token: token);
        }

        try
        {
            return await cache.TryGetAsync<T>(key, SetSharedLevelOnly, token);
        }
        catch (FusionCacheDistributedCacheException)
        {
            return await cache.TryGetAsync<T>(key, SetMemoryOnly, token);
        }
    }

    /// <summary>
    /// Writes a value for <see cref="TryGetSharedAsync"/>, kept for <paramref name="duration"/>. When the distributed
    /// level fails, the value is kept in the memory of this process for the same time.
    /// </summary>
    public static async ValueTask SetSharedAsync<T>(this IFusionCache cache, string key, T value, TimeSpan duration, CancellationToken token = default)
    {
        if (!cache.HasDistributedCache)
        {
            await cache.SetAsync(key, value, options => options.SetDuration(duration).SetSkipBackplaneNotifications(true), token);

            return;
        }

        try
        {
            await cache.SetAsync(key, value, options => SetSharedLevelOnly(options.SetDuration(duration)), token);
        }
        catch (FusionCacheDistributedCacheException)
        {
            await cache.SetAsync(key, value, options => SetMemoryOnly(options.SetDuration(duration)), token);
        }
    }

    /// <summary>
    /// Removes a value written by <see cref="SetSharedAsync"/>. When the distributed level fails, the copy in the
    /// memory of this process is removed, and the value of the level stays until its duration ends.
    /// </summary>
    public static async ValueTask RemoveSharedAsync(this IFusionCache cache, string key, CancellationToken token = default)
    {
        if (!cache.HasDistributedCache)
        {
            await cache.RemoveAsync(key, options => options.SetSkipBackplaneNotifications(true), token);

            return;
        }

        try
        {
            await cache.RemoveAsync(key, SetSharedLevelOnly, token);
        }
        catch (FusionCacheDistributedCacheException)
        {
            await cache.RemoveAsync(key, SetMemoryOnly, token);
        }
    }

    // The distributed level alone, and its failure thrown instead of read as "no value".
    private static void SetSharedLevelOnly(FusionCacheEntryOptions options)
    {
        options.SetSkipMemoryCache().SetSkipBackplaneNotifications(true);
        options.ReThrowDistributedCacheExceptions = true;
        options.AllowBackgroundDistributedCacheOperations = false;
    }

    private static void SetMemoryOnly(FusionCacheEntryOptions options)
    {
        options.SetSkipDistributedCache(true, true).SetSkipBackplaneNotifications(true);
    }

    /// <summary>
    /// Removes a key from the "memory" cache AND tells the other nodes to drop it.
    /// The "memory" cache skips backplane notifications by default (an L1-only cache that notified on every
    /// factory fill turned shared keys into a cross-process DB ping-pong), so an invalidation that must be
    /// seen by other processes has to opt back in — always use this instead of a bare RemoveAsync.
    /// </summary>
    public static ValueTask RemoveAndNotifyAsync(this IFusionCache cache, string key, CancellationToken token = default)
    {
        return cache.RemoveAsync(key, options => options.SetSkipBackplaneNotifications(false), token);
    }

    /// <summary>
    /// Expires every "memory" cache entry carrying <paramref name="tag"/> on this node AND on the other nodes.
    /// Tag invalidation is a tag-timestamp entry, and with <c>options == null</c> FusionCache writes it with
    /// <c>TagsDefaultEntryOptions</c> — which, unlike the memory cache's <c>DefaultEntryOptions</c>, neither skips
    /// the distributed cache nor the backplane, so the timestamp lands in Redis where every process checks it.
    /// Do NOT pass <c>DefaultEntryOptions</c> here: with <c>SkipDistributedCacheWrite = true</c> the timestamp
    /// stays on one node and the other services keep serving stale data.
    /// </summary>
    public static ValueTask RemoveByTagAndNotifyAsync(this IFusionCache cache, string tag, CancellationToken token = default)
    {
        return cache.RemoveByTagAsync(tag, options: null, token);
    }

    public static string GetUserTag(int tenant, Guid userId)
    {
        return $"user-{tenant}-{userId}";
    }

    public static string GetUserPhotoTag(int tenant, Guid userId)
    {
        return $"userphoto-{tenant}-{userId}";
    }

    public static string GetSettingsTag(int tenant, string settingName)
    {
        return $"settings-{tenant}-{settingName}";
    }

    public static string GetSettingsTag(int tenant, Guid userId, string settingName)
    {
        return $"settings-{tenant}-{userId}-{settingName}";
    }

    public static string GetTenantQuotaTag(string key)
    {
        return $"quota-{key}";
    }

    /// <summary>
    /// Tenant-wide tag for every cached quota-row list (portal-wide and per-user) of the tenant.
    /// Deliberately not derived from the rows themselves: a list cached while the tenant has no rows yet
    /// would otherwise carry no tags and could never be expired.
    /// </summary>
    public static string GetTenantQuotaRowsTag(int tenant)
    {
        return $"quotarows-{tenant}";
    }

    public static string GetRelationTag(int tenant, Guid sourceUserId)
    {
        return $"relation-{tenant}-{sourceUserId}";
    }

    public static string GetGroupTag(int tenant, Guid id)
    {
        return $"group-{tenant}-{id}";
    }

    public static string GetGroupRefsTag(int tenant)
    {
        return $"refs-{tenant}";
    }

    public static string GetWebPluginsTag(int tenant)
    {
        return $"webplugin-{tenant}";
    }

    public static string GetProviderFileTag(string selector, int id, string fileId)
    {
        return $"provider-file-{selector}-{id}-{fileId}";
    }

    public static string GetProviderFolderTag(string selector, int id, string folderId)
    {
        return $"provider-folder-{selector}-{id}-{folderId}";
    }

    public static string GetProviderFolderItemsTag(string selector, int id, string folderId)
    {
        return $"provider-folder-items-{selector}-{id}-{folderId}";
    }

    // The tag of the marks a listing of a connected storage sets while it waits for the storage: every reset of an
    // entry of that storage removes it, so the listing can tell that a reset came in the meantime.
    public static string GetProviderListingTag(string selector, int id)
    {
        return $"provider-listing-{selector}-{id}";
    }

    public static string GetProviderTag(string selector, int id)
    {
        return $"provider-{selector}-{id}";
    }

    public static string GetWebItemSecurityTag(int tenant)
    {
        return $"webItem-{tenant}";
    }

    /// <summary>
    /// Drops every entry of the "memory" cache in this process and, over the backplane, in the other processes: for
    /// the one case where all that the processes keep is stale at once, a restore on a standalone installation
    /// (<c>RestorePortalTask</c>). The mark of the clear is kept out of the distributed level: the default cache keeps its own
    /// mark there under the same key, so a mark written there would drop the entries of the default cache as well.
    /// Without a backplane (<c>Redis:Enabled=false</c>) only this process is cleared.
    /// </summary>
    public static ValueTask ClearAndNotifyAsync(this IFusionCache cache, CancellationToken token = default)
    {
        return cache.ClearAsync(false, new FusionCacheEntryOptions
        {
            SkipDistributedCacheRead = true,
            SkipDistributedCacheWrite = true,
            SkipBackplaneNotifications = false
        }, token);
    }

    public static string GetTenantTag(int tenant)
    {
        return "tenant-" + tenant.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The tag of every cached tenant of a standalone installation, where a change of one portal drops them all: an
    /// address without a portal name (an IP address) is answered with a portal chosen among all of them.
    /// </summary>
    public static string GetTenantsTag()
    {
        return "tenants";
    }

    public static string GetTenantSettingsTag(int tenant, string key)
    {
        return $"settings-{tenant}-{key}";
    }

    public static string GetMetadataTemplatesTag(int tenant)
    {
        return $"metadatatemplates-{tenant}";
    }
}
