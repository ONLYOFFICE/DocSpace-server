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

namespace ASC.FederatedLogin;

[Scope]
public class AccountLinker(
    IDbContextFactory<AccountLinkContext> accountLinkContextManager,
    TenantManager tenantManager,
    IFusionCacheProvider cacheProvider)
{
    private readonly IFusionCache _cache = cacheProvider.GetMemoryCache();

    public async Task<IEnumerable<string>> GetLinkedObjectsByHashIdAsync(string hashId)
    {
        await using var accountLinkContext = await accountLinkContextManager.CreateDbContextAsync();
        return await Queries.LinkedObjectsByHashIdAsync(accountLinkContext, hashId).ToListAsync();
    }

    public async Task<IEnumerable<LoginProfile>> GetLinkedProfilesAsync(string obj, string provider)
    {
        return (await GetLinkedProfilesAsync(obj)).Where(profile => profile.Provider.Equals(provider));
    }

    public async Task<List<LoginProfile>> GetLinkedProfilesAsync(string obj)
    {
        return await GetFromCacheAsync(obj, GetLinkedProfilesFromDbAsync);
    }

    /// <summary>The profile of <paramref name="provider"/> of each of the users that has one, in one read past the cache.</summary>
    public async Task<Dictionary<Guid, LoginProfile>> GetLinkedProfilesAsync(IReadOnlyCollection<Guid> objs, string provider)
    {
        if (objs.Count == 0)
        {
            return [];
        }

        await using var accountLinkContext = await accountLinkContextManager.CreateDbContextAsync();

        var result = new Dictionary<Guid, LoginProfile>();
        await foreach (var link in Queries.LinkedProfilesOfAsync(accountLinkContext, objs.Select(o => o.ToString()), provider))
        {
            result.TryAdd(Guid.Parse(link.Id), new LoginProfile(link.Profile));
        }

        return result;
    }

    public async Task<IEnumerable<LoginProfile>> GetLinkedProfilesAsync()
    {
        var tenant = tenantManager.GetCurrentTenantId();
        var cacheKey = CacheKey(tenant);

        var profiles = await GetFromCacheAsync(cacheKey, async _ =>
        {
            await using var accountLinkContext = await accountLinkContextManager.CreateDbContextAsync();
            return await Queries.AccountLinksByTenantAsync(accountLinkContext, tenant)
                .Select(x => new LoginProfile(x.Profile, x.Id))
                .ToListAsync();
        });

        return profiles;
    }

    public async Task AddLinkAsync(Guid obj, LoginProfile profile)
    {
        var accountLink = new AccountLinks
        {
            Id = obj.ToString(),
            UId = profile.HashId,
            Provider = profile.Provider,
            Profile = profile.ToString(),
            Linked = DateTime.UtcNow
        };

        await using var accountLinkContext = await accountLinkContextManager.CreateDbContextAsync();
        var tenant = tenantManager.GetCurrentTenantId();

        if (await Queries.ExistAccountAsync(accountLinkContext, tenant, profile.HashId))
        {
            throw new ArgumentException("The account is already in use");
        }
        await accountLinkContext.AddOrUpdateAsync(a => a.AccountLinks, accountLink);
        await accountLinkContext.SaveChangesAsync();

        await RemoveFromCacheAsync(obj.ToString());
        await RemoveFromCacheAsync(CacheKey(tenant));
    }

    /// <summary>
    /// Stores the profile as the only one of its provider the user has, in one transaction: a failure leaves the stored one.
    /// For a profile that belongs to this user alone, so nobody else can have it in use.
    /// </summary>
    public async Task SetLinkAsync(Guid obj, LoginProfile profile)
    {
        await using var accountLinkContext = await accountLinkContextManager.CreateDbContextAsync();

        var stored = await Queries.AccountLinkAsync(accountLinkContext, obj.ToString(), profile.Provider, null);
        if (stored != null && stored.UId != profile.HashId)
        {
            accountLinkContext.AccountLinks.Remove(stored);
        }

        await accountLinkContext.AddOrUpdateAsync(a => a.AccountLinks, new AccountLinks
        {
            Id = obj.ToString(),
            UId = profile.HashId,
            Provider = profile.Provider,
            Profile = profile.ToString(),
            Linked = DateTime.UtcNow
        });
        await accountLinkContext.SaveChangesAsync();

        await RemoveFromCacheAsync(obj.ToString());
        await RemoveFromCacheAsync(CacheKey(tenantManager.GetCurrentTenantId()));
    }

    public async Task RemoveProviderAsync(Guid obj, string provider = null, string hashId = null)
    {
        await using var accountLinkContext = await accountLinkContextManager.CreateDbContextAsync();
        var tenant = tenantManager.GetCurrentTenantId();

        var accountLink = await Queries.AccountLinkAsync(accountLinkContext, obj.ToString(), provider, hashId);

        if (accountLink != null)
        {
            accountLinkContext.AccountLinks.Remove(accountLink);
            await accountLinkContext.SaveChangesAsync();

            await RemoveFromCacheAsync(obj.ToString());
            await RemoveFromCacheAsync(CacheKey(tenant));
        }
    }

    private async Task<List<LoginProfile>> GetLinkedProfilesFromDbAsync(string obj)
    {
        await using var accountLinkContext = await accountLinkContextManager.CreateDbContextAsync();
        //Retrieve by unique id
        return (await Queries.LinkedProfilesFromDbAsync(accountLinkContext, obj).ToListAsync())
                .ConvertAll(r => new LoginProfile(r));
    }

    private static string CacheKey(int tenantId) => $"tenant_profiles_{tenantId}";

    public async Task RemoveFromCacheAsync(string obj)
    {
        await _cache.RemoveAndNotifyAsync(obj);
    }

    public async Task<List<LoginProfile>> GetFromCacheAsync(string obj, Func<string, Task<List<LoginProfile>>> fromDb)
    {
        var profiles = await _cache.GetOrSetAsync<List<LoginProfile>>(obj, async (ctx, token) =>
        {
            var profiles = await fromDb(obj);

            return ctx.Modified(profiles);
        }, TimeSpan.FromMinutes(10));

        return profiles;
    }
}

