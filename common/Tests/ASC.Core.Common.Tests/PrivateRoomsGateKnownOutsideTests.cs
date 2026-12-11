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
/// <c>PrivateRoomsGate.IsKnownOutsidePrivateRooms</c>: the entries that are shown whatever the state of the
/// end-to-end encrypted rooms app is, so that the state is not read for them. An entry the method does not
/// recognise is asked where it lies and, if it lies in a private room, the app is asked.
/// </summary>
public class PrivateRoomsGateKnownOutsideTests
{
    public static TheoryData<string, FolderType, FolderType, bool, bool> Folders => new()
    {
        { "a room that is not private", FolderType.CustomRoom, FolderType.VirtualRooms, false, true },
        { "a private room", FolderType.CustomRoom, FolderType.VirtualRooms, true, false },
        { "an archived private room", FolderType.CustomRoom, FolderType.Archive, true, false },
        { "the Rooms section itself", FolderType.VirtualRooms, FolderType.VirtualRooms, false, true },
        { "the Archive section itself", FolderType.Archive, FolderType.Archive, false, true },
        { "a folder of a room that was not given", FolderType.DEFAULT, FolderType.VirtualRooms, false, false },
        { "a folder of an archived room that was not given", FolderType.DEFAULT, FolderType.Archive, false, false },
        { "a folder of My documents", FolderType.DEFAULT, FolderType.USER, false, true },
        { "a folder of the trash", FolderType.DEFAULT, FolderType.TRASH, false, true }
    };

    [Theory]
    [MemberData(nameof(Folders))]
    public void IsKnownOutsidePrivateRooms_FolderWithoutItsRoom(string because, FolderType folderType, FolderType rootFolderType, bool settingsPrivate, bool expected)
    {
        var folder = new Folder<int>(null) { Id = 7, ParentId = 3, FolderType = folderType, RootFolderType = rootFolderType, SettingsPrivate = settingsPrivate };

        PrivateRoomsGate.IsKnownOutsidePrivateRooms(folder, null).Should().Be(expected, because);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void IsKnownOutsidePrivateRooms_FolderWithItsRoom_FollowsTheRoom(bool roomIsPrivate, bool expected)
    {
        var room = new Folder<int>(null) { Id = 2, FolderType = FolderType.CustomRoom, RootFolderType = FolderType.VirtualRooms, SettingsPrivate = roomIsPrivate };
        var folder = new Folder<int>(null) { Id = 7, ParentId = 2, FolderType = FolderType.DEFAULT, RootFolderType = FolderType.VirtualRooms };

        PrivateRoomsGate.IsKnownOutsidePrivateRooms(folder, room).Should().Be(expected);
    }

    [Fact]
    public void IsKnownOutsidePrivateRooms_FolderWithAParentThatIsNotARoom_IsNotKnown()
    {
        var notARoom = new Folder<int>(null) { Id = 3, FolderType = FolderType.DEFAULT, RootFolderType = FolderType.VirtualRooms };
        var folder = new Folder<int>(null) { Id = 7, ParentId = 3, FolderType = FolderType.DEFAULT, RootFolderType = FolderType.VirtualRooms };

        PrivateRoomsGate.IsKnownOutsidePrivateRooms(folder, notARoom).Should().BeFalse();
    }
}
