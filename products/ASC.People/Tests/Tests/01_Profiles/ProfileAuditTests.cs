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

namespace ASC.People.Tests.Tests._01_Profiles;

/// <summary>
/// The lifecycle changes of a portal member are audited: creating, inviting, suspending, deleting an account and
/// changing one's own language each write one audit action. The events reach the trail after the request has returned,
/// so every read polls (<see cref="BaseTest.PollAuditAsync"/>).
/// </summary>
public class ProfileAuditTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    [Fact]
    public async Task AddMember_Owner_RecordsAUserCreatedEvent()
    {
        // Arrange
        var fakeMember = Initializer.FakerMember.Generate();

        // Act
        var created = await _profilesApi.AddMemberAsync(new MemberRequestDto
        {
            CultureName = "en-US",
            Spam = false,
            Type = EmployeeType.User,
            Email = fakeMember.Email,
            PasswordHash = Initializer.GetClientPassword(fakeMember.Password),
            FirstName = fakeMember.FirstName,
            LastName = fakeMember.LastName
        }, TestContext.Current.CancellationToken);

        // Assert
        var events = await PollAuditAsync(MessageAction.UserCreated, created.Response.Id);
        events.Should().NotBeEmpty("creating a member is audited with the member as its target");
    }

    // The language can be changed only for the calling account (403 for another one, even for an administrator).
    [Fact]
    public async Task UpdateMemberCulture_OwnLanguage_RecordsAUserUpdatedLanguageEvent()
    {
        // Act
        var updated = await _profilesApi.UpdateMemberCultureAsync(
            Owner.Id.ToString(), new UpdateMemberCultureRequest("es"), TestContext.Current.CancellationToken);

        // Assert
        updated.Response.CultureName.Should().Be("es");
        var events = await PollAuditAsync(MessageAction.UserUpdatedLanguage, Owner.Id);
        events.Should().NotBeEmpty();
    }

    [Fact]
    public async Task UpdateUserStatus_Terminate_RecordsAUsersUpdatedStatusEvent()
    {
        // Arrange
        var member = await InviteContact(EmployeeType.User);

        // Act
        await _userStatusApi.UpdateUserStatusAsync(
            EmployeeStatus.Terminated, new UpdateMembersRequestDto([member.Id]), TestContext.Current.CancellationToken);

        // Assert
        var events = await PollAuditAsync(MessageAction.UsersUpdatedStatus, member.Id);
        events.Should().NotBeEmpty();
    }

    [Fact]
    public async Task DeleteMember_SuspendedMember_RecordsAUserDeletedEvent()
    {
        // Arrange: a member has to be suspended before it can be deleted.
        var member = await InviteContact(EmployeeType.User);
        await TerminateUser(member);

        // Act
        await _profilesApi.DeleteMemberAsync(member.Id.ToString(), TestContext.Current.CancellationToken);

        // Assert
        var events = await PollAuditAsync(MessageAction.UserDeleted, member.Id);
        events.Should().NotBeEmpty();
    }

    [Fact]
    public async Task InviteUsers_Owner_RecordsASendJoinInviteEvent()
    {
        // Arrange: the record names the inviting person, as plain text
        await _profilesApi.UpdateMemberAsync(
            Owner.Id.ToString(), new UpdateMemberRequestDto { FirstName = "Scarlett", LastName = "O'Hara" }, TestContext.Current.CancellationToken);

        // Act
        await _profilesApi.InviteUsersAsync(
            new InviteUsersRequestDto([new UserInvitationRequestDto { Type = EmployeeType.DocSpaceAdmin, Email = Initializer.FakerMember.Generate().Email }]),
            TestContext.Current.CancellationToken);

        // Assert
        var events = await PollAuditAsync(MessageAction.SendJoinInvite);
        events.Should().NotBeEmpty();
        events.Should().OnlyContain(e => e.Action.Contains("O'Hara"));
    }

    // A DocSpace administrator may not delete another one (403, as DELETE /people/{id}); the refused call must neither
    // delete the account nor write a deletion by the refused caller, while the owner's real deletion is audited.
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "85573")]
    public async Task RemoveUsers_DocSpaceAdminOnDisabledDocSpaceAdmin_IsRefusedAndOnlyTheOwnersDeletionIsAudited()
    {
        // Arrange
        var target = await InviteContact(EmployeeType.DocSpaceAdmin);
        await TerminateUser(target);
        var targetName = (await _profilesApi.GetProfileByUserIdAsync(target.Id.ToString(), TestContext.Current.CancellationToken)).Response.DisplayName;
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);

        // Act: the administrator's batch delete is refused ...
        await _peopleClient.Authenticate(admin);
        var exception = await Record.ExceptionAsync(async () =>
            await _profilesApi.RemoveUsersAsync(new UpdateMembersRequestDto([target.Id]), TestContext.Current.CancellationToken));

        // ... and the owner's goes through.
        await _peopleClient.Authenticate(Owner);
        var stillThere = (await _profilesApi.GetProfileByUserIdAsync(target.Id.ToString(), TestContext.Current.CancellationToken)).Response;
        await _profilesApi.RemoveUsersAsync(new UpdateMembersRequestDto([target.Id]), TestContext.Current.CancellationToken);

        // Assert
        bool OfTarget(AuditEventDto e) => (e.Target ?? []).Contains(target.Id.ToString()) || (e.Action ?? "").Contains(targetName);
        await PollAuditAsync(MessageAction.UsersDeleted, where: e => OfTarget(e) && e.UserId == Owner.Id);
        var deletions = await PollAuditAsync(MessageAction.UsersDeleted, where: OfTarget);

        exception.Should().BeOfType<ApiException>().Which.ErrorCode.Should().Be(403, "refused as DELETE /people/{id} is");
        stillThere.Id.Should().Be(target.Id, "the refused call deleted nothing");
        deletions.Select(e => e.UserId).Should().Contain(Owner.Id);
        deletions.Select(e => e.UserId).Should().NotContain(admin.Id, "a refused deletion is not audited");
    }
}