static file class Queries
{
    public static readonly Func<AccountLinkContext, string, IAsyncEnumerable<string>> LinkedObjectsByHashIdAsync =
        EF.CompileAsyncQuery(
            (AccountLinkContext ctx, string hashId) =>
                ctx.AccountLinks
                    .Where(r => r.UId == hashId)
                    .Where(r => r.Provider != string.Empty)
                    .Select(r => r.Id));

    public static readonly Func<AccountLinkContext, string, string, string, Task<AccountLinks>> AccountLinkAsync =
        EF.CompileAsyncQuery(
            (AccountLinkContext ctx, string id, string provider, string hashId) =>
                ctx.AccountLinks
                    .Where(r => r.Id == id)
                    .Where(r => string.IsNullOrEmpty(provider) || r.Provider == provider)
                    .FirstOrDefault(r => string.IsNullOrEmpty(hashId) || r.UId == hashId));

    public static readonly Func<AccountLinkContext, string, IAsyncEnumerable<string>> LinkedProfilesFromDbAsync =
        EF.CompileAsyncQuery(
            (AccountLinkContext ctx, string id) =>
                ctx.AccountLinks
                    .Where(r => r.Id == id)
                    .Select(r => r.Profile));

    public static readonly Func<AccountLinkContext, IEnumerable<string>, string, IAsyncEnumerable<AccountLinks>> LinkedProfilesOfAsync =
        EF.CompileAsyncQuery(
            (AccountLinkContext ctx, IEnumerable<string> ids, string provider) =>
                ctx.AccountLinks
                    .Where(r => ids.Contains(r.Id))
                    .Where(r => r.Provider == provider));

    public static readonly Func<AccountLinkContext, int, string, Task<bool>> ExistAccountAsync =
        EF.CompileAsyncQuery(
            (AccountLinkContext ctx, int tenant, string hashId) =>
                ctx.AccountLinks.Join(ctx.Users, a => a.Id, u => u.Id.ToString(),
                        (accountLink, user) => new { accountLink, user })
                        .Any(q => q.accountLink.UId == hashId && q.user.TenantId == tenant));

    public static readonly Func<AccountLinkContext, int, IAsyncEnumerable<AccountLinks>> AccountLinksByTenantAsync =
        EF.CompileAsyncQuery(
            (AccountLinkContext ctx, int tenant) =>
                ctx.AccountLinks.Join(ctx.Users, a => a.Id, u => u.Id.ToString(),
                        (accountLink, user) => new { accountLink, user })
                        .Where(x => x.user.TenantId == tenant)
                        .Select(x => x.accountLink));
}