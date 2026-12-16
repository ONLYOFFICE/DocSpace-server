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
/// <c>getRecoveryFiles</c> serves the files to recover with a wrap in pages: ascending ids after <c>afterFileId</c>,
/// <c>count</c> from 1 to 1000.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryFilesPagingTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task TheFilesComeInPages_AndAFileRecoveredBetweenThem_DoesNotShiftTheNext()
    {
        var scene = await RecoveryRoomOfAnother();
        var ids = new List<int>();
        for (var i = 0; i < 3; i++)
        {
            ids.Add(await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true));
        }

        await _filesClient.Authenticate(Owner);
        var first = await RecoveryFiles(scene.Member.Id, scene.RoomId, "?count=2");
        first.FileIds.Should().Equal(ids[0], ids[1]);
        first.HasMore.Should().BeTrue();

        await _filesClient.Authenticate(scene.Member);
        (await WriteFileKeys(ids[0], (scene.Member.Id, scene.MemberKeyId, "member-key"))).Status.Should().Be(200);

        await _filesClient.Authenticate(Owner);
        var second = await RecoveryFiles(scene.Member.Id, scene.RoomId, $"?afterFileId={ids[1]}&count=2");
        second.FileIds.Should().Equal(ids[2]);
        second.HasMore.Should().BeFalse();
        (await RecoveryFiles(scene.Member.Id, scene.RoomId)).FileIds.Should().Equal(ids[1], ids[2]);
    }

    [Theory]
    [InlineData("?count=1000", 200)]
    [InlineData("?count=1001", 400)]
    [InlineData("?count=0", 400)]
    [InlineData("?count=-1", 400)]
    [InlineData("?afterFileId=-1", 400)]
    public async Task TheFilesPage_IsFromOneToAThousand(string query, int status)
    {
        var scene = await RecoveryRoomOfAnother();

        await _filesClient.Authenticate(Owner);
        (await RecoveryFiles(scene.Member.Id, scene.RoomId, query)).Status.Should().Be(status);
    }
}
