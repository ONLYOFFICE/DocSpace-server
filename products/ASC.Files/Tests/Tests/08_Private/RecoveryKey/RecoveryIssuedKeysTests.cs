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
/// A file key that names a former recovery key as its sender does not count for the user: the file is listed and served
/// for recovery until another key takes its place, which the recovery write does in one step.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
[Collection(nameof(HeldFileKeysCollection))]
public class RecoveryIssuedKeysTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task KeysIssuedWithTheFormerKey_PutTheirFilesToRecover_UntilTheUserStoresAnOwnOne()
    {
        var (scene, files, _) = await RoomIssuedWithTheFormerKey(files: 2);

        (await RecoveryRooms(scene.Member.Id)).Rooms.Should().Equal(new RecoveryRoomRow(scene.RoomId, scene.Title, 2, 2));
        (await RecoveryFiles(scene.Member.Id, scene.RoomId)).FileIds.Should().Equal(files);
        (await RecoveryWraps(scene.Member.Id, scene.RoomId, files)).Wraps.Select(w => w.FileId).Should().Equal(files);

        await _filesClient.Authenticate(scene.Member);
        (await WriteFileKeys(files[0], (scene.Member.Id, scene.MemberKeyId, Wrap(scene.Member.Id)))).Status.Should().Be(200);

        await _filesClient.Authenticate(Owner);
        (await RecoveryRooms(scene.Member.Id)).Rooms.Should().Equal(new RecoveryRoomRow(scene.RoomId, scene.Title, 1, 1));
        (await RecoveryFiles(scene.Member.Id, scene.RoomId)).FileIds.Should().Equal(files[1]);
        (await RecoveryWraps(scene.Member.Id, scene.RoomId, files)).Wraps.Select(w => w.FileId).Should().Equal(files[1]);
    }

    [Fact]
    public async Task AKeyIssuedWithTheCurrentKey_TakesThePlaceOfTheIssuedOne_AndNeedsNoRecovery()
    {
        var (scene, files, currentId) = await RoomIssuedWithTheFormerKey(files: 1);
        var restored = Wrap(currentId);

        (await RecoveryWrite(scene.Member.Id, scene.RoomId, (files[0], scene.MemberKeyId, restored))).Items.Should().Equal((files[0], null));

        (await StoredKeys(files[0], scene.Member.Id)).Should().Equal(restored);
        (await RecoveryRooms(scene.Member.Id)).Rooms.Should().BeEmpty();
        (await RecoveryWrite(scene.Member.Id, scene.RoomId, (files[0], scene.MemberKeyId, Wrap(currentId)))).Items.Should().Equal((files[0], 409));

        await _filesClient.Authenticate(scene.Member);
        (await OwnFileKeyPairs(files[0])).Should().Equal((scene.MemberKeyId, restored));
    }

    [Fact]
    public async Task AKeyIssuedWithTheFormerKey_IsNotStoredAfterTheChange_AndItsItemIs409()
    {
        var (scene, files, currentId) = await RoomIssuedWithTheFormerKey(files: 2);
        var issued = await StoredKeys(files[0], scene.Member.Id);

        (await RecoveryWrite(scene.Member.Id, scene.RoomId, (files[0], scene.MemberKeyId, Wrap(scene.RecoveryKeyId)), (files[1], scene.MemberKeyId, Wrap(currentId)))).Items
            .Should().Equal((files[0], 409), (files[1], null));

        (await StoredKeys(files[0], scene.Member.Id)).Should().Equal(issued);
        (await RecoveryFiles(scene.Member.Id, scene.RoomId)).FileIds.Should().Equal(files[0]);
    }

    [Fact]
    public async Task AKeyIssuedWithAnyFormerKey_NeedsRecovery()
    {
        var (scene, _, _) = await RoomIssuedWithTheFormerKey(files: 1);
        (await DeleteFormerWraps(scene.RecoveryKeyId)).Status.Should().Be(204);
        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(200);

        // The key that issued it was replaced before the last one; no wrap for the newest key was made yet.
        (await RecoveryRooms(scene.Member.Id)).Rooms.Should().Equal(new RecoveryRoomRow(scene.RoomId, scene.Title, 1, 0));
    }

    [Fact]
    public async Task AMemberWithAKeyIssuedWithTheFormerKey_CanStillBecomeTheOwnerOfTheRoom()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        var successor = await InviteContact(EmployeeType.RoomAdmin);
        await _filesClient.Authenticate(successor);
        var successorKeyId = Guid.NewGuid();
        await SetFakeKeys(successorKeyId, "successor");
        await _filesClient.Authenticate(scene.RoomOwner);
        await InviteToRoom(scene.RoomId, successor, FileShare.RoomManager);
        await _filesClient.Authenticate(Owner);
        (await RecoveryWrite(successor.Id, scene.RoomId, (fileId, successorKeyId, Wrap(scene.RecoveryKeyId)))).Items.Should().Equal((fileId, null));
        var currentId = (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Response.GetProperty("id").GetGuid();
        (await StoreRoomWraps(scene.RoomId, currentId, (fileId, Wrap(Owner.Id)))).Items.Should().Equal((fileId, null));

        using var response = await SendRawPrivacyRoomRequest(HttpMethod.Put, $"api/2.0/privacyroom/recoveryKey/rooms/{scene.RoomId}/owner",
            JsonSerializer.Serialize(new { userId = successor.Id }));

        ((int)response.StatusCode).Should().Be(200, "the member holds a key for a current pair");
    }

    [Fact]
    public async Task AFailedStore_KeepsTheIssuedKey()
    {
        var (scene, files, currentId) = await RoomIssuedWithTheFormerKey(files: 1);
        var issued = await StoredKeys(files[0], scene.Member.Id);
        var trigger = $"test_fail_recovered_key_{TenantId}";
        await ExecuteSql($"""
            CREATE TRIGGER {trigger} BEFORE INSERT ON files_file_keys FOR EACH ROW
            BEGIN
                IF NEW.tenant_id = {TenantId} AND NEW.user_id = '{scene.Member.Id}' THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'store failure of the test';
                END IF;
            END
            """);
        try
        {
            (await RecoveryWrite(scene.Member.Id, scene.RoomId, (files[0], scene.MemberKeyId, Wrap(currentId)))).Items.Should().Equal((files[0], 500));
        }
        finally
        {
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }

        issued.Should().ContainSingle();
        (await StoredKeys(files[0], scene.Member.Id)).Should().Equal(issued);
    }

    /// <summary>
    /// The user replaces the issued key of the second file after the call checked it and before the call writes it: a
    /// trigger of the test database holds the insert for the first file on a named lock of the database server that the
    /// test owns. The trigger and the locks name one portal; the trigger is dropped after the test.
    /// </summary>
    [Fact]
    public async Task AnOwnKeyStoredDuringTheCall_IsKept_AndItsItemIs409()
    {
        var (scene, files, currentId) = await RoomIssuedWithTheFormerKey(files: 2);
        var own = Wrap(scene.Member.Id);
        var trigger = $"test_hold_reissued_key_{TenantId}";
        var marker = $"test_reissued_key_started_{TenantId}";
        var gate = $"test_reissued_key_gate_{TenantId}";
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT GET_LOCK('{gate}', 0);";
        Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture).Should().Be(1);
        await ExecuteSql($"""
            CREATE TRIGGER {trigger} BEFORE INSERT ON files_file_keys FOR EACH ROW
            BEGIN
                IF NEW.tenant_id = {TenantId} AND NEW.user_id = '{scene.Member.Id}' AND NEW.file_id = {files[0]} THEN
                    DO GET_LOCK('{marker}', 0);
                    DO GET_LOCK('{gate}', 20);
                    DO RELEASE_LOCK('{gate}');
                    DO RELEASE_LOCK('{marker}');
                END IF;
            END
            """);
        try
        {
            var write = RecoveryWrite(scene.Member.Id, scene.RoomId, files.Select(id => (id, scene.MemberKeyId, Wrap(currentId))));
            await SaveStarted(marker);

            await _filesClient.Authenticate(scene.Member);
            (await WriteFileKeys(files[1], (scene.Member.Id, scene.MemberKeyId, own))).Status.Should().Be(200);
            command.CommandText = $"SELECT RELEASE_LOCK('{gate}');";
            await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);

            (await write).Items.Should().Equal((files[0], null), (files[1], 409));
            (await StoredKeys(files[1], scene.Member.Id)).Should().Equal(own);
        }
        finally
        {
            command.CommandText = $"SELECT RELEASE_LOCK('{gate}');";
            await command.ExecuteScalarAsync(CancellationToken.None);
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }
    }
}
