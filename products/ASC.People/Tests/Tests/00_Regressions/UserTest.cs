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

namespace ASC.People.Tests.Tests._00_Regressions;

public class UserTest(AspireAppFixture fixture) : BaseTest(fixture)
{
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "79334")]
    public async Task CreateUser_AsRoomAdmin_ShouldCreateUserSuccessfully()
    {
        await _webApiClient.Authenticate(Owner);
        var roomAdmin = await InviteContact(EmployeeType.RoomAdmin);
        await _peopleClient.Authenticate(roomAdmin);

        var fakeMember = Initializer.FakerMember.Generate();

        var user = await _profilesApi.AddMemberAsync(new MemberRequestDto
        {
            CultureName = "en-US",
            Spam = false,
            Type = EmployeeType.User,
            Email = fakeMember.Email,
            Password = fakeMember.Password,
            FirstName = fakeMember.FirstName,
            LastName = fakeMember.LastName
        }, TestContext.Current.CancellationToken);

        user.Should().NotBeNull();
        user.Response.FirstName.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "79724")]
    public async Task UpdateDocspaceAdmin_ByDocspaceAdmin_ShouldThrowAccessDenied()
    {
        await _peopleClient.Authenticate(Owner);

        var owner = await _profilesApi.GetSelfProfileAsync(TestContext.Current.CancellationToken);
        owner.Should().NotBeNull();
        owner.Response.Should().NotBeNull();

        var docspaceAdmin1 = await InviteContact(EmployeeType.DocSpaceAdmin);
        var docspaceAdmin2 = await InviteContact(EmployeeType.DocSpaceAdmin);

        await _peopleClient.Authenticate(docspaceAdmin1);

        // Try to update Owner - should throw access denied
        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _profilesApi.UpdateMemberAsync(
                owner.Response.Id.ToString(),
                new UpdateMemberRequestDto(),
                TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(403);

        // Try to update another Docspace admin - should throw access denied
        exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _profilesApi.UpdateMemberAsync(
                docspaceAdmin2.Id.ToString(),
                new UpdateMemberRequestDto(),
                TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(403);

        // Update self - can't disable, can't change type, but can update other fields
        var user = await _profilesApi.UpdateMemberAsync(
                docspaceAdmin1.Id.ToString(),
                new UpdateMemberRequestDto()
                {
                    FirstName = "UpdatedFirstName",
                    LastName = "UpdatedLastName",
                    Disable = true,
                    IsUser = true
                },
                TestContext.Current.CancellationToken);

        user.Should().NotBeNull();
        user.Response.Should().NotBeNull();
        user.Response.Id.Should().Be(docspaceAdmin1.Id);
        user.Response.FirstName.Should().Be("UpdatedFirstName");
        user.Response.LastName.Should().Be("UpdatedLastName");
        user.Response.Status.Should().Be(EmployeeStatus.Active);
        user.Response.IsAdmin.Should().Be(true);
        user.Response.IsVisitor.Should().Be(false);

        var groups = await _groupApi.GetGroupByUserIdAsync(
                docspaceAdmin1.Id,
                TestContext.Current.CancellationToken);

        groups.Should().NotBeNull();
        groups.Response.Should().NotBeNull();
        groups.Response.Select(x=>x.Id).Should().NotContain(Core.Users.Constants.GroupGuest.ID);
    }

    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "80474")]
    public async Task PromoteUserToDocspaceAdmin_ByDocspaceAdmin_ShouldThrowAccessDenied()
    {
        await _peopleClient.Authenticate(Owner);

        var docspaceAdmin = await InviteContact(EmployeeType.DocSpaceAdmin);
        var user = await InviteContact(EmployeeType.User);

        await _peopleClient.Authenticate(docspaceAdmin);

        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _userTypeApi.UpdateUserTypeAsync(
                EmployeeType.DocSpaceAdmin,
                new UpdateMembersRequestDto([user.Id]),
                TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(403);

        // State after the refusal, read by the owner: the type is what it was. The control after it: the owner may promote
        // a User to DocSpace admin and the change shows in the profile, so the unchanged profile means "refused".
        await _peopleClient.Authenticate(Owner);
        (await _profilesApi.GetProfileByUserIdAsync(user.Id.ToString(), TestContext.Current.CancellationToken)).Response.IsAdmin
            .Should().BeFalse();

        var control = await InviteContact(EmployeeType.User);
        await _userTypeApi.UpdateUserTypeAsync(EmployeeType.DocSpaceAdmin, new UpdateMembersRequestDto([control.Id]), TestContext.Current.CancellationToken);
        (await _profilesApi.GetProfileByUserIdAsync(control.Id.ToString(), TestContext.Current.CancellationToken)).Response.IsAdmin
            .Should().BeTrue("control: the owner's promotion shows in the profile");
    }

    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "80478")]
    public async Task PromoteGuestToUser_ByRoomAdmin_ShouldThrowAccessDenied()
    {
        await _peopleClient.Authenticate(Owner);

        var roomAdmin1 = await InviteContact(EmployeeType.RoomAdmin);
        var roomAdmin2 = await InviteContact(EmployeeType.RoomAdmin);

        var guest = await InviteGuest(roomAdmin1);

        await _peopleClient.Authenticate(roomAdmin2);

        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _userTypeApi.UpdateUserTypeAsync(
                EmployeeType.User,
                new UpdateMembersRequestDto([guest.Id]),
                TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(403);
    }
}
