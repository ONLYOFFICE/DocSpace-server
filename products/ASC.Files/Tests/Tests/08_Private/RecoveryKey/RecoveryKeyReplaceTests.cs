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
/// <c>PUT privacyroom/recoveryKey</c> (replaceRecoveryKey): the portal owner replaces the key under a new id while no
/// file has a wrap for it; the same public key changes nothing. The route goes over raw HTTP: the SDK has no method for
/// it yet.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyReplaceTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task AKeyWithoutWraps_IsReplacedUnderANewId()
    {
        var former = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var publicKey = NewPublicKey();

        var (status, response) = await ReplaceRecoveryKey(new { publicKey });

        status.Should().Be(200);
        var id = response.GetProperty("id").GetGuid();
        id.Should().NotBe(former).And.NotBe(Guid.Empty);
        response.GetProperty("publicKey").GetString().Should().Be(publicKey);
        response.GetProperty("state").GetString().Should().Be("active");
        var reported = (await RecoveryKeyInSettings())!.Value;
        reported.GetProperty("id").GetGuid().Should().Be(id);
        reported.GetProperty("publicKey").GetString().Should().Be(publicKey);
    }

    [Fact]
    public async Task AKeyWithAWrap_Is409_AndTheFormerKeyIsKept()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id)))).Status.Should().Be(200);

        await _filesClient.Authenticate(Owner);
        var (status, _) = await ReplaceRecoveryKey(new { publicKey = NewPublicKey() });

        status.Should().Be(409);
        (await RecoveryKeyInSettings())!.Value.GetProperty("id").GetGuid().Should().Be(scene.KeyId);
        (await StoredKeys(scene.FileId, scene.KeyId)).Should().HaveCount(1);
    }

    [Fact]
    public async Task APortalWithoutAKey_Is404_AndGetsNoKey()
    {
        await _filesClient.Authenticate(Owner);

        var (status, _) = await ReplaceRecoveryKey(new { publicKey = NewPublicKey() });

        status.Should().Be(404);
        (await RecoveryKeyInSettings()).Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheSamePublicKey_Is200WithTheSameId_AndRecordsNothing(bool withAWrap)
    {
        var scene = await SceneWithRecoveryKey();
        if (withAWrap)
        {
            await _filesClient.Authenticate(scene.Creator);
            (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id)))).Status.Should().Be(200);
        }

        await _filesClient.Authenticate(Owner);
        var publicKey = (await RecoveryKeyInSettings())!.Value.GetProperty("publicKey").GetString();
        var (status, response) = await ReplaceRecoveryKey(new { publicKey });

        status.Should().Be(200);
        response.GetProperty("id").GetGuid().Should().Be(scene.KeyId);
        // The creation's record is the marker that a record of the replacement would be in by now.
        await PollUntil(() => AuditRecords(RecoveryKeyCreatedAction, scene.KeyId), count => count > 0);
        (await AuditRecordsOf(RecoveryKeyReplacedAction)).Should().Be(0);
    }

    public static TheoryData<string> RefusedBodies => new()
    {
        { $$"""{"publicKey":"{{NewPublicKey(31)}}"}""" },
        { $$"""{"publicKey":"{{NewPublicKey(33)}}"}""" },
        { """{"publicKey":"not base64!"}""" },
        { """{"publicKey":""}""" },
        { "{}" },
        { $$"""{"publicKey":"{{Convert.ToBase64String(new byte[32])}}"}""" }
    };

    [Theory]
    [MemberData(nameof(RefusedBodies))]
    public async Task APublicKeyOfAnotherShape_OrWithAnAllZeroExchange_Is400_AndTheKeyIsKept(string body)
    {
        var former = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();

        var (status, _) = await ReplaceRecoveryKey(body);

        status.Should().Be(400);
        (await RecoveryKeyInSettings())!.Value.GetProperty("id").GetGuid().Should().Be(former);
    }

    [Theory]
    [InlineData(EmployeeType.DocSpaceAdmin)]
    [InlineData(EmployeeType.User)]
    [InlineData(EmployeeType.Guest)]
    public async Task SomebodyElse_IsRefused_AndTheKeyIsKept(EmployeeType employeeType)
    {
        var caller = await InviteMember(employeeType);
        var former = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        await _filesClient.Authenticate(caller);

        var (status, _) = await ReplaceRecoveryKey(new { publicKey = NewPublicKey() });

        status.Should().Be(403);
        (await RecoveryKeyInSettings())!.Value.GetProperty("id").GetGuid().Should().Be(former);
    }

    [Fact]
    public async Task Anonymous_Gets401()
    {
        await CreateRecoveryKeyAsOwner();
        await _filesClient.Authenticate(null);

        var (status, _) = await ReplaceRecoveryKey(new { publicKey = NewPublicKey() });

        status.Should().Be(401);
    }

    /// <summary>
    /// A wrap of a file that left the private rooms (its folder deleted without <c>immediately</c>) is not counted by
    /// the coverage summary: it does not stop the replacement, and it is deleted with the former id.
    /// </summary>
    [Fact]
    public async Task AWrapOfAFileOutsideTheRooms_DoesNotStopTheReplacement_AndIsDeleted()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(Owner);
        var folder = await CreateSubfolder(scene.RoomId, "leaves");
        var fileId = await UploadEncryptedFile(folder.Id, "outside.docx");
        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(fileId, (scene.KeyId, Wrap(scene.Creator.Id)))).Status.Should().Be(200);

        await _filesClient.Authenticate(Owner);
        await _foldersApi.DeleteFolderAsync(folder.Id, new DeleteFolderRequest(deleteAfter: false, immediately: false), TestContext.Current.CancellationToken);
        (await WaitLongOperation())!.Should().OnlyContain(o => string.IsNullOrEmpty(o.Error));
        (await StoredKeys(fileId, scene.KeyId)).Should().HaveCount(1, "the wrap of the file outside the rooms is what the replacement has to see past");
        (await Coverage()).Coverage.GetProperty("totalFiles").GetInt32().Should().Be(1, "only the file left in the room is counted");

        var (status, response) = await ReplaceRecoveryKey(new { publicKey = NewPublicKey() });

        status.Should().Be(200);
        response.GetProperty("id").GetGuid().Should().NotBe(scene.KeyId);
        (await StoredKeys(fileId, scene.KeyId)).Should().BeEmpty();
    }

    /// <summary>
    /// The save of the new key fails: a trigger of the test refuses the settings row of the recovery key of this portal.
    /// The former key stays, nothing is recorded, the wrap of the file outside the rooms is already gone with the former
    /// id, and the next call replaces the key.
    /// </summary>
    [Fact]
    public async Task AFailedSave_KeepsTheFormerKey_RecordsNothing_AndTheNextCallReplaces()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(Owner);
        var folder = await CreateSubfolder(scene.RoomId, "leaves");
        var fileId = await UploadEncryptedFile(folder.Id, "outside.docx");
        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(fileId, (scene.KeyId, Wrap(scene.Creator.Id)))).Status.Should().Be(200);

        await _filesClient.Authenticate(Owner);
        await _foldersApi.DeleteFolderAsync(folder.Id, new DeleteFolderRequest(deleteAfter: false, immediately: false), TestContext.Current.CancellationToken);
        (await WaitLongOperation())!.Should().OnlyContain(o => string.IsNullOrEmpty(o.Error));
        (await StoredKeys(fileId, scene.KeyId)).Should().HaveCount(1);

        var trigger = $"test_fail_recovery_key_{TenantId}";
        var condition = $"NEW.id = '2ce5ddbb-26c8-455b-9af3-d63f26a8e02a' AND NEW.tenantid = {TenantId}";
        await ExecuteSql($"""
            CREATE TRIGGER {trigger}_insert BEFORE INSERT ON webstudio_settings FOR EACH ROW
            BEGIN
                IF {condition} THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'store failure of the test';
                END IF;
            END
            """);
        try
        {
            await ExecuteSql($"""
                CREATE TRIGGER {trigger}_update BEFORE UPDATE ON webstudio_settings FOR EACH ROW
                BEGIN
                    IF {condition} THEN
                        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'store failure of the test';
                    END IF;
                END
                """);

            (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(500);
        }
        finally
        {
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger}_insert;");
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger}_update;");
        }

        (await RecoveryKeyInSettings())!.Value.GetProperty("id").GetGuid().Should().Be(scene.KeyId);
        (await StoredKeys(fileId, scene.KeyId)).Should().BeEmpty("the wraps of files outside the rooms are deleted before the save");

        var (status, response) = await ReplaceRecoveryKey(new { publicKey = NewPublicKey() });

        status.Should().Be(200);
        response.GetProperty("id").GetGuid().Should().NotBe(scene.KeyId);
        (await PollUntil(() => AuditRecordsOf(RecoveryKeyReplacedAction), count => count > 0)).Should().Be(1, "the failed call recorded nothing");
    }
}
