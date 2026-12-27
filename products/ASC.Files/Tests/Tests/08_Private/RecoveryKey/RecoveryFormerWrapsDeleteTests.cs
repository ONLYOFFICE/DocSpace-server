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
/// <c>deleteFormerRecoveryKeyWraps</c>, over raw HTTP: the SDK does not have it yet. The portal owner ends the change of
/// the key: every wrap of the former key goes, and nothing else.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryFormerWrapsDeleteTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const int FormerWrapsDeleted = 5193;

    [Fact]
    public async Task TheOwner_DeletesEveryWrapOfTheFormerKey_AndNothingElse()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(Owner);
        var second = await UploadEncryptedFile(scene.RoomId, "second.docx");
        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (scene.Creator.Id, "creator-key"), (scene.KeyId, Wrap(scene.Creator.Id)))).Status.Should().Be(200);
        (await WriteFileKeys(second, (scene.KeyId, Wrap(scene.Creator.Id)))).Status.Should().Be(200);
        await _filesClient.Authenticate(Owner);
        var current = (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Response.GetProperty("id").GetGuid();
        (await WriteFileKeys(scene.FileId, (current, Wrap(Owner.Id)))).Status.Should().Be(200);

        var (status, answer) = await DeleteFormerWraps(scene.KeyId);

        status.Should().Be(204, answer.ToString());
        (await RowsUnder(scene.KeyId)).Should().Be(0);
        (await RowsUnder(current)).Should().Be(1);
        (await StoredKeys(scene.FileId, scene.Creator.Id)).Should().Equal("creator-key");
        var key = (await RecoveryKeyInSettings())!.Value;
        key.GetProperty("id").GetGuid().Should().Be(current);
        key.TryGetProperty("formerKey", out _).Should().BeFalse("the change is finished");
        key.GetProperty("formerKeys").EnumerateArray().Select(k => k.GetProperty("id").GetGuid()).Should().Equal(scene.KeyId);
        var row = (await AuditRows(FormerWrapsDeleted)).Should().ContainSingle().Which;
        row.UserId.Should().Be(Owner.Id);
        JsonSerializer.Deserialize<string[]>(row.Description).Should().Equal(scene.KeyId.ToString(), "2");
        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(200, "the next change can start");
    }

    [Fact]
    public async Task ARepeatedCall_AndAKeyReplacedWithoutWraps_Are204_AndRecordNothing()
    {
        var first = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(200);

        (await DeleteFormerWraps(first)).Status.Should().Be(204);
        (await DeleteFormerWraps(first)).Status.Should().Be(204);

        (await AuditRows(FormerWrapsDeleted)).Should().BeEmpty("no wrap was stored");
    }

    [Fact]
    public async Task AnotherId_AndNoId_AreRefused_AndTheWrapsStay()
    {
        await _filesClient.Authenticate(Owner);
        (await DeleteFormerWraps(Guid.NewGuid())).Status.Should().Be(404, "the portal has no key");
        var oldest = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        (await DeleteFormerWraps(oldest)).Status.Should().Be(409, "no key was replaced yet");
        var former = (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Response.GetProperty("id").GetGuid();
        var fileId = await UploadEncryptedFile(await OwnerRoom(), "covered.docx");
        (await WriteFileKeys(fileId, (former, Wrap(Owner.Id)))).Status.Should().Be(200);
        var current = (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Response.GetProperty("id").GetGuid();
        (await WriteFileKeys(fileId, (current, Wrap(Owner.Id)))).Status.Should().Be(200);

        foreach (var id in new[] { Guid.NewGuid(), oldest, current })
        {
            (await DeleteFormerWraps(id)).Status.Should().Be(409);
        }

        (await DeleteFormerWraps(new { })).Status.Should().Be(400);
        (await DeleteFormerWraps(Guid.Empty)).Status.Should().Be(400);
        (await RowsUnder(former)).Should().Be(1);
        (await RowsUnder(current)).Should().Be(1);
        (await AuditRows(FormerWrapsDeleted)).Should().BeEmpty();
    }

    [Fact]
    public async Task ARecoveryAdministrator_AndAMember_AreRefusedBeforeTheBody_AndTheWrapsStay()
    {
        var (former, _) = await SceneWithAnOpenChange();

        await ListedAdmin();
        (await DeleteFormerWraps(former.KeyId)).Status.Should().Be(403);
        (await DeleteFormerWraps(new { })).Status.Should().Be(403);
        RecoveryCaller = former.Creator;
        await _filesClient.Authenticate(former.Creator);
        (await DeleteFormerWraps(former.KeyId)).Status.Should().Be(403);
        await _filesClient.Authenticate(null);
        (await DeleteFormerWraps(former.KeyId)).Status.Should().Be(401);

        (await RowsUnder(former.KeyId)).Should().Be(1);
    }

    /// <summary>
    /// The wraps go in parts, so a deletion of many is no single long transaction: a failure on the last one keeps the parts
    /// done before it, and the repeated call finishes. The rows beyond the first are of files that do not exist.
    /// </summary>
    [Fact]
    public async Task ADeletionThatFailsAtItsEnd_KeepsThePartsDone_AndTheRepeatedCallFinishes()
    {
        const int added = 2500;
        var (scene, _, _) = await RoomToCarryOver(files: 1);
        var former = scene.RecoveryKeyId;
        await ExecuteSql($"""
            INSERT INTO files_file_keys (tenant_id, file_id, user_id, public_key_id, private_key_enc, create_on)
            WITH RECURSIVE n (d) AS (SELECT 0 UNION ALL SELECT d + 1 FROM n WHERE d < 49)
            SELECT {TenantId}, 2000000000 + a.d * 50 + b.d, '{former}', '{former}', 'wrap', UTC_TIMESTAMP() FROM n a JOIN n b;
            """);
        (await RowsUnder(former)).Should().Be(added + 1);
        var trigger = $"test_fail_last_wrap_deletion_{TenantId}";
        await ExecuteSql($"""
            CREATE TRIGGER {trigger} BEFORE DELETE ON files_file_keys FOR EACH ROW
            BEGIN
                IF OLD.tenant_id = {TenantId} AND OLD.user_id = '{former}' AND OLD.file_id = {2000000000 + added - 1} THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'store failure of the test';
                END IF;
            END
            """);
        try
        {
            (await DeleteFormerWraps(former)).Status.Should().Be(500);
        }
        finally
        {
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }

        var left = await RowsUnder(former);
        left.Should().BeInRange(1, added - 1);
        (await AuditRows(FormerWrapsDeleted)).Should().BeEmpty();

        (await DeleteFormerWraps(former)).Status.Should().Be(204);
        (await RowsUnder(former)).Should().Be(0);
        JsonSerializer.Deserialize<string[]>((await AuditRows(FormerWrapsDeleted)).Should().ContainSingle().Which.Description).Should().Equal(former.ToString(), left.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// A trigger of the test database holds the deletion for a few seconds and holds a named lock of the database server
    /// meanwhile. The store that comes then waits for it and finds no wrap of the former key. The trigger and the lock name
    /// one portal, so parallel tests are not touched.
    /// </summary>
    [Fact]
    public async Task AStoreDuringTheDeletion_WaitsForIt_AndItsItemIs404()
    {
        var (scene, files, currentId) = await RoomToCarryOver(files: 1);
        var trigger = $"test_hold_wrap_deletion_{TenantId}";
        var marker = $"test_wrap_deletion_started_{TenantId}";
        await ExecuteSql($"""
            CREATE TRIGGER {trigger} BEFORE DELETE ON files_file_keys FOR EACH ROW
            BEGIN
                IF OLD.tenant_id = {TenantId} AND OLD.user_id = '{scene.RecoveryKeyId}' THEN
                    DO GET_LOCK('{marker}', 0);
                    DO SLEEP(4);
                    DO RELEASE_LOCK('{marker}');
                END IF;
            END
            """);
        try
        {
            var delete = DeleteFormerWraps(scene.RecoveryKeyId);
            await SaveStarted(marker);

            var (status, items) = await StoreRoomWraps(scene.RoomId, currentId, (files[0], Wrap(Owner.Id)));

            (await delete).Status.Should().Be(204);
            status.Should().Be(200);
            items.Should().Equal((files[0], 404));
            (await RowsUnder(currentId)).Should().Be(0);
        }
        finally
        {
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }
    }

    [Fact]
    public async Task ADeletionThatFails_LeavesTheChangeOpen_AndIsRepeated()
    {
        var (former, currentId) = await SceneWithAnOpenChange();

        await WhileWrapsCannotBeDeleted(former.KeyId, async () => (await DeleteFormerWraps(former.KeyId)).Status.Should().Be(500));

        (await RowsUnder(former.KeyId)).Should().Be(1);
        (await AuditRows(FormerWrapsDeleted)).Should().BeEmpty();
        var key = (await RecoveryKeyInSettings())!.Value;
        key.GetProperty("id").GetGuid().Should().Be(currentId);
        key.GetProperty("formerKey").GetProperty("id").GetGuid().Should().Be(former.KeyId);
        (await DeleteFormerWraps(former.KeyId)).Status.Should().Be(204);
        (await RowsUnder(former.KeyId)).Should().Be(0);
    }
}
