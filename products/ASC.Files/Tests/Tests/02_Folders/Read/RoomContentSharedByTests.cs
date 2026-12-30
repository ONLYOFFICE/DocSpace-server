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

namespace ASC.Files.Tests.Tests._02_Folders.Read;

/// <summary>
/// Who shared an entry, as a listing of a room says it. The room itself was given to the member, its files and folders
/// were not, so none of them names a sharer, whichever of them the listing checks first.
/// </summary>
[Trait("Category", "Folders")]
public class RoomContentSharedByTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task Listing_RoomGivenToTheMember_NoEntryOfItNamesASharer()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Room Content Shared By");

        for (var i = 0; i < 3; i++)
        {
            await CreateFile($"Autotest Shared By {i}.docx", room.Id);
            await CreateFolder($"Autotest Shared By {i}", room.Id);
        }

        var member = await InviteContact(EmployeeType.User);
        await _roomsApi.SetRoomSecurityAsync(room.Id, new RoomInvitationRequest { Invitations = [new RoomInvitation { Id = member.Id, Access = FileShare.Read }] }, TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(member);

        // Act
        var listing = (await _foldersApi.GetFolderByFolderIdAsync(room.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        var files = listing.Files.OfType<FileDto>().ToList();
        var folders = listing.Folders.OfType<FolderDto>().ToList();
        files.Should().HaveCount(3);
        folders.Should().HaveCount(3);
        files.Should().OnlyContain(f => f.SharedBy == null);
        folders.Should().OnlyContain(f => f.SharedBy == null);
    }
}
