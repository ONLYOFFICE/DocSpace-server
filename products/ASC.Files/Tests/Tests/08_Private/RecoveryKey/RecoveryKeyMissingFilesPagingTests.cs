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
/// The report of files without a wrap for the recovery key is read in pages after a file id: ascending ids, at most
/// <c>count</c> (1 to 1000, by default 1000), <c>hasMore</c> while a greater id is left. Raw HTTP: the SDK has no method
/// for the route yet, and some queries carry values a typed call cannot send.
/// </summary>
[Trait("Category", "Validation")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyMissingFilesPagingTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task ThreeFiles_AreReadInTwoPages()
    {
        var (roomId, fileIds, _, _) = await RoomWithKeyedFiles(3);
        var ids = fileIds.Order().ToList();

        var first = await Missing(roomId, "?count=2");
        var second = await Missing(roomId, $"?count=2&afterFileId={first.FileIds[^1]}");

        first.Should().BeEquivalentTo(new MissingPage(200, ids[..2], true));
        second.Should().BeEquivalentTo(new MissingPage(200, ids[2..], false));
    }

    [Fact]
    public async Task FilesCoveredBetweenThePages_DoNotMoveTheThirdOut()
    {
        var (roomId, fileIds, keyId, creator) = await RoomWithKeyedFiles(3);
        var first = await Missing(roomId, "?count=2");
        foreach (var fileId in first.FileIds)
        {
            (await WriteFileKeys(fileId, (keyId, Wrap(creator.Id)))).Status.Should().Be(200);
        }

        var second = await Missing(roomId, $"?count=2&afterFileId={first.FileIds[^1]}");

        second.FileIds.Should().Equal(fileIds.Max());
    }

    [Fact]
    public async Task ACountOf1000_IsAnswered_And1001_Is400()
    {
        var (roomId, fileIds, _, _) = await RoomWithKeyedFiles(1);

        (await Missing(roomId, "?count=1000")).Should().BeEquivalentTo(new MissingPage(200, fileIds, false));
        (await Missing(roomId, "?count=1001")).Status.Should().Be(400);
    }

    [Theory]
    [InlineData("?count=0")]
    [InlineData("?count=-1")]
    [InlineData("?afterFileId=-1")]
    [InlineData("?count=many")]
    [InlineData("?afterFileId=last")]
    public async Task AValueOutOfRange_OrNotANumber_Is400(string query)
    {
        var (roomId, _, _, _) = await RoomWithKeyedFiles(1);

        (await Missing(roomId, query)).Status.Should().Be(400);
    }

    [Fact]
    public async Task NoParameters_StartAtTheSmallestId()
    {
        var (roomId, fileIds, _, _) = await RoomWithKeyedFiles(3);

        (await Missing(roomId)).Should().BeEquivalentTo(new MissingPage(200, fileIds.Order().ToList(), false));
    }
}
