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
/// <c>PUT privacyroom/recoveryKey/rooms/{roomId}/owner</c> makes a member the owner of a private room whose owner's
/// account is disabled or removed, for a recovery administrator. The new owner must be an active member, a room admin or
/// DocSpace admin with a personal key, who holds the key of every file of the room that has a wrap. The change is
/// recorded as <c>RoomChangeOwner</c> in the room's history and as <c>RecoveryKeyRoomOwnerAssigned</c> in the audit
/// trail, which names the former owner by the id the room had; a refused call records neither and keeps the owner.
/// </summary>
[Trait("Category", "Functional")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryOwnerAssignTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const int ChangeOwner = 5159;
    private const int OwnerAssigned = 5182;
    private const string KeyNotSetType = "ASC.Web.Studio.Core.EncryptionKeyNotSetException";

    private sealed record OwnerScene(RecoveryScene Room, int FileId, User Former, User Successor, Guid SuccessorKeyId);

    /// <summary>
    /// A private room with an encrypted file that has a wrap for the recovery key and a member key, and a room admin
    /// with a key pair as its room manager, and a second file without a wrap when asked. Unless <paramref name="actingOwner"/>, the room is then given to an account
    /// that was disabled, and removed when asked: the API refuses to disable the owner of a private room, so the owner
    /// is written in the database after the account left.
    /// </summary>
    private async Task<OwnerScene> SceneWithoutOwner(bool removed = false, bool actingOwner = false, bool successorHoldsTheKey = false, bool fileWithoutAWrap = false, bool archived = false)
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);
        if (fileWithoutAWrap)
        {
            await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: false);
        }

        var successor = await InviteContact(EmployeeType.RoomAdmin);
        await _filesClient.Authenticate(successor);
        var successorKeyId = Guid.NewGuid();
        await SetFakeKeys(successorKeyId, "successor");

        await _filesClient.Authenticate(scene.RoomOwner);
        await InviteToRoom(scene.RoomId, successor, FileShare.RoomManager);
        if (successorHoldsTheKey)
        {
            (await WriteFileKeys(fileId, (successor.Id, successorKeyId, "successor-key"))).Status.Should().Be(200);
        }

        if (archived)
        {
            await ArchiveRoomAndWait(scene.RoomId);
        }

        var former = scene.RoomOwner;
        if (!actingOwner)
        {
            former = await InviteContact(EmployeeType.RoomAdmin);
            await TerminateUser(former);
            if (removed)
            {
                await _peopleClient.Authenticate(Owner);
                await _userDataApi.StartRemoveAsync(new TerminateRequestDto(former.Id), TestContext.Current.CancellationToken);
                await RemoveProgress(former.Id);
            }

            await ExecuteSql($"UPDATE files_folder SET create_by = '{former.Id}' WHERE id = {scene.RoomId};");
        }

        await _filesClient.Authenticate(Owner);

        return new OwnerScene(scene, fileId, former, successor, successorKeyId);
    }

    /// <summary>The removal of an account, polled until it completes, so that it no longer reassigns anything.</summary>
    private async Task RemoveProgress(Guid userId)
    {
        await _peopleClient.Authenticate(Owner);
        (await PollUntil(
            async () => (await _userDataApi.GetRemoveProgressAsync(userId, TestContext.Current.CancellationToken)).Response,
            progress => progress?.IsCompleted == true,
            TimeSpan.FromSeconds(60)))!.IsCompleted.Should().BeTrue();
    }

    /// <summary><c>setRecoveryRoomOwner</c> as the current caller: the status and the answer, the refusal's body included.</summary>
    private async Task<(int Status, JsonElement Answer)> Assign(int roomId, Guid userId)
    {
        using var response = await SendRawPrivacyRoomRequest(HttpMethod.Put, $"api/2.0/privacyroom/recoveryKey/rooms/{roomId}/owner", JsonSerializer.Serialize(new { userId }));
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var root = text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone();
        var answer = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("response", out var inner) ? inner : root;

        return ((int)response.StatusCode, answer);
    }

    /// <summary>The owner of the room gives the successor the key of the file, so that the successor can become its owner.</summary>
    private async Task<Written> WriteFileKeysAsOwnerOf(OwnerScene s)
    {
        await _filesClient.Authenticate(s.Former);
        var written = await WriteFileKeys(s.FileId, (s.Successor.Id, s.SuccessorKeyId, "successor-key"));
        await _filesClient.Authenticate(Owner);

        return written;
    }

    /// <summary>The owner of the room as stored.</summary>
    private Task<string> StoredOwner(int roomId) => Scalar($"SELECT create_by FROM files_folder WHERE id = {roomId};");

    /// <summary>The access records of the room that name the account.</summary>
    private Task<string> RecordsOf(int roomId, Guid userId) =>
        Scalar($"SELECT COUNT(*) FROM files_security WHERE tenant_id = {TenantId} AND entry_id = '{roomId}' AND entry_type = 1 AND subject = '{userId}';");

    /// <summary>The stored role of the account in the room, empty without one.</summary>
    private Task<string> RoleOf(int roomId, Guid userId) =>
        Scalar($"SELECT security FROM files_security WHERE tenant_id = {TenantId} AND entry_id = '{roomId}' AND entry_type = 1 AND subject = '{userId}';");

    private async Task<string> Scalar(string sql)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        return Convert.ToString(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture)!;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFormerOwnerDisabledOrRemoved_GetsNoRecord_AndTheEventNamesTheirId(bool removed)
    {
        var s = await SceneWithoutOwner(removed, successorHoldsTheKey: true);

        var (status, answer) = await Assign(s.Room.RoomId, s.Successor.Id);

        status.Should().Be(200, answer.ToString());
        answer.GetProperty("roomId").GetInt32().Should().Be(s.Room.RoomId);
        answer.GetProperty("ownerId").GetGuid().Should().Be(s.Successor.Id);
        (await StoredOwner(s.Room.RoomId)).Should().Be(s.Successor.Id.ToString());
        (await RecordsOf(s.Room.RoomId, s.Former.Id)).Should().Be("0");
        (await RecordsOf(s.Room.RoomId, s.Successor.Id)).Should().Be("0", "the owner holds the room without a record");

        await _filesClient.Authenticate(s.Successor);
        // this entry goes over the event bus and can reach the history after the answer
        (await PollUntil(() => RoomHistory(s.Room.RoomId), h => h.Any(e => e.Action == ChangeOwner)))
            .Should().Contain(e => e.Action == ChangeOwner && e.InitiatorId == Owner.Id);

        var events = await AuditRows(OwnerAssigned);
        events.Should().ContainSingle();
        var (userId, target, description) = events[0];
        userId.Should().Be(Owner.Id);
        target.Should().Contain(s.Room.RoomId.ToString(CultureInfo.InvariantCulture));
        description.Should().Contain(s.Former.Id.ToString()).And.Contain(s.Successor.Id.ToString())
            .And.NotContain(ASC.Core.Users.Constants.LostUser.Id.ToString());
    }

    [Fact]
    public async Task ANewOwner_IsToldToTheClientsThatShowTheRoom()
    {
        var s = await SceneWithoutOwner(successorHoldsTheKey: true);
        await _filesClient.Authenticate(s.Successor);
        var roomsId = await GetFolderIdAsync(FolderType.VirtualRooms, s.Successor);
        await using var socket = await ConnectSocket(s.Successor);
        await socket.SubscribeAsync(true, TestContext.Current.CancellationToken, $"DIR-{roomsId}");
        await _filesClient.Authenticate(Owner);

        (await Assign(s.Room.RoomId, s.Successor.Id)).Status.Should().Be(200);

        await socket.WaitForAsync(
            "s:modify-folder",
            p => p.GetProperty("cmd").GetString() == "update" && p.GetProperty("type").GetString() == "folder" && p.GetProperty("id").GetInt32() == s.Room.RoomId,
            cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AnArchivedRoom_GetsItsOwner_AndStaysArchived()
    {
        var s = await SceneWithoutOwner(successorHoldsTheKey: true, archived: true);

        var (status, answer) = await Assign(s.Room.RoomId, s.Successor.Id);

        status.Should().Be(200, answer.ToString());
        (await StoredOwner(s.Room.RoomId)).Should().Be(s.Successor.Id.ToString());
        (await AuditRecordsOf(OwnerAssigned)).Should().Be(1);

        await _filesClient.Authenticate(s.Successor);
        (await _roomsApi.GetRoomInfoAsync(s.Room.RoomId, TestContext.Current.CancellationToken)).Response.RootFolderType
            .Should().Be(FolderType.Archive, "the room stays in the archive");
    }

    [Fact]
    public async Task DuringAChange_AFileThatRestsOnTheFormerKeyAlone_NeedsAKeyOfTheNewOwnerToo()
    {
        var s = await SceneWithoutOwner();
        var currentId = (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Response.GetProperty("id").GetGuid();

        (await Assign(s.Room.RoomId, s.Successor.Id)).Status.Should().Be(409);

        (await StoredOwner(s.Room.RoomId)).Should().Be(s.Former.Id.ToString());
        (await AuditRecordsOf(OwnerAssigned)).Should().Be(0);
        (await StoreRoomWraps(s.Room.RoomId, currentId, (s.FileId, Wrap(Owner.Id)))).Items.Should().Equal((s.FileId, null));
        (await RecoveryWrite(s.Successor.Id, s.Room.RoomId, (s.FileId, s.SuccessorKeyId, Wrap(currentId)))).Items.Should().Equal((s.FileId, null));
        (await Assign(s.Room.RoomId, s.Successor.Id)).Status.Should().Be(200);
    }

    /// <summary>A trigger of the test database refuses the new owner of this one room, so parallel tests are not touched.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnOwnerWhoCannotBeStored_StaysAMember_AndTheCallCanBeRepeated(bool actingOwner)
    {
        var s = await SceneWithoutOwner(actingOwner: actingOwner, successorHoldsTheKey: true);
        var trigger = $"test_refuse_room_owner_{TenantId}";
        await ExecuteSql($"""
            CREATE TRIGGER {trigger} BEFORE UPDATE ON files_folder FOR EACH ROW
            BEGIN
                IF OLD.id = {s.Room.RoomId} AND NEW.create_by <> OLD.create_by THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'store failure of the test';
                END IF;
            END
            """);
        try
        {
            (await Assign(s.Room.RoomId, s.Successor.Id)).Status.Should().Be(500);
        }
        finally
        {
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }

        (await StoredOwner(s.Room.RoomId)).Should().Be(s.Former.Id.ToString());
        (await RoleOf(s.Room.RoomId, s.Successor.Id)).Should().Be(((int)FileShare.RoomManager).ToString(CultureInfo.InvariantCulture));
        (await RecordsOf(s.Room.RoomId, s.Former.Id)).Should().Be("0", "the owner holds the room without a record");
        (await AuditRecordsOf(OwnerAssigned)).Should().Be(0);

        (await Assign(s.Room.RoomId, s.Successor.Id)).Status.Should().Be(200);
        (await StoredOwner(s.Room.RoomId)).Should().Be(s.Successor.Id.ToString());
    }

    [Fact]
    public async Task AnActingOwner_IsReplaced_StaysAsARoomManager_AndCanBeDisabled()
    {
        var s = await SceneWithoutOwner(actingOwner: true, successorHoldsTheKey: true);

        var (status, answer) = await Assign(s.Room.RoomId, s.Successor.Id);

        status.Should().Be(200, answer.ToString());
        (await StoredOwner(s.Room.RoomId)).Should().Be(s.Successor.Id.ToString());
        (await AuditRecordsOf(OwnerAssigned)).Should().Be(1);

        await _filesClient.Authenticate(s.Successor);
        (await MembersOf(s.Room)).Should().Contain(s.Former.Id, FileShare.RoomManager);
        await _filesClient.Authenticate(s.Former);
        (await _filesApi.GetFileInfoAsync(s.FileId, cancellationToken: TestContext.Current.CancellationToken)).Response.Id.Should().Be(s.FileId);

        await TerminateUser(s.Former);
    }

    /// <summary>
    /// The owner of a private room keeps it when they are made a user, who cannot be a room manager: the former owner gets
    /// the highest role a user may have.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnActingOwner_WhoWasMadeAUser_IsReplaced_AndStaysAsAContentCreator(bool archived)
    {
        var s = await SceneWithoutOwner(actingOwner: true, successorHoldsTheKey: true, archived: archived);
        await _peopleClient.Authenticate(Owner);
        await _userTypeApi.StartUserTypeUpdateAsync(new StartUpdateUserTypeDto(EmployeeType.User, s.Former.Id, Owner.Id), TestContext.Current.CancellationToken);
        (await PollUntil(
            async () => (await _userTypeApi.GetUserTypeUpdateProgressAsync(s.Former.Id, TestContext.Current.CancellationToken)).Response,
            progress => progress?.IsCompleted == true,
            TimeSpan.FromSeconds(60)))!.Error.Should().BeNullOrEmpty();
        (await StoredOwner(s.Room.RoomId)).Should().Be(s.Former.Id.ToString(), "the change of the type leaves the room to its owner");
        await _filesClient.Authenticate(Owner);

        var (status, answer) = await Assign(s.Room.RoomId, s.Successor.Id);

        status.Should().Be(200, answer.ToString());
        (await StoredOwner(s.Room.RoomId)).Should().Be(s.Successor.Id.ToString());
        (await RoleOf(s.Room.RoomId, s.Former.Id)).Should().Be(((int)FileShare.ContentCreator).ToString(CultureInfo.InvariantCulture));
        (await AuditRecordsOf(OwnerAssigned)).Should().Be(1);
    }

    [Fact]
    public async Task ThePresentOwner_IsTakenAgain_AndNothingIsRecorded()
    {
        var s = await SceneWithoutOwner(actingOwner: true);

        var (status, answer) = await Assign(s.Room.RoomId, s.Former.Id);

        status.Should().Be(200, answer.ToString());
        answer.GetProperty("ownerId").GetGuid().Should().Be(s.Former.Id);
        (await StoredOwner(s.Room.RoomId)).Should().Be(s.Former.Id.ToString());
        (await AuditRecordsOf(OwnerAssigned)).Should().Be(0);
        // the record of a change goes over the event bus: the one of a later change shows that an earlier one would be there
        (await WriteFileKeysAsOwnerOf(s)).Status.Should().Be(200);
        (await Assign(s.Room.RoomId, s.Successor.Id)).Status.Should().Be(200);
        (await PollUntil(() => AuditRecordsOf(ChangeOwner), count => count > 0)).Should().Be(1);
    }

    [Fact]
    public async Task AnAdministratorOutsideTheList_TheRoomOwner_AndAMember_Are403()
    {
        var s = await SceneWithoutOwner(actingOwner: true, successorHoldsTheKey: true);
        var unlisted = await InviteContact(EmployeeType.DocSpaceAdmin);

        foreach (var caller in new[] { unlisted, s.Former, s.Successor, s.Room.Member })
        {
            await _filesClient.Authenticate(caller);
            (await Assign(s.Room.RoomId, s.Successor.Id)).Status.Should().Be(403);
        }

        (await StoredOwner(s.Room.RoomId)).Should().Be(s.Former.Id.ToString());
        (await AuditRecordsOf(OwnerAssigned)).Should().Be(0);
    }

    [Fact]
    public async Task SomebodyOutsideTheRoom_Is400()
    {
        var s = await SceneWithoutOwner(successorHoldsTheKey: true);
        var outsider = await InviteWithKeys(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(Owner);

        (await Assign(s.Room.RoomId, outsider.Id)).Status.Should().Be(400);
        await TerminateUser(s.Successor);
        await _filesClient.Authenticate(Owner);
        (await Assign(s.Room.RoomId, s.Successor.Id)).Status.Should().Be(400, "a disabled member");
        (await Assign(s.Room.RoomId, Guid.NewGuid())).Status.Should().Be(400);
        (await Assign(s.Room.RoomId, Guid.Empty)).Status.Should().Be(400);

        (await StoredOwner(s.Room.RoomId)).Should().Be(s.Former.Id.ToString());
        (await AuditRecordsOf(OwnerAssigned)).Should().Be(0);
    }

    [Fact]
    public async Task AMemberWhoCannotOwnARoom_Is403()
    {
        var s = await SceneWithoutOwner(successorHoldsTheKey: true);

        var (userStatus, userAnswer) = await Assign(s.Room.RoomId, s.Room.Member.Id);
        userStatus.Should().Be(403, userAnswer.ToString());
        ErrorType(userAnswer).Should().NotBe(KeyNotSetType);

        await _filesClient.Authenticate(s.Successor);
        await _privacyRoomApi.DeleteKeysAsync(s.SuccessorKeyId, TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(Owner);
        var (status, answer) = await Assign(s.Room.RoomId, s.Successor.Id);
        status.Should().Be(403, answer.ToString());
        ErrorType(answer).Should().Be(KeyNotSetType);

        (await StoredOwner(s.Room.RoomId)).Should().Be(s.Former.Id.ToString());
    }

    [Fact]
    public async Task ANewOwnerWithoutTheKeys_Is409()
    {
        var s = await SceneWithoutOwner();

        (await Assign(s.Room.RoomId, s.Successor.Id)).Status.Should().Be(409);
        (await StoredOwner(s.Room.RoomId)).Should().Be(s.Former.Id.ToString());
        (await AuditRecordsOf(OwnerAssigned)).Should().Be(0);

        var (writeStatus, items) = await RecoveryWrite(s.Successor.Id, s.Room.RoomId, (s.FileId, s.SuccessorKeyId, "restored"));
        writeStatus.Should().Be(200);
        items.Should().ContainSingle().Which.Should().Be((s.FileId, (int?)null));

        (await Assign(s.Room.RoomId, s.Successor.Id)).Status.Should().Be(200);
        (await StoredOwner(s.Room.RoomId)).Should().Be(s.Successor.Id.ToString());
        // over the event bus, so the record of the change is awaited, and the refused call left none before it
        (await PollUntil(() => AuditRecordsOf(ChangeOwner), count => count > 0)).Should().Be(1);
    }

    [Fact]
    public async Task AFileWithoutAWrap_DoesNotStopTheAssignment()
    {
        var s = await SceneWithoutOwner(successorHoldsTheKey: true, fileWithoutAWrap: true);

        (await Assign(s.Room.RoomId, s.Successor.Id)).Status.Should().Be(200);
        (await StoredOwner(s.Room.RoomId)).Should().Be(s.Successor.Id.ToString());
    }
}
