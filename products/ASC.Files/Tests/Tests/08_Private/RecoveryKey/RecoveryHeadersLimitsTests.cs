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
/// <c>fileIds</c> of <c>POST privacyroom/recoveryKey/rooms/{roomId}/headers</c> holds from 0 to 50 numeric ids, an id
/// named twice counting once. More than 50 different ids, an id that is not a number, or no <c>fileIds</c> answer 400 and
/// serve nothing; an empty list answers an empty list.
/// </summary>
[Trait("Category", "Validation")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryHeadersLimitsTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const int HeadersRead = 5183;

    /// <summary>The wrapped file followed by ids no file has, <paramref name="count"/> different ids in all.</summary>
    private static List<int> IdsWith(int fileId, int count) => [fileId, .. Enumerable.Range(int.MaxValue - count + 2, count - 1)];

    [Fact]
    public async Task FiftyIds_AreTaken_AndFiftyOne_Are400_AndServeNothing()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileWithContent(scene, scene.RoomId, new byte[100]);

        var (status, headers) = await RoomHeaders(scene.RoomId, IdsWith(fileId, 50));
        status.Should().Be(200);
        headers.Select(h => h.FileId).Should().Equal(fileId);
        (await AuditRows(HeadersRead)).Should().ContainSingle();

        (await RoomHeaders(scene.RoomId, IdsWith(fileId, 51))).Status.Should().Be(400);
        (await AuditRows(HeadersRead)).Should().ContainSingle();
    }

    [Fact]
    public async Task AnIdNamedTwice_CountsOnce()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileWithContent(scene, scene.RoomId, new byte[100]);

        var (status, headers) = await RoomHeaders(scene.RoomId, [.. IdsWith(fileId, 50), fileId]);

        status.Should().Be(200);
        headers.Select(h => h.FileId).Should().Equal(fileId);
    }

    [Fact]
    public async Task AnEmptyList_IsAnEmptyAnswer_AndNoList_OrAWord_Is400()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileWithContent(scene, scene.RoomId, new byte[100]);

        var (status, headers) = await RoomHeaders(scene.RoomId, "{\"fileIds\":[]}");
        status.Should().Be(200);
        headers.Should().BeEmpty();

        (await RoomHeaders(scene.RoomId, "{}")).Status.Should().Be(400);
        (await RoomHeaders(scene.RoomId, $"{{\"fileIds\":[{fileId},\"abc\"]}}")).Status.Should().Be(400);
        (await AuditRows(HeadersRead)).Should().BeEmpty();
    }
}
