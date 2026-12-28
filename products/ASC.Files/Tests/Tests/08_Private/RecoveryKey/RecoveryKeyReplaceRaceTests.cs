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
/// No wrap is stored under the id of a replaced recovery key: a write after the replacement skips the former id, and a
/// write that comes while the key is being replaced waits for it and skips the former id too. A wrap stored first stays.
/// Of two replacements of one key at once, the first alone replaces it.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyReplaceRaceTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task AWriteUnderTheFormerId_AfterTheReplacement_IsSkipped()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(Owner);
        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(200);

        await _filesClient.Authenticate(scene.Creator);
        var written = await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id)));

        written.Status.Should().Be(200);
        written.Skipped.Should().Equal(scene.KeyId);
        written.AlreadyWritten.Should().BeEmpty();
        (await RowsUnder(scene.KeyId)).Should().Be(0);
    }

    /// <summary>
    /// The write comes while the replacement saves the new key: a trigger of the test database
    /// holds the save of the key's record for a few seconds and holds a named lock of the database server meanwhile,
    /// which the test sees from its own connection. The write then has to wait for the replacement and skip the former id; a write that went ahead
    /// would store a wrap under it. The owner makes both calls, so neither switches the identity of the other. The trigger
    /// and the lock name one portal, so parallel tests are not touched; the trigger is dropped after the test.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AWriteWhileTheKeyIsReplaced_WaitsForIt_AndSkipsTheFormerId(bool batch)
    {
        var roomId = await OwnerRoom();
        var fileId = await UploadEncryptedFile(roomId, "raced.docx");
        var former = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        await WhileTheKeySaveIsHeld(async saveStarted =>
        {
            var replace = ReplaceRecoveryKey(new { publicKey = NewPublicKey() });
            await saveStarted();

            List<Guid> skipped;
            if (batch)
            {
                var (status, items) = await WriteBatch(new[] { Item(fileId, (former, Wrap(Owner.Id))) });
                status.Should().Be(200);
                skipped = Ids(items[0], "skippedUserIds");
            }
            else
            {
                skipped = (await WriteFileKeys(fileId, (former, Wrap(Owner.Id)))).Skipped;
            }

            (await replace).Status.Should().Be(200);
            skipped.Should().Equal(former);
            (await RowsUnder(former)).Should().Be(0);
        });
    }

    /// <summary>
    /// The write comes first: a trigger of the test database holds the insert of the wrap for a few seconds and holds a
    /// named lock of the database server meanwhile. The replacement that comes then waits for the write: the
    /// wrap stays under the former id, and none is stored under the new one. The trigger and the lock name one portal.
    /// </summary>
    [Fact]
    public async Task AWrapBeingStored_WhenTheReplacementComes_StaysUnderTheFormerId()
    {
        var roomId = await OwnerRoom();
        var fileId = await UploadEncryptedFile(roomId, "raced.docx");
        var former = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var trigger = $"test_hold_wrap_store_{TenantId}";
        var marker = $"test_wrap_store_started_{TenantId}";
        await ExecuteSql($"""
            CREATE TRIGGER {trigger} BEFORE INSERT ON files_file_keys FOR EACH ROW
            BEGIN
                IF NEW.tenant_id = {TenantId} AND NEW.user_id = '{former}' THEN
                    DO GET_LOCK('{marker}', 0);
                    DO SLEEP(4);
                    DO RELEASE_LOCK('{marker}');
                END IF;
            END
            """);
        try
        {
            var write = WriteFileKeys(fileId, (former, Wrap(Owner.Id)));
            await SaveStarted(marker);

            var replacement = ReplaceRecoveryKey(new { publicKey = NewPublicKey() });
            var checks = 0;
            while (true)
            {
                // read first: a wrap still being stored after the read means the key was read during the store
                var stored = await StoredKeyId();
                if (await Scalar($"SELECT IS_USED_LOCK('{marker}') IS NOT NULL;") != "1")
                {
                    break;
                }

                stored.Should().Be(former, "the replacement waits for the write");
                checks++;
                await Task.Delay(100, TestContext.Current.CancellationToken);
            }

            checks.Should().BeGreaterThan(10, "the replacement had time to go ahead");
            var (status, replaced) = await replacement;
            var written = await write;
            written.Status.Should().Be(200);
            written.Skipped.Should().BeEmpty("the write came first");
            status.Should().Be(200);
            (await RowsUnder(former)).Should().Be(1);
            (await RowsUnder(replaced.GetProperty("id").GetGuid())).Should().Be(0);
        }
        finally
        {
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }
    }

    /// <summary>
    /// The portal owner replaces the key while the replacement of a listed administrator saves its new key (see
    /// <see cref="AWriteWhileTheKeyIsReplaced_WaitsForIt_AndSkipsTheFormerId"/>). Both name the same key: the second call
    /// waits and is then refused, since that key is the former one by now.
    /// </summary>
    [Fact]
    public async Task TwoReplacementsOfOneKeyAtOnce_TheFirstReplacesIt_AndTheOtherIs409()
    {
        var id = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        await ListedAdmin();
        var publicKey = NewPublicKey();

        await WhileTheKeySaveIsHeld(async saveStarted =>
        {
            var first = ReplaceRecoveryKey(new { id, publicKey });
            await saveStarted();

            await _filesClient.Authenticate(Owner);
            RecoveryCaller = null;
            var (status, _) = await ReplaceRecoveryKey(new { id, publicKey = NewPublicKey() });

            (await first).Status.Should().Be(200);
            status.Should().Be(409);
        });

        (await RecoveryKeyInSettings())!.Value.GetProperty("publicKey").GetString().Should().Be(publicKey);
    }

    /// <summary>
    /// The deletion of a room's wraps comes while the replacement saves the new key (see
    /// <see cref="AWriteWhileTheKeyIsReplaced_WaitsForIt_AndSkipsTheFormerId"/>). It passes its checks with the former key,
    /// waits, and is then refused, since the key it names is the former one: the wrap of that key stays.
    /// </summary>
    [Fact]
    public async Task ADeletionWhileTheKeyIsReplaced_WaitsForIt_AndIs409_AndTheFormerWrapStays()
    {
        var roomId = await OwnerRoom();
        var fileId = await UploadEncryptedFile(roomId, "raced.docx");
        var former = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        (await WriteFileKeys(fileId, (former, Wrap(Owner.Id)))).Status.Should().Be(200);

        await WhileTheKeySaveIsHeld(async saveStarted =>
        {
            var replace = ReplaceRecoveryKey(new { publicKey = NewPublicKey() });
            await saveStarted();

            var (status, _) = await DeleteRoomWraps(roomId, former, Initializer.GetClientPassword(Owner.Password), fileId);

            (await replace).Status.Should().Be(200);
            status.Should().Be(409);
        });

        (await RowsUnder(former)).Should().Be(1);
    }
}
