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
/// <c>PUT privacyroom/recoveryKey</c> (replaceRecoveryKey): the portal owner replaces the key under a new id, the wraps of
/// the former one stay, and no other replacement runs while one of them is stored; the same public key changes nothing.
/// The call names the key it replaces, and replaces no other one.
/// The route goes over raw HTTP: the SDK has no method for it yet.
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
    public async Task AKeyWithWraps_IsReplaced_AndTheWrapsStayUnderTheFormerId()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(Owner);
        var second = await UploadEncryptedFile(scene.RoomId, "second.docx");
        await _filesClient.Authenticate(scene.Creator);
        var wraps = new[] { Wrap(scene.Creator.Id), Wrap(scene.Creator.Id) };
        (await WriteFileKeys(scene.FileId, (scene.KeyId, wraps[0]))).Status.Should().Be(200);
        (await WriteFileKeys(second, (scene.KeyId, wraps[1]))).Status.Should().Be(200);

        await _filesClient.Authenticate(Owner);
        var publicKey = NewPublicKey();
        var (status, response) = await ReplaceRecoveryKey(new { publicKey });

        status.Should().Be(200, response.ToString());
        var id = response.GetProperty("id").GetGuid();
        id.Should().NotBe(scene.KeyId);
        response.GetProperty("publicKey").GetString().Should().Be(publicKey);
        (await StoredKeys(scene.FileId, scene.KeyId)).Should().Equal(wraps[0]);
        (await StoredKeys(second, scene.KeyId)).Should().Equal(wraps[1]);
        (await RowsUnder(id)).Should().Be(0, "no wrap is moved to the new id");
        (await Coverage()).Coverage.GetProperty("uncoveredFiles").GetInt32().Should().Be(2);
    }

    /// <summary>The next key is refused to the owner and to a listed administrator; the call whose answer was lost is not.</summary>
    [Fact]
    public async Task WhileAWrapOfTheFormerKeyIsStored_AnotherKeyIs409_AndTheSamePublicKeyIs200()
    {
        var (former, currentId) = await SceneWithAnOpenChange();
        var publicKey = (await RecoveryKeyInSettings())!.Value.GetProperty("publicKey").GetString();
        var stored = await StoredRecord();

        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(409);
        var (repeated, answer) = await ReplaceRecoveryKey(new { publicKey, phraseMayBeKnown = true });
        repeated.Should().Be(200);
        answer.GetProperty("id").GetGuid().Should().Be(currentId);
        (await StoredRecord()).Should().Be(stored, "neither call changes the key or the mark of the former one");
        (await RowsUnder(former.KeyId)).Should().Be(1);

        await ListedAdmin();
        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(409);
        (await RecoveryKeyInSettings())!.Value.GetProperty("id").GetGuid().Should().Be(currentId);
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
        (await PollUntil(() => AuditRecords(RecoveryKeyCreatedAction, scene.KeyId), count => count > 0)).Should().Be(1);
        (await AuditRecordsOf(RecoveryKeyReplacedAction)).Should().Be(0);
    }

    /// <summary>
    /// Another administrator replaced the key: the owner's call that names the former key, and one that names a key the
    /// portal never had, leave the new key and give the former one no mark. The accepted replacement at the end is the
    /// marker: an event or a record of a refused call would be in before its own.
    /// </summary>
    [Fact]
    public async Task TheIdOfAnotherKey_Is409_AndNothingIsStored_Sent_OrRecorded()
    {
        var former = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        await ListedAdmin();
        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(200);
        (await PollUntil(() => AuditRecordsOf(RecoveryKeyReplacedAction), count => count > 0)).Should().Be(1);
        await _filesClient.Authenticate(Owner);
        RecoveryCaller = null;
        var stored = await StoredRecord();
        await using var socket = await ConnectSocket(Owner);
        await socket.SubscribeAsync(false, TestContext.Current.CancellationToken, "quota");

        foreach (var id in new[] { former, Guid.NewGuid() })
        {
            (await ReplaceRecoveryKey(new { id, publicKey = NewPublicKey(), phraseMayBeKnown = true })).Status.Should().Be(409);
        }

        (await StoredRecord()).Should().Be(stored);
        await OnlyTheNextReplacementFollows(socket);
    }

    /// <summary>
    /// The caller did not get the answer and sends the same body: the <c>id</c> in it is the one of the former key by now.
    /// </summary>
    [Fact]
    public async Task TheSameBodyAgain_Is200WithTheIdOfTheFirstAnswer_AndChangesNothing()
    {
        var body = new { id = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid(), publicKey = NewPublicKey() };
        var first = await ReplaceRecoveryKey(body);
        first.Status.Should().Be(200);
        (await PollUntil(() => AuditRecordsOf(RecoveryKeyReplacedAction), count => count > 0)).Should().Be(1);
        var stored = await StoredRecord();
        await using var socket = await ConnectSocket(Owner);
        await socket.SubscribeAsync(false, TestContext.Current.CancellationToken, "quota");

        var (status, response) = await ReplaceRecoveryKey(body);

        status.Should().Be(200, response.ToString());
        response.GetProperty("id").GetGuid().Should().Be(first.Response.GetProperty("id").GetGuid());
        (await StoredRecord()).Should().Be(stored);
        await OnlyTheNextReplacementFollows(socket);
    }

    /// <summary>
    /// Replaces the key once more, after one recorded replacement, and waits for the event and the record of that call:
    /// they are the only ones since <paramref name="socket"/> subscribed.
    /// </summary>
    private async Task OnlyTheNextReplacementFollows(PortalSocket socket)
    {
        var (status, response) = await ReplaceRecoveryKey(new { publicKey = NewPublicKey() });
        status.Should().Be(200);
        var id = response.GetProperty("id").GetGuid();

        await socket.WaitForAsync("s:change-recovery-key", payload => payload.GetProperty("id").GetGuid() == id, cancellationToken: TestContext.Current.CancellationToken);
        socket.CountOf("s:change-recovery-key", payload => payload.GetProperty("id").GetGuid() != id).Should().Be(0);
        (await PollUntil(() => AuditRecordsOf(RecoveryKeyReplacedAction), count => count > 1)).Should().Be(2);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\"id\":null,")]
    [InlineData("\"id\":\"00000000-0000-0000-0000-000000000000\",")]
    public async Task NoId_Is400_AndTheKeyIsKept(string id)
    {
        await CreateRecoveryKeyAsOwner();
        var stored = await StoredRecord();

        var (status, _) = await ReplaceRecoveryKey($$"""{{{id}}"publicKey":"{{NewPublicKey()}}","passwordHash":"{{Initializer.GetClientPassword(Owner.Password)}}"}""");

        status.Should().Be(400);
        (await StoredRecord()).Should().Be(stored);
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

        // as an object, so that the id and the owner's password go with it and the key alone is what is refused
        var (status, _) = await ReplaceRecoveryKey(JsonNode.Parse(body)!);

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
        RecoveryCaller = caller;

        var (status, answer) = await ReplaceRecoveryKey(new { publicKey = NewPublicKey() });

        status.Should().Be(403);
        answer.GetRawText().Should().NotContain("RecoveryKeyPassword", "the role is refused, not the password");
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
    /// the coverage summary: it does not stop the replacement and stays, and it keeps the change open as any other does.
    /// </summary>
    [Fact]
    public async Task AWrapOfAFileOutsideTheRooms_StaysAfterTheReplacement_AndStopsTheNextOne()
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
        (await Coverage()).Coverage.GetProperty("totalFiles").GetInt32().Should().Be(1, "only the file left in the room is counted");

        var (status, response) = await ReplaceRecoveryKey(new { publicKey = NewPublicKey() });

        status.Should().Be(200);
        response.GetProperty("id").GetGuid().Should().NotBe(scene.KeyId);
        (await StoredKeys(fileId, scene.KeyId)).Should().HaveCount(1);
        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(409);
        (await DeleteFormerWraps(scene.KeyId)).Status.Should().Be(204);
        (await StoredKeys(fileId, scene.KeyId)).Should().BeEmpty();
        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(200);
    }

    /// <summary>
    /// The save of the new key fails: a trigger of the test refuses the settings row of the recovery key of this portal.
    /// The former key and its wrap stay, nothing is recorded, and the next call replaces the key.
    /// </summary>
    [Fact]
    public async Task AFailedSave_KeepsTheFormerKey_RecordsNothing_AndTheNextCallReplaces()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id)))).Status.Should().Be(200);
        await _filesClient.Authenticate(Owner);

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
        (await RowsUnder(scene.KeyId)).Should().Be(1);

        var (status, response) = await ReplaceRecoveryKey(new { publicKey = NewPublicKey() });

        status.Should().Be(200);
        response.GetProperty("id").GetGuid().Should().NotBe(scene.KeyId);
        (await PollUntil(() => AuditRecordsOf(RecoveryKeyReplacedAction), count => count > 0)).Should().Be(1, "the failed call recorded nothing");
    }
}
