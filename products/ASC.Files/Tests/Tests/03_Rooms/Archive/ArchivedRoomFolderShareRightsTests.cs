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

namespace ASC.Files.Tests.Tests._03_Rooms.Archive;

/// <summary>
/// The share rights a listed folder of an archived room offers (<c>availableShareRights</c>). They come from the type of
/// its room, which the server finds among the parents of the folder: a folder whose room is not found offers none.
/// The folder sits below the top level of the room, so its parent is not the room itself. A custom room offers its
/// files and folders an external link, which is what the case looks for.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "Archive")]
public class ArchivedRoomFolderShareRightsTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task ListedFolder_BelowTheTopLevelOfAnArchivedRoom_OffersTheShareRightsOfItsRoom()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest Room Archived Share Rights");
        var parent = await CreateFolder("Autotest Archived Share Rights Parent", room.Id);
        var nested = await CreateFolder("Autotest Archived Share Rights Folder", parent.Id);
        await ArchiveRoom(room.Id);

        // Act
        var listing = (await _foldersApi.GetFolderByFolderIdAsync(parent.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;
        var listed = listing.Folders.OfType<FolderDto>().SingleOrDefault(f => f.Id == nested.Id);

        // Assert
        listed.Should().NotBeNull();
        listed!.AvailableShareRights.Should().NotBeNull();
        listed.AvailableShareRights.ExternalLink.Should().NotBeNullOrEmpty();
    }
}
