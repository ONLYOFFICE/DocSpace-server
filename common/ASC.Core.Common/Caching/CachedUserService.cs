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


[Scope(typeof(IUserService))]
public class CachedUserService : IUserService
{
    private readonly EFUserService _service;
    private readonly IFusionCache _cache;
    private readonly ILogger<CachedUserService> _logger;

    private readonly TimeSpan _cacheExpiration;
    private readonly TimeSpan _photoExpiration;

    public CachedUserService(
        EFUserService service,
        IFusionCacheProvider cacheProvider,
        ILogger<CachedUserService> logger)
    {
        _service = service;
        _logger = logger;
        _cache = cacheProvider.GetMemoryCache();
        _cacheExpiration = TimeSpan.FromMinutes(20);
        _photoExpiration = TimeSpan.FromMinutes(10);
    }

    private const string Users = "users";
    private const string Refs = "refs";
    private const string Groups = "groups";
    private const string Relations = "relations";

    public static string GetUserPhotoCacheKey(int tenant, Guid userId)
    {
        return tenant + "userphoto" + userId;
    }

    public static string GetGroupCacheKey(int tenant)
    {
        return tenant + Groups;
    }

    public static string GetGroupCacheKey(int tenant, Guid groupId)
    {
        return tenant + Groups + groupId;
    }

    public static string GetRefCacheKey(int tenant)
    {
        return tenant + Refs;
    }
    public static string GetRefCacheKey(int tenant, Guid groupId, UserGroupRefType refType)
    {
        return tenant.ToString() + groupId + (int)refType;
    }

    public static string GetUserCacheKey(int tenant)
    {
        return tenant + Users;
    }

    public static string GetUserCacheKey(int tenant, Guid userId)
    {
        return tenant + Users + userId;
    }

    public static string GetGroupMembersCountCacheKey(int tenant, Guid groupId)
    {
        return tenant + Users + "members" + groupId;
    }

    public static string GetUsersOutsideGroupsCountCacheKey(int tenant, Guid firstGroupId, Guid secondGroupId)
    {
        return tenant + Users + "outside" + firstGroupId + secondGroupId;
    }

    public static string GetRelationCacheKey(int tenant, string sourceUserId)
    {
        return tenant + Relations + sourceUserId;
    }

    public Task<int> GetUsersCountAsync(UserQueryFilter filter)
    {
        return _service.GetUsersCountAsync(filter);
    }

    public IAsyncEnumerable<UserInfo> GetUsers(UserQueryFilter filter)
    {
        return _service.GetUsers(filter);
    }

    public async Task<UserInfo> GetUserAsync(int tenant, Guid id)
    {
        var key = GetUserCacheKey(tenant, id);
        var user = await _cache.GetOrSetAsync<UserInfo>(key, async (ctx, token) =>
        {
            var user = await _service.GetUserAsync(tenant, id);

            return ctx.Modified(user);
        }, _cacheExpiration, [CacheExtention.GetUserTag(tenant, id)]);

        return user;
    }

    public UserInfo GetUser(int tenant, Guid id)
    {
        var key = GetUserCacheKey(tenant, id);
        var user = _cache.GetOrSet<UserInfo>(key, (ctx, token) =>
        {
            var user = _service.GetUser(tenant, id);

            return ctx.Modified(user, lastModified: DateTime.UtcNow);
        }, _cacheExpiration, [CacheExtention.GetUserTag(tenant, id)]);

        return user;
    }

    public async Task<UserInfo> GetUserAsync(int tenant, string email)
    {
        return await _service.GetUserAsync(tenant, email);
    }

    public async Task<UserInfo> GetUserByUserName(int tenant, string userName)
    {
        return await _service.GetUserByUserName(tenant, userName);
    }

