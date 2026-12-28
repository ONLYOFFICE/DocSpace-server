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
/// The tests that hold an insert into <c>files_file_keys</c> until another call has written to the table. Not run in
/// parallel: xUnit runs it after the parallel collections, so no other test creates a trigger on the table meanwhile. MySQL
/// would queue the other call behind that trigger until the hold ends.
/// </summary>
[CollectionDefinition(nameof(HeldFileKeysCollection), DisableParallelization = true)]
public class HeldFileKeysCollection;

/// <summary>
/// The user gets a new key pair and a file key made for it while a call that read the former key is still running: the new
/// key is kept.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
[Collection(nameof(HeldFileKeysCollection))]
public class FileKeysNewPairRaceTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    /// <summary>
    /// The call has read a key of a former pair for the second file and is still storing the first one when the member gets
    /// a new pair and a key made for it.
    /// </summary>
    [Fact]
    public async Task AKeyForANewPair_StoredWhileACallRuns_IsNotReplacedByIt()
    {
        var (creator, second, member) = (await KeyedMember(EmployeeType.User), await KeyedMember(EmployeeType.User), await KeyedMember(EmployeeType.User));
        var roomId = await OwnerRoom();
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        await InviteToRoom(roomId, second, FileShare.ContentCreator);
        await InviteToRoom(roomId, member, FileShare.Read);
        var first = await UploadEncryptedFile(roomId, "first.docx");
        var later = await UploadEncryptedFile(roomId, "later.docx");
        var formerPair = Guid.NewGuid();
        await _filesClient.Authenticate(creator);
        (await WriteFileKeys(first, (member.Id, formerPair, "former"))).Refused.Should().BeEmpty();
        (await WriteFileKeys(later, (member.Id, formerPair, "former"))).Refused.Should().BeEmpty();
        var newPair = Guid.NewGuid();

        var (status, items) = await WhileAFileKeyIsBeingStored(first,
            () => WriteBatch(new[] { ItemOfTheMember(first), ItemOfTheMember(later) }),
            async () =>
            {
                await _filesClient.Authenticate(member);
                await SetFakeKeys(newPair);
                await _filesClient.Authenticate(second);
                (await WriteFileKeys(later, (member.Id, newPair, "new-pair"))).Refused.Should().BeEmpty();
            });

        status.Should().Be(200);
        Ids(items[0], "refusedUserIds").Should().BeEmpty();
        Ids(items[1], "refusedUserIds").Should().Equal(member.Id);
        (await StoredKeys(first, member.Id)).Should().Equal("batch");
        (await StoredKeys(later, member.Id)).Should().Equal("new-pair");

        object ItemOfTheMember(int fileId) => new { fileId, keys = new[] { new { userId = member.Id, publicKeyId = Guid.Empty, privateKeyEnc = "batch" } } };
    }

    /// <summary>
    /// The same for a caller who manages the room and may replace any stored key: a key of the second file that another call
    /// stored for the new pair, over one of the former pair or as the first one, is kept. The call still replaces the current
    /// key of the other member it names for that file.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AKeyForANewPair_StoredWhileTheCallOfTheRoomOwnerRuns_IsNotReplacedByIt(bool heldAKeyBefore)
    {
        var (creator, member) = (await KeyedMember(EmployeeType.User), await KeyedMember(EmployeeType.User));
        var roomId = await OwnerRoom();
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        await InviteToRoom(roomId, member, FileShare.Read);
        var first = await UploadEncryptedFile(roomId, "first.docx");
        var later = await UploadEncryptedFile(roomId, "later.docx");
        var formerPair = Guid.NewGuid();
        await _filesClient.Authenticate(creator);
        (await WriteFileKeys(first, (member.Id, formerPair, "former"))).Refused.Should().BeEmpty();
        (await WriteFileKeys(later, (creator.Id, Guid.Empty, "creator"))).Refused.Should().BeEmpty();
        if (heldAKeyBefore)
        {
            (await WriteFileKeys(later, (member.Id, formerPair, "former"))).Refused.Should().BeEmpty();
        }

        var newPair = Guid.NewGuid();

        await _filesClient.Authenticate(Owner);
        var (status, items) = await WhileAFileKeyIsBeingStored(first,
            () => WriteBatch(new[] { Item(first, member.Id), Item(later, member.Id, creator.Id) }),
            async () =>
            {
                await _filesClient.Authenticate(member);
                await SetFakeKeys(newPair);
                await _filesClient.Authenticate(creator);
                (await WriteFileKeys(later, (member.Id, newPair, "new-pair"))).Refused.Should().BeEmpty();
            });

        status.Should().Be(200);
        Ids(items[0], "refusedUserIds").Should().BeEmpty();
        Ids(items[1], "refusedUserIds").Should().Equal(member.Id);
        (await StoredKeys(first, member.Id)).Should().Equal("batch");
        (await StoredKeys(later, member.Id)).Should().Equal("new-pair");
        (await StoredKeys(later, creator.Id)).Should().Equal("batch");

        static object Item(int fileId, params Guid[] userIds) => new { fileId, keys = userIds.Select(userId => new { userId, publicKeyId = Guid.Empty, privateKeyEnc = "batch" }) };
    }

    /// <summary>
    /// The call has read the pairs of the user and is still storing the first file when the user gets a new pair and a key
    /// of the second file made for it.
    /// </summary>
    [Fact]
    public async Task AKeyForANewPair_StoredWhileTheCallRuns_IsNotReplaced()
    {
        var scene = await RecoveryRoomOfAnother();
        var first = await FileToRecover(scene, scene.RoomId, memberKeyId: Guid.NewGuid(), wrapped: true);
        var second = await FileToRecover(scene, scene.RoomId, memberKeyId: Guid.NewGuid(), wrapped: true);
        var newPair = Guid.NewGuid();

        await _filesClient.Authenticate(Owner);
        var (status, items) = await WhileAFileKeyIsBeingStored(first,
            () => RecoveryWrite(scene.Member.Id, scene.RoomId, (first, scene.MemberKeyId, "restored-1"), (second, scene.MemberKeyId, "restored-2")),
            async () =>
            {
                await _filesClient.Authenticate(scene.Member);
                await SetFakeKeys(newPair, "member-new");
                await _filesClient.Authenticate(scene.RoomOwner);
                (await WriteFileKeys(second, (scene.Member.Id, newPair, "new-pair"))).Status.Should().Be(200);
            });

        status.Should().Be(200);
        items.Should().Equal((first, null), (second, 409));
        (await StoredKeys(first, scene.Member.Id)).Should().Equal("restored-1");
        (await StoredKeys(second, scene.Member.Id)).Should().Equal("new-pair");
    }

    /// <summary>
    /// Starts <paramref name="call"/>, holds its store of the first key of <paramref name="fileId"/> until
    /// <paramref name="meanwhile"/> is done, and returns its answer. A trigger of the test database waits for a named lock
    /// the test holds, for 30 seconds at most. The meanwhile work writes to the same table, so a trigger created there by
    /// another test at that moment would wait for this one and hold the work back: the class runs alone.
    /// </summary>
    private async Task<T> WhileAFileKeyIsBeingStored<T>(int fileId, Func<Task<T>> call, Func<Task> meanwhile)
    {
        var trigger = $"test_hold_key_of_file_{fileId}";
        var marker = $"test_key_of_file_started_{fileId}";
        var gate = $"test_key_of_file_gate_{fileId}";
        await using var gateKeeper = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = gateKeeper.CreateCommand();
        command.CommandText = $"SELECT GET_LOCK('{gate}', 0);";
        await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        await ExecuteSql($"""
            CREATE TRIGGER {trigger} BEFORE INSERT ON files_file_keys FOR EACH ROW
            BEGIN
                IF NEW.tenant_id = {TenantId} AND NEW.file_id = {fileId} THEN
                    DO GET_LOCK('{marker}', 0);
                    DO GET_LOCK('{gate}', 30);
                    DO RELEASE_LOCK('{gate}');
                    DO RELEASE_LOCK('{marker}');
                END IF;
            END
            """);
        try
        {
            var held = call();
            await SaveStarted(marker);
            await meanwhile();
            command.CommandText = $"SELECT RELEASE_LOCK('{gate}');";
            await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);

            return await held;
        }
        finally
        {
            command.CommandText = $"SELECT RELEASE_LOCK('{gate}');";
            await command.ExecuteScalarAsync(CancellationToken.None);
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }
    }
}
