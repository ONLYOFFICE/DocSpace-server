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

namespace ASC.Files.Tests.Tests._03_Rooms.NewItems;

/// <summary>
/// The "new" counts of the sections of the start page (<c>GET files/@root</c>). The Rooms and Forms sections count
/// from the same marks under the rooms root, which one read answers for the two, so each has to show its own rooms only,
/// and a file deep in a room once. My documents shows the count of the mark of the section itself.
/// </summary>
[Trait("Category", "Rooms")]
public class RootSectionsNewCountTests(
    AspireAppFixture fixture)
    : RoomNewItemsTestBase(fixture)
{
    [Fact]
    public async Task GetRootFolders_NewFilesInACustomAndAFormRoom_CountsEachInItsOwnSection()
    {
        // Arrange
        var custom = await CreateCustomRoom("Autotest Root New Custom");
        var form = await CreateFillingFormsRoom("Autotest Root New Form");
        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(custom.Id, member, FileShare.Read);
        await InviteToRoom(form.Id, member, FileShare.ContentCreator);

        await _filesClient.Authenticate(member);
        await VisitRoom(custom.Id);
        await VisitRoom(form.Id);

        await _filesClient.Authenticate(Owner);
        await CreateFile("root-new-1.docx", custom.Id);
        await CreateFile("root-new-2.docx", custom.Id);
        await CreateFile("root-new-3.pdf", form.Id);

        // Act
        await _filesClient.Authenticate(member);
        var (rooms, forms) = await SectionCounts(until: counts => counts is { Rooms: 2, Forms: 1 });

        // Assert
        rooms.Should().Be(2);
        forms.Should().Be(1);
    }

    [Fact]
    public async Task GetFolder_NewFilesOnThreeLevelsOfARoom_CountsEachOnceInTheSectionTheRoomAndTheFolder()
    {
        // Arrange
        var (room, member) = await CreateRoomWithVisitor("Autotest Root New Nested", FileShare.Read);
        var folder = await CreateFolder("Autotest New Nested", room.Id);
        var inner = await CreateFolder("Autotest New Nested Inner", folder.Id);
        await CreateFile("nested-new-1.docx", room.Id);
        await CreateFile("nested-new-2.docx", folder.Id);
        await CreateFile("nested-new-3.docx", inner.Id);

        // Act
        await _filesClient.Authenticate(member);
        var (rooms, _) = await SectionCounts(until: counts => counts.Rooms == 3);
        var listing = (await _foldersApi.GetFolderByFolderIdAsync(room.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        rooms.Should().Be(3);
        listing.Current.New.Should().Be(3);
        listing.Folders.OfType<FolderDto>().Single(f => f.Id == folder.Id).New.Should().Be(2);
    }

    [Fact]
    public async Task GetRootFolders_FilesCreatedByAnotherAccountInMyDocuments_CountInTheSectionOfItsOwner()
    {
        // Arrange - a folder of the owner's My documents that another account may write to
        var folder = await CreateFolderInMy("Autotest Root New My", Owner);
        var writer = await InviteMember(EmployeeType.User);
        await _sharingApi.SetFolderSecurityInfoAsync(
            folder.Id,
            new SecurityInfoSimpleRequestDto { Share = [new FileShareParams { ShareTo = writer.Id, Access = FileShare.ReadWrite }] },
            TestContext.Current.CancellationToken);

        await _filesClient.Authenticate(writer);
        await CreateFile("root-new-my-1.docx", folder.Id);
        await CreateFile("root-new-my-2.docx", folder.Id);

        // Act
        await _filesClient.Authenticate(Owner);
        var my = await SectionCount(FolderType.USER, until: count => count == 2);

        // Assert
        my.Should().Be(2);
    }

    /// <summary>The count on one section folder, polled: the marks are written asynchronously.</summary>
    private async Task<int> SectionCount(FolderType section, Func<int, bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);

        while (true)
        {
            var sections = (await _foldersApi.GetRootFoldersAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;
            var count = sections.Single(s => s.Current.RootFolderType == section).Current.New;

            if (until(count) || DateTime.UtcNow >= deadline)
            {
                return count;
            }

            await Task.Delay(300, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>The counts on the two section folders, polled: the marks are written asynchronously.</summary>
    private async Task<(int Rooms, int Forms)> SectionCounts(Func<(int Rooms, int Forms), bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);

        while (true)
        {
            var sections = (await _foldersApi.GetRootFoldersAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;
            var counts = (
                sections.Single(s => s.Current.RootFolderType == FolderType.VirtualRooms).Current.New,
                sections.Single(s => s.Current.RootFolderType == FolderType.Forms).Current.New);

            if (until(counts) || DateTime.UtcNow >= deadline)
            {
                return counts;
            }

            await Task.Delay(300, TestContext.Current.CancellationToken);
        }
    }
}
