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



namespace ASC.Files.Tests.Tests._08_Privacy.RecoveryKey;

/// <summary>
/// A <c>PUT privacyroom/recoveryKey/admins</c> that changes the list records <c>RecoveryKeyAdminsChanged</c> and sends
/// <c>s:change-recovery-key-admins</c>, without a value, to the portal owner and to each user of the former or the new
/// list. A call that changes nothing and a refused call record and send nothing. A disabled or demoted administrator
/// leaves the list with the same event.
/// </summary>
[Trait("Category", "Socket")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryAdminsEventTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const string Event = "s:change-recovery-key-admins";
    private const int RecoveryKeyAdminsChangedAction = 5178;
    private static readonly TimeSpan _noDeliveryWindow = TimeSpan.FromSeconds(2);

    [Fact]
    public async Task AnAddedAdministrator_GetsTheEvent_AndAnotherUserDoesNot()
    {
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        var other = await InviteMember(EmployeeType.DocSpaceAdmin);
        await CreateRecoveryKeyAsOwner();
        await using var adminSocket = await ConnectSocket(admin);
        await using var otherSocket = await ConnectSocket(other);
        await using var ownerSocket = await ConnectSocket(Owner);

        (await SetAdmins(admin.Id)).Status.Should().Be(200);

        var received = await adminSocket.WaitForAsync(Event, _ => true, cancellationToken: TestContext.Current.CancellationToken);
        received.Payload.ValueKind.Should().Be(JsonValueKind.Undefined, "the client re-reads the list");
        await ownerSocket.WaitForAsync(Event, _ => true, cancellationToken: TestContext.Current.CancellationToken);
        (await otherSocket.ArrivesWithinAsync(Event, _ => true, _noDeliveryWindow, TestContext.Current.CancellationToken))
            .Should().BeFalse("the list neither gained nor lost this user");

        (await PollUntil(() => AuditRecords(RecoveryKeyAdminsChangedAction, admin.Id), count => count > 0)).Should().Be(1);
        (await AuditRecordsOf(RecoveryKeyAdminsChangedAction, Owner.Id)).Should().Be(1);
    }

    [Fact]
    public async Task ARemovedAdministrator_AndAKeptOne_GetTheEvent()
    {
        var (removed, kept) = (await InviteMember(EmployeeType.DocSpaceAdmin), await InviteMember(EmployeeType.DocSpaceAdmin));
        await CreateRecoveryKeyAsOwner();
        (await SetAdmins(removed.Id, kept.Id)).Status.Should().Be(200);
        await using var removedSocket = await ConnectSocket(removed);
        await using var keptSocket = await ConnectSocket(kept);

        (await SetAdmins(kept.Id)).Status.Should().Be(200);

        await removedSocket.WaitForAsync(Event, _ => true, cancellationToken: TestContext.Current.CancellationToken);
        await keptSocket.WaitForAsync(Event, _ => true, cancellationToken: TestContext.Current.CancellationToken);
        (await PollUntil(() => AuditRecordsOf(RecoveryKeyAdminsChangedAction), count => count >= 2)).Should().Be(2);
        (await PollUntil(() => AuditRecords(RecoveryKeyAdminsChangedAction, removed.Id), count => count >= 2)).Should().Be(2,
            "the record of the removal names the removed user");
    }

    [Fact]
    public async Task ADisabledAdministrator_LeavesTheList_AndTheOthersGetTheEvent()
    {
        var (disabled, kept) = (await InviteMember(EmployeeType.DocSpaceAdmin), await InviteMember(EmployeeType.DocSpaceAdmin));
        await CreateRecoveryKeyAsOwner();
        (await SetAdmins(disabled.Id, kept.Id)).Status.Should().Be(200);
        await using var ownerSocket = await ConnectSocket(Owner);
        await using var keptSocket = await ConnectSocket(kept);

        await _filesClient.Authenticate(Owner);
        await _userStatusApi.UpdateUserStatusAsync(EmployeeStatus.Terminated, new UpdateMembersRequestDto([disabled.Id], resendAll: false), TestContext.Current.CancellationToken);

        await ownerSocket.WaitForAsync(Event, _ => true, cancellationToken: TestContext.Current.CancellationToken);
        await keptSocket.WaitForAsync(Event, _ => true, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ADemotedAdministrator_LeavesTheList_AndTheOthersGetTheEvent_WithoutARead()
    {
        var (demoted, kept) = (await InviteMember(EmployeeType.DocSpaceAdmin), await InviteMember(EmployeeType.DocSpaceAdmin));
        await CreateRecoveryKeyAsOwner();
        (await SetAdmins(demoted.Id, kept.Id)).Status.Should().Be(200);
        await using var ownerSocket = await ConnectSocket(Owner);
        await using var keptSocket = await ConnectSocket(kept);

        await _peopleClient.Authenticate(Owner);
        await _userTypeApi.UpdateUserTypeAsync(EmployeeType.RoomAdmin, new UpdateMembersRequestDto([demoted.Id], resendAll: false), TestContext.Current.CancellationToken);

        await ownerSocket.WaitForAsync(Event, _ => true, cancellationToken: TestContext.Current.CancellationToken);
        await keptSocket.WaitForAsync(Event, _ => true, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AnotherPortalOwner_ReachesTheFormerOwner_TheNewOne_AndTheList()
    {
        var (next, listed) = (await InviteMember(EmployeeType.DocSpaceAdmin), await InviteMember(EmployeeType.DocSpaceAdmin));
        await CreateRecoveryKeyAsOwner();
        (await SetAdmins(listed.Id)).Status.Should().Be(200);
        await using var formerSocket = await ConnectSocket(Owner);
        await using var nextSocket = await ConnectSocket(next);
        await using var listedSocket = await ConnectSocket(listed);

        await MakeOwner(next);

        await formerSocket.WaitForAsync(Event, _ => true, cancellationToken: TestContext.Current.CancellationToken);
        await nextSocket.WaitForAsync(Event, _ => true, cancellationToken: TestContext.Current.CancellationToken);
        await listedSocket.WaitForAsync(Event, _ => true, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ANewPortalOwner_LeavesTheStoredList_AndStaysOutOfItAsAFormerOwner()
    {
        var (next, listed) = (await InviteMember(EmployeeType.DocSpaceAdmin), await InviteMember(EmployeeType.DocSpaceAdmin));
        await CreateRecoveryKeyAsOwner();
        (await SetAdmins(next.Id, listed.Id)).Status.Should().Be(200);

        await MakeOwner(next);

        (await PollUntil(StoredAdmins, ids => !ids.Contains(next.Id))).Should().Equal(listed.Id);
    }

    /// <summary>
    /// <c>PUT settings/owner</c> with the link <c>POST settings/owner</c> would mail, computed from the machine key of the
    /// stack: the link reaches nobody in a test.
    /// </summary>
    private async Task MakeOwner(User next)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["core:machinekey"] = Fixture.GetAppHostSetting("core:machinekey") })
            .Build();
        var machineKeys = new MachinePseudoKeys(configuration);
        var provider = new EmailValidationKeyProvider(machineKeys, null!, configuration, Microsoft.Extensions.Logging.Abstractions.NullLogger<EmailValidationKeyProvider>.Instance);
        var key = provider.GetEmailKey(Owner.Email + "PortalOwnerChange" + next.Id, TenantId);
        var encryptedEmail = await new InstanceCrypto(machineKeys).EncryptAsync(Owner.Email);
        var confirm = $"type=PortalOwnerChange&key={Uri.EscapeDataString(key)}&uid={next.Id}&email={Uri.EscapeDataString(Owner.Email)}&encemail={Uri.EscapeDataString(encryptedEmail)}";

        await _webApiClient.Authenticate(null);
        _webApiClient.DefaultRequestHeaders.Add("confirm", confirm);
        try
        {
            await _ownerApi.UpdatePortalOwnerAsync(new OwnerIdSettingsRequestDto(next.Id), TestContext.Current.CancellationToken);
        }
        finally
        {
            _webApiClient.DefaultRequestHeaders.Remove("confirm");
        }
    }

    [Fact]
    public async Task TheSameListAgain_OrARefusedCall_RecordsAndSendsNothing()
    {
        var (first, second) = (await InviteMember(EmployeeType.DocSpaceAdmin), await InviteMember(EmployeeType.DocSpaceAdmin));
        var user = await InviteContact(EmployeeType.User);
        await CreateRecoveryKeyAsOwner();
        await using var ownerSocket = await ConnectSocket(Owner);

        (await SetAdmins(first.Id)).Status.Should().Be(200);
        (await SetAdmins(first.Id)).Status.Should().Be(200);
        (await SetAdmins(first.Id, user.Id)).Status.Should().Be(400);

        // The last change is the marker: once its event and record are in, those of the calls before would be too.
        (await SetAdmins(second.Id)).Status.Should().Be(200);
        await ownerSocket.WaitForCountAsync(Event, _ => true, 2, cancellationToken: TestContext.Current.CancellationToken);
        (await PollUntil(() => AuditRecords(RecoveryKeyAdminsChangedAction, second.Id), count => count > 0)).Should().Be(1);

        var third = () => ownerSocket.WaitForCountAsync(Event, _ => true, 3, _noDeliveryWindow, TestContext.Current.CancellationToken);
        await third.Should().ThrowAsync<TimeoutException>("the same list and the refused call send none");
        (await AuditRecordsOf(RecoveryKeyAdminsChangedAction)).Should().Be(2);
    }
}
