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

namespace ASC.Core.Common.Settings;

[Scope]
public class SettingsManager(
    IServiceProvider serviceProvider,
    ILogger<SettingsManager> logger,
    AuthContext authContext,
    TenantManager tenantManager,
    IDbContextFactory<WebstudioDbContext> dbContextFactory,
    IFusionCache fusionCache)
{
    private static readonly TimeSpan _expirationTimeout = TimeSpan.FromMinutes(5);
    private static readonly JsonSerializerOptions _options = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault
    };

    public async Task ClearCacheAsync<T>() where T : class, ISettings<T>
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        var key = $"{T.ID}{tenantId}{Guid.Empty}";

        await fusionCache.RemoveAsync(key);
    }

    public T GetDefault<T>() where T : class, ISettings<T>
    {
        var settingsInstance = ActivatorUtilities.CreateInstance<T>(serviceProvider);
        return settingsInstance.GetDefault();
    }

    public async Task<T> LoadAsync<T>(DateTime? lastModified = null) where T : class, ISettings<T>
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        return await LoadAsync<T>(tenantId, Guid.Empty, lastModified);
    }

    public async Task<T> LoadAsync<T>(Guid userId) where T : class, ISettings<T>
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        return await LoadAsync<T>(tenantId, userId);
    }

    public async Task<T> LoadAsync<T>(UserInfo user) where T : class, ISettings<T>
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        return await LoadAsync<T>(tenantId, user.Id);
    }

    public Task<T> LoadAsync<T>(int tenantId, DateTime? lastModified = null) where T : class, ISettings<T>
    {
        return LoadAsync<T>(tenantId, Guid.Empty, lastModified);
    }

    public Task<T> LoadForDefaultTenantAsync<T>(DateTime? lastModified = null) where T : class, ISettings<T>
    {
        return LoadAsync<T>(Tenant.DefaultTenant, lastModified);
    }

    public Task<T> LoadForCurrentUserAsync<T>() where T : class, ISettings<T>
    {
        return LoadAsync<T>(authContext.CurrentAccount.ID);
    }

    public async Task<bool> SaveAsync<T>(T data) where T : class, ISettings<T>
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        return await SaveAsync(data, tenantId, Guid.Empty);
    }

    public async Task<bool> SaveAsync<T>(T data, Guid userId) where T : class, ISettings<T>
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        return await SaveAsync(data, tenantId, userId);
    }

    public async Task<bool> SaveAsync<T>(T data, UserInfo user) where T : class, ISettings<T>
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        return await SaveAsync(data, tenantId, user.Id);
    }

    public Task<bool> SaveAsync<T>(T data, int tenantId) where T : class, ISettings<T>
    {
        return SaveAsync(data, tenantId, Guid.Empty);
    }

    /// <summary>
    /// The portal-wide settings of every portal that keeps its own, by portal. A portal on the defaults keeps no
    /// row and is not in the result. One query past the cache, for a job that walks the whole installation.
    /// </summary>
    public async Task<Dictionary<int, T>> LoadOfAllTenantsAsync<T>() where T : class, ISettings<T>
    {
        await using var context = await dbContextFactory.CreateDbContextAsync();

        var result = new Dictionary<int, T>();

        await foreach (var row in context.WebStudioSettingsOfAllTenantsAsync(T.ID))
        {
            result[row.TenantId] = Deserialize<T>(row.Data);
        }

        return result;
    }

    public async Task<Dictionary<Guid, T>> LoadForUsersAsync<T>(IEnumerable<Guid> userIds) where T : class, ISettings<T>
    {
        var ids = userIds.Distinct().ToList();
        var result = ids.ToDictionary(id => id, _ => GetDefault<T>());

        if (ids.Count == 0)
        {
            return result;
        }

        await using var context = await dbContextFactory.CreateDbContextAsync();

        await foreach (var row in context.WebStudioSettingsOfUsersAsync(tenantManager.GetCurrentTenantId(), T.ID, ids))
        {
            result[row.UserId] = Deserialize<T>(row.Data);
        }

        return result;
    }

    public Task<bool> SaveForDefaultTenantAsync<T>(T data) where T : class, ISettings<T>
    {
        return SaveAsync(data, Tenant.DefaultTenant);
    }

    public Task<bool> SaveForCurrentUserAsync<T>(T data) where T : class, ISettings<T>
    {
        return SaveAsync(data, authContext.CurrentAccount.ID);
    }

    public async Task<bool> ManageAsync<T>(Action<T> action) where T : class, ISettings<T>
    {
        var settings = await LoadAsync<T>();
        action(settings);
        return await SaveAsync(settings);
    }

    /// <summary>
    /// Entry options of the first look of <see cref="LoadAsync{T}(int, Guid, DateTime?)"/>: no read of the distributed level.
    /// </summary>
    public static void ReadMemoryLevelOnly(FusionCacheEntryOptions options)
    {
        options.SetSkipDistributedCacheRead(true);
    }

    internal async Task<T> LoadAsync<T>(int tenantId, Guid userId, DateTime? lastModified = null) where T : class, ISettings<T>
    {
        var key = T.ID.ToString() + tenantId + userId;

        // A cached value needs no default. The default is a new settings object with its dependencies resolved from
        // this scope, so it is built only for the read that may have to fill the entry. This first look is at the
        // memory of the process alone: the read below asks the distributed level itself when the memory has no entry.
        var cached = await fusionCache.TryGetAsync<T>(key, ReadMemoryLevelOnly);
        if (cached.HasValue)
        {
            return cached.Value;
        }

        var def = GetDefault<T>();

        var settings = await fusionCache.GetOrSetAsync<T>(key, async (ctx, token) =>
        {
            if (lastModified.HasValue && ctx is { HasStaleValue: true, HasLastModified: true } && ctx.LastModified <= lastModified.Value)
            {
                return ctx.NotModified();
            }

            await using var context = await dbContextFactory.CreateDbContextAsync(token);
            var result = await context.WebStudioSettingsAsync(tenantId, T.ID, userId);
            var settings = def;
            def.LastModified = DateTime.UtcNow;

            if (result != null)
            {
                settings = Deserialize<T>(result.Data);
                settings.LastModified = result.LastModified;
            }

            return ctx.Modified(settings, lastModified: settings.LastModified);
        },
        opt => opt.SetDuration(_expirationTimeout).SetFailSafe(true));

        return settings;
    }


    /// <summary>
    /// Saves the portal-wide settings of the current portal like <see cref="SaveAsync{T}(T)"/>, but a failure is
    /// thrown instead of returned as false. Settings that cannot be stored (<see cref="SettingsSaveFailures.CheckStorable"/>)
    /// are refused before the write. A write that fails for a known cause throws <see cref="SettingsSaveException"/>
    /// with that cause (<see cref="SettingsSaveFailures.Classify"/>); any other exception is thrown as it is.
    /// </summary>
    public async Task SaveOrThrowAsync<T>(T data) where T : class, ISettings<T>
    {
        ArgumentNullException.ThrowIfNull(data);

        var tenantId = tenantManager.GetCurrentTenantId();

        try
        {
            await using var context = await dbContextFactory.CreateDbContextAsync();

            await WriteAsync(context, data, tenantId, Guid.Empty, refuseUnstorable: true);
        }
        catch (Exception ex) when (ex is not SettingsSaveException && SettingsSaveFailures.Classify(ex) is var failure && failure != SettingsSaveFailure.Unknown)
        {
            throw new SettingsSaveException(failure, ex);
        }
    }

    private async Task<bool> SaveAsync<T>(T settings, int tenantId, Guid userId) where T : class, ISettings<T>
    {
        ArgumentNullException.ThrowIfNull(settings);

        await using var context = await dbContextFactory.CreateDbContextAsync();

        try
        {
            await WriteAsync(context, settings, tenantId, userId, refuseUnstorable: false);

            return true;
        }
        catch (Exception ex)
        {
            logger.ErrorSaveSettingsFor(ex);

            return false;
        }
    }

    private async Task WriteAsync<T>(WebstudioDbContext context, T settings, int tenantId, Guid userId, bool refuseUnstorable) where T : class, ISettings<T>
    {
        var key = T.ID.ToString() + tenantId + userId;
        var data = Serialize(settings);
        var def = GetDefault<T>();

        var defaultData = Serialize(def);

        if (data.SequenceEqual(defaultData))
        {
            var s = await context.WebStudioSettingsAsync(tenantId, T.ID, userId);

            if (s != null)
            {
                context.WebstudioSettings.Remove(s);
            }
        }
        else
        {
            if (refuseUnstorable && SettingsSaveFailures.CheckStorable(data) is { } failure)
            {
                throw new SettingsSaveException(failure);
            }

            var s = new DbWebstudioSettings
            {
                Id = T.ID,
                UserId = userId,
                TenantId = tenantId,
                Data = data,
                LastModified = DateTime.UtcNow
            };

            await context.AddOrUpdateAsync(q => q.WebstudioSettings, s);
        }

        await context.SaveChangesAsync();

        await fusionCache.RemoveAsync(key);
    }

    /// <summary>
    /// Saves settings for a tenant that has just been created. No settings row can exist for it
    /// yet, so data equal to the default needs no row at all, and non-default data is inserted
    /// directly without the lookup queries of the regular save path.
    /// </summary>
    public async Task<bool> SaveForNewTenantAsync<T>(T settings, int tenantId) where T : class, ISettings<T>
    {
        ArgumentNullException.ThrowIfNull(settings);

        try
        {
            var data = Serialize(settings);
            var def = GetDefault<T>();

            var defaultData = Serialize(def);

            if (!data.SequenceEqual(defaultData))
            {
                await using var context = await dbContextFactory.CreateDbContextAsync();

                var s = new DbWebstudioSettings
                {
                    Id = T.ID,
                    UserId = Guid.Empty,
                    TenantId = tenantId,
                    Data = data,
                    LastModified = DateTime.UtcNow
                };

                // plain insert (not upsert): the "brand-new tenant" precondition guarantees no row exists yet;
                // a duplicate here means the contract was violated and will surface as a logged failure
                await context.WebstudioSettings.AddAsync(s);
                await context.SaveChangesAsync();
            }

            return true;
        }
        catch (Exception ex)
        {
            logger.ErrorSaveSettingsFor(ex);

            return false;
        }
    }

    private T Deserialize<T>(string data)
    {
        return JsonSerializer.Deserialize<T>(data, _options);
    }

    internal static string Serialize<T>(T settings) where T : class, ISettings<T>
    {
        var temp = settings.LastModified;
        settings.LastModified = default;
        var result = JsonSerializer.Serialize(settings, _options);
        settings.LastModified = temp;
        return result;
    }
}
