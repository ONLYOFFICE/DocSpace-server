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

namespace ASC.Core.Common.Tests;

/// <summary>
/// The members of several groups read at once (<see cref="UserManager.GetMemberIdsByGroupsAsync"/>): the same as asked
/// for one group at a time, with the users and the memberships of the tenant read once, however many groups are asked for.
/// </summary>
[Trait("Category", "Users")]
public class GroupMembersTests
{
    private const int TenantId = 1;

    private static readonly Guid _ownerId = Guid.NewGuid();
    private static readonly Guid _userId = Guid.NewGuid();
    private static readonly Guid _guestId = Guid.NewGuid();
    private static readonly Guid _roomAdminId = Guid.NewGuid();
    private static readonly Guid _terminatedId = Guid.NewGuid();
    private static readonly Guid _removedId = Guid.NewGuid();
    private static readonly Guid _firstGroupId = Guid.NewGuid();
    private static readonly Guid _secondGroupId = Guid.NewGuid();
    private static readonly Guid _unknownGroupId = Guid.NewGuid();

    private static readonly UserInfo[] _users =
    [
        new() { Id = _ownerId, Status = EmployeeStatus.Active },
        new() { Id = _userId, Status = EmployeeStatus.Active },
        new() { Id = _guestId, Status = EmployeeStatus.Pending },
        new() { Id = _roomAdminId, Status = EmployeeStatus.Active },
        new() { Id = _terminatedId, Status = EmployeeStatus.Terminated },
        new() { Id = _removedId, Status = EmployeeStatus.Active, Removed = true }
    ];

    private static readonly UserGroupRef[] _refs =
    [
        Ref(_userId, ASC.Core.Users.Constants.GroupUser.ID),
        Ref(_guestId, ASC.Core.Users.Constants.GroupGuest.ID),
        Ref(_userId, _firstGroupId),
        Ref(_guestId, _firstGroupId),
        Ref(_terminatedId, _firstGroupId),
        Ref(_removedId, _firstGroupId),
        Ref(_roomAdminId, _firstGroupId, removed: true),
        Ref(_userId, _secondGroupId),
        Ref(_roomAdminId, _secondGroupId, UserGroupRefType.Manager)
    ];

    [Fact]
    public async Task SeveralGroups_GiveTheMembersOfEachWithoutDisabledAndDeletedOnes()
    {
        var (userManager, _) = CreateUserManager();

        var members = await userManager.GetMemberIdsByGroupsAsync([_firstGroupId, _secondGroupId, _unknownGroupId, _firstGroupId]);

        members.Should().HaveCount(3);
        members[_firstGroupId].Should().BeEquivalentTo([_userId, _guestId]);
        members[_secondGroupId].Should().BeEquivalentTo([_userId], "the manager of a group is not its member");
        members[_unknownGroupId].Should().BeEmpty();
    }

    [Fact]
    public async Task SystemGroups_GiveTheSameMembersAsOneGroupAtATime()
    {
        var (userManager, _) = CreateUserManager();
        var groupIds = ASC.Core.Users.Constants.SystemGroups.Select(g => g.ID).ToList();

        var members = await userManager.GetMemberIdsByGroupsAsync(groupIds);

        members[ASC.Core.Users.Constants.GroupEveryone.ID].Should().BeEquivalentTo([_ownerId, _userId, _guestId, _roomAdminId]);
        members[ASC.Core.Users.Constants.GroupAdmin.ID].Should().BeEquivalentTo([_ownerId]);
        foreach (var groupId in groupIds)
        {
            members[groupId].Should().BeEquivalentTo((await userManager.GetUsersByGroupAsync(groupId)).Select(u => u.Id));
        }
    }

    [Fact]
    public async Task SeveralGroups_ReadTheUsersAndTheMembershipsOnce()
    {
        var (userManager, userService) = CreateUserManager();

        await userManager.GetMemberIdsByGroupsAsync([_firstGroupId, _secondGroupId, ASC.Core.Users.Constants.GroupEveryone.ID]);

        userService.Calls.Should().BeEquivalentTo([nameof(IUserService.GetUsersAsync), nameof(IUserService.GetUserGroupRefsAsync)]);
    }

    [Fact]
    public async Task NoGroups_ReadNothing()
    {
        var (userManager, userService) = CreateUserManager();

        (await userManager.GetMemberIdsByGroupsAsync([])).Should().BeEmpty();

        userService.Calls.Should().BeEmpty();
    }

    private static UserGroupRef Ref(Guid userId, Guid groupId, UserGroupRefType type = UserGroupRefType.Contains, bool removed = false)
    {
        return new UserGroupRef(userId, groupId, type) { TenantId = TenantId, Removed = removed };
    }

    private static (UserManager UserManager, GroupMembersUserService UserService) CreateUserManager()
    {
        var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);
        tenantManager.SetCurrentTenant(new Tenant(TenantId, "test") { OwnerId = _ownerId });

        var userService = DispatchProxy.Create<IUserService, GroupMembersUserService>();
        var standIn = (GroupMembersUserService)(object)userService;
        standIn.Users = _users;
        standIn.Refs = _refs.ToDictionary(r => r.CreateKey());

        return (new UserManager(
            userService, tenantManager, null!, null!, null!, null!, null!,
            new ASC.Core.Users.Constants(new ConfigurationBuilder().Build()), null!, null!, null!, null!, null!, null!, null!), standIn);
    }
}

/// <summary>A user service that knows the users and the memberships of the tenant and writes down each read; any other call fails the test.</summary>
public class GroupMembersUserService : DispatchProxy
{
    public IEnumerable<UserInfo> Users { get; set; } = [];

    public IDictionary<string, UserGroupRef> Refs { get; set; } = new Dictionary<string, UserGroupRef>();

    public List<string> Calls { get; } = [];

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        Calls.Add(targetMethod!.Name);

        return targetMethod.Name switch
        {
            nameof(IUserService.GetUsersAsync) => Task.FromResult(Users),
            nameof(IUserService.GetUserGroupRefsAsync) => Task.FromResult(Refs),
            _ => throw new NotSupportedException($"IUserService.{targetMethod.Name} is not expected on this path")
        };
    }
}
