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
/// <c>enableRecoveryKey</c>, over raw HTTP: the SDK does not have it yet. Only the portal owner makes a disabled key active
/// again, with the wraps it has, and only before the date of its deletion.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyEnableTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const int Enabled = 5189;

    [Fact]
    public async Task TheOwner_EnablesTheSameKey_WithItsWrapsAndItsVerification()
    {
        var scene = await RecoveryRoomOfAnother();
        var wrapped = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        await _filesClient.Authenticate(Owner);
        var (verifiedStatus, verified) = await Verified(scene.RecoveryKeyId);
        verifiedStatus.Should().Be(200);
        var verifiedOn = VerifiedOn(verified);
        verifiedOn.Should().NotBeNull();
        var before = (await RecoveryKeyInSettings())!.Value.ToString();
        (await SetKeyState("disable", scene.RecoveryKeyId)).Status.Should().Be(200);
        var meanwhile = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        await using var socket = await ConnectSocket(Owner);
        await socket.SubscribeAsync(false, TestContext.Current.CancellationToken, "quota");
        await _filesClient.Authenticate(Owner);

        var (status, key) = await SetKeyState("enable", scene.RecoveryKeyId);

        status.Should().Be(200, key.ToString());
        await socket.WaitForAsync("s:change-recovery-key", payload => payload.GetProperty("state").GetString() == "active", cancellationToken: TestContext.Current.CancellationToken);
        key.GetProperty("state").GetString().Should().Be("active");
        (await RecoveryKeyInSettings())!.Value.ToString().Should().Be(before, "the key is as it was before");
        (await StoredKeys(wrapped, scene.RecoveryKeyId)).Should().ContainSingle();
        (await StoredKeys(meanwhile, scene.RecoveryKeyId)).Should().BeEmpty();
        var coverage = (await Coverage()).Coverage;
        coverage.GetProperty("totalFiles").GetInt32().Should().Be(2);
        coverage.GetProperty("uncoveredFiles").GetInt32().Should().Be(1);
        VerifiedOn(coverage).Should().Be(verifiedOn);
        var row = (await AuditRows(Enabled)).Should().ContainSingle().Which;
        row.UserId.Should().Be(Owner.Id);
        row.Description.Should().Contain(scene.RecoveryKeyId.ToString());
    }

    [Fact]
    public async Task TheAdministratorWhoDisabledTheKey_AndAUser_Are403()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        await ListedAdmin();
        (await SetKeyState("disable", keyId)).Status.Should().Be(200);

        (await SetKeyState("enable", keyId)).Status.Should().Be(403);
        (await SetKeyState("enable", new { })).Status.Should().Be(403);
        var user = await InviteContact(EmployeeType.User);
        RecoveryCaller = user;
        await _filesClient.Authenticate(user);
        (await SetKeyState("enable", keyId)).Status.Should().Be(403);
        await _filesClient.Authenticate(null);
        (await SetKeyState("enable", keyId)).Status.Should().Be(401);

        await AssertStaysDisabled();
    }

    /// <summary>The store keeps the wrap, so the background pass does not end the key before the call.</summary>
    [Fact]
    public async Task FromTheDateOfTheDeletionOn_Is409()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(Owner);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(Owner.Id)))).Status.Should().Be(200);
        (await SetKeyState("disable", scene.KeyId)).Status.Should().Be(200);

        await WhileWrapsCannotBeDeleted(scene.KeyId, async () =>
        {
            await SetDeletesOn(DateTime.UtcNow.AddSeconds(-1));

            (await SetKeyState("enable", scene.KeyId)).Status.Should().Be(409);

            await AssertStaysDisabled();
        });
    }

    [Fact]
    public async Task NoKey_AnotherId_NoId_AndAnActiveKey_AreRefused()
    {
        await _filesClient.Authenticate(Owner);
        (await SetKeyState("enable", Guid.NewGuid())).Status.Should().Be(404);
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        (await SetKeyState("enable", keyId)).Status.Should().Be(409, "the key is active");
        (await SetKeyState("disable", keyId)).Status.Should().Be(200);

        (await SetKeyState("enable", Guid.NewGuid())).Status.Should().Be(409);
        (await SetKeyState("enable", new { })).Status.Should().Be(400);
        (await SetKeyState("enable", new { id = keyId, passwordHash = Initializer.GetClientPassword("not the owner's password") })).Status.Should().Be(403);

        await AssertStaysDisabled();
    }

    private async Task AssertStaysDisabled()
    {
        await _filesClient.Authenticate(Owner);
        (await RecoveryKeyInSettings())!.Value.GetProperty("state").GetString().Should().Be("disabled");
        (await AuditRows(Enabled)).Should().BeEmpty();
    }
}
