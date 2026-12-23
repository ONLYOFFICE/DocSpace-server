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
/// The deletion of wraps of the recovery key takes the caller's own password, checked after the caller, the room, the
/// presence of <c>id</c> and the list, and before the key is compared or anything is deleted: a missing one is 400, a
/// wrong one 403, and a refused call deletes and records nothing.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryWrapsDeletePasswordTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const int WrapsDeleted = 5184;
    private const string RefusedType = "ASC.Files.Core.Helpers.RecoveryKeyPasswordRefusedException";
    private const string BlockedType = "ASC.Files.Core.Helpers.RecoveryKeyPasswordBlockedException";

    private static string WrongPassword => Initializer.GetClientPassword("not the caller's password");

    [Fact]
    public async Task AWrongPassword_Is403_AndTheWrapStays()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);
        await _filesClient.Authenticate(Owner);

        var (wrongStatus, wrong) = await DeleteRoomWraps(scene.RoomId, scene.RecoveryKeyId, WrongPassword, fileId);
        wrongStatus.Should().Be(403);
        ErrorType(wrong).Should().Be(RefusedType);
        (await DeleteRoomWraps(scene.RoomId, JsonSerializer.Serialize(new { id = scene.RecoveryKeyId, fileIds = new[] { fileId } }))).Status.Should().Be(400);
        (await StoredKeys(fileId, scene.RecoveryKeyId)).Should().ContainSingle();
        (await AuditRows(WrapsDeleted)).Should().BeEmpty();

        var (status, answer) = await DeleteRoomWraps(scene.RoomId, scene.RecoveryKeyId, Initializer.GetClientPassword(Owner.Password), fileId);

        status.Should().Be(200);
        DeletedFiles(answer).Should().Equal(fileId);
        (await StoredKeys(fileId, scene.RecoveryKeyId)).Should().BeEmpty();
    }

    [Fact]
    public async Task TheCallerAndTheList_AreCheckedBeforeThePassword_AndARefusedListIsNoWrongAttempt()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);

        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(admin);
        var (adminStatus, adminAnswer) = await DeleteRoomWraps(scene.RoomId, scene.RecoveryKeyId, Initializer.GetClientPassword(admin.Password), fileId);
        adminStatus.Should().Be(403);
        ErrorType(adminAnswer).Should().NotBe(RefusedType).And.NotBe(BlockedType);

        await _filesClient.Authenticate(Owner);
        List<int> tooMany = [fileId, .. Enumerable.Range(int.MaxValue - 199, 200)];
        (await DeleteRoomWraps(scene.RoomId, scene.RecoveryKeyId, WrongPassword, tooMany)).Status.Should().Be(400);

        (await DeleteRoomWraps(scene.RoomId, JsonSerializer.Serialize(new { fileIds = new[] { fileId }, passwordHash = WrongPassword }))).Status.Should().Be(400);

        // Were the refused list or the missing id a wrong attempt, the last of these would be blocked.
        var attempts = await AttemptCount();
        for (var i = 0; i < attempts; i++)
        {
            ErrorType((await DeleteRoomWraps(scene.RoomId, scene.RecoveryKeyId, WrongPassword, fileId)).Answer).Should().Be(RefusedType);
        }

        (await StoredKeys(fileId, scene.RecoveryKeyId)).Should().ContainSingle();
    }

    [Fact]
    public async Task TheIdOfAFormerKey_IsRefusedAfterThePassword()
    {
        var (scene, files, _) = await RoomToCarryOver(files: 1);

        var (wrongStatus, wrong) = await DeleteRoomWraps(scene.RoomId, scene.RecoveryKeyId, WrongPassword, files);
        wrongStatus.Should().Be(403);
        ErrorType(wrong).Should().Be(RefusedType);
        (await DeleteRoomWraps(scene.RoomId, scene.RecoveryKeyId, Initializer.GetClientPassword(Owner.Password), files)).Status.Should().Be(409);

        (await RowsUnder(scene.RecoveryKeyId)).Should().Be(1);
    }
}