    public async Task<UserInfo> GetUserByPasswordHashAsync(int tenant, string login, string passwordHash)
    {
        return await _service.GetUserByPasswordHashAsync(tenant, login, passwordHash);
    }
    public async Task<IEnumerable<UserInfo>> GetUsersAllTenantsAsync(IEnumerable<Guid> userIds)
    {
        return await _service.GetUsersAllTenantsAsync(userIds);
    }
    public async Task<IEnumerable<UserInfo>> GetUsersAllTenantsAsync(string email, EmployeeActivationStatus? status)
    {
        return await _service.GetUsersAllTenantsAsync(email, status);
    }

    public async Task<UserInfo> SaveUserAsync(int tenant, UserInfo user)
    {
        var tag = CacheExtention.GetUserTag(tenant, user.Id);
        var tenantTag = CacheExtention.GetUserTag(tenant, Guid.Empty);

        user = await _service.SaveUserAsync(tenant, user);

        await _cache.RemoveByTagAndNotifyAsync(tag);

        // A save can change the status of a user that exists already: the count GetUsersOutsideGroupsCountAsync keeps
        // carries the tag of the tenant's users only, not the tag of each of them.
        if (tag != tenantTag)
        {
            await _cache.RemoveByTagAndNotifyAsync(tenantTag);
        }

        return user;
    }

    public async Task RemoveUserAsync(int tenant, Guid id, bool immediate = false)
    {
        await _service.RemoveUserAsync(tenant, id, immediate);

        var tag = CacheExtention.GetUserTag(tenant, id);
        await _cache.RemoveByTagAndNotifyAsync(tag);
        await _cache.RemoveByTagAndNotifyAsync(CacheExtention.GetUserTag(tenant, Guid.Empty));
    }

    public async Task<byte[]> GetUserPhotoAsync(int tenant, Guid id)
    {
        var key = GetUserPhotoCacheKey(tenant, id);
        var photo = await _cache.GetOrSetAsync<byte[]>(key, async (ctx, token) =>
        {
            var photo = await _service.GetUserPhotoAsync(tenant, id);

            return ctx.Modified(photo);
        }, _photoExpiration, [CacheExtention.GetUserPhotoTag(tenant, id)]);
        return photo;
    }

    public async Task SetUserPhotoAsync(int tenant, Guid id, byte[] photo)
    {
        await _service.SetUserPhotoAsync(tenant, id, photo);

        await _cache.RemoveByTagAndNotifyAsync(CacheExtention.GetUserPhotoTag(tenant, id));
        await _cache.RemoveByTagAndNotifyAsync(CacheExtention.GetUserTag(tenant, id));
    }

    public async Task SaveUsersRelationAsync(int tenantId, Guid sourceUserId, Guid targetUserId)
    {
        await _service.SaveUsersRelationAsync(tenantId, sourceUserId, targetUserId);

        var tag = CacheExtention.GetRelationTag(tenantId, sourceUserId);
        await _cache.RemoveByTagAndNotifyAsync(tag);
    }

    public async Task<Dictionary<Guid, UserRelation>> GetUserRelationsAsync(int tenantId, Guid sourceUserId)
    {
        var key = GetRelationCacheKey(tenantId, sourceUserId.ToString());

        var relations = await _cache.GetOrSetAsync<Dictionary<Guid, UserRelation>>(key, async (ctx, token) =>
        {
            var relations = await _service.GetUserRelationsAsync(tenantId, sourceUserId);

            return ctx.Modified(relations);
        }, _cacheExpiration, [CacheExtention.GetRelationTag(tenantId, sourceUserId)]);

        return relations;
    }

    public async Task DeleteUserRelationAsync(int tenantId, Guid sourceUserId, Guid targetUserId)
    {
        await _service.DeleteUserRelationAsync(tenantId, sourceUserId, targetUserId);

        var tag = CacheExtention.GetRelationTag(tenantId, sourceUserId);
        await _cache.RemoveByTagAndNotifyAsync(tag);
    }

