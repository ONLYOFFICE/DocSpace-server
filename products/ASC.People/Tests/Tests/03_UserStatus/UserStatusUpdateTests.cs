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

namespace ASC.People.Tests.Tests._03_UserStatus;

/// <summary>
/// <c>PUT /people/status/{status}</c> — functional coverage. Who may call it (permission
/// coverage) lives in <see cref="UserStatusUpdatePermissionsTests"/>.
/// </summary>
public class UserStatusUpdateTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    [Fact]
    public async Task OwnerDeactivatesAllUserTypes_UpdatesStatusAndRoles()
    {
        await _peopleClient.Authenticate(Owner);

        var guest = await InviteGuest();
        var user = await InviteContact(EmployeeType.User);
        var roomAdmin = await InviteContact(EmployeeType.RoomAdmin);
        var docSpaceAdmin = await InviteContact(EmployeeType.DocSpaceAdmin);

        var request = new UpdateMembersRequestDto([guest.Id, user.Id, roomAdmin.Id, docSpaceAdmin.Id], false);

        var result = await _userStatusApi.UpdateUserStatusAsync(EmployeeStatus.Terminated, request, TestContext.Current.CancellationToken);

        result.Response.Should().HaveCount(4);

        result.Response[0].Id.Should().Be(guest.Id);
        result.Response[0].Status.Should().Be(EmployeeStatus.Terminated);
        result.Response[0].IsVisitor.Should().BeTrue();

        result.Response[1].Id.Should().Be(user.Id);
        result.Response[1].Status.Should().Be(EmployeeStatus.Terminated);
        result.Response[1].IsCollaborator.Should().BeTrue();

        result.Response[2].Id.Should().Be(roomAdmin.Id);
        result.Response[2].Status.Should().Be(EmployeeStatus.Terminated);
        result.Response[2].IsRoomAdmin.Should().BeTrue();

        result.Response[3].Id.Should().Be(docSpaceAdmin.Id);
        result.Response[3].Status.Should().Be(EmployeeStatus.Terminated);
        result.Response[3].IsAdmin.Should().BeTrue();
    }

    [Fact]
    public async Task OwnerActivatesAllUserTypes_RestoresStatusAndRoles()
    {
        await _peopleClient.Authenticate(Owner);

        var guest = await InviteGuest();
        var user = await InviteContact(EmployeeType.User);
        var roomAdmin = await InviteContact(EmployeeType.RoomAdmin);
        var docSpaceAdmin = await InviteContact(EmployeeType.DocSpaceAdmin);

        var request = new UpdateMembersRequestDto([guest.Id, user.Id, roomAdmin.Id, docSpaceAdmin.Id], false);

        await _userStatusApi.UpdateUserStatusAsync(EmployeeStatus.Terminated, request, TestContext.Current.CancellationToken);

        var result = await _userStatusApi.UpdateUserStatusAsync(EmployeeStatus.Active, request, TestContext.Current.CancellationToken);

        result.Response.Should().HaveCount(4);

        result.Response[0].Id.Should().Be(guest.Id);
        result.Response[0].Status.Should().Be(EmployeeStatus.Active);
        result.Response[0].IsVisitor.Should().BeTrue();

        result.Response[1].Id.Should().Be(user.Id);
        result.Response[1].Status.Should().Be(EmployeeStatus.Active);
        result.Response[1].IsCollaborator.Should().BeTrue();

        result.Response[2].Id.Should().Be(roomAdmin.Id);
        result.Response[2].Status.Should().Be(EmployeeStatus.Active);
        result.Response[2].IsRoomAdmin.Should().BeTrue();

        result.Response[3].Id.Should().Be(docSpaceAdmin.Id);
        result.Response[3].Status.Should().Be(EmployeeStatus.Active);
        result.Response[3].IsAdmin.Should().BeTrue();
    }

    /// <remarks>
    /// An invitation nobody accepted goes back to <c>Pending</c> when it is enabled again, also after an administrator gave it names.
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InvitedAccountDisabledAndEnabled_IsPendingAgain(bool renamed)
    {
        await _peopleClient.Authenticate(Owner);
        var email = Initializer.Faker.Internet.Email();
        var invited = await _profilesApi.InviteUsersAsync(
            new InviteUsersRequestDto([new UserInvitationRequestDto { Type = EmployeeType.User, Email = email }]), TestContext.Current.CancellationToken);
        var userId = invited.Response.Single(u => u.DisplayName == email).Id;

        if (renamed)
        {
            var named = await _profilesApi.UpdateMemberAsync(
                userId.ToString(), new UpdateMemberRequestDto { FirstName = "Autotest", LastName = "Invited" }, TestContext.Current.CancellationToken);
            named.Response.FirstName.Should().Be("Autotest");
        }

        // The invitation is recognised by its audit record, which is written after the call that sends it
        (await PollAuditAsync(MessageAction.SendJoinInvite, userId)).Should().NotBeEmpty();

        var request = new UpdateMembersRequestDto([userId], false);
        await _userStatusApi.UpdateUserStatusAsync(EmployeeStatus.Terminated, request, TestContext.Current.CancellationToken);
        var enabled = await _userStatusApi.UpdateUserStatusAsync(EmployeeStatus.Active, request, TestContext.Current.CancellationToken);

        enabled.Response.Should().ContainSingle().Which.Status.Should().Be(EmployeeStatus.Pending);
    }

    /// <remarks>
    /// The account has the <c>Pending</c> activation status and an invitation record, as an invitation nobody accepted, but it has a password and signs in with it.
    /// </remarks>
    [Fact]
    public async Task AccountWithAPasswordDisabledAndEnabled_IsActiveAfterAResentInvitation()
    {
        var user = await InviteContact(EmployeeType.User);
        await _peopleClient.Authenticate(Owner);
        var resent = await _profilesApi.ResendUserInvitesAsync(new UpdateMembersRequestDto([user.Id]), TestContext.Current.CancellationToken);
        resent.Response.Should().ContainSingle().Which.ActivationStatus.Should().Be(EmployeeActivationStatus.Pending);
        (await PollAuditAsync(MessageAction.SendJoinInvite, user.Id)).Should().NotBeEmpty();

        var request = new UpdateMembersRequestDto([user.Id], false);
        await _userStatusApi.UpdateUserStatusAsync(EmployeeStatus.Terminated, request, TestContext.Current.CancellationToken);
        var enabled = await _userStatusApi.UpdateUserStatusAsync(EmployeeStatus.Active, request, TestContext.Current.CancellationToken);

        enabled.Response.Should().ContainSingle().Which.Status.Should().Be(EmployeeStatus.Active);
    }

    [Fact]
    public async Task DocSpaceAdminDeactivatesLowerUserTypes_UpdatesStatusAndRoles()
    {
        await _peopleClient.Authenticate(Owner);

        var guest = await InviteGuest();
        var user = await InviteContact(EmployeeType.User);
        var roomAdmin = await InviteContact(EmployeeType.RoomAdmin);
        var docSpaceAdmin = await InviteContact(EmployeeType.DocSpaceAdmin);

        var request = new UpdateMembersRequestDto([guest.Id, user.Id, roomAdmin.Id], false);

        await _peopleClient.Authenticate(docSpaceAdmin);
        var result = await _userStatusApi.UpdateUserStatusAsync(EmployeeStatus.Terminated, request, TestContext.Current.CancellationToken);

        result.Response.Should().HaveCount(3);

        result.Response[0].Id.Should().Be(guest.Id);
        result.Response[0].Status.Should().Be(EmployeeStatus.Terminated);
        result.Response[0].IsVisitor.Should().BeTrue();

        result.Response[1].Id.Should().Be(user.Id);
        result.Response[1].Status.Should().Be(EmployeeStatus.Terminated);
        result.Response[1].IsCollaborator.Should().BeTrue();

        result.Response[2].Id.Should().Be(roomAdmin.Id);
        result.Response[2].Status.Should().Be(EmployeeStatus.Terminated);
        result.Response[2].IsRoomAdmin.Should().BeTrue();
    }

    [Fact]
    public async Task DocSpaceAdminActivatesLowerUserTypes_RestoresStatusAndRoles()
    {
        await _peopleClient.Authenticate(Owner);

        var user = await InviteContact(EmployeeType.User);
        var roomAdmin = await InviteContact(EmployeeType.RoomAdmin);
        var docSpaceAdmin = await InviteContact(EmployeeType.DocSpaceAdmin);

        var request = new UpdateMembersRequestDto([user.Id, roomAdmin.Id], false);

        await _userStatusApi.UpdateUserStatusAsync(EmployeeStatus.Terminated, request, TestContext.Current.CancellationToken);

        await _peopleClient.Authenticate(docSpaceAdmin);
        var result = await _userStatusApi.UpdateUserStatusAsync(EmployeeStatus.Active, request, TestContext.Current.CancellationToken);

        result.Response.Should().HaveCount(2);

        result.Response[0].Id.Should().Be(user.Id);
        result.Response[0].Status.Should().Be(EmployeeStatus.Active);
        result.Response[0].IsCollaborator.Should().BeTrue();

        result.Response[1].Id.Should().Be(roomAdmin.Id);
        result.Response[1].Status.Should().Be(EmployeeStatus.Active);
        result.Response[1].IsRoomAdmin.Should().BeTrue();
    }
}
