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
/// <c>deleteRecoveryKey</c>, over raw HTTP: the SDK does not have it yet. The portal owner deletes a disabled key with its
/// wraps in the call, and the portal can have a new key right after it.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyDeleteTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const int Deleted = 5190;

    [Fact]
    public async Task TheOwner_DeletesADisabledKeyAtOnce_AndCreatesAnother()
    {
        var scene = await RecoveryRoomOfAnother();
        var keyed = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);
        await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        await using var socket = await ConnectSocket(scene.Member);
        await socket.SubscribeAsync(false, TestContext.Current.CancellationToken, "quota");
        await _filesClient.Authenticate(Owner);
        (await SetKeyState("disable", scene.RecoveryKeyId)).Status.Should().Be(200);
        (await RowsUnder(scene.RecoveryKeyId)).Should().Be(2);

        (await DeleteKey(scene.RecoveryKeyId)).Should().Be(204);

        (await RowsUnder(scene.RecoveryKeyId)).Should().Be(0);
        (await StoredKeys(keyed, scene.Member.Id)).Should().Equal("member-key");
        (await RecoveryKeyInSettings()).Should().BeNull();
        (await DeleteKey(scene.RecoveryKeyId)).Should().Be(404);
        var row = (await AuditRows(Deleted)).Should().ContainSingle().Which;
        row.UserId.Should().Be(Owner.Id);
        JsonSerializer.Deserialize<string[]>(row.Description).Should().Equal(scene.RecoveryKeyId.ToString(), "2");
        var next = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        next.Should().NotBe(scene.RecoveryKeyId);
        await socket.WaitForAsync("s:change-recovery-key", payload => payload.GetProperty("id").GetGuid() == next, cancellationToken: TestContext.Current.CancellationToken);
        socket.CountOf("s:change-recovery-key", payload => payload.GetProperty("id").GetGuid() == scene.RecoveryKeyId).Should().Be(2, "it was disabled and deleted");
        socket.CountOf("s:change-recovery-key", payload => payload.GetProperty("id").GetGuid() == scene.RecoveryKeyId && payload.GetProperty("state").GetString() == "deleted").Should().Be(1);
    }

    [Fact]
    public async Task AnActiveKey_AnotherId_NoId_AndAWrongPassword_AreRefused_AndNothingIsDeleted()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(Owner);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(Owner.Id)))).Status.Should().Be(200);

        (await DeleteKey(scene.KeyId)).Should().Be(409, "the key is active");
        (await SetKeyState("disable", scene.KeyId)).Status.Should().Be(200);
        (await DeleteKey(Guid.NewGuid())).Should().Be(409);
        (await DeleteKey(Guid.Empty)).Should().Be(400);
        (await DeleteKey(scene.KeyId, "not the owner's password")).Should().Be(403);

        await AssertStaysDisabledWithItsWrap(scene.KeyId);
    }

    [Fact]
    public async Task AListedAdministrator_IsRefused_AndSoIsAnonymous()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(Owner);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(Owner.Id)))).Status.Should().Be(200);
        await ListedAdmin();
        (await SetKeyState("disable", scene.KeyId)).Status.Should().Be(200);

        (await DeleteKey(scene.KeyId)).Should().Be(403);
        await _filesClient.Authenticate(null);
        (await DeleteKey(scene.KeyId)).Should().Be(401);

        await AssertStaysDisabledWithItsWrap(scene.KeyId);
    }

    /// <summary>The background pass may finish the deletion before the repeated call, so the call answers 204 or 404.</summary>
    [Fact]
    public async Task ADeletionThatBreaksOff_LeavesAKeyNobodyEnables_AndIsFinishedLater()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(Owner);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(Owner.Id)))).Status.Should().Be(200);
        (await SetKeyState("disable", scene.KeyId)).Status.Should().Be(200);

        await WhileWrapsCannotBeDeleted(scene.KeyId, async () =>
        {
            (await DeleteKey(scene.KeyId)).Should().Be(500);
            (await SetKeyState("enable", scene.KeyId)).Status.Should().Be(409);
            await AssertStaysDisabledWithItsWrap(scene.KeyId);
        });

        (await DeleteKey(scene.KeyId)).Should().BeOneOf(204, 404);
        (await RowsUnder(scene.KeyId)).Should().Be(0);
        (await RecoveryKeyInSettings()).Should().BeNull();
        (await AuditRows(Deleted)).Should().ContainSingle();
    }

    private async Task AssertStaysDisabledWithItsWrap(Guid keyId)
    {
        await _filesClient.Authenticate(Owner);
        (await RecoveryKeyInSettings())!.Value.GetProperty("state").GetString().Should().Be("disabled");
        (await RowsUnder(keyId)).Should().Be(1);
        (await AuditRows(Deleted)).Should().BeEmpty();
    }
}
