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
/// The background pass ends a disabled key on its date without a call of anybody. The stand runs it every 5 seconds; the date
/// is moved in the stored record.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyDeletionPassTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const int Deleted = 5190;

    /// <summary>
    /// A row under the same id on the portal the installation is seeded with stands for a wrap of another portal. The file is
    /// moved to the Trash in the store: a file deleted from a private room bypasses it.
    /// </summary>
    [Fact]
    public async Task OnItsDate_EveryWrapIsDeleted_AlsoInTheTrashAndTheArchive_WithTheAppOff()
    {
        var scene = await RecoveryRoomOfAnother();
        var keyed = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);
        var trashed = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        var trashId = (await _foldersApi.GetTrashFolderAsync(cancellationToken: TestContext.Current.CancellationToken)).Response.Current.Id;
        await ExecuteSql($"UPDATE files_file SET folder_id = {trashId} WHERE tenant_id = {TenantId} AND id = {trashed};");
        await ArchiveRoomAndWait(scene.RoomId);
        const int elsewhere = 1;
        await ExecuteSql($"INSERT INTO files_file_keys (tenant_id, file_id, user_id, public_key_id, private_key_enc, create_on) VALUES ({elsewhere}, {keyed}, '{scene.RecoveryKeyId}', '{scene.RecoveryKeyId}', 'another-portal', UTC_TIMESTAMP());");
        await _filesClient.Authenticate(Owner);
        (await SetKeyState("disable", scene.RecoveryKeyId)).Status.Should().Be(200);
        await using var socket = await ConnectSocket(Owner);
        await socket.SubscribeAsync(false, TestContext.Current.CancellationToken, "quota");
        await SetApp(false);
        (await RowsUnder(scene.RecoveryKeyId)).Should().Be(2);

        await SetDeletesOn(DateTime.UtcNow.AddSeconds(-1));

        await KeyIsGone();
        await socket.WaitForAsync("s:change-recovery-key", payload => payload.GetProperty("id").GetGuid() == scene.RecoveryKeyId, cancellationToken: TestContext.Current.CancellationToken);
        (await RowsUnder(scene.RecoveryKeyId)).Should().Be(0);
        (await StoredKeys(keyed, scene.Member.Id)).Should().Equal("member-key");
        (await RowsElsewhere(elsewhere, scene.RecoveryKeyId)).Should().Be(1);
        JsonSerializer.Deserialize<string[]>((await AuditRows(Deleted)).Should().ContainSingle().Which.Description).Should().Equal(scene.RecoveryKeyId.ToString(), "2");
        (await Scalar($"SELECT initiator FROM audit_events WHERE tenant_id = {TenantId} AND action = {Deleted};")).Should().Be("AutoCleanUp");
        (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid().Should().NotBe(scene.RecoveryKeyId);
    }

    [Fact]
    public async Task ADayBefore_TheNoticeIsStored_AndTheKeyKeepsItsWraps_AndCanBeEnabled()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(Owner);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(Owner.Id)))).Status.Should().Be(200);
        (await SetKeyState("disable", scene.KeyId)).Status.Should().Be(200);

        await SetDeletesOn(DateTime.UtcNow.AddHours(23));

        (await PollUntil(StoredRecord, record => record!.Contains("DeletionNoticeOn"), TimeSpan.FromSeconds(60))).Should().Contain("DeletionNoticeOn");
        (await RowsUnder(scene.KeyId)).Should().Be(1);
        (await AuditRows(Deleted)).Should().BeEmpty();
        (await SetKeyState("enable", scene.KeyId)).Status.Should().Be(200);
        (await StoredRecord()).Should().NotContain("DeletionNoticeOn").And.NotContain("DeletesOn");
    }

    [Fact]
    public async Task APassThatFails_LeavesTheKeyDisabled_AndTheNextOneFinishes()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(Owner);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(Owner.Id)))).Status.Should().Be(200);
        (await SetKeyState("disable", scene.KeyId)).Status.Should().Be(200);

        await WhileWrapsCannotBeDeleted(scene.KeyId, async () =>
        {
            await SetDeletesOn(DateTime.UtcNow.AddSeconds(-1));

            // Two periods of the pass and a margin: nothing outside the worker shows that a pass has failed.
            await Task.Delay(TimeSpan.FromSeconds(12), TestContext.Current.CancellationToken);

            (await CreateRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(409);
            (await RecoveryKeyInSettings())!.Value.GetProperty("state").GetString().Should().Be("disabled");
            (await AuditRows(Deleted)).Should().BeEmpty();
            (await RowsUnder(scene.KeyId)).Should().Be(1);
        });

        await KeyIsGone();
        (await RowsUnder(scene.KeyId)).Should().Be(0);
        (await AuditRows(Deleted)).Should().ContainSingle();
    }

    /// <summary>The record stands under the portal the installation is seeded with; no test signs in to that one.</summary>
    [Fact]
    public async Task ARecordThatCannotBeRead_DoesNotStopTheOtherPortals()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(Owner);
        (await SetKeyState("disable", scene.KeyId)).Status.Should().Be(200);
        await ExecuteSql($$"""INSERT INTO webstudio_settings (TenantID, ID, UserID, Data) VALUES (1, '{{RecoveryKeySettingsId}}', '{{Guid.Empty}}', '{"State":"a state of another version"}');""");
        try
        {
            await SetDeletesOn(DateTime.UtcNow.AddSeconds(-1));

            await KeyIsGone();
        }
        finally
        {
            await ExecuteSql($"DELETE FROM webstudio_settings WHERE TenantID = 1 AND ID = '{RecoveryKeySettingsId}';");
        }
    }

    /// <summary>The event is stored after the record is emptied, so it is what the wait ends on.</summary>
    private async Task KeyIsGone()
    {
        (await PollUntil(() => AuditRecordsOf(Deleted), count => count > 0, TimeSpan.FromSeconds(60))).Should().Be(1);
        await _filesClient.Authenticate(Owner);
        (await PollUntil(RecoveryKeyInSettings, key => key == null)).Should().BeNull();
    }

    private async Task<long> RowsElsewhere(int tenantId, Guid keyId) =>
        Convert.ToInt64(await Scalar($"SELECT COUNT(*) FROM files_file_keys WHERE tenant_id = {tenantId} AND user_id = '{keyId}';"), CultureInfo.InvariantCulture);

    private async Task<object?> Scalar(string sql)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }
}
