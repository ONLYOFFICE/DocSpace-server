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
/// The rooms of the coverage summary are read in pages: ascending <c>roomId</c>, <c>count</c> rooms (1 to 100) after
/// <c>startIndex</c>, the totals over every room whatever the page. Raw HTTP: the SDK has no method for the route yet,
/// and some queries carry values a typed call cannot send.
/// </summary>
[Trait("Category", "Validation")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyCoveragePagingTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task TheSecondPage_HoldsTheLastRoom_WithTheTotalsOfTheFirst()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var roomIds = new List<int>();
        for (var i = 0; i < 3; i++)
        {
            roomIds.Add((await OwnerRoomWithFiles(keyId, files: 1, covered: 0)).RoomId);
        }

        var (_, first) = await Coverage("?startIndex=0&count=2");
        var (_, second) = await Coverage("?startIndex=2&count=2");

        first.GetProperty("rooms").EnumerateArray().Select(r => r.GetProperty("roomId").GetInt32()).Should().Equal(roomIds.Order().Take(2));
        second.GetProperty("rooms").EnumerateArray().Select(r => r.GetProperty("roomId").GetInt32()).Should().Equal(roomIds.Max());
        second.GetProperty("totalFiles").GetInt32().Should().Be(first.GetProperty("totalFiles").GetInt32()).And.Be(3);
        second.GetProperty("uncoveredFiles").GetInt32().Should().Be(first.GetProperty("uncoveredFiles").GetInt32()).And.Be(3);
    }

    [Fact]
    public async Task ACountOf100_IsAnswered_And101_Is400()
    {
        await CreateRecoveryKeyAsOwner();

        (await Coverage("?count=100")).Status.Should().Be(200);
        (await Coverage("?count=101")).Status.Should().Be(400);
    }

    [Theory]
    [InlineData("?count=0")]
    [InlineData("?count=-1")]
    [InlineData("?startIndex=-1")]
    [InlineData("?count=many")]
    public async Task AValueOutOfRange_OrNotANumber_Is400(string query)
    {
        await CreateRecoveryKeyAsOwner();

        (await Coverage(query)).Status.Should().Be(400);
    }
}
