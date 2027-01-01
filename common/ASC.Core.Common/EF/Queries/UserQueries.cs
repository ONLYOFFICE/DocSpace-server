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

namespace ASC.Core.Common.EF;

public partial class UserDbContext
{
    [PreCompileQuery]
    public Task<DateTime?> LastModifiedAsync(int tenantId, Guid userId)
    {
        return Queries.LastModifiedAsync(this, tenantId, userId);
    }

    [PreCompileQuery]
    public Task<byte[]> PhotoAsync(int tenantId, Guid userId)
    {
        return Queries.PhotoAsync(this, tenantId, userId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<Guid> GroupIdsAsync(int tenantId, Guid parentId)
    {
        return Queries.GroupIdsAsync(this, tenantId, parentId);
    }

    [PreCompileQuery]
    public Task<int> DeleteAclByIdsAsync(int tenantId, IEnumerable<Guid> ids)
    {
        return Queries.DeleteAclByIdsAsync(this, tenantId, ids);
    }

    [PreCompileQuery]
    public Task<int> DeleteSubscriptionsByIdsAsync(int tenantId, IEnumerable<string> ids)
    {
        return Queries.DeleteSubscriptionsByIdsAsync(this, tenantId, ids);
    }


    [PreCompileQuery]
    public Task<int> DeleteDbSubscriptionMethodsByIdsAsync(int tenantId, IEnumerable<string> ids)
    {
        return Queries.DeleteDbSubscriptionMethodsByIdsAsync(this, tenantId, ids);
    }

    [PreCompileQuery]
    public Task<int> DeleteUserGroupsByIdsAsync(int tenantId, IEnumerable<Guid> ids)
    {
        return Queries.DeleteUserGroupsByIdsAsync(this, tenantId, ids);
    }

    [PreCompileQuery]
    public Task<int> UpdateUserGroupsByIdsAsync(int tenantId, IEnumerable<Guid> ids)
    {
        return Queries.UpdateUserGroupsByIdsAsync(this, tenantId, ids);
    }

    [PreCompileQuery]
    public Task<int> DeleteDbGroupsAsync(int tenantId, IEnumerable<Guid> ids)
    {
        return Queries.DeleteDbGroupsAsync(this, tenantId, ids);
    }

    [PreCompileQuery]
    public Task<int> UpdateDbGroupsAsync(int tenantId, IEnumerable<Guid> ids)
    {
        return Queries.UpdateDbGroupsAsync(this, tenantId, ids);
    }

    [PreCompileQuery]
    public Task<int> DeleteAclAsync(int tenantId, Guid id)
    {
        return Queries.DeleteAclAsync(this, tenantId, id);
    }

    [PreCompileQuery]
    public Task<int> DeleteSubscriptionsAsync(int tenantId, string id)
    {
        return Queries.DeleteSubscriptionsAsync(this, tenantId, id);
    }

    [PreCompileQuery]
    public Task<int> DeleteDbSubscriptionMethodsAsync(int tenantId, string id)
    {
        return Queries.DeleteDbSubscriptionMethodsAsync(this, tenantId, id);
    }

    [PreCompileQuery]
    public Task<int> DeleteUserPhotosAsync(int tenantId, Guid userId)
    {
        return Queries.DeleteUserPhotosAsync(this, tenantId, userId);
    }

    [PreCompileQuery]
    public Task<int> DeleteAccountLinksAsync(string id)
    {
        return Queries.DeleteAccountLinksAsync(this, id);
    }

    [PreCompileQuery]
    public Task<int> DeleteUserGroupsAsync(int tenantId, Guid userId)
    {
        return Queries.DeleteUserGroupsAsync(this, tenantId, userId);
    }

    [PreCompileQuery]
    public Task<int> UpdateUserGroupsAsync(int tenantId, Guid userId)
    {
        return Queries.UpdateUserGroupsAsync(this, tenantId, userId);
    }

    [PreCompileQuery]
    public Task<int> DeleteUsersAsync(int tenantId, Guid userId)
    {
        return Queries.DeleteUsersAsync(this, tenantId, userId);
    }

    [PreCompileQuery]
    public Task<int> UpdateUsersAsync(int tenantId, Guid userId)
    {
        return Queries.UpdateUsersAsync(this, tenantId, userId);
    }

    [PreCompileQuery]
    public Task<int> DeleteUserSecuritiesAsync(int tenantId, Guid userId)
    {
        return Queries.DeleteUserSecuritiesAsync(this, tenantId, userId);
    }

    [PreCompileQuery]
    public Task<int> DeleteUserGroupsByGroupIdAsync(int tenantId, Guid userId, Guid groupId, UserGroupRefType refType)
    {
        return Queries.DeleteUserGroupsByGroupIdAsync(this, tenantId, userId, groupId, refType);
    }

    [PreCompileQuery]
    public Task<int> UpdateUserGroupsByGroupIdAsync(int tenantId, Guid userId, Guid groupId, UserGroupRefType refType)
    {
        return Queries.UpdateUserGroupsByGroupIdAsync(this, tenantId, userId, groupId, refType);
    }

    //[PreCompileQuery]
    public Task<User> UserAsync(int tenantId, Guid userId)
    {
        return Queries.UserAsync(this, tenantId, userId);
    }

    [PreCompileQuery]
    public Task<User> UserByIdAsync(int tenantId, Guid userId)
    {
        return Queries.UserByIdAsync(this, tenantId, userId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<UserGroup> GroupsByTenantAsync(int tenantId)
    {
        return Queries.GroupsByTenantAsync(this, tenantId);
    }

    [PreCompileQuery]
    public Task<User> UserByEmailAsync(int tenantId, string email)
    {
        return Queries.UserByEmailAsync(this, tenantId, email);
    }

    /// <summary>
    /// The users with the email that are not removed: of the portal, or of every portal for <see cref="Tenant.DefaultTenant"/>.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<User> UsersByEmailAsync(int tenantId, string email)
    {
        return Queries.UsersByEmailAsync(this, tenantId, email);
    }

    /// <summary>
    /// The user with the id that is not removed and whose stored password hash is the given one: of the portal, or of
    /// any portal for <see cref="Tenant.DefaultTenant"/>.
    /// </summary>
    [PreCompileQuery]
    public Task<User> UserByIdAndPasswordHashAsync(int tenantId, Guid userId, string pwdHash)
    {
        return Queries.UserByIdAndPasswordHashAsync(this, tenantId, userId, pwdHash);
    }

    /// <summary>
    /// Whether the stored password hash of the user is the given one. The row is found by the user id, the key of the
    /// table; the caller has read the user for its portal.
    /// </summary>
    [PreCompileQuery]
    public Task<bool> AnyUserSecurityAsync(Guid userId, string pwdHash)
    {
        return Queries.AnyUserSecurityAsync(this, userId, pwdHash);
    }


    [PreCompileQuery]
    public Task<User> UserByUserNameAsync(int tenantId, string userName)
    {
        return Queries.UserByUserNameAsync(this, tenantId, userName);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<User> UserByTenantAsync(int tenantId)
    {
        return Queries.UserByTenantAsync(this, tenantId);
    }

    [PreCompileQuery]
    public Task<bool> AnyUsersAsync(int tenantId, string userName, Guid id)
    {
        return Queries.AnyUsersAsync(this, tenantId, userName, id);
    }

    [PreCompileQuery]
    public Task<bool> AnyUsersByEmailAsync(int tenantId, string email, Guid id)
    {
        return Queries.AnyUsersByEmailAsync(this, tenantId, email, id);
    }

    [PreCompileQuery]
    public Task<User> FirstOrDefaultUserAsync(int tenantId, Guid id)
    {
        return Queries.FirstOrDefaultUserAsync(this, tenantId, id);
    }

    [PreCompileQuery]
    public Task<int> RemoveUsersFromGroupAsync(int tenantId, IEnumerable<Guid> userIds, Guid groupId, DateTime modified)
    {
        return Queries.RemoveUsersFromGroupAsync(this, tenantId, userIds, groupId, modified);
    }

    [PreCompileQuery]
    public Task<int> TouchUsersAsync(int tenantId, IEnumerable<Guid> userIds, DateTime modified)
    {
        return Queries.TouchUsersAsync(this, tenantId, userIds, modified);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<Guid> ExistingUserIdsAsync(int tenantId, IEnumerable<Guid> ids)
    {
        return Queries.ExistingUserIdsAsync(this, tenantId, ids);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<Guid> UserIdsWithGroupRefAsync(int tenantId, IEnumerable<Guid> userIds, Guid groupId, UserGroupRefType refType)
    {
        return Queries.UserIdsWithGroupRefAsync(this, tenantId, userIds, groupId, refType);
    }

    [PreCompileQuery]
    public Task<UserPhoto> UserPhotoAsync(int tenantId, Guid userId)
    {
        return Queries.UserPhotoAsync(this, tenantId, userId);
    }

    [PreCompileQuery]
    public Task DeleteUserRelationsAsync(int tenantId, Guid userId)
    {
        return Queries.DeleteUserRelationsAsync(this, tenantId, userId);
    }

    [PreCompileQuery]
    public Task DeleteUserRelationAsync(int tenantId, Guid sourceUserId, Guid targetUserId)
    {
        return Queries.DeleteUserRelationAsync(this, tenantId, sourceUserId, targetUserId);
    }

    [PreCompileQuery]
    public Task<InvitationLink> GetInvitationLinkAsync(int tenantId, Guid id)
    {
        return Queries.GetInvitationLinkByIdAsync(this, tenantId, id);
    }

    [PreCompileQuery]
    public Task<InvitationLink> GetInvitationLinkAsync(int tenantId, EmployeeType employeeType)
    {
        return Queries.GetInvitationLinkByTypeAsync(this, tenantId, employeeType);
    }

    [PreCompileQuery]
    public Task<int> UpdateInvitationLinkAsync(int tenantId, Guid id, DateTime expiration, int? maxUseCount)
    {
        return Queries.UpdateInvitationLinkAsync(this, tenantId, id, expiration, maxUseCount);
    }

    [PreCompileQuery]
    public Task<int> IncreaseInvitationLinkUsageAsync(int tenantId, Guid id)
    {
        return Queries.IncreaseInvitationLinkUsageAsync(this, tenantId, id);
    }

    [PreCompileQuery]
    public Task<int> DeleteInvitationLinkAsync(int tenantId, Guid id)
    {
        return Queries.DeleteInvitationLinkAsync(this, tenantId, id);
    }

    // The members of a group by its membership rows: the users not removed and not terminated, as
    // UserManager.GetUsersByGroupAsync counts them with EmployeeStatus.Default. It answers for a group users are
    // added to and for the guests' group, whose members hold a membership row; not for the system groups that
    // follow from the user type without one.
    [PreCompileQuery]
    public Task<int> GroupMembersCountAsync(int tenantId, Guid groupId)
    {
        return Queries.GroupMembersCountAsync(this, tenantId, groupId);
    }

    // The member counts of several groups in one read, by the rule of GroupMembersCountAsync. A group none of whose
    // membership rows is counted gives no row.
    [PreCompileQuery]
    public IAsyncEnumerable<GroupMembersCount> GroupsMembersCountAsync(int tenantId, IEnumerable<Guid> groupIds)
    {
        return Queries.GroupsMembersCountAsync(this, tenantId, groupIds);
    }

    // The users that hold neither of two groups, not removed and not terminated. With the guests' and the users'
    // groups these are the members UserManager.GetUsersByGroupAsync finds in the room administrators' group with
    // EmployeeStatus.Default: a member of that group is whoever is neither a guest nor a user.
    [PreCompileQuery]
    public Task<int> UsersOutsideGroupsCountAsync(int tenantId, Guid firstGroupId, Guid secondGroupId)
    {
        return Queries.UsersOutsideGroupsCountAsync(this, tenantId, firstGroupId, secondGroupId);
    }
}

static file class Queries
{
    public static readonly Func<UserDbContext, int, Guid, Task<int>> GroupMembersCountAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, Guid groupId) =>
                ctx.UserGroups.Count(ug =>
                    ug.TenantId == tenantId && ug.UserGroupId == groupId && ug.RefType == UserGroupRefType.Contains && !ug.Removed &&
                    ctx.Users.Any(u => u.TenantId == tenantId && u.Id == ug.Userid && !u.Removed && u.Status != EmployeeStatus.Terminated)));

    public static readonly Func<UserDbContext, int, IEnumerable<Guid>, IAsyncEnumerable<GroupMembersCount>> GroupsMembersCountAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, IEnumerable<Guid> groupIds) =>
                ctx.UserGroups
                    .Where(ug =>
                        ug.TenantId == tenantId && groupIds.Contains(ug.UserGroupId) && ug.RefType == UserGroupRefType.Contains && !ug.Removed &&
                        ctx.Users.Any(u => u.TenantId == tenantId && u.Id == ug.Userid && !u.Removed && u.Status != EmployeeStatus.Terminated))
                    .GroupBy(ug => ug.UserGroupId)
                    .Select(g => new GroupMembersCount { GroupId = g.Key, Count = g.Count() }));

    public static readonly Func<UserDbContext, int, Guid, Guid, Task<int>> UsersOutsideGroupsCountAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, Guid firstGroupId, Guid secondGroupId) =>
                ctx.Users.Count(u =>
                    u.TenantId == tenantId && !u.Removed && u.Status != EmployeeStatus.Terminated &&
                    !ctx.UserGroups.Any(ug =>
                        ug.TenantId == tenantId && ug.Userid == u.Id && ug.RefType == UserGroupRefType.Contains && !ug.Removed &&
                        (ug.UserGroupId == firstGroupId || ug.UserGroupId == secondGroupId))));

    public static readonly Func<UserDbContext, int, Guid, Task<DateTime?>> LastModifiedAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, Guid userId) =>
                ctx.UserSecurity
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.UserId == userId)
                    .Select(r => r.LastModified)
                    .FirstOrDefault());

    public static readonly Func<UserDbContext, int, Guid, Task<byte[]>> PhotoAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, Guid userId) =>
                ctx.Photos
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.UserId == userId)
                    .Select(r => r.Photo)
                    .FirstOrDefault());

    public static readonly Func<UserDbContext, int, Guid, IAsyncEnumerable<Guid>> GroupIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, Guid parentId) =>
                ctx.Groups
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.ParentId == parentId)
                    .Select(r => r.Id));

    public static readonly Func<UserDbContext, int, IEnumerable<Guid>, Task<int>> DeleteAclByIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, IEnumerable<Guid> ids) =>
                ctx.Acl
                    .Where(r => r.TenantId == tenantId && ids.Any(i => i == r.Subject))
                    .ExecuteDelete());

    public static readonly Func<UserDbContext, int, IEnumerable<string>, Task<int>> DeleteSubscriptionsByIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, IEnumerable<string> ids) =>
                ctx.Subscriptions
                    .Where(r => r.TenantId == tenantId && ids.Any(i => i == r.Recipient))
                    .ExecuteDelete());

    public static readonly Func<UserDbContext, int, IEnumerable<string>, Task<int>> DeleteDbSubscriptionMethodsByIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, IEnumerable<string> ids) =>
                ctx.SubscriptionMethods
                    .Where(r => r.TenantId == tenantId && ids.Any(i => i == r.Recipient))
                    .ExecuteDelete());

    public static readonly Func<UserDbContext, int, IEnumerable<Guid>, Task<int>> DeleteUserGroupsByIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, IEnumerable<Guid> ids) =>
                ctx.UserGroups
                    .Where(r => r.TenantId == tenantId && ids.Any(i => i == r.UserGroupId))
                    .ExecuteDelete());

    public static readonly Func<UserDbContext, int, IEnumerable<Guid>, Task<int>> UpdateUserGroupsByIdsAsync =
        (UserDbContext ctx, int tenantId, IEnumerable<Guid> ids) =>
            ctx.UserGroups
                .Where(r => r.TenantId == tenantId && ids.Any(i => i == r.UserGroupId))
                .ExecuteUpdateAsync(q => q.SetProperty(p => p.Removed, true)
                                          .SetProperty(p => p.LastModified, DateTime.UtcNow));

    public static readonly Func<UserDbContext, int, IEnumerable<Guid>, Task<int>> DeleteDbGroupsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, IEnumerable<Guid> ids) =>
                ctx.Groups
                    .Where(r => r.TenantId == tenantId && ids.Any(i => i == r.Id))
                    .ExecuteDelete());

    public static readonly Func<UserDbContext, int, IEnumerable<Guid>, Task<int>> UpdateDbGroupsAsync =
        (UserDbContext ctx, int tenantId, IEnumerable<Guid> ids) =>
            ctx.Groups
                .Where(r => r.TenantId == tenantId && ids.Any(i => i == r.Id))
                .ExecuteUpdateAsync(q => q.SetProperty(p => p.Removed, true)
                                          .SetProperty(p => p.LastModified, DateTime.UtcNow));

    public static readonly Func<UserDbContext, int, Guid, Task<int>> DeleteAclAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, Guid id) =>
                ctx.Acl
                    .Where(r => r.TenantId == tenantId && r.Subject == id)
                    .ExecuteDelete());

    public static readonly Func<UserDbContext, int, string, Task<int>> DeleteSubscriptionsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, string id) =>
                ctx.Subscriptions
                    .Where(r => r.TenantId == tenantId && r.Recipient == id)
                    .ExecuteDelete());

    public static readonly Func<UserDbContext, int, string, Task<int>> DeleteDbSubscriptionMethodsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, string id) =>
                ctx.SubscriptionMethods
                    .Where(r => r.TenantId == tenantId && r.Recipient == id)
                    .ExecuteDelete());

    public static readonly Func<UserDbContext, int, Guid, Task<int>> DeleteUserPhotosAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, Guid userId) =>
                ctx.Photos
                    .Where(r => r.TenantId == tenantId && r.UserId == userId)
                    .ExecuteDelete());

    public static readonly Func<UserDbContext, string, Task<int>> DeleteAccountLinksAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, string id) =>
                ctx.AccountLinks
                    .Where(r => r.Id == id)
                    .ExecuteDelete());

    public static readonly Func<UserDbContext, int, Guid, Task<int>> DeleteUserGroupsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, Guid userId) =>
                ctx.UserGroups
                    .Where(r => r.TenantId == tenantId && r.Userid == userId)
                    .ExecuteDelete());

    public static readonly Func<UserDbContext, int, Guid, Task<int>> UpdateUserGroupsAsync =
        (UserDbContext ctx, int tenantId, Guid userId) =>
            ctx.UserGroups
                .Where(r => r.TenantId == tenantId && r.Userid == userId)
                .ExecuteUpdateAsync(q => q.SetProperty(p => p.Removed, true)
                                          .SetProperty(p => p.LastModified, DateTime.UtcNow));

    public static readonly Func<UserDbContext, int, Guid, Task<int>> DeleteUsersAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, Guid id) =>
                ctx.Users.Where(r => r.TenantId == tenantId && r.Id == id)
                    .ExecuteDelete());

    public static readonly Func<UserDbContext, int, Guid, Task<int>> UpdateUsersAsync =
        (UserDbContext ctx, int tenantId, Guid id) =>
            ctx.Users.Where(r => r.TenantId == tenantId && r.Id == id)
                .ExecuteUpdateAsync(q => q.SetProperty(p => p.Removed, true)
                                          .SetProperty(p => p.LastModified, DateTime.UtcNow)
                                          .SetProperty(p => p.TerminatedDate, DateTime.UtcNow)
                                          .SetProperty(p => p.Status, EmployeeStatus.Terminated));

    public static readonly Func<UserDbContext, int, Guid, Task<int>> DeleteUserSecuritiesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, Guid userId) =>
                ctx.UserSecurity
                    .Where(r => r.TenantId == tenantId && r.UserId == userId)
                    .ExecuteDelete());

    public static readonly Func<UserDbContext, int, Guid, Guid, UserGroupRefType, Task<int>> DeleteUserGroupsByGroupIdAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, Guid userId, Guid groupId, UserGroupRefType refType) =>
                ctx.UserGroups
                    .Where(r => r.TenantId == tenantId
                                && r.Userid == userId
                                && r.UserGroupId == groupId
                                && r.RefType == refType)
                    .ExecuteDelete());

    public static readonly Func<UserDbContext, int, Guid, Guid, UserGroupRefType, Task<int>> UpdateUserGroupsByGroupIdAsync =
        (UserDbContext ctx, int tenantId, Guid userId, Guid groupId, UserGroupRefType refType) =>
            ctx.UserGroups
                .Where(r => r.TenantId == tenantId
                            && r.Userid == userId
                            && r.UserGroupId == groupId
                            && r.RefType == refType)
                .ExecuteUpdateAsync(q => q.SetProperty(p => p.Removed, true)
                                          .SetProperty(p => p.LastModified, DateTime.UtcNow));

    // Not precompiled on purpose: an ExecuteUpdate. The members and the manager alike
    public static readonly Func<UserDbContext, int, IEnumerable<Guid>, Guid, DateTime, Task<int>> RemoveUsersFromGroupAsync =
        (UserDbContext ctx, int tenantId, IEnumerable<Guid> userIds, Guid groupId, DateTime modified) =>
            ctx.UserGroups
                .Where(r => r.TenantId == tenantId && userIds.Contains(r.Userid) && r.UserGroupId == groupId)
                .ExecuteUpdateAsync(q => q.SetProperty(p => p.Removed, true)
                                          .SetProperty(p => p.LastModified, modified));

    // Not precompiled on purpose: an ExecuteUpdate
    public static readonly Func<UserDbContext, int, IEnumerable<Guid>, DateTime, Task<int>> TouchUsersAsync =
        (UserDbContext ctx, int tenantId, IEnumerable<Guid> userIds, DateTime modified) =>
            ctx.Users
                .Where(r => r.TenantId == tenantId && userIds.Contains(r.Id))
                .ExecuteUpdateAsync(q => q.SetProperty(p => p.LastModified, modified));

    public static readonly Func<UserDbContext, int, Guid, Task<User>> UserAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, Guid userId) =>
                ctx.Users.First(r => r.TenantId == tenantId && r.Id == userId));

    public static readonly Func<UserDbContext, int, Guid, Task<User>> UserByIdAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, Guid userId) =>
                ctx.Users.FirstOrDefault(r => r.TenantId == tenantId && r.Id == userId));

    public static readonly Func<UserDbContext, int, IAsyncEnumerable<UserGroup>> GroupsByTenantAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId) =>
                ctx.UserGroups.Where(r => tenantId == Tenant.DefaultTenant || r.TenantId == tenantId));

    public static readonly Func<UserDbContext, int, string, Task<User>> UserByEmailAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, string email) =>
                ctx.Users.FirstOrDefault(r => r.TenantId == tenantId && r.Email == email && !r.Removed));

    public static readonly Func<UserDbContext, int, string, IAsyncEnumerable<User>> UsersByEmailAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, string email) =>
                ctx.Users
                    .Where(r => tenantId == Tenant.DefaultTenant || r.TenantId == tenantId)
                    .Where(r => !r.Removed)
                    .Where(r => r.Email == email));

    public static readonly Func<UserDbContext, int, Guid, string, Task<User>> UserByIdAndPasswordHashAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, Guid userId, string pwdHash) =>
                ctx.Users
                    .Where(r => tenantId == Tenant.DefaultTenant || r.TenantId == tenantId)
                    .Where(r => !r.Removed)
                    .Where(r => r.Id == userId)
                    .Join(ctx.UserSecurity, r => r.Id, r => r.UserId, (user, security) => new DbUserSecurity
                    {
                        User = user,
                        UserSecurity = security
                    })
                    .Where(r => r.UserSecurity.PwdHash == pwdHash)
                    .Where(r => tenantId == Tenant.DefaultTenant || r.UserSecurity.TenantId == tenantId)
                    .Select(r => r.User)
                    .FirstOrDefault());

    public static readonly Func<UserDbContext, Guid, string, Task<bool>> AnyUserSecurityAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, Guid userId, string pwdHash) =>
                ctx.UserSecurity.Any(r => r.UserId == userId && r.PwdHash == pwdHash));

    public static readonly Func<UserDbContext, int, string, Task<User>> UserByUserNameAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, string userName) =>
                ctx.Users.FirstOrDefault(r => r.TenantId == tenantId && r.UserName == userName && !r.Removed));

    public static readonly Func<UserDbContext, int, IAsyncEnumerable<User>> UserByTenantAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId) =>
                ctx.Users.Where(r => r.TenantId == tenantId));

    public static readonly Func<UserDbContext, int, string, Guid, Task<bool>> AnyUsersAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, string userName, Guid id) =>
                ctx.Users
                    .Where(r => tenantId == Tenant.DefaultTenant || r.TenantId == tenantId)
                    .Any(r => r.UserName == userName && r.Id != id && !r.Removed));

    public static readonly Func<UserDbContext, int, string, Guid, Task<bool>> AnyUsersByEmailAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, string email, Guid id) =>
                ctx.Users
                    .Where(r => tenantId == Tenant.DefaultTenant || r.TenantId == tenantId)
                    .Any(r => r.Email == email && r.Id != id && !r.Removed));

    public static readonly Func<UserDbContext, int, IEnumerable<Guid>, IAsyncEnumerable<Guid>> ExistingUserIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, IEnumerable<Guid> ids) =>
                ctx.Users.Where(r => r.TenantId == tenantId && ids.Contains(r.Id)).Select(r => r.Id));

    public static readonly Func<UserDbContext, int, IEnumerable<Guid>, Guid, UserGroupRefType, IAsyncEnumerable<Guid>> UserIdsWithGroupRefAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, IEnumerable<Guid> userIds, Guid groupId, UserGroupRefType refType) =>
                ctx.UserGroups.Where(r => r.TenantId == tenantId && userIds.Contains(r.Userid) && r.UserGroupId == groupId && r.RefType == refType).Select(r => r.Userid));

    public static readonly Func<UserDbContext, int, Guid, Task<User>> FirstOrDefaultUserAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, Guid id) =>
                ctx.Users
                    .Where(r => tenantId == Tenant.DefaultTenant || r.TenantId == tenantId)
                    .FirstOrDefault(a => a.Id == id));

    public static readonly Func<UserDbContext, int, Guid, Task<UserPhoto>> UserPhotoAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, Guid userId) =>
                ctx.Photos.FirstOrDefault(r => r.UserId == userId && r.TenantId == tenantId));

    public static readonly Func<UserDbContext, int, Guid, Task<int>> DeleteUserRelationsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, Guid userId) =>
                ctx.UserRelations
                    .Where(r => r.TenantId == tenantId &&
                                (r.SourceUserId == userId || r.TargetUserId == userId))
                    .ExecuteDelete());

    public static readonly Func<UserDbContext, int, Guid, Guid, Task<int>> DeleteUserRelationAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, Guid sourceUserId, Guid targetUserId) =>
                ctx.UserRelations
                    .Where(r =>
                        r.TenantId == tenantId &&
                        r.SourceUserId == sourceUserId &&
                        r.TargetUserId == targetUserId)
                    .ExecuteDelete());

    public static readonly Func<UserDbContext, int, Guid, Task<InvitationLink>> GetInvitationLinkByIdAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, Guid id) =>
                ctx.InvitationLinks
                    .FirstOrDefault(r => r.TenantId == tenantId && r.Id == id));

    public static readonly Func<UserDbContext, int, EmployeeType, Task<InvitationLink>> GetInvitationLinkByTypeAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, EmployeeType employeeType) =>
                ctx.InvitationLinks
                    .FirstOrDefault(r => r.TenantId == tenantId && r.EmployeeType == employeeType));

    public static readonly Func<UserDbContext, int, Guid, DateTime, int?, Task<int>> UpdateInvitationLinkAsync =
        (UserDbContext ctx, int tenantId, Guid id, DateTime expiration, int? maxUseCount) =>
            ctx.InvitationLinks
                .Where(r => r.TenantId == tenantId && r.Id == id)
                .ExecuteUpdateAsync(q => q.SetProperty(p => p.Expiration, expiration)
                                          .SetProperty(p => p.MaxUseCount, maxUseCount));

    public static readonly Func<UserDbContext, int, Guid, Task<int>> IncreaseInvitationLinkUsageAsync =
        (UserDbContext ctx, int tenantId, Guid id) =>
            ctx.InvitationLinks
                .Where(r => r.TenantId == tenantId && r.Id == id)
                .ExecuteUpdateAsync(q => q.SetProperty(p => p.CurrentUseCount, p => p.CurrentUseCount + 1));

    public static readonly Func<UserDbContext, int, Guid, Task<int>> DeleteInvitationLinkAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (UserDbContext ctx, int tenantId, Guid id) =>
                ctx.InvitationLinks
                    .Where(r => r.TenantId == tenantId && r.Id == id)
                    .ExecuteDelete());
}