    public async Task<DateTime> GetUserPasswordStampAsync(int tenant, Guid id)
    {
        return await _service.GetUserPasswordStampAsync(tenant, id);
    }

    public async Task SetUserPasswordHashAsync(int tenant, Guid id, string passwordHash)
    {
        await _service.SetUserPasswordHashAsync(tenant, id, passwordHash);
    }

    public async Task<Group> GetGroupAsync(int tenant, Guid id)
    {
        var key = GetGroupCacheKey(tenant, id);

        var group = await _cache.GetOrSetAsync<Group>(key, async (ctx, token) =>
        {
            var group = await _service.GetGroupAsync(tenant, id);

            return ctx.Modified(group);
        }, _cacheExpiration, [CacheExtention.GetGroupTag(tenant, id)]);

        return group;
    }

    public async Task<Group> SaveGroupAsync(int tenant, Group group)
    {
        var tag = CacheExtention.GetGroupTag(tenant, group.Id);

        group = await _service.SaveGroupAsync(tenant, group);

        await _cache.RemoveByTagAndNotifyAsync(tag);

        return group;
    }

    public async Task RemoveGroupAsync(int tenant, Guid id)
    {
        await _service.RemoveGroupAsync(tenant, id);

        var tag = CacheExtention.GetGroupTag(tenant, id);
        await _cache.RemoveByTagAndNotifyAsync(tag);
    }


    public async Task<IDictionary<string, UserGroupRef>> GetUserGroupRefsAsync(int tenant)
    {
        var key = GetRefCacheKey(tenant);

        var refs = await _cache.GetOrSetAsync<UserGroupRefStore>(key, async (ctx, token) =>
        {
            var refs = await _service.GetUserGroupRefsAsync(tenant);

            ctx.Tags = [CacheExtention.GetGroupRefsTag(tenant)];

            return ctx.Modified(new UserGroupRefStore(refs));
        }, _cacheExpiration);

        return refs;
    }

    public async Task<UserGroupRef> GetUserGroupRefAsync(int tenant, Guid groupId, UserGroupRefType refType)
    {
        var key = GetRefCacheKey(tenant, groupId, refType);

        var groupRef = await _cache.GetOrSetAsync<UserGroupRef>(key, async (ctx, token) =>
        {
            var groupRef = await _service.GetUserGroupRefAsync(tenant, groupId, refType);

            ctx.Tags = [CacheExtention.GetGroupRefsTag(tenant)];

            return ctx.Modified(groupRef, lastModified: DateTime.UtcNow);
        }, _cacheExpiration);

        return groupRef;
    }

    public async Task<UserGroupRef> SaveUserGroupRefAsync(int tenant, UserGroupRef r)
    {
        r = await _service.SaveUserGroupRefAsync(tenant, r);

        var tag = CacheExtention.GetGroupRefsTag(tenant);
        await _cache.RemoveByTagAndNotifyAsync(tag);

        return r;
    }

    public Task SaveUserGroupRefsAsync(int tenant, IReadOnlyCollection<Guid> userIds, Guid groupId)
    {
        return WriteThenResetAsync(
            () => _service.SaveUserGroupRefsAsync(tenant, userIds, groupId),
            () => ResetGroupRefsOfUsersAsync(tenant, userIds),
            e => _logger.WarningResetAfterFailedWrite(e));
    }

    public Task RemoveUserGroupRefsAsync(int tenant, IReadOnlyCollection<Guid> userIds, Guid groupId)
    {
        return WriteThenResetAsync(
            () => _service.RemoveUserGroupRefsAsync(tenant, userIds, groupId),
            () => ResetGroupRefsOfUsersAsync(tenant, userIds),
            e => _logger.WarningResetAfterFailedWrite(e));
    }

