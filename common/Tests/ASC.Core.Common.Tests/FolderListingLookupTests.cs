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

namespace ASC.Core.Common.Tests;

/// <summary>
/// Three decisions a listing makes per folder without a query: where the room of a folder is looked up
/// (<c>FileSecurity.GetRoomLookupId</c>), which folder of its chain of parents is the room
/// (<c>FileStorageService.GetRoomOfListedChain</c>) and whether its favorite mark still has to be read
/// (<c>Folder.NeedsFavoriteCheck</c>).
/// </summary>
public class FolderListingLookupTests
{
    private static readonly Guid _account = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid _otherAccount = Guid.Parse("22222222-2222-2222-2222-222222222222");

    [Fact]
    public void GetRoomLookupId_StoredFolderThatIsNotARoom_IsItsParent()
    {
        var folder = new Folder<int>(null) { Id = 7, ParentId = 3, FolderType = FolderType.DEFAULT };

        FileSecurity.GetRoomLookupId(folder).Should().Be(3);
    }

    [Fact]
    public void GetRoomLookupId_Room_IsTheRoomItself()
    {
        var room = new Folder<int>(null) { Id = 7, ParentId = 3, FolderType = FolderType.CustomRoom };

        FileSecurity.GetRoomLookupId(room).Should().Be(7);
    }

    [Fact]
    public void GetRoomLookupId_FolderNotSavedYet_IsItsOwnEmptyId()
    {
        var folder = new Folder<int>(null) { Id = 0, ParentId = 3, FolderType = FolderType.DEFAULT };

        FileSecurity.GetRoomLookupId(folder).Should().Be(0);
    }

    [Fact]
    public void GetRoomLookupId_FolderWithoutAParent_IsTheFolderItself()
    {
        var folder = new Folder<int>(null) { Id = 7, ParentId = 0, FolderType = FolderType.DEFAULT };

        FileSecurity.GetRoomLookupId(folder).Should().Be(7);
    }

    [Fact]
    public void GetRoomLookupId_FolderOfAConnectedStorage_IsTheFolderItself()
    {
        var folder = new Folder<string>(null) { Id = "sbox-1-folder", ParentId = "sbox-1-parent", FolderType = FolderType.DEFAULT };

        FileSecurity.GetRoomLookupId(folder).Should().Be("sbox-1-folder");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void GetRoomOfListedChain_RootOrFolderRightUnderIt_HasNoRoom(int length)
    {
        var chain = Enumerable.Range(1, length).Select(id => new Folder<int>(null) { Id = id }).ToList();

        FileStorageService.GetRoomOfListedChain(chain).Should().BeNull();
    }

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void GetRoomOfListedChain_FolderBelowTheSecondOfTheChain_IsTheSecondFolder(int length)
    {
        var chain = Enumerable.Range(1, length).Select(id => new Folder<int>(null) { Id = id }).ToList();

        FileStorageService.GetRoomOfListedChain(chain).Should().BeSameAs(chain[1]);
    }

    [Fact]
    public void NeedsFavoriteCheck_FolderNeverLookedUp_IsTrue()
    {
        var folder = new Folder<int>(null) { Id = 7 };

        folder.NeedsFavoriteCheck(_account).Should().BeTrue();
    }

    [Fact]
    public void NeedsFavoriteCheck_NoMarkFoundForTheSameAccount_IsFalse()
    {
        var folder = new Folder<int>(null) { Id = 7, FavoriteCheckedFor = _account };

        folder.NeedsFavoriteCheck(_account).Should().BeFalse();
    }

    [Fact]
    public void NeedsFavoriteCheck_NoMarkFoundForAnotherAccount_IsTrue()
    {
        var folder = new Folder<int>(null) { Id = 7, FavoriteCheckedFor = _otherAccount };

        folder.NeedsFavoriteCheck(_account).Should().BeTrue();
    }

    [Fact]
    public void NeedsFavoriteCheck_FolderAlreadyMarked_IsFalse()
    {
        var folder = new Folder<int>(null) { Id = 7, IsFavorite = true };

        folder.NeedsFavoriteCheck(_account).Should().BeFalse();
    }
}
