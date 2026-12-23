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
/// An archived private room is served by the recovery routes of its members and by those of the wraps of a room as one in
/// Rooms; a member is not added to it (<see cref="RecoveryRoomRoutesAccessTests"/>).
/// </summary>
[Trait("Category", "Functional")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryArchivedRoomTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task AMember_GetsTheirAccessBack()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        await ArchiveRoomAndWait(scene.RoomId);

        await _filesClient.Authenticate(Owner);
        (await RecoveryFiles(scene.Member.Id, scene.RoomId)).FileIds.Should().Equal(fileId);
        (await RecoveryWraps(scene.Member.Id, scene.RoomId, fileId)).Wraps.Should().ContainSingle().Which.FileId.Should().Be(fileId);
        (await RecoveryWrite(scene.Member.Id, scene.RoomId, (fileId, scene.MemberKeyId, "restored"))).Items.Should().Equal((fileId, null));

        (await RecoveryRooms(scene.Member.Id)).Rooms.Should().BeEmpty();
        await _filesClient.Authenticate(scene.Member);
        (await OwnFileKeyPairs(fileId)).Should().Equal((scene.MemberKeyId, "restored"));
    }

    [Fact]
    public async Task ItsWraps_AreReadAndDeleted_AndTheKeyCanThenBeReplaced()
    {
        var scene = await RecoveryRoomOfAnother();
        var content = Enumerable.Range(0, 100).Select(i => (byte)i).ToArray();
        var fileId = await FileWithContent(scene, scene.RoomId, content);
        await ArchiveRoomAndWait(scene.RoomId);

        var (_, headers) = await RoomHeaders(scene.RoomId, fileId);
        headers.Should().ContainSingle().Which.Header.Should().Equal(content);
        var (status, wraps) = await RecoveryRoute($"rooms/{scene.RoomId}/wraps");
        status.Should().Be(200);
        wraps.GetProperty("wraps").EnumerateArray().Select(w => w.GetProperty("fileId").GetInt32()).Should().Equal(fileId);

        var (deletedStatus, deleted) = await DeleteRoomWraps(scene.RoomId, scene.RecoveryKeyId, Initializer.GetClientPassword(Owner.Password), fileId);
        deletedStatus.Should().Be(200);
        DeletedFiles(deleted).Should().Equal(fileId);
        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(200);
        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(200, "no wrap of the first key is left");
    }
}
