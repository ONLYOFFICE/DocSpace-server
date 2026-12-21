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
/// No wrap stays under the id of a replaced recovery key: a write after the replacement skips the former id, and a write
/// that comes while the key is being replaced waits for it and skips the former id too.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyReplaceRaceTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const string RecoveryKeySettingsId = "2ce5ddbb-26c8-455b-9af3-d63f26a8e02a";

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
    /// The write comes after the replacement found no wrap and while it saves the new key: a trigger of the test database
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
        var trigger = $"test_hold_key_save_{TenantId}";
        var marker = $"test_key_save_started_{TenantId}";
        await ExecuteSql($"""
            CREATE TRIGGER {trigger} BEFORE UPDATE ON webstudio_settings FOR EACH ROW
            BEGIN
                IF NEW.TenantID = {TenantId} AND NEW.ID = '{RecoveryKeySettingsId}' AND NEW.UserID = '{Guid.Empty}' THEN
                    DO GET_LOCK('{marker}', 0);
                    DO SLEEP(4);
                    DO RELEASE_LOCK('{marker}');
                END IF;
            END
            """);
        try
        {
            var replace = ReplaceRecoveryKey(new { publicKey = NewPublicKey() });
            await SaveStarted(marker);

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
        }
        finally
        {
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }
    }

    /// <summary>
    /// The write comes first: a trigger of the test database holds the insert of the wrap for a few seconds and holds a
    /// named lock of the database server meanwhile. The replacement that comes then waits for the write, sees its wrap
    /// and answers 409; the wrap and the former key stay. The trigger and the lock name one portal.
    /// </summary>
    [Fact]
    public async Task AWrapBeingStored_WhenTheReplacementComes_Gives409()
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

            var (status, _) = await ReplaceRecoveryKey(new { publicKey = NewPublicKey() });

            (await write).Status.Should().Be(200);
            status.Should().Be(409);
            (await RowsUnder(former)).Should().Be(1);
            (await RecoveryKeyInSettings())!.Value.GetProperty("id").GetGuid().Should().Be(former);
        }
        finally
        {
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }
    }

    /// <summary>
    /// The deletion of the last wrap and a replacement of the key are sent at once by the owner. Whichever takes the lock
    /// of the key first, no wrap stays under the id of a replaced key: the replacement either finds the wrap and answers
    /// 409, after which the deletion removes it, or comes after the deletion and answers 200.
    /// </summary>
    [Fact]
    public async Task ADeletionOfTheLastWrap_AndAReplacement_LeaveNoWrapUnderAFormerId()
    {
        var roomId = await OwnerRoom();
        var fileId = await UploadEncryptedFile(roomId, "raced.docx");
        var former = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        (await WriteFileKeys(fileId, (former, Wrap(Owner.Id)))).Status.Should().Be(200);

        var delete = DeleteRoomWraps(roomId, Initializer.GetClientPassword(Owner.Password), fileId);
        var replace = ReplaceRecoveryKey(new { publicKey = NewPublicKey() });
        await Task.WhenAll(delete, replace);

        (await delete).Status.Should().Be(200);
        (await replace).Status.Should().BeOneOf(200, 409);
        (await RowsUnder(former)).Should().Be(0);
        var current = (await RecoveryKeyInSettings())!.Value.GetProperty("id").GetGuid();
        if ((await replace).Status == 200)
        {
            current.Should().NotBe(former);
        }
        else
        {
            current.Should().Be(former);
            DeletedFiles((await delete).Answer).Should().Equal(fileId);
        }
    }

    /// <summary>Waits on a deadline until a trigger of the test holds the named lock: the held write has started.</summary>
    private async Task SaveStarted(string marker)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT IS_USED_LOCK('{marker}') IS NOT NULL;";
            var started = Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture) > 0;

            if (started)
            {
                return;
            }

            DateTime.UtcNow.Should().BeBefore(deadline, "the held write starts");
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
    }

    private async Task<long> RowsUnder(Guid keyId)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT COUNT(*) FROM files_file_keys WHERE tenant_id = @tenant AND user_id = @user;";
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@user", keyId.ToString());

        return Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture);
    }
}
