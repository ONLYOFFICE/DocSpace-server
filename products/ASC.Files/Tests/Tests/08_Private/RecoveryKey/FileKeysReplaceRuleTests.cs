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
/// Who may replace the file key stored for another recipient: the recipient, a caller with the right to change the
/// access of the room, or anyone when the key was made for a key pair the recipient no longer holds. Any other entry is
/// kept out and named in <c>refusedUserIds</c>, and a first key is written once also when two writes meet. The members
/// hold one key pair each, with the all-zero id, so a key written for it is a current one.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
[Collection(nameof(HeldFileKeysCollection))]
public class FileKeysReplaceRuleTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const int FileKeysSet = 5164;

    private sealed record Room(int RoomId, int FileId, User Creator, User Member);

    /// <summary>A private room of the owner with an encrypted file, a content creator and a member with Read.</summary>
    private async Task<Room> RoomWithMembers()
    {
        var creator = await KeyedMember(EmployeeType.User);
        var member = await KeyedMember(EmployeeType.User);
        var roomId = await OwnerRoom();
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        await InviteToRoom(roomId, member, FileShare.Read);
        var fileId = await UploadEncryptedFile(roomId, "replaced.docx");

        return new Room(roomId, fileId, creator, member);
    }

    private async Task<Written> WriteAs(User caller, int fileId, params (Guid UserId, Guid KeyId, string Wrap)[] entries)
    {
        await _filesClient.Authenticate(caller);

        return await WriteFileKeys(fileId, entries);
    }

    [Fact]
    public async Task FirstKeysOfTwoMembers_AreBothStored()
    {
        var room = await RoomWithMembers();
        var second = await KeyedMember(EmployeeType.User);
        await InviteToRoom(room.RoomId, second, FileShare.Read);

        var written = await WriteAs(room.Creator, room.FileId, (room.Member.Id, Guid.Empty, "member"), (second.Id, Guid.Empty, "second"));

        written.Status.Should().Be(200);
        written.Refused.Should().BeEmpty();
        (await StoredKeys(room.FileId, room.Member.Id)).Should().Equal("member");
        (await StoredKeys(room.FileId, second.Id)).Should().Equal("second");
    }

    [Fact]
    public async Task AContentCreator_DoesNotReplaceACurrentKeyOfAnotherMember()
    {
        var room = await RoomWithMembers();
        (await WriteAs(room.Creator, room.FileId, (room.Member.Id, Guid.Empty, "earlier"), (room.Creator.Id, Guid.Empty, "own-earlier"))).Refused.Should().BeEmpty();

        var written = await WriteAs(room.Creator, room.FileId, (room.Member.Id, Guid.Empty, "later"), (room.Creator.Id, Guid.Empty, "own-later"));

        written.Status.Should().Be(200);
        written.Refused.Should().Equal(room.Member.Id);
        (await StoredKeys(room.FileId, room.Member.Id)).Should().Equal("earlier");
        (await StoredKeys(room.FileId, room.Creator.Id)).Should().Equal("own-later");
    }

    [Fact]
    public async Task ARoomManager_ReplacesACurrentKeyOfAMember()
    {
        var room = await RoomWithMembers();
        var manager = await KeyedMember(EmployeeType.RoomAdmin);
        await InviteToRoom(room.RoomId, manager, FileShare.RoomManager);
        (await WriteAs(room.Creator, room.FileId, (room.Member.Id, Guid.Empty, "earlier"))).Refused.Should().BeEmpty();

        var written = await WriteAs(manager, room.FileId, (room.Member.Id, Guid.Empty, "later"));

        written.Status.Should().Be(200);
        written.Refused.Should().BeEmpty();
        (await StoredKeys(room.FileId, room.Member.Id)).Should().Equal("later");
    }

    [Fact]
    public async Task AKeyOfAFormerPair_IsReplacedByAContentCreator()
    {
        var room = await RoomWithMembers();
        (await WriteAs(room.Creator, room.FileId, (room.Member.Id, Guid.Empty, "earlier"))).Refused.Should().BeEmpty();
        var newPair = Guid.NewGuid();
        await _filesClient.Authenticate(room.Member);
        await SetFakeKeys(newPair);
        await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);

        var written = await WriteAs(room.Creator, room.FileId, (room.Member.Id, newPair, "later"));

        written.Status.Should().Be(200);
        written.Refused.Should().BeEmpty();
        (await StoredKeys(room.FileId, room.Member.Id)).Should().Equal("later");
    }

    [Fact]
    public async Task EveryEntryRefused_Is200_AndRecordsNothing()
    {
        var room = await RoomWithMembers();
        (await WriteAs(room.Creator, room.FileId, (room.Member.Id, Guid.Empty, "earlier"))).Refused.Should().BeEmpty();

        var written = await WriteAs(room.Creator, room.FileId, (room.Member.Id, Guid.Empty, "later"));

        written.Status.Should().Be(200);
        written.Refused.Should().Equal(room.Member.Id);
        // the record goes over the event bus: once the one of a later write is there, one of the refused write would be too
        (await WriteAs(room.Creator, room.FileId, (room.Creator.Id, Guid.Empty, "own"))).Status.Should().Be(200);
        var rows = await PollUntil(() => AuditRows(FileKeysSet), r => r.Exists(row => row.Description.Contains(room.Creator.Id.ToString(), StringComparison.Ordinal)));
        rows.Should().HaveCount(2);
        rows.Should().ContainSingle(row => row.Description.Contains(room.Member.Id.ToString()), "the first write alone stored a key of the member")
            .Which.Description.Should().NotContain(room.Creator.Id.ToString());
    }

    /// <summary>
    /// The first of two first keys is stored and the second fails: the batch meets a duplicate, so each key is tried on its
    /// own, and the second one is refused by the store. A trigger of the test database makes both failures: the duplicate
    /// while the test holds a named lock, which it releases once the first try has started.
    /// </summary>
    [Fact]
    public async Task AKeyStoredBeforeTheNextOneFails_IsRecorded()
    {
        var room = await RoomWithMembers();
        var second = await KeyedMember(EmployeeType.User);
        await InviteToRoom(room.RoomId, second, FileShare.Read);
        var trigger = $"test_fail_second_key_{TenantId}";
        var marker = $"test_second_key_started_{TenantId}";
        var firstTry = $"test_second_key_first_{TenantId}";
        await ExecuteSql($"""
            CREATE TRIGGER {trigger} BEFORE INSERT ON files_file_keys FOR EACH ROW
            BEGIN
                IF NEW.tenant_id = {TenantId} AND NEW.user_id = '{second.Id}' THEN
                    IF IS_USED_LOCK('{firstTry}') IS NOT NULL THEN
                        DO GET_LOCK('{marker}', 0);
                        DO GET_LOCK('{firstTry}', 20);
                        DO RELEASE_LOCK('{firstTry}');
                        DO RELEASE_LOCK('{marker}');
                        SIGNAL SQLSTATE '23000' SET MYSQL_ERRNO = 1062, MESSAGE_TEXT = 'Duplicate entry of the test';
                    END IF;
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'store failure of the test';
                END IF;
            END
            """);
        try
        {
            await using var gateKeeper = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
            await using var command = gateKeeper.CreateCommand();
            command.CommandText = $"SELECT GET_LOCK('{firstTry}', 0);";
            await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);

            var write = WriteAs(room.Creator, room.FileId, (room.Member.Id, Guid.Empty, "member"), (second.Id, Guid.Empty, "second"));
            await HeldUntilStarted(marker);
            command.CommandText = $"SELECT RELEASE_LOCK('{firstTry}');";
            await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
            (await write).Status.Should().Be(500);
        }
        finally
        {
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }

        (await StoredKeys(room.FileId, room.Member.Id)).Should().Equal("member");
        (await StoredKeys(room.FileId, second.Id)).Should().BeEmpty();
        (await PollUntil(() => AuditRows(FileKeysSet), r => r.Count > 0)).Should().ContainSingle()
            .Which.Description.Should().Contain(room.Member.Id.ToString()).And.NotContain(second.Id.ToString());
    }

    [Fact]
    public async Task InABatch_TheItemNamesTheRefusedMember_AndHasNoError()
    {
        var room = await RoomWithMembers();
        (await WriteAs(room.Creator, room.FileId, (room.Member.Id, Guid.Empty, "earlier"))).Refused.Should().BeEmpty();

        await _filesClient.Authenticate(room.Creator);
        var (status, items) = await WriteBatch(new[]
        {
            new { fileId = room.FileId, keys = new[] { new { userId = room.Member.Id, publicKeyId = Guid.Empty, privateKeyEnc = "later" } } }
        });

        status.Should().Be(200);
        var item = items.EnumerateArray().Single();
        Ids(item, "refusedUserIds").Should().Equal(room.Member.Id);
        ErrorStatus(item).Should().BeNull();
        (await StoredKeys(room.FileId, room.Member.Id)).Should().Equal("earlier");
    }

    /// <summary>
    /// Two content creators write the first key of one member at once: a trigger of the test database holds the first
    /// write before its insert, so the second write, which read that no key is stored, inserts first. The held write
    /// then finds the row and keeps it.
    /// </summary>
    [Fact]
    public async Task TwoFirstWritesAtOnce_StoreOneKey_AndTheOtherAnswerNamesTheMember()
    {
        var room = await RoomWithMembers();
        var second = await KeyedMember(EmployeeType.User);
        await InviteToRoom(room.RoomId, second, FileShare.ContentCreator);
        var trigger = $"test_hold_first_key_{TenantId}";
        var marker = $"test_first_key_started_{TenantId}";
        var gate = $"test_first_key_gate_{TenantId}";
        await ExecuteSql($"""
            CREATE TRIGGER {trigger} BEFORE INSERT ON files_file_keys FOR EACH ROW
            BEGIN
                IF NEW.tenant_id = {TenantId} AND NEW.user_id = '{room.Member.Id}' AND IS_USED_LOCK('{marker}') IS NULL THEN
                    DO GET_LOCK('{marker}', 0);
                    DO GET_LOCK('{gate}', 20);
                    DO RELEASE_LOCK('{gate}');
                    DO RELEASE_LOCK('{marker}');
                END IF;
            END
            """);
        try
        {
            // the first write waits at the gate until the other one has answered, for 20 seconds at most
            await using var gateKeeper = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
            await using var command = gateKeeper.CreateCommand();
            command.CommandText = $"SELECT GET_LOCK('{gate}', 0);";
            await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);

            await _filesClient.Authenticate(room.Creator);
            var first = WriteFileKeys(room.FileId, (room.Member.Id, Guid.Empty, "first"));
            await HeldUntilStarted(marker);

            var other = await WriteAs(second, room.FileId, (room.Member.Id, Guid.Empty, "other"));
            command.CommandText = $"SELECT RELEASE_LOCK('{gate}');";
            await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
            var held = await first;

            held.Status.Should().Be(200);
            other.Status.Should().Be(200);
            other.Refused.Should().BeEmpty();
            held.Refused.Should().Equal(room.Member.Id);
            (await StoredKeys(room.FileId, room.Member.Id)).Should().Equal("other");
        }
        finally
        {
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }
    }

    /// <summary>Waits on a deadline until the trigger of the test holds the named lock: the held insert has started.</summary>
    private async Task HeldUntilStarted(string marker)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT IS_USED_LOCK('{marker}') IS NOT NULL;";
            if (Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture) > 0)
            {
                return;
            }

            DateTime.UtcNow.Should().BeBefore(deadline, "the held insert starts");
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>The upload of a file to a room of ten members: every first key is stored and nothing is refused.</summary>
    [Fact]
    public async Task AnUploadForTenMembers_StoresEveryFirstKey()
    {
        var room = await RoomWithMembers();
        var members = new List<User> { room.Member };
        for (var i = members.Count; i < 10; i++)
        {
            var member = await KeyedMember(EmployeeType.User);
            await InviteToRoom(room.RoomId, member, FileShare.Read);
            members.Add(member);
        }

        await _filesClient.Authenticate(room.Creator);
        var fileId = await UploadEncryptedFile(room.RoomId, "for-ten.docx");
        var written = await WriteFileKeys(fileId, [.. members.Select(m => (m.Id, Guid.Empty, $"key-{m.Id:N}")).Append((room.Creator.Id, Guid.Empty, "own"))]);

        written.Status.Should().Be(200);
        written.Refused.Should().BeEmpty();
        written.Skipped.Should().BeEmpty();
        foreach (var member in members)
        {
            (await StoredKeys(fileId, member.Id)).Should().Equal($"key-{member.Id:N}");
        }
    }
}
