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
/// The member count in the answer of a group built without its members (<see cref="ASC.People.ApiModels.ResponseDto.GroupFullDtoHelper"/>): counted by
/// the count read of the user service, never from the users and the memberships of the whole tenant.
/// </summary>
[Trait("Category", "Users")]
public class GroupDtoMembersCountTests
{
    private const int TenantId = 1;

    private static readonly Guid _firstGroupId = Guid.NewGuid();
    private static readonly Guid _secondGroupId = Guid.NewGuid();
    private static readonly Guid _emptyGroupId = Guid.NewGuid();

    [Fact]
    public async Task OneGroupWithoutMembers_IsCountedByTheCountRead()
    {
        var (helper, userService) = CreateHelper();

        var dto = await helper.Get(new ASC.Core.Users.GroupInfo { ID = _firstGroupId, Name = "first" }, false);

        dto.MembersCount.Should().Be(2);
        dto.Members.Should().BeNull();
        userService.Calls.Should().NotContain([nameof(IUserService.GetUsersAsync), nameof(IUserService.GetUserGroupRefsAsync)]);
    }

    [Fact]
    public async Task APageOfGroups_IsCountedByOneReadForAllOfThem()
    {
        var (helper, userService) = CreateHelper();

        var dtos = await helper.GetListAsync(
        [
            (new ASC.Core.Users.GroupInfo { ID = _secondGroupId, Name = "second" }, true),
            (new ASC.Core.Users.GroupInfo { ID = _emptyGroupId, Name = "empty" }, null),
            (new ASC.Core.Users.GroupInfo { ID = _firstGroupId, Name = "first" }, false)
        ]);

        dtos.Select(d => (d.Id, d.MembersCount, d.Shared)).Should().Equal(
            (_secondGroupId, 5, true),
            (_emptyGroupId, 0, null),
            (_firstGroupId, 2, false));
        userService.Calls.Count(c => c == nameof(IUserService.GetGroupMembersCountsAsync)).Should().Be(1);
        userService.Calls.Should().NotContain([nameof(IUserService.GetUsersAsync), nameof(IUserService.GetUserGroupRefsAsync), nameof(IUserService.GetGroupMembersCountAsync)]);
    }

    [Fact]
    public async Task AnEmptyPage_GivesNoAnswers()
    {
        var (helper, _) = CreateHelper();

        (await helper.GetListAsync([])).Should().BeEmpty();
    }

    private static (ASC.People.ApiModels.ResponseDto.GroupFullDtoHelper Helper, GroupCountUserService UserService) CreateHelper()
    {
        var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);
        tenantManager.SetCurrentTenant(new Tenant(TenantId, "test") { OwnerId = Guid.NewGuid() });

        var userService = DispatchProxy.Create<IUserService, GroupCountUserService>();
        var standIn = (GroupCountUserService)(object)userService;
        standIn.Counts = new Dictionary<Guid, int> { [_firstGroupId] = 2, [_secondGroupId] = 5 };

        var constants = new ASC.Core.Users.Constants(new ConfigurationBuilder().Build());
        var userManager = new UserManager(
            userService, tenantManager, null!, new UserManagerConstants(constants), null!, null!, null!,
            constants, null!, null!, null!, null!, null!, null!, null!);

        return (new ASC.People.ApiModels.ResponseDto.GroupFullDtoHelper(userManager, null!), standIn);
    }
}

/// <summary>
/// A user service that answers the member counts and knows no manager of any group; it writes down each read and has
/// no users and no memberships of the tenant to give, so a read of either fails the test.
/// </summary>
public class GroupCountUserService : DispatchProxy
{
    public Dictionary<Guid, int> Counts { get; set; } = [];

    public List<string> Calls { get; } = [];

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        Calls.Add(targetMethod!.Name);

        return targetMethod.Name switch
        {
            nameof(IUserService.GetUserGroupRefAsync) => Task.FromResult<UserGroupRef>(null!),
            nameof(IUserService.GetGroupAsync) => Task.FromResult(new Group { Id = (Guid)args![1]!, TenantId = (int)args[0]! }),
            nameof(IUserService.GetUserAsync) => Task.FromResult<UserInfo>(null!),
            nameof(IUserService.GetGroupMembersCountAsync) => Task.FromResult(Counts.GetValueOrDefault((Guid)args![1]!)),
            nameof(IUserService.GetGroupMembersCountsAsync) => Task.FromResult(((IReadOnlyCollection<Guid>)args![1]!).ToDictionary(id => id, id => Counts.GetValueOrDefault(id))),
            _ => throw new NotSupportedException($"IUserService.{targetMethod.Name} is not expected on this path")
        };
    }
}
