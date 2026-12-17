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

using Microsoft.AspNetCore.Http.Extensions;

using Constants = ASC.Core.Users.Constants;

namespace ASC.Core;

[Singleton]
public class UserManagerConstants
{
    public IDictionary<Guid, UserInfo> SystemUsers { get; }
    internal Constants Constants { get; }

    public UserManagerConstants(Constants constants)
    {
        SystemUsers = Configuration.Constants.SystemAccounts.ToDictionary(a => a.ID, a => new UserInfo { Id = a.ID, LastName = a.Name });
        SystemUsers[Constants.LostUser.Id] = Constants.LostUser;
        SystemUsers[Constants.OutsideUser.Id] = Constants.OutsideUser;
        SystemUsers[constants.NamingPoster.Id] = constants.NamingPoster;
        Constants = constants;
    }
}

[Scope]
public class UserManager(
    IUserService userService,
    TenantManager tenantManager,
    PermissionContext permissionContext,
    UserManagerConstants userManagerConstants,
    CoreSettings coreSettings,
    InstanceCrypto instanceCrypto,
    RadicaleClient radicalClient,
    CardDavAddressbook cardDavAddressBook,
    ILogger<UserManager> log,
    IFusionCacheProvider cacheProvider,
    TenantQuotaFeatureCheckerCount<CountPaidUserFeature> countPaidUserChecker,
    TenantQuotaFeatureCheckerCount<CountUserFeature> activeUsersFeatureChecker,
    Constants constants,
    IHttpContextAccessor httpContextAccessor,
    UserFormatter userFormatter,
    QuotaSocketManager quotaSocketManager,
    TenantQuotaFeatureStatHelper tenantQuotaFeatureStatHelper,
    IDistributedLockProvider distributedLockProvider,
    CoreBaseSettings coreBaseSettings,
    IEventBus eventBus)
{
    private IDictionary<Guid, UserInfo> SystemUsers => userManagerConstants.SystemUsers;

    private Tenant Tenant => tenantManager.GetCurrentTenant();



    #region Users

    public async Task<UserInfo[]> GetUsersAsync()
    {
        return await GetUsersAsync(EmployeeStatus.Default);
    }

    public async Task<UserInfo[]> GetUsersAsync(EmployeeStatus status)
    {
        return await GetUsersAsync(status, EmployeeType.All);
    }

    public async Task<UserInfo[]> GetUsersAsync(EmployeeStatus status, EmployeeType type)
    {
        var users = (await GetUsersInternalAsync()).Where(u => (u.Status & status) == u.Status).ToAsyncEnumerable();
        switch (type)
        {
            case EmployeeType.RoomAdmin:
                users = users.Where(async (u, _) => !await this.IsGuestAsync(u) && !await this.IsUserAsync(u) && !await this.IsDocSpaceAdminAsync(u));
                break;
            case EmployeeType.DocSpaceAdmin:
                users = users.Where(async (u, _) => await this.IsDocSpaceAdminAsync(u));
                break;
            case EmployeeType.User:
                users = users.Where(async (u, _) => await this.IsUserAsync(u));
                break;
            case EmployeeType.Guest:
                users = users.Where(async (u, _) => await this.IsGuestAsync(u));
                break;
        }

        return await users.ToArrayAsync();
    }

    public async Task<UserInfo> GetUsersAsync(Guid id, bool returnLostUserIfRemoved = true)
    {
        if (IsSystemUser(id))
        {
            return SystemUsers[id];
        }

        var u = await userService.GetUserAsync(Tenant.Id, id);

        if (returnLostUserIfRemoved)
        {
            return u is { Removed: false } ? u : Constants.LostUser;
        }

        return u ?? Constants.LostUser;
    }

    public async Task<UserInfo> GetUserAsync(Guid id, Expression<Func<User, UserInfo>> exp)
    {
        if (IsSystemUser(id))
        {
            return SystemUsers[id];
        }

        var u = await userService.GetUserAsync(Tenant.Id, id, exp);

        return u is { Removed: false } ? u : Constants.LostUser;
    }

    public Task<int> GetUsersCountAsync(UserQueryFilter filter)
    {
        filter.TenantId = Tenant.Id;
        filter.OwnerId = Tenant.OwnerId;

        return userService.GetUsersCountAsync(filter);
    }

    public IAsyncEnumerable<UserInfo> GetUsers(UserQueryFilter filter)
    {
        filter.TenantId = Tenant.Id;
        filter.OwnerId = Tenant.OwnerId;

        return userService.GetUsers(filter);
    }

    public UserInfo GetUsers(Guid id)
    {
        if (IsSystemUser(id))
        {
            return SystemUsers[id];
        }

        var u = userService.GetUser(Tenant.Id, id);

        return u is { Removed: false } ? u : Constants.LostUser;
    }

    public async Task<string[]> GetUserNamesAsync(EmployeeStatus status)
    {
        return (await GetUsersAsync(status))
            .Select(u => u.UserName)
            .Where(s => !string.IsNullOrEmpty(s))
            .ToArray();
    }

    public async Task<UserInfo> GetUserByUserNameAsync(string username)
    {
        var u = await userService.GetUserByUserName(tenantManager.GetCurrentTenantId(), username);

        return u ?? Constants.LostUser;
    }

    public async Task<UserInfo> GetUserBySidAsync(string sid)
    {
        return (await GetUsersInternalAsync())
                .FirstOrDefault(u => u.Sid != null && string.Equals(u.Sid, sid, StringComparison.CurrentCultureIgnoreCase)) ?? Constants.LostUser;
    }

    public async Task<UserInfo> GetSsoUserByNameIdAsync(string nameId)
    {
        return (await GetUsersInternalAsync())
            .FirstOrDefault(u => !string.IsNullOrEmpty(u.SsoNameId) && string.Equals(u.SsoNameId, nameId, StringComparison.CurrentCultureIgnoreCase)) ?? Constants.LostUser;
    }

    public async Task<UserInfo> GetUsersByPasswordHashAsync(int tenant, string login, string passwordHash)
    {
        var u = await userService.GetUserByPasswordHashAsync(tenant, login, passwordHash);

        return u is { Removed: false } ? u : Constants.LostUser;
    }

    public async Task<bool> UserExistsAsync(Guid id)
    {
        return UserExists(await GetUsersAsync(id));
    }

    public bool UserExists(UserInfo user)
    {
        return !user.Equals(Constants.LostUser);
    }

    public bool IsSystemUser(Guid id)
    {
        return SystemUsers.ContainsKey(id);
    }

    public async Task<UserInfo> GetUserByEmailAsync(string email)
    {
        if (string.IsNullOrEmpty(email))
        {
            return Constants.LostUser;
        }

        var u = await userService.GetUserAsync(Tenant.Id, email);

        return u is { Removed: false } ? u : Constants.LostUser;
    }

    public async Task<UserInfo> SearchUserAsync(string id)
    {
        var result = Constants.LostUser;

        if (32 <= id.Length)
        {
            var guid = Guid.Empty;
            try
            {
                guid = new Guid(id);
            }
            catch (FormatException) { }
            catch (OverflowException) { }

            if (guid != Guid.Empty)
            {
                result = await GetUsersAsync(guid);
            }
        }

        if (Constants.LostUser.Equals(result))
        {
            result = await GetUserByEmailAsync(id);
        }

        if (Constants.LostUser.Equals(result))
        {
            result = await GetUserByUserNameAsync(id);
        }

        return result;
    }

    public async Task<UserInfo[]> SearchAsync(string text, EmployeeStatus status, Guid groupId)
    {
        if (text == null || text.Trim().Length == 0)
        {
            return [];
        }

        var words = text.Split([' '], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return [];
        }

        var users = groupId == Guid.Empty ?
            await GetUsersAsync(status) :
            (await GetUsersByGroupAsync(groupId)).Where(u => (u.Status & status) == status);

        var findUsers = new List<UserInfo>();
        foreach (var user in users)
        {
            var properties = new[]
            {
                    user.LastName ?? string.Empty,
                    user.FirstName ?? string.Empty,
                    user.Title ?? string.Empty,
                    user.Location ?? string.Empty,
                    user.Email ?? string.Empty
            };
            if (IsPropertiesContainsWords(properties, words))
            {
                findUsers.Add(user);
            }
        }

        return findUsers.ToArray();
    }

    public async Task<UserInfo> UpdateUserInfoAsync(UserInfo u, bool afterInvite = false, bool notifyWebSocket = true)
    {
        if (IsSystemUser(u.Id))
        {
            return SystemUsers[u.Id];
        }

        if (afterInvite)
        {
            await permissionContext.DemandPermissionsAsync(new UserSecurityProvider(u.Id, await this.GetUserTypeAsync(u.Id)), Constants.Action_AddRemoveUser);
        }
        else
        {
            await permissionContext.DemandPermissionsAsync(new UserSecurityProvider(u.Id), Constants.Action_EditUser);
        }

        var tenant = tenantManager.GetCurrentTenant();
        if (u.Status == EmployeeStatus.Terminated && u.Id == tenant.OwnerId)
        {
            throw new InvalidOperationException("Can not disable tenant owner.");
        }

        var oldUserData = await userService.GetUserByUserName(tenant.Id, u.UserName);

        if (oldUserData == null || Equals(oldUserData, Constants.LostUser))
        {
            throw new InvalidOperationException("User not found.");
        }

        var (name, value) = ("", -1);

        if (await IsPaidUserAsync(oldUserData) &&
            oldUserData.Status != u.Status && notifyWebSocket)
        {
            (name, value) = await tenantQuotaFeatureStatHelper.GetStatAsync<CountPaidUserFeature, int>();
            value = oldUserData.Status == EmployeeStatus.Terminated ? ++value : --value;//crutch: data race
        }

        var newUserData = await userService.SaveUserAsync(tenant.Id, u);

        if (value > 0 && notifyWebSocket)
        {
            _ = quotaSocketManager.ChangeQuotaUsedValueAsync(name, value);
        }

        if (oldUserData.Status != EmployeeStatus.Terminated && newUserData.Status == EmployeeStatus.Terminated)
        {
            await PublishUserDisabledAsync(tenant.Id, newUserData.Id);
        }

        return newUserData;
    }

    // Every way of disabling an account passes here, an LDAP synchronization too, so the cleanup that services outside this
    // process owe a disabled account (the file keys of private rooms) is started here. Best effort: the account is already
    // saved, and a failed publish must not fail the call that disabled it.
    private async Task PublishUserDisabledAsync(int tenantId, Guid userId)
    {
        try
        {
            // the cleanup acts as the system, whoever disabled the account
            await eventBus.PublishAsync(new UserDisabledIntegrationEvent(Configuration.Constants.CoreSystem.ID, tenantId) { UserId = userId });
        }
        catch (Exception exception)
        {
            log.WarningPublishUserDisabled(tenantId, userId, exception);
        }
    }

    public async Task<UserInfo> UpdateUserInfoWithSyncCardDavAsync(UserInfo u)
    {
        var newUser = await UpdateUserInfoAsync(u);

        return newUser;
    }

    public async Task<UserInfo> SaveUserInfo(UserInfo u, EmployeeType type = EmployeeType.RoomAdmin, bool syncCardDav = false, bool paidUserQuotaCheck = true)
    {
        if (IsSystemUser(u.Id))
        {
            return SystemUsers[u.Id];
        }

        await permissionContext.DemandPermissionsAsync(new UserSecurityProvider(u.Id, type), Constants.Action_AddRemoveUser);

        // No username pre-check here: the store rejects a duplicate username right before the INSERT, so the read only
        // cost one more query on every user creation. The store's exception is translated below so that this method
        // keeps reporting a taken username the way it always has.

        IDistributedLockHandle lockHandle = null;

        try
        {
            if (type is EmployeeType.Guest or EmployeeType.User)
            {
                lockHandle = await distributedLockProvider.TryAcquireFairLockAsync(LockKeyHelper.GetUsersCountCheckKey(Tenant.Id));

                await activeUsersFeatureChecker.CheckAppend();
            }
            else if (paidUserQuotaCheck)
            {
                lockHandle = await distributedLockProvider.TryAcquireFairLockAsync(LockKeyHelper.GetPaidUsersCountCheckKey(Tenant.Id));

                await countPaidUserChecker.CheckAppend();
            }

            UserInfo newUser;

            try
            {
                newUser = await userService.SaveUserAsync(tenantManager.GetCurrentTenantId(), u);
            }
            catch (DuplicateUserNameException)
            {
                throw new InvalidOperationException("User already exist.");
            }

            if (syncCardDav)
            {
                await SyncCardDavAsync(u, null, newUser);
            }

            if (u.CreatedBy.HasValue)
            {
                await AddUserRelationAsync(u.CreatedBy.Value, newUser);
            }

            return newUser;
        }
        finally
        {
            if (lockHandle != null)
            {
                await lockHandle.ReleaseAsync();
            }
        }
    }

    /// <summary>
    /// The key under which the address of the request that adds a user is kept for <see cref="RequestUrlCacheDuration"/>,
    /// in the "memory" cache of the process that serves it: the address book of the user is synchronized after the
    /// request, where there is no request to take the address from.
    /// </summary>
    public static string GetRequestUrlCacheKey(int tenantId)
    {
        return "REWRITE_URL" + tenantId;
    }

    public static readonly TimeSpan RequestUrlCacheDuration = TimeSpan.FromMinutes(5);

    private string GetPortalUrl(Tenant tenant)
    {
        if (httpContextAccessor?.HttpContext != null)
        {
            return httpContextAccessor.HttpContext.Request.GetDisplayUrl();
        }

        var requestUrl = cacheProvider.GetMemoryCache().GetOrDefault<string>(GetRequestUrlCacheKey(tenant.Id));

        return requestUrl != null ? new Uri(requestUrl).ToString() : tenant.GetTenantDomain(coreSettings);
    }

    private async Task SyncCardDavAsync(UserInfo u, UserInfo oldUserData, UserInfo newUser)
    {
        var tenant = tenantManager.GetCurrentTenant();
        var myUri = GetPortalUrl(tenant);

        var rootAuthorization = await cardDavAddressBook.GetSystemAuthorizationAsync();

        if (rootAuthorization != null)
        {
            var allUserEmails = (await GetDavUserEmailsAsync()).ToList();

            if (oldUserData != null && oldUserData.Status != newUser.Status && newUser.Status == EmployeeStatus.Terminated)
            {
                var userAuthorization = oldUserData.Email.ToLower() + ":" + await instanceCrypto.EncryptAsync(oldUserData.Email);
                var requestUrlBook = cardDavAddressBook.GetRadicaleUrl(myUri, newUser.Email.ToLower(), true, true);
                var collection = await cardDavAddressBook.GetCollection(requestUrlBook, userAuthorization, myUri);
                if (collection.Completed && collection.StatusCode != 404)
                {
                    await cardDavAddressBook.Delete(myUri, newUser.Id, newUser.Email, tenant.Id);
                }
                foreach (var email in allUserEmails)
                {
                    var requestUrlItem = cardDavAddressBook.GetRadicaleUrl(myUri, email.ToLower(), true, true, itemID: newUser.Id.ToString());
                    try
                    {
                        var davItemRequest = new DavRequest
                        {
                            Url = requestUrlItem,
                            Authorization = rootAuthorization,
                            Header = myUri
                        };
                        await radicalClient.RemoveAsync(davItemRequest).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        log.ErrorWithException(ex);
                    }
                }
            }
            else
            {
                try
                {
                    var cardDavUser = new CardDavItem(u.Id, u.FirstName, u.LastName, u.UserName, u.BirthDate, u.Sex, u.Title, u.Email, u.ContactsList, u.MobilePhone);
                    try
                    {
                        await cardDavAddressBook.UpdateItemForAllAddBooks(allUserEmails, myUri, cardDavUser, tenantManager.GetCurrentTenantId(), oldUserData != null && oldUserData.Email != newUser.Email ? oldUserData.Email : null);
                    }
                    catch (Exception ex)
                    {
                        log.ErrorWithException(ex);
                    }
                }
                catch (Exception ex)
                {
                    log.ErrorWithException(ex);
                }
            }
        }
    }

    public async Task<IEnumerable<string>> GetDavUserEmailsAsync()
    {
        return await userService.GetDavUserEmailsAsync(tenantManager.GetCurrentTenantId());
    }

    public async Task DeleteUserAsync(Guid id)
    {
        if (IsSystemUser(id))
        {
            return;
        }

        await permissionContext.DemandPermissionsAsync(Constants.Action_AddRemoveUser);
        if (id == Tenant.OwnerId)
        {
            throw new InvalidOperationException("Can not remove tenant owner.");
        }

        var delUser = await GetUsersAsync(id);
        await userService.RemoveUserAsync(Tenant.Id, id);
        var tenant = tenantManager.GetCurrentTenant();

        try
        {
            var currentMail = delUser.Email.ToLower();
            var currentAccountPassword = await instanceCrypto.EncryptAsync(currentMail);
            var userAuthorization = currentMail + ":" + currentAccountPassword;
            var rootAuthorization = await cardDavAddressBook.GetSystemAuthorizationAsync();
            var myUri = GetPortalUrl(tenant);
            var davUsersEmails = await GetDavUserEmailsAsync();
            var requestUrlBook = cardDavAddressBook.GetRadicaleUrl(myUri, delUser.Email.ToLower(), true, true);

            if (rootAuthorization != null)
            {
                var addBookCollection = await cardDavAddressBook.GetCollection(requestUrlBook, userAuthorization, myUri);
                if (addBookCollection.Completed && addBookCollection.StatusCode != 404)
                {
                    var davbookRequest = new DavRequest
                    {
                        Url = requestUrlBook,
                        Authorization = rootAuthorization,
                        Header = myUri
                    };
                    await radicalClient.RemoveAsync(davbookRequest).ConfigureAwait(false);
                }

                foreach (var email in davUsersEmails)
                {
                    var requestUrlItem = cardDavAddressBook.GetRadicaleUrl(myUri, email.ToLower(), true, true, itemID: delUser.Id.ToString());
                    try
                    {
                        var davItemRequest = new DavRequest
                        {
                            Url = requestUrlItem,
                            Authorization = rootAuthorization,
                            Header = myUri
                        };
                        await radicalClient.RemoveAsync(davItemRequest).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        log.ErrorWithException(ex);
                    }
                }
            }

        }
        catch (Exception ex)
        {
            log.ErrorWithException(ex);
        }
    }

    public async Task SaveUserPhotoAsync(Guid id, byte[] photo)
    {
        if (IsSystemUser(id))
        {
            return;
        }

        await permissionContext.DemandPermissionsAsync(new UserSecurityProvider(id), Constants.Action_EditUser);

        await userService.SetUserPhotoAsync(Tenant.Id, id, photo);
    }

    public async Task<byte[]> GetUserPhotoAsync(Guid id)
    {
        if (IsSystemUser(id))
        {
            return null;
        }

        return await userService.GetUserPhotoAsync(Tenant.Id, id);
    }

    public async Task<List<GroupInfo>> GetUserGroupsAsync(Guid id)
    {
        return await GetUserGroupsAsync(id, IncludeType.Distinct, Guid.Empty);
    }

    public async Task<List<GroupInfo>> GetUserGroupsAsync(Guid userID, IncludeType includeType)
    {
        return await GetUserGroupsAsync(userID, includeType, null);
    }

    private async Task<List<GroupInfo>> GetUserGroupsAsync(Guid userID, IncludeType includeType, Guid? categoryId)
    {
        var key = (categoryId.HasValue ? GroupCaheKeys.SpecificGroupInfo : GroupCaheKeys.FullGroupInfo).ToStringFast();
        var httpRequestDictionary = new HttpRequestDictionary<List<GroupInfo>>(httpContextAccessor?.HttpContext, key);
        var result = httpRequestDictionary.Get(userID.ToString());
        if (result is { Count: > 0 })
        {
            if (categoryId.HasValue)
            {
                result = result.Where(r => r.CategoryID.Equals(categoryId.Value)).ToList();
            }

            return result;
        }

        result = [];
        var distinctUserGroups = new List<GroupInfo>();

        var refs = await GetRefsInternalAsync();
        IEnumerable<UserGroupRef> userRefs = null;
        if (refs is UserGroupRefStore store)
        {
            userRefs = store.GetRefsByUser(userID);
        }

        var userRefsContainsNotRemoved = userRefs?.Where(r => !r.Removed && r.RefType == UserGroupRefType.Contains).ToList();

        foreach (var g in (await GetGroupsInternalAsync()).Where(g => !categoryId.HasValue || g.CategoryID == categoryId))
        {
            if (((g.CategoryID == Constants.SysGroupCategoryId || userRefs == null) && IsUserInGroupInternal(userID, g.ID, refs)) ||
                (userRefsContainsNotRemoved != null && userRefsContainsNotRemoved.Any(r => r.GroupId == g.ID)))
            {
                distinctUserGroups.Add(g);
            }
        }

        if (IncludeType.Distinct == (includeType & IncludeType.Distinct))
        {
            result.AddRange(distinctUserGroups);
        }

        result.Sort((group1, group2) => string.Compare(group1.Name, group2.Name, StringComparison.Ordinal));

        httpRequestDictionary.Add(userID.ToString(), result);

        if (categoryId.HasValue)
        {
            result = result.Where(r => r.CategoryID.Equals(categoryId.Value)).ToList();
        }

        return result;
    }

    public async Task<bool> IsUserInGroupAsync(Guid userId, Guid groupId)
    {
        return IsUserInGroupInternal(userId, groupId, await GetRefsInternalAsync());
    }

    /// <summary>
    /// How many active and pending members a group that is not a system group has, counted by one uncached SQL query
    /// over the membership rows and users of the tenant (the user cache passes it straight through). The members of a
    /// system group follow from the user types: count those with <see cref="GetUsersByGroupAsync"/>, the guests and
    /// the room administrators with <see cref="GetGuestsCountAsync"/> and <see cref="GetRoomAdminsCountAsync"/>.
    /// </summary>
    public Task<int> GetGroupMembersCountAsync(Guid groupId)
    {
        return userService.GetGroupMembersCountAsync(Tenant.Id, groupId);
    }

    /// <summary>
    /// How many members <see cref="GetUsersByGroupAsync"/> finds in the guests' group with
    /// <see cref="EmployeeStatus.Default"/>, counted by one SQL query over the membership rows instead of the list of
    /// all users: a user save drops that list from the cache, so a count taken from it after a save loaded every user
    /// of the portal. The user cache keeps the answer until a user or a membership of the tenant changes.
    /// </summary>
    public Task<int> GetGuestsCountAsync()
    {
        return userService.GetGroupMembersCountAsync(Tenant.Id, Constants.GroupGuest.ID);
    }

    /// <summary>
    /// How many members <see cref="GetUsersByGroupAsync"/> finds in the room administrators' group with
    /// <see cref="EmployeeStatus.Default"/>: the users that are neither guests nor users, counted by one SQL query
    /// whose answer the user cache keeps until a user or a membership of the tenant changes.
    /// </summary>
    public Task<int> GetRoomAdminsCountAsync()
    {
        return userService.GetUsersOutsideGroupsCountAsync(Tenant.Id, Constants.GroupGuest.ID, Constants.GroupUser.ID);
    }

    public async Task<UserInfo[]> GetUsersByGroupAsync(Guid groupId, EmployeeStatus employeeStatus = EmployeeStatus.Default)
    {
        var refs = await GetRefsInternalAsync();

        return (await GetUsersAsync(employeeStatus)).Where(u => IsUserInGroupInternal(u.Id, groupId, refs)).ToArray();
    }

    public async Task AddUserIntoGroupAsync(Guid userId, Guid groupId, bool dontClearAddressBook = false, bool notifyWebSocket = true)
    {
        if (Constants.LostUser.Id == userId || Constants.LostGroupInfo.ID == groupId)
        {
            return;
        }

        var user = await GetUsersAsync(userId);
        var isPaidUserBefore = await IsPaidUserAsync(user);

        await permissionContext.DemandPermissionsAsync(new UserGroupObject(new UserAccount(user, tenantManager.GetCurrentTenantId(), userFormatter), groupId),
            Constants.Action_EditGroups);

        await userService.SaveUserGroupRefAsync(Tenant.Id, new UserGroupRef(userId, groupId, UserGroupRefType.Contains));

        ResetGroupCache(userId);

        if (groupId == Constants.GroupGuest.ID)
        {
            var tenant = tenantManager.GetCurrentTenant();
            var myUri = GetPortalUrl(tenant);

            if (!dontClearAddressBook)
            {
                await cardDavAddressBook.Delete(myUri, user.Id, user.Email, tenant.Id);
            }
        }

        if (!notifyWebSocket)
        {
            return;
        }

        var isPaidUserAfter = await IsPaidUserAsync(user);

        if (await this.IsSystemGroup(groupId) && ((isPaidUserBefore && !isPaidUserAfter) || (!isPaidUserBefore && isPaidUserAfter)))
        {
            var (name, value) = await tenantQuotaFeatureStatHelper.GetStatAsync<CountPaidUserFeature, int>();
            _ = quotaSocketManager.ChangeQuotaUsedValueAsync(name, value);
        }
    }

    public async Task RemoveUserFromGroupAsync(Guid userId, Guid groupId, bool notifyWebSocket = true)
    {
        if (Constants.LostUser.Id == userId || Constants.LostGroupInfo.ID == groupId)
        {
            return;
        }

        var managerIdTask = GetDepartmentManagerAsync(groupId);
        var user = await GetUsersAsync(userId);

        var isPaidUserBefore = await IsPaidUserAsync(user);

        await permissionContext.DemandPermissionsAsync(new UserGroupObject(new UserAccount(user, tenantManager.GetCurrentTenantId(), userFormatter), groupId),
            Constants.Action_EditGroups);

        await userService.RemoveUserGroupRefAsync(Tenant.Id, userId, groupId, UserGroupRefType.Contains);

        var managerId = await managerIdTask;
        if (managerId == userId)
        {
            await userService.RemoveUserGroupRefAsync(Tenant.Id, userId, groupId, UserGroupRefType.Manager);
        }

        ResetGroupCache(userId);

        if (!notifyWebSocket)
        {
            return;
        }

        var isPaidUserAfter = await IsPaidUserAsync(user);

        if (await this.IsSystemGroup(groupId) && ((isPaidUserBefore && !isPaidUserAfter) || (!isPaidUserBefore && isPaidUserAfter)))
        {
            var (name, value) = await tenantQuotaFeatureStatHelper.GetStatAsync<CountPaidUserFeature, int>();
            _ = quotaSocketManager.ChangeQuotaUsedValueAsync(name, value);
        }
    }

    internal void ResetGroupCache(Guid userID)
    {
        new HttpRequestDictionary<List<GroupInfo>>(httpContextAccessor?.HttpContext, GroupCaheKeys.SpecificGroupInfo.ToStringFast()).Reset(userID.ToString());
        new HttpRequestDictionary<List<GroupInfo>>(httpContextAccessor?.HttpContext, GroupCaheKeys.FullGroupInfo.ToStringFast()).Reset(userID.ToString());
        new HttpRequestDictionary<List<Guid>>(httpContextAccessor?.HttpContext, GroupCaheKeys.GroupInfoID.ToStringFast()).Reset(userID.ToString());
    }

    [EnumExtensions]
    internal enum GroupCaheKeys
    {
        SpecificGroupInfo,
        FullGroupInfo,
        GroupInfoID
    }

    public async Task ChangeUserCulture(UserInfo user, string cultureName)
    {
        var curLng = user.CultureName;
        if (coreBaseSettings.EnabledCultures.Find(c => string.Equals(c.Name, cultureName, StringComparison.InvariantCultureIgnoreCase)) != null && curLng != cultureName)
        {
            user.CultureName = cultureName;

            try
            {
                await UpdateUserInfoAsync(user);
            }
            catch
            {
                user.CultureName = curLng;
                throw;
            }
        }
    }

    public async Task AddUserRelationAsync(Guid sourceUserId, Guid targetUserId)
    {
        if (sourceUserId == targetUserId)
        {
            return;
        }

        var sourceUser = await GetUsersAsync(sourceUserId);
        if (!IsValidRelationUser(sourceUser))
        {
            return;
        }

        var targetUser = await GetUsersAsync(targetUserId);
        if (!IsValidRelationUser(targetUser))
        {
            return;
        }

        await userService.SaveUsersRelationAsync(Tenant.Id, sourceUserId, targetUserId);
    }

    /// <summary>
    /// Same as <see cref="AddUserRelationAsync(Guid, Guid)"/> for a target the caller already holds, e.g. the user
    /// it has just created: saves the read of the target, which is a cache miss for a new user.
    /// </summary>
    public async Task AddUserRelationAsync(Guid sourceUserId, UserInfo targetUser)
    {
        if (sourceUserId == targetUser.Id || !IsValidRelationUser(targetUser))
        {
            return;
        }

        var sourceUser = await GetUsersAsync(sourceUserId);
        if (!IsValidRelationUser(sourceUser))
        {
            return;
        }

        await userService.SaveUsersRelationAsync(Tenant.Id, sourceUserId, targetUser.Id);
    }

    private static bool IsValidRelationUser(UserInfo userInfo)
    {
        return !userInfo.Equals(Constants.LostUser) && userInfo.Status != EmployeeStatus.Terminated;
    }

    public Task<Dictionary<Guid, UserRelation>> GetUserRelationsAsync(Guid sourceUserId)
    {
        return userService.GetUserRelationsAsync(Tenant.Id, sourceUserId);
    }

    public Task<Dictionary<Guid, UserRelation>> GetUserRelationsByTargetAsync(Guid targetUserId)
    {
        return userService.GetUserRelationsAsync(Tenant.Id, targetUserId);
    }

    public Task DeleteUserRelationAsync(Guid sourceUserId, Guid targetUserId)
    {
        return userService.DeleteUserRelationAsync(Tenant.Id, sourceUserId, targetUserId);
    }

    #endregion Users


    #region Company

    public async Task<Guid> GetDepartmentManagerAsync(Guid deparmentID)
    {
        var groupRef = await userService.GetUserGroupRefAsync(Tenant.Id, deparmentID, UserGroupRefType.Manager);

        return groupRef?.UserId ?? Guid.Empty;
    }

    public async Task SetDepartmentManagerAsync(Guid deparmentID, Guid userID)
    {
        var managerId = await GetDepartmentManagerAsync(deparmentID);
        if (managerId != Guid.Empty)
        {
            await userService.RemoveUserGroupRefAsync(
                Tenant.Id,
                managerId, deparmentID, UserGroupRefType.Manager);
        }
        if (userID != Guid.Empty)
        {
            await userService.SaveUserGroupRefAsync(
                Tenant.Id,
                new UserGroupRef(userID, deparmentID, UserGroupRefType.Manager));
        }
    }


    #endregion Company


    #region Groups

    public IAsyncEnumerable<GroupInfo> GetGroupsAsync(string text, Guid userId, bool manager, GroupSortType sortBy, bool sortOrderAsc, int offset = 0, int count = -1)
    {
        return userService.GetGroupsAsync(Tenant.Id, text, userId, manager, sortBy, sortOrderAsc, offset, count)
            .Select(group => new GroupInfo(group.CategoryId)
            {
                ID = group.Id,
                Name = group.Name,
                Sid = group.Sid
            });
    }

    public Task<int> GetGroupsCountAsync(string text, Guid userId, bool manager)
    {
        return userService.GetGroupsCountAsync(Tenant.Id, text, userId, manager);
    }

    public async Task<GroupInfo[]> GetGroupsAsync()
    {
        return await GetGroupsAsync(Guid.Empty);
    }

    public async Task<GroupInfo[]> GetGroupsAsync(Guid categoryID)
    {
        return (await GetGroupsInternalAsync())
            .Where(g => g.CategoryID == categoryID)
            .ToArray();
    }

    public async Task<GroupInfo> GetGroupInfoAsync(Guid groupID)
    {
        var group = await userService.GetGroupAsync(Tenant.Id, groupID) ??
                    ToGroup(Constants.SystemGroups.FirstOrDefault(r => r.ID == groupID) ?? Constants.LostGroupInfo);

        if (group == null)
        {
            return Constants.LostGroupInfo;
        }

        return new GroupInfo
        {
            ID = group.Id,
            CategoryID = group.CategoryId,
            Name = group.Name,
            Sid = group.Sid,
            Removed = group.Removed
        };
    }

    public async Task<GroupInfo> GetGroupInfoBySidAsync(string sid)
    {
        return (await GetGroupsInternalAsync())
            .SingleOrDefault(g => g.Sid == sid) ?? Constants.LostGroupInfo;
    }

    public async Task<GroupInfo> SaveGroupInfoAsync(GroupInfo g)
    {
        if (Constants.LostGroupInfo.Equals(g))
        {
            return Constants.LostGroupInfo;
        }

        if (Constants.SystemGroups.Any(b => b.ID == g.ID))
        {
            return Constants.SystemGroups.Single(b => b.ID == g.ID);
        }

        await permissionContext.DemandPermissionsAsync(Constants.Action_EditGroups);

        var newGroup = await userService.SaveGroupAsync(Tenant.Id, ToGroup(g));

        return new GroupInfo(newGroup.CategoryId) { ID = newGroup.Id, Name = newGroup.Name, Sid = newGroup.Sid };
    }

    public async Task DeleteGroupAsync(Guid id)
    {
        if (Constants.LostGroupInfo.ID.Equals(id))
        {
            return;
        }

        if (Constants.SystemGroups.Any(b => b.ID == id))
        {
            return;
        }

        await permissionContext.DemandPermissionsAsync(Constants.Action_EditGroups);

        await userService.RemoveGroupAsync(Tenant.Id, id);
    }

    #endregion Groups


    #region InvitationLinks

    public async Task<InvitationLink> CreateInvitationLinkAsync(EmployeeType employeeType, DateTime expiration, int? maxUseCount)
    {
        return await userService.CreateInvitationLinkAsync(Tenant.Id, employeeType, expiration, maxUseCount);
    }

    public async Task<InvitationLink> GetInvitationLinkAsync(Guid id)
    {
        return await userService.GetInvitationLinkAsync(Tenant.Id, id);
    }

    public async Task<InvitationLink> GetInvitationLinkAsync(EmployeeType employeeType)
    {
        return await userService.GetInvitationLinkAsync(Tenant.Id, employeeType);
    }

    public async Task<List<InvitationLink>> GetInvitationLinksAsync()
    {
        return await userService.GetInvitationLinksAsync(Tenant.Id);
    }

    public async Task UpdateInvitationLinkAsync(Guid id, DateTime expiration, int? maxUseCount)
    {
        await userService.UpdateInvitationLinkAsync(Tenant.Id, id, expiration, maxUseCount);
    }

    public async Task IncreaseInvitationLinkUsageAsync(Guid id)
    {
        await userService.IncreaseInvitationLinkUsageAsync(Tenant.Id, id);
    }

    public async Task DeleteInvitationLinkAsync(Guid id)
    {
        await userService.DeleteInvitationLinkAsync(Tenant.Id, id);
    }

    #endregion

    private bool IsPropertiesContainsWords(string[] properties, IEnumerable<string> words)
    {
        foreach (var w in words)
        {
            var find = false;
            foreach (var p in properties)
            {
                find = 2 <= w.Length && 0 <= p.IndexOf(w, StringComparison.CurrentCultureIgnoreCase);
                if (find)
                {
                    break;
                }
            }
            if (!find)
            {
                return false;
            }
        }

        return true;
    }


    private async Task<IEnumerable<UserInfo>> GetUsersInternalAsync()
    {
        return (await userService.GetUsersAsync(Tenant.Id))
            .Where(u => !u.Removed);
    }

    private async Task<IEnumerable<GroupInfo>> GetGroupsInternalAsync()
    {
        return (await userService.GetGroupsAsync(Tenant.Id))
            .Where(g => !g.Removed)
            .Select(g => new GroupInfo(g.CategoryId) { ID = g.Id, Name = g.Name, Sid = g.Sid })
            .Concat(Constants.SystemGroups)
            .ToList();
    }

    private Task<IDictionary<string, UserGroupRef>> GetRefsInternalAsync()
    {
        return userService.GetUserGroupRefsAsync(Tenant.Id);
    }

    private bool IsUserInGroupInternal(Guid userId, Guid groupId, IDictionary<string, UserGroupRef> refs)
    {
        if (groupId == Constants.GroupEveryone.ID)
        {
            return true;
        }
        if (groupId == Constants.GroupAdmin.ID && (Tenant.OwnerId == userId || userId == Configuration.Constants.CoreSystem.ID || userId == constants.NamingPoster.Id))
        {
            return true;
        }
        if (groupId == Constants.GroupGuest.ID && userId == Constants.OutsideUser.Id)
        {
            return true;
        }

        UserGroupRef r;
        if (groupId == Constants.GroupRoomAdmin.ID || groupId == Constants.GroupGuest.ID || groupId == Constants.GroupUser.ID)
        {
            var isGuest = refs.TryGetValue(UserGroupRef.CreateKey(Tenant.Id, userId, Constants.GroupGuest.ID, UserGroupRefType.Contains), out r) && !r.Removed;
            if (groupId == Constants.GroupGuest.ID)
            {
                return isGuest;
            }

            var isUser = refs.TryGetValue(UserGroupRef.CreateKey(Tenant.Id, userId, Constants.GroupUser.ID, UserGroupRefType.Contains), out r) && !r.Removed;
            if (groupId == Constants.GroupUser.ID)
            {
                return isUser;
            }

            if (groupId == Constants.GroupRoomAdmin.ID)
            {
                return !isGuest && !isUser;
            }
        }

        return refs.TryGetValue(UserGroupRef.CreateKey(Tenant.Id, userId, groupId, UserGroupRefType.Contains), out r) && !r.Removed;
    }

    private Group ToGroup(GroupInfo g)
    {
        if (g == null)
        {
            return null;
        }

        return new Group
        {
            Id = g.ID,
            Name = g.Name,
            ParentId = g.Parent?.ID ?? Guid.Empty,
            CategoryId = g.CategoryID,
            Sid = g.Sid,
            Removed = g.Removed
        };
    }

    private async Task<bool> IsPaidUserAsync(UserInfo userInfo)
    {
        var type = await this.GetUserTypeAsync(userInfo.Id);
        return type is EmployeeType.DocSpaceAdmin or EmployeeType.RoomAdmin;
    }
}