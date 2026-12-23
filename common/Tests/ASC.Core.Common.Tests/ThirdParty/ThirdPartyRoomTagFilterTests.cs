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
namespace ASC.Core.Common.Tests.ThirdParty;

/// <summary>
/// The count behind <c>matchAllTags</c> that <c>ThirdPartyFolderDao</c> and <c>ThirdPartyProviderDao</c> share: a pair is a room and the name of one of its tags among the named ones.
/// </summary>
public class ThirdPartyRoomTagFilterTests
{
    [Fact]
    public async Task WithAllTags_KeepsOnlyTheRoomsThatCarryEveryTag_EachOnce()
    {
        var rooms = await FilterAsync([("both", "red"), ("one", "red"), ("both", "blue")], ["red", "blue"]);

        rooms.Should().Equal("both");
    }

    [Fact]
    public async Task WithAllTags_NameRepeatedInTheRequest_CountsOnce()
    {
        var rooms = await FilterAsync([("one", "red")], ["red", "red"]);

        rooms.Should().Equal("one");
    }

    [Fact]
    public async Task WithAllTags_NameRepeatedOnTheRoom_CountsOnce()
    {
        var rooms = await FilterAsync([("one", "red"), ("one", "red")], ["red", "blue"]);

        rooms.Should().BeEmpty();
    }

    private static async Task<List<string>> FilterAsync((string Room, string Tag)[] pairs, string[] tags)
    {
        var source = pairs.Select(p => (Room: new Folder<string>(null!) { Id = p.Room }, p.Tag)).ToAsyncEnumerable();

        return await BaseFolderDao.WithAllTags(source, tags).Select(r => r.Id).ToListAsync(TestContext.Current.CancellationToken);
    }
}
