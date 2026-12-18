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
/// <c>GET</c> and <c>PUT privacyroom/recoveryKey/admins</c>: the portal owner and the recovery administrators keep the list,
/// which they read, with or without a key. Raw HTTP: the SDK has no method for the routes yet, and a few cases send
/// bodies a typed model cannot carry.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryAdminsListTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task TheOwner_SetsTheList_AndReadsItBack()
    {
        var (first, second) = (await InviteMember(EmployeeType.DocSpaceAdmin), await InviteMember(EmployeeType.DocSpaceAdmin));
        await CreateRecoveryKeyAsOwner();

        var stored = await SetAdmins(first.Id, second.Id);

        stored.Status.Should().Be(200);
        stored.OwnerId.Should().Be(Owner.Id);
        stored.UserIds.Should().BeEquivalentTo([first.Id, second.Id]);
        (await ReadAdmins()).Should().BeEquivalentTo(stored);
    }

    [Fact]
    public async Task AListedAdministrator_ReadsTheList()
    {
        var (first, second) = (await InviteMember(EmployeeType.DocSpaceAdmin), await InviteMember(EmployeeType.DocSpaceAdmin));
        await CreateRecoveryKeyAsOwner();
        (await SetAdmins(first.Id, second.Id)).Status.Should().Be(200);

        await _filesClient.Authenticate(first);
        var read = await ReadAdmins();

        read.Status.Should().Be(200);
        read.OwnerId.Should().Be(Owner.Id);
        read.UserIds.Should().BeEquivalentTo([first.Id, second.Id]);
    }

    [Theory]
    [InlineData("user")]
    [InlineData("guest")]
    [InlineData("disabled admin")]
    [InlineData("nobody")]
    public async Task SomebodyWhoIsNoActiveAdmin_Is400_AndTheListStays(string who)
    {
        var listed = await InviteMember(EmployeeType.DocSpaceAdmin);
        var id = await IdOf(who);
        await CreateRecoveryKeyAsOwner();
        (await SetAdmins(listed.Id)).Status.Should().Be(200);

        (await SetAdmins(listed.Id, id)).Status.Should().Be(400);

        (await ReadAdmins()).UserIds.Should().Equal(listed.Id);
    }

    [Theory]
    [InlineData(EmployeeType.DocSpaceAdmin)]
    [InlineData(EmployeeType.User)]
    [InlineData(EmployeeType.Guest)]
    public async Task SomebodyElse_CannotChangeTheList(EmployeeType type)
    {
        var listed = await InviteMember(EmployeeType.DocSpaceAdmin);
        var caller = await InviteMember(type);
        await CreateRecoveryKeyAsOwner();
        (await SetAdmins(listed.Id)).Status.Should().Be(200);

        await _filesClient.Authenticate(caller);
        RecoveryCaller = caller;
        (await SetAdmins()).Status.Should().Be(403);
        RecoveryCaller = null;

        await _filesClient.Authenticate(Owner);
        (await ReadAdmins()).UserIds.Should().Equal(listed.Id);
    }

    [Theory]
    [InlineData(EmployeeType.DocSpaceAdmin)]
    [InlineData(EmployeeType.User)]
    [InlineData(EmployeeType.Guest)]
    public async Task SomebodyOutsideTheList_CannotReadIt(EmployeeType type)
    {
        var caller = await InviteMember(type);
        await CreateRecoveryKeyAsOwner();

        await _filesClient.Authenticate(caller);

        (await ReadAdmins()).Status.Should().Be(403);
    }

    [Fact]
    public async Task AListedAdministrator_ChangesTheList()
    {
        var (first, second) = (await InviteMember(EmployeeType.DocSpaceAdmin), await InviteMember(EmployeeType.DocSpaceAdmin));
        await CreateRecoveryKeyAsOwner();
        (await SetAdmins(first.Id, second.Id)).Status.Should().Be(200);
        var third = await InviteMember(EmployeeType.DocSpaceAdmin);

        await _filesClient.Authenticate(first);
        RecoveryCaller = first;
        var stored = await SetAdmins(first.Id, third.Id);

        stored.Status.Should().Be(200);
        stored.UserIds.Should().BeEquivalentTo([first.Id, third.Id]);
        (await StoredAdmins()).Should().BeEquivalentTo([first.Id, third.Id]);
        await _filesClient.Authenticate(second);
        (await ReadAdmins()).Status.Should().Be(403);
    }

    [Fact]
    public async Task AnAdministratorWhoLeavesTheList_Is403Afterwards()
    {
        var (first, second) = (await InviteMember(EmployeeType.DocSpaceAdmin), await InviteMember(EmployeeType.DocSpaceAdmin));
        await CreateRecoveryKeyAsOwner();
        (await SetAdmins(first.Id)).Status.Should().Be(200);
        await _filesClient.Authenticate(first);
        RecoveryCaller = first;

        var emptied = await SetAdmins();
        emptied.Status.Should().Be(200);
        emptied.OwnerId.Should().Be(Owner.Id);

        (await SetAdmins(first.Id)).Status.Should().Be(403);
        (await ReadAdmins()).Status.Should().Be(403);
        RecoveryCaller = null;
        await _filesClient.Authenticate(Owner);
        (await SetAdmins(second.Id)).UserIds.Should().Equal(second.Id);
    }

    [Fact]
    public async Task APortalWithoutAKey_TakesAndReadsTheList()
    {
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(Owner);

        (await SetAdmins(admin.Id)).UserIds.Should().Equal(admin.Id);
        (await ReadAdmins()).UserIds.Should().Equal(admin.Id);

        await _filesClient.Authenticate(admin);
        (await ReadAdmins()).UserIds.Should().Equal(admin.Id);
        (await RecoveryKeyInSettings()).Should().BeNull();
    }

    [Fact]
    public async Task WithoutSigningIn_BothRoutesAre401()
    {
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(null);

        (await SetAdmins(admin.Id)).Status.Should().Be(401);
        (await ReadAdmins()).Status.Should().Be(401);
    }

    [Fact]
    public async Task FourIdsAreTaken_AndFiveAreRefused()
    {
        var five = await FiveAdmins();
        await CreateRecoveryKeyAsOwner();

        (await SetAdmins(five[..4])).UserIds.Should().Equal(five[..4]);

        (await SetAdmins(five)).Status.Should().Be(400);
        (await ReadAdmins()).UserIds.Should().Equal(five[..4]);
    }

    [Fact]
    public async Task ALongerListStoredEarlier_IsRead_AndOnlyAShorterOneIsSaved()
    {
        var five = await FiveAdmins();
        await CreateRecoveryKeyAsOwner();
        (await SetAdmins(five[..2])).Status.Should().Be(200);

        // A list of five, as a release with a higher limit stored it: the stored array of two becomes one of five.
        var quoted = (IEnumerable<Guid> ids) => string.Join(",", ids.Select(id => $"\"{id}\""));
        await ExecuteSql($"""
            UPDATE webstudio_settings SET Data = REPLACE(Data, '{quoted(five[..2])}', '{quoted(five)}')
            WHERE TenantID = {TenantId} AND ID = 'f2374c64-6b8c-48d8-b8ca-13936f959d13' AND UserID = '00000000-0000-0000-0000-000000000000';
            """);
        (await StoredAdmins()).Should().Equal(five);

        (await ReadAdmins()).UserIds.Should().Equal(five);
        (await SetAdmins(five)).Status.Should().Be(400);
        (await StoredAdmins()).Should().Equal(five);

        (await SetAdmins(five[..4])).UserIds.Should().Equal(five[..4]);
        (await StoredAdmins()).Should().Equal(five[..4]);
    }

    private async Task<Guid[]> FiveAdmins()
    {
        var ids = new Guid[5];
        for (var i = 0; i < ids.Length; i++)
        {
            ids[i] = (await InviteMember(EmployeeType.DocSpaceAdmin)).Id;
        }

        return ids;
    }

    [Fact]
    public async Task AnEmptyList_LeavesTheOwnerAlone()
    {
        var (first, second) = (await InviteMember(EmployeeType.DocSpaceAdmin), await InviteMember(EmployeeType.DocSpaceAdmin));
        await CreateRecoveryKeyAsOwner();
        (await SetAdmins(first.Id, second.Id)).Status.Should().Be(200);

        var emptied = await SetAdmins();

        emptied.Status.Should().Be(200);
        emptied.UserIds.Should().BeEmpty();
        await _filesClient.Authenticate(first);
        (await ReadAdmins()).Status.Should().Be(403);
    }

    [Fact]
    public async Task AnIdSentTwice_IsStoredOnce_AndTheOwnerIsLeftOut()
    {
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await CreateRecoveryKeyAsOwner();

        var stored = await SetAdmins(admin.Id, admin.Id, Owner.Id);

        stored.Status.Should().Be(200);
        stored.UserIds.Should().Equal(admin.Id);
    }

    [Theory]
    [InlineData("""{"userIds":["not-a-guid"]}""")]
    [InlineData("{}")]
    public async Task AnIdThatIsNoGuid_OrNoList_Is400(string body)
    {
        await CreateRecoveryKeyAsOwner();

        (await SendAdmins(body)).Status.Should().Be(400);
    }

    private async Task<Guid> IdOf(string who)
    {
        switch (who)
        {
            case "user":
                return (await InviteMember(EmployeeType.User)).Id;
            case "guest":
                return (await InviteMember(EmployeeType.Guest)).Id;
            case "disabled admin":
                var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
                await _peopleClient.Authenticate(Owner);
                await _userStatusApi.UpdateUserStatusAsync(
                    EmployeeStatus.Terminated,
                    new UpdateMembersRequestDto([admin.Id], resendAll: false),
                    TestContext.Current.CancellationToken);

                return admin.Id;
            default:
                return Guid.NewGuid();
        }
    }
}
