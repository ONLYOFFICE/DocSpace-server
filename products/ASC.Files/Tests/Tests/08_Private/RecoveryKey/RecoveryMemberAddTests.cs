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
/// <c>PUT privacyroom/recoveryKey/rooms/{roomId}/members</c> adds a user to a private room for a recovery administrator
/// who is not a member of it, with the role sent; the user then reads the room and needs recovery of its encrypted files.
/// The owner of the room and a member are refused with 409, and the member keeps their role.
/// </summary>
[Trait("Category", "Functional")]
[Trait("Feature", "PrivacyRoom")]
[Collection(RecoveryKeyTestBase.FilesSecurityHeld)]
public class RecoveryMemberAddTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private async Task<(RecoveryScene Scene, int FileId, User Newcomer, Guid NewcomerKeyId, User Admin)> SceneWithNewcomer()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);

        var newcomer = await InviteContact(EmployeeType.RoomAdmin);
        await _filesClient.Authenticate(newcomer);
        var newcomerKeyId = Guid.NewGuid();
        await SetFakeKeys(newcomerKeyId, "newcomer");

        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(Owner);
        (await SetAdmins(admin.Id)).Status.Should().Be(200);

        return (scene, fileId, newcomer, newcomerKeyId, admin);
    }

    [Fact]
    public async Task AnAdministratorOutsideTheRoom_AddsARoomAdmin_WhoThenNeedsRecoveryOfTheRoom()
    {
        var (scene, fileId, newcomer, _, admin) = await SceneWithNewcomer();
        (await MembersOf(scene)).Should().NotContainKey(newcomer.Id);

        await _filesClient.Authenticate(admin);
        var (status, answer) = await AddRecoveryMember(scene.RoomId, newcomer.Id, FileShare.RoomManager);

        status.Should().Be(200, answer.ToString());
        answer.GetProperty("roomId").GetInt32().Should().Be(scene.RoomId);
        answer.GetProperty("userId").GetGuid().Should().Be(newcomer.Id);
        answer.GetProperty("access").GetInt32().Should().Be((int)FileShare.RoomManager);

        (await MembersOf(scene)).Should().Contain(newcomer.Id, FileShare.RoomManager);

        await _filesClient.Authenticate(newcomer);
        (await RoomInfoStatus(scene.RoomId)).Should().Be(200);

        await _filesClient.Authenticate(admin);
        var (roomsStatus, rooms) = await RecoveryRooms(newcomer.Id);
        roomsStatus.Should().Be(200);
        rooms.Should().ContainSingle(r => r.RoomId == scene.RoomId).Which.FilesToRecover.Should().Be(1);
        (await RecoveryFiles(newcomer.Id, scene.RoomId)).FileIds.Should().Equal(fileId);
    }

    [Fact]
    public async Task TheAddedUser_ReadsTheKeysTheAdministratorWritesThroughTheRecoveryRoutes()
    {
        var (scene, fileId, newcomer, newcomerKeyId, admin) = await SceneWithNewcomer();

        await _filesClient.Authenticate(admin);
        (await AddRecoveryMember(scene.RoomId, newcomer.Id, FileShare.Editing)).Status.Should().Be(200);
        var (status, items) = await RecoveryWrite(newcomer.Id, scene.RoomId, (fileId, newcomerKeyId, "restored"));
        status.Should().Be(200);
        items.Should().ContainSingle().Which.Should().Be((fileId, (int?)null));

        await _filesClient.Authenticate(newcomer);
        (await OwnFileKeyPairs(fileId)).Should().Equal((newcomerKeyId, "restored"));
    }

    [Fact]
    public async Task TheAddedUser_FindsTheRoomMarkedAsNew_UntilTheyOpenIt()
    {
        var (scene, _, newcomer, _, admin) = await SceneWithNewcomer();

        await _filesClient.Authenticate(admin);
        (await AddRecoveryMember(scene.RoomId, newcomer.Id, FileShare.RoomManager)).Status.Should().Be(200);

        await _filesClient.Authenticate(newcomer);
        (await NewRoomInPrivateRooms(scene.RoomId)).Should().BeTrue();

        (await RoomInfoStatus(scene.RoomId)).Should().Be(200);
        (await NewRoomInPrivateRooms(scene.RoomId)).Should().BeFalse();
    }

    /// <summary>The <c>newRoom</c> field of the room in the private rooms section of the caller; the generated SDK predates it.</summary>
    private async Task<bool> NewRoomInPrivateRooms(int roomId)
    {
        var raw = new RawApiClient(_filesClient);
        using var response = await raw.GetAsync("api/2.0/files/rooms?searchArea=PrivateRooms&count=100", TestContext.Current.CancellationToken);
        var content = await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        return content.GetProperty("folders").EnumerateArray().Single(f => f.GetProperty("id").GetInt32() == roomId).GetProperty("newRoom").GetBoolean();
    }

    [Fact]
    public async Task AMemberWithAnotherRole_AndTheOwner_Are409_AndTheMemberKeepsTheRole()
    {
        var scene = await RecoveryRoomOfAnother();
        var before = await MembersOf(scene);
        before.Should().Contain(scene.Member.Id, FileShare.ContentCreator);

        await _filesClient.Authenticate(Owner);
        (await AddRecoveryMember(scene.RoomId, scene.Member.Id, FileShare.Editing)).Status.Should().Be(409);
        (await AddRecoveryMember(scene.RoomId, scene.RoomOwner.Id, FileShare.Editing)).Status.Should().Be(409);

        (await MembersOf(scene)).Should().Equal(before);
    }

    [Fact]
    public async Task TwoAdditionsAtOnce_AddTheUserOnce_AndTheOtherIs409()
    {
        var (scene, _, newcomer, _, admin) = await SceneWithNewcomer();

        await _filesClient.Authenticate(admin);
        var results = await Task.WhenAll(
            AddRecoveryMember(scene.RoomId, newcomer.Id, FileShare.Read),
            AddRecoveryMember(scene.RoomId, newcomer.Id, FileShare.RoomManager));

        results.Select(r => r.Status).Should().BeEquivalentTo([200, 409]);
        var added = results.Single(r => r.Status == 200).Answer.GetProperty("access").GetInt32();
        (await MembersOf(scene)).Should().Contain(newcomer.Id, (FileShare)added);
        (await AuditRecordsOf(RoomUserAddedByOrganization)).Should().Be(1);
    }

    /// <summary>
    /// The room's own manager invites the user while the addition is being stored: a transaction of the test holds the
    /// record, so the addition does not see it and waits for it on its insert. The first role then stays.
    /// </summary>
    [Fact]
    public async Task ARoleGivenMeanwhile_Stays_AndTheAdditionIs409()
    {
        var (scene, _, newcomer, _, admin) = await SceneWithNewcomer();
        await _filesClient.Authenticate(admin);

        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var invitation = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.Transaction = invitation;
        command.CommandText = $"""
            INSERT INTO files_security (tenant_id, entry_id, entry_type, subject, subject_type, owner, security, timestamp, internal_entry_id)
            VALUES ({TenantId}, '{scene.RoomId}', 1, '{newcomer.Id}', 0, '{scene.RoomOwner.Id}', {(int)FileShare.Read}, UTC_TIMESTAMP(), {scene.RoomId});
            """;
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);

        var addition = AddRecoveryMember(scene.RoomId, newcomer.Id, FileShare.RoomManager);
        (await PollUntil(() => Scalar("SELECT COUNT(*) FROM information_schema.innodb_trx WHERE trx_state = 'LOCK WAIT' AND trx_query LIKE '%files_security%';"), count => count != "0"))
            .Should().NotBe("0", "the addition waits for the record");
        await invitation.CommitAsync(TestContext.Current.CancellationToken);

        (await addition).Status.Should().Be(409);
        (await MembersOf(scene)).Should().Contain(newcomer.Id, FileShare.Read);
        (await AuditRecordsOf(RoomUserAddedByOrganization)).Should().Be(0);
    }

    private const int RoomUserAddedByOrganization = 5181;
}
