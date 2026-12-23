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
/// <c>getRecoveryWraps</c> hands out the wraps for the recovery key of the named files of a room that need recovery for
/// the user, at most 200 different ids.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryWrapsTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task TwoFilesToRecover_AreServedWithTheirWraps_AnIdNamedTwiceOnce()
    {
        var scene = await RecoveryRoomOfAnother();
        var (firstWrap, secondWrap) = (Wrap(scene.RoomOwner.Id), Wrap(scene.RoomOwner.Id));
        var first = await FileWithWrap(scene, scene.RoomId, firstWrap);
        var second = await FileWithWrap(scene, scene.RoomId, secondWrap);

        await _filesClient.Authenticate(Owner);
        var (status, wraps) = await RecoveryWraps(scene.Member.Id, scene.RoomId, second, first, second);

        status.Should().Be(200);
        wraps.Should().Equal((first, firstWrap), (second, secondWrap));
    }

    [Fact]
    public async Task AFileOfAnotherRoom_IsNotServed()
    {
        var scene = await RecoveryRoomOfAnother();
        var held = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);
        var unwrapped = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: false);
        var otherRoomId = (await CreatePrivateRoom("Autotest Other " + Guid.NewGuid().ToString("N")[..6], RoomType.CustomRoom)).Id;
        await InviteToRoom(otherRoomId, scene.Member, FileShare.ContentCreator);
        var ofAnotherRoom = await FileToRecover(scene, otherRoomId, memberKeyId: null, wrapped: true);

        await _filesClient.Authenticate(Owner);
        (await RecoveryWraps(scene.Member.Id, otherRoomId, ofAnotherRoom)).Wraps.Should().ContainSingle("the file is to recover in its own room");
        var (status, wraps) = await RecoveryWraps(scene.Member.Id, scene.RoomId, ofAnotherRoom, held, unwrapped);

        status.Should().Be(200);
        wraps.Should().BeEmpty();
    }

    [Fact]
    public async Task TwoHundredDifferentIds_AreTaken_AndTwoHundredAndOne400()
    {
        var scene = await RecoveryRoomOfAnother();
        var ids = Enumerable.Range(int.MaxValue - 1000, 201).ToList();

        await _filesClient.Authenticate(Owner);
        (await RecoveryWraps(scene.Member.Id, scene.RoomId, ids[..200])).Status.Should().Be(200);
        (await RecoveryWraps(scene.Member.Id, scene.RoomId, [.. ids[..200], ids[0]])).Status.Should().Be(200, "an id named twice counts once");
        (await RecoveryWraps(scene.Member.Id, scene.RoomId, ids)).Status.Should().Be(400);
    }

    [Theory]
    [InlineData("""{"fileIds":[]}""", 200)]
    [InlineData("{}", 400)]
    [InlineData("""{"fileIds":["x"]}""", 400)]
    public async Task AnEmptyList_IsAnEmptyAnswer_AndNoListOrAnIdNotANumber400(string json, int status)
    {
        var scene = await RecoveryRoomOfAnother();

        await _filesClient.Authenticate(Owner);
        var answer = await RecoveryWraps(scene.Member.Id, scene.RoomId, json);

        answer.Status.Should().Be(status);
        answer.Wraps.Should().BeEmpty();
    }

    [Fact]
    public async Task AnEventThatCannotBeSaved_Is500_AndHandsNoWrapOut()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        await _filesClient.Authenticate(Owner);

        await WhileEventsCannotBeSaved(5179, async () =>
        {
            var (status, wraps) = await RecoveryWraps(scene.Member.Id, scene.RoomId, fileId);

            status.Should().Be(500);
            wraps.Should().BeEmpty();
        });

        (await RecoveryWraps(scene.Member.Id, scene.RoomId, fileId)).Wraps.Should().ContainSingle();
    }

    [Fact]
    public async Task Anonymous_Gets401()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        await _filesClient.Authenticate(null);

        (await RecoveryWraps(scene.Member.Id, scene.RoomId, fileId)).Status.Should().Be(401);
    }
}
