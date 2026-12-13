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
/// No wrap stays under the id of a replaced recovery key: a write after the replacement skips the former id, and a
/// write that runs while the key is replaced leaves no row under it, whichever call comes first.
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

        written.Skipped.Should().Equal(scene.KeyId);
        (await RowsUnder(scene.KeyId)).Should().Be(0);
    }

    /// <summary>
    /// The owner writes a wrap under the current id and replaces the key at once, again and again. A replacement that
    /// went through leaves no row under the former id; one that met the wrap first answers 409, and the test removes
    /// that wrap from the database to go on.
    /// </summary>
    [Fact]
    public async Task WritesWhileTheKeyIsReplaced_LeaveNoRowUnderTheFormerId()
    {
        var roomId = await OwnerRoom();
        await CreateRecoveryKeyAsOwner();
        var outcomes = new List<(int Replace, int Write)>();

        for (var i = 0; i < 12; i++)
        {
            var fileId = await UploadEncryptedFile(roomId, $"raced-{i}.docx");
            var former = (await RecoveryKeyInSettings())!.Value.GetProperty("id").GetGuid();

            var write = WriteFileKeys(fileId, (former, Wrap(Owner.Id)));
            var replace = ReplaceRecoveryKey(new { publicKey = NewPublicKey() });
            await Task.WhenAll(write, replace);
            outcomes.Add(((await replace).Status, (await write).Status));

            if ((await replace).Status == 200)
            {
                (await RowsUnder(former)).Should().Be(0, $"round {i}: the key was replaced, so no wrap stays under its former id");
            }
            else
            {
                (await replace).Status.Should().Be(409);
                await DeleteRowsUnder(former);
            }
        }

        outcomes.Should().Contain(o => o.Replace == 200, string.Join(", ", outcomes));
    }

    /// <summary>
    /// The replacement lands between the write's read of the key and its insert: a trigger of the test database points
    /// the key's record at a new id when the wrap row of that file is inserted, as a replacement on another instance
    /// would at that moment. The trigger names one file, so parallel tests are not touched; it is dropped after the test.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AWrapStoredWhileTheKeyIsReplaced_IsDeleted_AndAnsweredAsSkipped(bool batch)
    {
        var scene = await SceneWithRecoveryKey();
        var trigger = $"test_replace_key_{scene.FileId}";
        var record = JsonSerializer.Serialize(new { Id = Guid.NewGuid(), PublicKey = NewPublicKey(), State = "active" });
        await ExecuteSql($"""
            CREATE TRIGGER {trigger} BEFORE INSERT ON files_file_keys FOR EACH ROW
            BEGIN
                IF NEW.file_id = {scene.FileId} THEN
                    UPDATE webstudio_settings SET Data = '{record}'
                    WHERE TenantID = {TenantId} AND ID = '2ce5ddbb-26c8-455b-9af3-d63f26a8e02a' AND UserID = '{Guid.Empty}';
                END IF;
            END
            """);
        try
        {
            await _filesClient.Authenticate(scene.Creator);
            List<Guid> skipped;
            if (batch)
            {
                var (status, items) = await WriteBatch(new[] { Item(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id))) });
                status.Should().Be(200);
                skipped = Ids(items[0], "skippedUserIds");
            }
            else
            {
                skipped = (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id)))).Skipped;
            }

            skipped.Should().Equal(scene.KeyId);
            (await RowsUnder(scene.KeyId)).Should().Be(0);
        }
        finally
        {
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }
    }

    private async Task ExecuteSql(string sql)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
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

    private async Task DeleteRowsUnder(Guid keyId)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "DELETE FROM files_file_keys WHERE tenant_id = @tenant AND user_id = @user;";
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@user", keyId.ToString());

        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }
}