    /// <summary>
    /// Runs a bulk write of memberships and resets what the cache keeps of them, also after a write that failed: the
    /// batches written before the failed one stay. A reset that fails after a failed write is reported to
    /// <paramref name="resetFailed"/> and the failure of the write reaches the caller; one that fails after a write
    /// that took effect is thrown, since the cache may still hold the old memberships.
    /// </summary>
    internal static async Task WriteThenResetAsync(Func<Task> writeAsync, Func<Task> resetAsync, Action<Exception> resetFailed)
    {
        try
        {
            await writeAsync();
        }
        catch
        {
            try
            {
                await resetAsync();
            }
            catch (Exception e)
            {
                resetFailed(e);
            }

            throw;
        }

        await resetAsync();
    }

    // After a bulk write of memberships, also one that failed: the batches written before a failed one stay, and the
    // rows of the users have a new modification date. Each user has a tag of its own; the removals do not depend on
    // each other, so they are sent several at a time, and a large group waits for its parts, not for each user in turn.
    private async Task ResetGroupRefsOfUsersAsync(int tenant, IReadOnlyCollection<Guid> userIds)
    {
        await _cache.RemoveByTagAndNotifyAsync(CacheExtention.GetGroupRefsTag(tenant));

        foreach (var part in userIds.Append(Guid.Empty).Chunk(UserTagRemovalsAtOnce))
        {
            await Task.WhenAll(part.Select(userId => _cache.RemoveByTagAndNotifyAsync(CacheExtention.GetUserTag(tenant, userId)).AsTask()));
        }
    }

    private const int UserTagRemovalsAtOnce = 32;

    public async Task RemoveUserGroupRefAsync(int tenant, Guid userId, Guid groupId, UserGroupRefType refType)
    {
        await _service.RemoveUserGroupRefAsync(tenant, userId, groupId, refType);

        var tag = CacheExtention.GetGroupRefsTag(tenant);
        await _cache.RemoveByTagAndNotifyAsync(tag);
    }


    public async Task<IEnumerable<UserInfo>> GetUsersAsync(int tenant)
    {
        var key = GetUserCacheKey(tenant);

        var users = await _cache.GetOrSetAsync<IEnumerable<UserInfo>>(key, async (ctx, token) =>
        {
            var users = await _service.GetUsersAsync(tenant);

            ctx.Tags = [CacheExtention.GetUserTag(tenant, Guid.Empty), .. users.Select(u => CacheExtention.GetUserTag(tenant, u.Id))];

            return ctx.Modified(users);
        }, _cacheExpiration);

        return users;
    }

    public async Task<IEnumerable<Group>> GetGroupsAsync(int tenant)
    {
        var key = GetGroupCacheKey(tenant);

        var groups = await _cache.GetOrSetAsync<IEnumerable<Group>>(key, async (ctx, token) =>
        {
            var groups = await _service.GetGroupsAsync(tenant);
            ctx.Tags = [CacheExtention.GetGroupTag(tenant, Guid.Empty), .. groups.Select(g => CacheExtention.GetGroupTag(tenant, g.Id))];

            return ctx.Modified(groups);
        }, _cacheExpiration);

        return groups;
    }

    public IAsyncEnumerable<Group> GetGroupsAsync(int tenant, string text, Guid userId, bool manager, GroupSortType sortBy, bool sortOrderAsc, int offset = 0, int count = -1)
    {
        return _service.GetGroupsAsync(tenant, text, userId, manager, sortBy, sortOrderAsc, offset, count);
    }

    public Task<int> GetGroupsCountAsync(int tenant, string text, Guid userId, bool manager)
    {
        return _service.GetGroupsCountAsync(tenant, text, userId, manager);
    }

