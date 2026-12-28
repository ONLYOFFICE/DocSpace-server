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
/// A recovery administrator is an active DocSpace admin: one who is demoted, disabled or deleted leaves the list for
/// good, in the answer of <c>getRecoveryKeyAdmins</c> and in the stored record. A second listed admin stays, so each
/// case checks a list that is not empty.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryAdminsStandingTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    /// <summary>The group of DocSpace admins, <c>AuthConstants.DocSpaceAdmin</c>.</summary>
    private const string DocSpaceAdminGroupId = "cd84e66b-b803-40fc-99f9-b2969a54a1de";

    /// <summary>The administrators of the files product, <c>WebItemManager.DocumentsProductID</c>.</summary>
    private const string FilesProductId = "e67be73d-f9ae-4ce1-8fec-1880cb518cb4";

    [Fact]
    public async Task ADemotedAdministrator_IsNotListedAnyMore()
    {
        var (demoted, kept) = await TwoListedAdmins();

        await ChangeType(demoted, EmployeeType.RoomAdmin);

        (await ReadAdmins()).UserIds.Should().Equal(kept.Id);
        (await StoredAdmins()).Should().Equal(kept.Id);
    }

    [Fact]
    public async Task APromotionAfterTheListWasRead_DoesNotBringTheAdministratorBack()
    {
        var (demoted, kept) = await TwoListedAdmins();
        await ChangeType(demoted, EmployeeType.RoomAdmin);
        (await ReadAdmins()).UserIds.Should().Equal(kept.Id);

        await ChangeType(demoted, EmployeeType.DocSpaceAdmin);

        (await ReadAdmins()).UserIds.Should().Equal(kept.Id);
        (await StoredAdmins()).Should().Equal(kept.Id);
    }

    [Fact]
    public async Task ADemotion_ReachesTheStoredList_WithoutARead_AndAPromotionDoesNotUndoIt()
    {
        var (demoted, kept) = await TwoListedAdmins();

        await ChangeType(demoted, EmployeeType.RoomAdmin);
        (await StoredAdminsUntil(ids => !ids.Contains(demoted.Id))).Should().Equal(kept.Id);

        await ChangeType(demoted, EmployeeType.DocSpaceAdmin);
        (await ReadAdmins()).UserIds.Should().Equal(kept.Id);
        await _filesClient.Authenticate(demoted);
        (await RecoveryRoute("rooms")).Status.Should().Be(403);
    }

    [Fact]
    public async Task TheRemovalOfTheProductAdministrator_ReachesTheStoredList_WithoutARead()
    {
        var (demoted, kept) = await TwoListedAdmins();

        await SetProductAdministrator(DocSpaceAdminGroupId, demoted, administrator: false);

        (await StoredAdminsUntil(ids => !ids.Contains(demoted.Id))).Should().Equal(kept.Id);
    }

    /// <summary>The role in the files product survives the demotion, and it gives no standing here.</summary>
    [Fact]
    public async Task ADemotedAdministrator_WhoStaysAnAdministratorOfTheFilesProduct_LosesTheStanding()
    {
        var (demoted, kept) = await TwoListedAdmins();
        await SetProductAdministrator(FilesProductId, demoted, administrator: true);

        await ChangeType(demoted, EmployeeType.RoomAdmin);

        (await Scalar($"SELECT COUNT(*) FROM core_usergroup WHERE tenant = {TenantId} AND userid = '{demoted.Id}' AND groupid = '{FilesProductId}' AND removed = 0"))
            .Should().Be("1", "the case is about one who keeps that role");
        await _filesClient.Authenticate(demoted);
        (await RecoveryRoute("rooms")).Status.Should().Be(403);
        (await StoredAdminsUntil(ids => !ids.Contains(demoted.Id))).Should().Equal(kept.Id);
        await _filesClient.Authenticate(Owner);
        (await ReadAdmins()).UserIds.Should().Equal(kept.Id);
    }

    [Fact]
    public async Task AnAdministratorOfTheFilesProductAlone_CannotBeListed()
    {
        var (first, second) = await TwoListedAdmins();
        var productAdmin = await InviteMember(EmployeeType.RoomAdmin);
        await SetProductAdministrator(FilesProductId, productAdmin, administrator: true);

        (await SetAdmins(first.Id, productAdmin.Id)).Status.Should().Be(400);

        (await StoredAdmins()).Should().BeEquivalentTo([first.Id, second.Id]);
    }

    private async Task SetProductAdministrator(string productId, User user, bool administrator)
    {
        await _webApiClient.Authenticate(Owner);
        await _securityApi.SetProductAdministratorAsync(new SecurityRequestDto(Guid.Parse(productId), user.Id, administrator), TestContext.Current.CancellationToken);
    }

    /// <summary>The event of <c>kept</c> goes first, so the removal of the other one shows that it was handled.</summary>
    [Fact]
    public async Task AnAdministratorPromotedBeforeTheEventIsHandled_StaysListed()
    {
        var (demoted, kept) = await TwoListedAdmins();

        await Fixture.PublishToEventBusAsync(new AdminDemotedIntegrationEvent(Owner.Id, TenantId) { UserId = kept.Id }, TestContext.Current.CancellationToken);
        await ChangeType(demoted, EmployeeType.RoomAdmin);

        (await StoredAdminsUntil(ids => !ids.Contains(demoted.Id))).Should().Equal(kept.Id);
    }

    [Fact]
    public async Task ADisabledAdministrator_LeavesTheStoredList_AlsoWhenTheirFileKeysCannotBeDeleted()
    {
        var scene = await SceneWithRecoveryKey();
        var (disabled, kept) = await TwoListedAdmins(createKey: false);
        await _filesClient.Authenticate(disabled);
        await SetFakeKeys(publicKeyPrefix: "admin");
        await _filesClient.Authenticate(Owner);
        await InviteToRoom(scene.RoomId, disabled, FileShare.Read);
        (await WriteFileKeys(scene.FileId, (disabled.Id, "admin-key"))).Status.Should().Be(200);

        await WhileWrapsCannotBeDeleted(disabled.Id, async () =>
        {
            await ChangeStatus(disabled, EmployeeStatus.Terminated);
            (await StoredAdminsUntil(ids => !ids.Contains(disabled.Id))).Should().Equal(kept.Id);
            (await RowsUnder(disabled.Id)).Should().Be(1, "the deletion of the keys did fail");
        });
    }

    [Fact]
    public async Task ADisabledAdministrator_LeavesTheStoredList_AndStaysOutWhenEnabledAgain()
    {
        var (disabled, kept) = await TwoListedAdmins();

        await ChangeStatus(disabled, EmployeeStatus.Terminated);
        (await StoredAdminsUntil(ids => !ids.Contains(disabled.Id))).Should().Equal(kept.Id);

        await ChangeStatus(disabled, EmployeeStatus.Active);
        (await ReadAdmins()).UserIds.Should().Equal(kept.Id);
        (await StoredAdmins()).Should().Equal(kept.Id);
    }

    /// <summary>
    /// The account loses its standing while a call that lists it is being stored: the list is held for a few seconds by a
    /// trigger of the test database, and the account is changed meanwhile.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnAdministratorWhoLosesTheStandingWhileTheyAreBeingListed_IsNotListed(bool disabled)
    {
        var (first, second) = await TwoListedAdmins();
        var added = await InviteMember(EmployeeType.DocSpaceAdmin);
        await _peopleClient.Authenticate(Owner);

        await WhileTheAdminsSaveIsHeld(async saveStarted =>
        {
            var save = SetAdmins(first.Id, second.Id, added.Id);
            await saveStarted();

            await (disabled ? ChangeStatus(added, EmployeeStatus.Terminated) : ChangeType(added, EmployeeType.RoomAdmin));

            (await save).Status.Should().Be(200);
        });

        (await StoredAdminsUntil(ids => !ids.Contains(added.Id))).Should().BeEquivalentTo([first.Id, second.Id]);
    }

    /// <summary>
    /// The caller is an administrator when the call starts and no more when its turn comes: the owner's change of the list
    /// is held by a trigger of the test database, and the call waits for it.
    /// </summary>
    [Fact]
    public async Task ACallerTakenOffTheListWhileTheirCallWaits_Is403_AndChangesNothing()
    {
        var (removed, kept) = await TwoListedAdmins();
        // signed in before, so the switch below asks the server for nothing
        await _filesClient.Authenticate(removed);
        await _filesClient.Authenticate(Owner);

        await WhileTheAdminsSaveIsHeld(async saveStarted =>
        {
            var ownersCall = SetAdmins(kept.Id);
            await saveStarted();

            await _filesClient.Authenticate(removed);
            RecoveryCaller = removed;
            var removedOnesCall = SetAdmins(removed.Id);

            (await ownersCall).Status.Should().Be(200);
            (await removedOnesCall).Status.Should().Be(403);
        });

        (await StoredAdmins()).Should().Equal(kept.Id);
    }

    /// <summary>
    /// The role is taken in the store alone, so no event names the user, and nobody reads the list. Given back later, it
    /// brings no standing back.
    /// </summary>
    [Fact]
    public async Task AnAdministratorWhoLostTheRole_LeavesTheStoredList_WithoutAnEventAndARead()
    {
        var (demoted, kept) = await TwoListedAdmins();

        await SetStoredRole(removed: 1);
        (await StoredAdminsUntil(ids => !ids.Contains(demoted.Id))).Should().Equal(kept.Id);

        await SetStoredRole(removed: 0);
        await _filesClient.Authenticate(demoted);
        (await RecoveryRoute("rooms")).Status.Should().Be(403);
        (await StoredAdmins()).Should().Equal(kept.Id);

        Task SetStoredRole(int removed) => ExecuteSql($"""
            UPDATE core_usergroup SET removed = {removed}, last_modified = UTC_TIMESTAMP()
            WHERE tenant = {TenantId} AND userid = '{demoted.Id}' AND groupid = '{DocSpaceAdminGroupId}';
            """);
    }

    /// <summary>
    /// The portal gets another owner while a call that lists that user waits for an earlier one: the owner is replaced in
    /// the store together with the save the call waits for.
    /// </summary>
    [Fact]
    public async Task AUserWhoBecomesThePortalOwnerWhileACallThatListsThemWaits_IsNotStored()
    {
        var (next, kept) = await TwoListedAdmins();
        // signed in before, so the switch below asks the server for nothing
        await _filesClient.Authenticate(kept);
        await _filesClient.Authenticate(Owner);

        await WhileTheAdminsSaveIsHeld(async saveStarted =>
        {
            var ownersCall = SetAdmins(kept.Id);
            await saveStarted();

            await _filesClient.Authenticate(kept);
            RecoveryCaller = kept;
            var waitingCall = SetAdmins(kept.Id, next.Id);

            (await ownersCall).Status.Should().Be(200);
            var answer = await waitingCall;
            answer.Status.Should().Be(200);
            answer.OwnerId.Should().Be(next.Id);
            answer.UserIds.Should().Equal(kept.Id);
        }, withTheSave: $"UPDATE tenants_tenants SET owner_id = '{next.Id}' WHERE id = {TenantId};");

        (await StoredAdmins()).Should().Equal(kept.Id);
    }

    [Fact]
    public async Task TheListIsShortened_OnWhatTheStoreHolds()
    {
        var (promoted, kept) = await TwoListedAdmins();
        await ChangeType(promoted, EmployeeType.RoomAdmin);
        (await StoredAdminsUntil(ids => !ids.Contains(promoted.Id))).Should().Equal(kept.Id);

        // The file settings of the listed user read the memberships, so the Files service caches the demotion.
        await _filesClient.Authenticate(promoted);
        (await RecoveryRouteOf("api/2.0/files/settings")).Status.Should().Be(200);
        await _filesClient.Authenticate(Owner);

        // Made a DocSpace admin again in the store alone, as another instance would leave it before this one's cache
        // hears of it: the read and the shortening of the stored list both go by the store.
        await ExecuteSql($"""
            INSERT INTO core_usergroup (tenant, userid, groupid, ref_type, removed, last_modified)
            VALUES ({TenantId}, '{promoted.Id}', '{DocSpaceAdminGroupId}', 0, 0, UTC_TIMESTAMP())
            ON DUPLICATE KEY UPDATE removed = 0, last_modified = UTC_TIMESTAMP();
            UPDATE webstudio_settings SET Data = JSON_SET(Data, '$.UserIds', JSON_ARRAY('{promoted.Id}', '{kept.Id}'))
            WHERE TenantID = {TenantId} AND ID = '{RecoveryKeyAdminsSettingsId}';
            """);

        (await ReadAdmins()).UserIds.Should().BeEquivalentTo([promoted.Id, kept.Id]);
        (await StoredAdmins()).Should().BeEquivalentTo([promoted.Id, kept.Id]);
    }

    /// <summary>Two DocSpace admins listed by the owner, with the owner signed in to the files and people clients.</summary>
    private async Task<(User First, User Second)> TwoListedAdmins(bool createKey = true)
    {
        var (first, second) = (await InviteMember(EmployeeType.DocSpaceAdmin), await InviteMember(EmployeeType.DocSpaceAdmin));
        if (createKey)
        {
            await CreateRecoveryKeyAsOwner();
        }

        await _filesClient.Authenticate(Owner);
        (await SetAdmins(first.Id, second.Id)).Status.Should().Be(200);
        (await StoredAdmins()).Should().BeEquivalentTo([first.Id, second.Id]);
        await _peopleClient.Authenticate(Owner);

        return (first, second);
    }

    private async Task ChangeType(User user, EmployeeType type) =>
        await _userTypeApi.UpdateUserTypeAsync(type, new UpdateMembersRequestDto([user.Id], resendAll: false), TestContext.Current.CancellationToken);

    private async Task ChangeStatus(User user, EmployeeStatus status) =>
        await _userStatusApi.UpdateUserStatusAsync(status, new UpdateMembersRequestDto([user.Id], resendAll: false), TestContext.Current.CancellationToken);

    /// <summary>The stored ids once <paramref name="until"/> holds, or the last read after 30 seconds: the Files worker also drops them.</summary>
    private async Task<List<Guid>> StoredAdminsUntil(Func<List<Guid>, bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            var ids = await StoredAdmins();
            if (until(ids) || DateTime.UtcNow >= deadline)
            {
                return ids;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }
}
