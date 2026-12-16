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
/// The list of <c>setRecoveryAccess</c> holds 0 to 200 items, each file named once; otherwise the whole call answers 400
/// and stores nothing.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryWriteLimitsTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task TwoHundredItems_AreAnswered_AndTwoHundredAndOne400StoringNothing()
    {
        var scene = await RecoveryRoomOfAnother();
        var real = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        var items = Enumerable.Range(int.MaxValue - 1000, 200).Select(id => (id, scene.MemberKeyId, "x")).ToList();

        await _filesClient.Authenticate(Owner);
        var (status, answered) = await RecoveryWrite(scene.Member.Id, scene.RoomId, items);
        status.Should().Be(200);
        answered.Should().HaveCount(200).And.OnlyContain(i => i.Error == 404);

        (await RecoveryWrite(scene.Member.Id, scene.RoomId, [(real, scene.MemberKeyId, "x"), .. items])).Status.Should().Be(400);
        (await RecoveryFiles(scene.Member.Id, scene.RoomId)).FileIds.Should().Equal(real);
    }

    [Theory]
    [InlineData("[]", 200)]
    [InlineData("", 400)]
    [InlineData("""[{"fileId":"x","publicKeyId":"3f6e2b1a-8c4d-4e5f-9a7b-1c2d3e4f5a6b","privateKeyEnc":"k"}]""", 400)]
    public async Task AnEmptyList_IsAnEmptyAnswer_AndAnEmptyBodyOrAnIdNotANumber400(string json, int status)
    {
        var scene = await RecoveryRoomOfAnother();

        await _filesClient.Authenticate(Owner);
        var answer = await RecoveryWrite(scene.Member.Id, scene.RoomId, json);

        answer.Status.Should().Be(status);
        answer.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task AFileNamedTwice_Is400_StoringNothing()
    {
        var scene = await RecoveryRoomOfAnother();
        var real = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);

        await _filesClient.Authenticate(Owner);
        (await RecoveryWrite(scene.Member.Id, scene.RoomId, (real, scene.MemberKeyId, "a"), (real, scene.MemberKeyId, "b"))).Status.Should().Be(400);
        (await RecoveryFiles(scene.Member.Id, scene.RoomId)).FileIds.Should().Equal(real);
    }
}