    // Not counted from the cached tenant lists: a membership or user change has just invalidated them when the count
    // is read for the group webhooks, and counting from them reloaded every user of the tenant for one number. The
    // query of the inner service reads the membership rows of the group by the index (tenant, groupid, removed) and
    // the user of each row. The count of the guests' group is kept like the count of the room administrators below: the
    // quota reads it on every answer of the portal's quota and on every user it creates. The counts of the other
    // groups are read for a webhook or a sharing panel and are not kept.
    public async Task<int> GetGroupMembersCountAsync(int tenant, Guid groupId)
    {
        if (groupId != ASC.Core.Users.Constants.GroupGuest.ID)
        {
            return await _service.GetGroupMembersCountAsync(tenant, groupId);
        }

        return await GetKeptCountAsync(_cache, GetGroupMembersCountCacheKey(tenant, groupId), tenant, () => _service.GetGroupMembersCountAsync(tenant, groupId), _cacheExpiration);
    }

    // The counts of several groups for one page of a list, read by one query and not kept, like the count of one
    // ordinary group above.
    public Task<Dictionary<Guid, int>> GetGroupMembersCountsAsync(int tenant, IReadOnlyCollection<Guid> groupIds)
    {
        return _service.GetGroupMembersCountsAsync(tenant, groupIds);
    }

    /// <summary>
    /// A count of the tenant's users, kept under the tags a save or a removal of a user and a change of a membership
    /// remove: the tag of the tenant's users and the tag of its memberships.
    /// </summary>
    internal static async Task<int> GetKeptCountAsync(IFusionCache cache, string key, int tenant, Func<Task<int>> read, TimeSpan duration, CancellationToken cancellationToken = default)
    {
        return await cache.GetOrSetAsync<int>(key, async (ctx, _) =>
        {
            var count = await read();

            ctx.Tags = [CacheExtention.GetUserTag(tenant, Guid.Empty), CacheExtention.GetGroupRefsTag(tenant)];

            return ctx.Modified(count);
        }, duration, token: cancellationToken);
    }

    // Kept like the list of the tenant's users this count used to be taken from, for the same time, and dropped by a
    // save or a removal of a user and by a change of a membership. The quota reads it on every answer of the portal's
    // quota, and the query behind it reads the row of every user of the tenant.
    public async Task<int> GetUsersOutsideGroupsCountAsync(int tenant, Guid firstGroupId, Guid secondGroupId)
    {
        var key = GetUsersOutsideGroupsCountCacheKey(tenant, firstGroupId, secondGroupId);

        return await GetKeptCountAsync(_cache, key, tenant, () => _service.GetUsersOutsideGroupsCountAsync(tenant, firstGroupId, secondGroupId), _cacheExpiration);
    }

    public async Task<UserInfo> GetUserAsync(int tenant, Guid id, Expression<Func<User, UserInfo>> exp)
    {
        if (exp == null)
        {
            return await GetUserAsync(tenant, id);
        }

        return await _service.GetUserAsync(tenant, id, exp);
    }

    public async Task<InvitationLink> CreateInvitationLinkAsync(int tenantId, EmployeeType employeeType, DateTime expiration, int? maxUseCount)
    {
        return await _service.CreateInvitationLinkAsync(tenantId, employeeType, expiration, maxUseCount);
    }

    public async Task<InvitationLink> GetInvitationLinkAsync(int tenantId, Guid id)
    {
        return await _service.GetInvitationLinkAsync(tenantId, id);
    }

    public async Task<InvitationLink> GetInvitationLinkAsync(int tenantId, EmployeeType employeeType)
    {
        return await _service.GetInvitationLinkAsync(tenantId, employeeType);
    }

    public async Task UpdateInvitationLinkAsync(int tenantId, Guid id, DateTime expiration, int? maxUseCount)
    {
        await _service.UpdateInvitationLinkAsync(tenantId, id, expiration, maxUseCount);
    }

    public async Task IncreaseInvitationLinkUsageAsync(int tenantId, Guid id)
    {
        await _service.IncreaseInvitationLinkUsageAsync(tenantId, id);
    }

    public async Task DeleteInvitationLinkAsync(int tenantId, Guid id)
    {
        await _service.DeleteInvitationLinkAsync(tenantId, id);
    }
}
