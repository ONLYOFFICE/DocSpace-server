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
/// <c>disableRecoveryKey</c>, over raw HTTP: the SDK does not have it yet. The portal owner or a recovery administrator
/// switches the key off with their own password; its wraps stay stored until the date in the answer.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyDisableTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const int Disabled = 5188;

    [Fact]
    public async Task AListedAdministrator_DisablesTheKey_AndItsWrapsStay()
    {
        var scene = await RecoveryRoomOfAnother();
        await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        var admin = await ListedAdmin();

        var (status, key) = await SetKeyState("disable", scene.RecoveryKeyId);

        status.Should().Be(200, key.ToString());
        key.GetProperty("id").GetGuid().Should().Be(scene.RecoveryKeyId);
        key.GetProperty("state").GetString().Should().Be("disabled");
        key.GetProperty("isRecoveryAdmin").GetBoolean().Should().BeTrue();
        key.GetProperty("disabledBy").GetGuid().Should().Be(admin.Id);
        var disabledOn = key.GetProperty("disabledOn").GetDateTimeOffset();
        disabledOn.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
        key.GetProperty("deletesOn").GetDateTimeOffset().Should().Be(disabledOn.AddDays(7));
        (await RowsUnder(scene.RecoveryKeyId)).Should().Be(1);
        var row = (await AuditRows(Disabled)).Should().ContainSingle().Which;
        row.UserId.Should().Be(admin.Id);
        row.Description.Should().Contain(scene.RecoveryKeyId.ToString());
    }

    [Fact]
    public async Task SomebodyElse_IsRefusedBeforeTheBody_AndTheKeyStaysActive()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        foreach (var type in new[] { EmployeeType.DocSpaceAdmin, EmployeeType.User })
        {
            var caller = await InviteContact(type);
            RecoveryCaller = caller;
            await _filesClient.Authenticate(caller);

            (await SetKeyState("disable", keyId)).Status.Should().Be(403);
            (await SetKeyState("disable", new { })).Status.Should().Be(403);
        }

        await _filesClient.Authenticate(null);
        (await SetKeyState("disable", keyId)).Status.Should().Be(401);

        (await State()).Should().Be("active");
        (await AuditRows(Disabled)).Should().BeEmpty();
    }

    [Fact]
    public async Task AnotherId_NoId_AndASecondCall_AreRefused_AndTheDateStays()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();

        (await SetKeyState("disable", Guid.NewGuid())).Status.Should().Be(409);
        (await SetKeyState("disable", new { })).Status.Should().Be(400);
        (await SetKeyState("disable", Guid.Empty)).Status.Should().Be(400);
        (await SetKeyState("disable", new { id = keyId, passwordHash = "" })).Status.Should().Be(400);
        (await State()).Should().Be("active");
        var (status, key) = await SetKeyState("disable", keyId);
        status.Should().Be(200);
        var stored = await StoredRecord();
        (await SetKeyState("disable", keyId)).Status.Should().Be(409);

        key.GetProperty("state").GetString().Should().Be("disabled");
        (await StoredRecord()).Should().Be(stored);
        (await AuditRows(Disabled)).Should().ContainSingle();
    }

    [Fact]
    public async Task AWrongPassword_Is403_WithATypeOfItsOwn_AndTheKeyStaysActive()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();

        var (status, answer) = await SetKeyState("disable", new { id = keyId, passwordHash = Initializer.GetClientPassword("not the owner's password") });

        status.Should().Be(403);
        ErrorType(answer).Should().EndWith("RecoveryKeyPasswordRefusedException");
        (await State()).Should().Be("active");
    }

    [Fact]
    public async Task WhileAWrapOfTheFormerKeyIsStored_Is409_AndTheKeyStaysActive()
    {
        var (former, currentId) = await SceneWithAnOpenChange();
        var stored = await StoredRecord();

        (await SetKeyState("disable", currentId)).Status.Should().Be(409);
        (await StoredRecord()).Should().Be(stored);
        (await AuditRows(Disabled)).Should().BeEmpty();
        (await State()).Should().Be("active");

        (await DeleteFormerWraps(former.KeyId)).Status.Should().Be(204);
        (await SetKeyState("disable", currentId)).Status.Should().Be(200);
    }

    [Fact]
    public async Task APortalWithoutAKey_Is404()
    {
        await _filesClient.Authenticate(Owner);

        (await SetKeyState("disable", Guid.NewGuid())).Status.Should().Be(404);
    }

    /// <summary>
    /// The batch comes while the disabling is being saved: a trigger of the test database holds the save of the key's
    /// record for a few seconds. The write of the wrap waits for it and is skipped; the other key of the item is stored.
    /// The owner makes both calls, so neither switches the identity of the other. The trigger and its lock name one portal.
    /// </summary>
    [Fact]
    public async Task ABatchWhileTheKeyIsDisabled_StoresTheOtherKeysAlone()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(Owner);
        var trigger = $"test_hold_disable_{TenantId}";
        var marker = $"test_disable_started_{TenantId}";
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
            var disable = SetKeyState("disable", scene.KeyId);
            await SaveStarted(marker);

            var (status, items) = await WriteBatch(new[] { Item(scene.FileId, (scene.Creator.Id, "member-key"), (scene.KeyId, Wrap(Owner.Id))) });

            (await disable).Status.Should().Be(200);
            status.Should().Be(200);
            Ids(items[0], "skippedUserIds").Should().Equal(scene.KeyId);
            (await StoredKeys(scene.FileId, scene.Creator.Id)).Should().Equal("member-key");
            (await RowsUnder(scene.KeyId)).Should().Be(0);
        }
        finally
        {
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }
    }

    private async Task<string?> State()
    {
        await _filesClient.Authenticate(Owner);

        return (await RecoveryKeyInSettings())!.Value.GetProperty("state").GetString();
    }
}
