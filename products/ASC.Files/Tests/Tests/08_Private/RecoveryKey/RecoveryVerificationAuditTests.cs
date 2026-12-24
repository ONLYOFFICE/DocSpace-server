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
/// The calls of a verification are on record: a read of wraps and a header read that served files, a deletion that deleted
/// wraps and a stored time each record one event in the audit trail and none in the history of a file. A call that served, deleted
/// or stored nothing records nothing.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryVerificationAuditTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const int HeadersRead = 5183;
    private const int WrapsDeleted = 5184;
    private const int KeyVerified = 5185;
    private const int RoomWrapsRead = 5186;

    [Fact]
    public async Task APageOfWraps_IsOneEvent_WithTheRoomAndItsFiles_AndAPageWithoutAny_IsNone()
    {
        var scene = await RecoveryRoomOfAnother();
        var first = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);
        var second = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);
        await _filesClient.Authenticate(Owner);

        (await RecoveryRoute($"rooms/{scene.RoomId}/wraps")).Status.Should().Be(200);
        (await RecoveryRoute($"rooms/{scene.RoomId}/wraps?afterFileId={second}")).Answer.GetProperty("wraps").GetArrayLength().Should().Be(0);

        var row = (await AuditRows(RoomWrapsRead)).Should().ContainSingle().Subject;
        row.UserId.Should().Be(Owner.Id);
        row.Description.Should().Contain(scene.RoomId.ToString(CultureInfo.InvariantCulture)).And.Contain($"2 ({first}, {second})");
        await _filesClient.Authenticate(scene.RoomOwner);
        (await RoomHistory(scene.RoomId)).Should().NotContain(e => e.Action == RoomWrapsRead);
    }

    [Fact]
    public async Task HeaderBytesServed_AreOneEvent_WithTheRoomAndBothFiles_AndNoFileHistoryEntry()
    {
        var scene = await RecoveryRoomOfAnother();
        var first = await FileWithContent(scene, scene.RoomId, new byte[100]);
        var second = await FileWithContent(scene, scene.RoomId, new byte[100]);

        (await RoomHeaders(scene.RoomId, first, second)).Headers.Should().HaveCount(2);

        var row = (await AuditRows(HeadersRead)).Should().ContainSingle().Subject;
        row.UserId.Should().Be(Owner.Id);
        row.Description.Should().Contain(scene.RoomId.ToString(CultureInfo.InvariantCulture)).And.Contain($"2 ({first}, {second})");
        await _filesClient.Authenticate(scene.RoomOwner);
        (await FileHistoryActions(first)).Should().NotContain(HeadersRead);
        (await FileHistoryActions(second)).Should().NotContain(HeadersRead);
    }

    [Fact]
    public async Task WrapsDeleted_AreOneEvent_WithTheRoomAndBothFiles()
    {
        var scene = await RecoveryRoomOfAnother();
        var first = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);
        var second = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);
        await _filesClient.Authenticate(Owner);

        DeletedFiles((await DeleteRoomWraps(scene.RoomId, scene.RecoveryKeyId, Initializer.GetClientPassword(Owner.Password), first, second)).Answer).Should().HaveCount(2);

        var row = (await AuditRows(WrapsDeleted)).Should().ContainSingle().Subject;
        row.UserId.Should().Be(Owner.Id);
        row.Description.Should().Contain(scene.RoomId.ToString(CultureInfo.InvariantCulture)).And.Contain($"2 ({first}, {second})");
        await _filesClient.Authenticate(scene.RoomOwner);
        (await FileHistoryActions(first)).Should().NotContain(WrapsDeleted);
    }

    [Fact]
    public async Task AStoredTime_IsOneEvent_WithTheKey()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();

        (await Verified(keyId)).Status.Should().Be(200);

        var row = (await AuditRows(KeyVerified)).Should().ContainSingle().Subject;
        row.UserId.Should().Be(Owner.Id);
        row.Description.Should().Contain(keyId.ToString());
    }

    [Fact]
    public async Task CallsThatServeDeleteOrStoreNothing_RecordNothing()
    {
        var scene = await RecoveryRoomOfAnother();
        var unwrapped = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: false);
        var wrapped = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);

        (await RoomHeaders(scene.RoomId, unwrapped)).Headers.Should().BeEmpty();
        (await RoomHeaders(scene.RoomId, "{\"fileIds\":[]}")).Headers.Should().BeEmpty();
        await _filesClient.Authenticate(Owner);
        (await RecoveryRoute($"rooms/{scene.RoomId}/wraps?afterFileId={wrapped}")).Status.Should().Be(200);
        DeletedFiles((await DeleteRoomWraps(scene.RoomId, scene.RecoveryKeyId, Initializer.GetClientPassword(Owner.Password), unwrapped)).Answer).Should().BeEmpty();
        (await Verified(Guid.NewGuid())).Status.Should().Be(409);

        var outsider = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(outsider);
        (await RecoveryRoute($"rooms/{scene.RoomId}/wraps")).Status.Should().Be(403);
        (await DeleteRoomWraps(scene.RoomId, scene.RecoveryKeyId, Initializer.GetClientPassword(outsider.Password), wrapped)).Status.Should().Be(403);
        (await Verified(scene.RecoveryKeyId, AMinuteAgo())).Status.Should().Be(403);

        (await AuditRows(HeadersRead)).Should().BeEmpty();
        (await AuditRows(WrapsDeleted)).Should().BeEmpty();
        (await AuditRows(KeyVerified)).Should().BeEmpty();
        (await AuditRows(RoomWrapsRead)).Should().BeEmpty();
    }
}
