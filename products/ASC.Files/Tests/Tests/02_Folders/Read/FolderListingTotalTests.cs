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
/// The <c>total</c> of a folder listing (<c>GET files/{folderId}</c>): the count of all the folders and files the
/// request matches, whatever part of them the page holds. The listing counts the files with a query of its own only
/// when the page it returns may not hold all of them, and takes the length of the list otherwise; these cases pin the
/// total and the page on both sides of that choice.
/// </summary>
[Trait("Category", "Folders")]
[Trait("Feature", "Listing")]
public class FolderListingTotalTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    /// <summary>A page of the listing: what was asked and how many folders and files it has to hold.</summary>
    public sealed record Page(int? Count, int? StartIndex, int Folders, int Files);

    // A folder with two folders and three files, the folders first. A page starts at StartIndex and holds Count
    // entries; the last comment of a row says how the listing learns the count of the files.
    private static readonly Page[] _pages =
    [
        new(null, null, 2, 3), // no page asked: the list holds every file
        new(100, 0, 2, 3),     // the page is not filled: the list holds every file
        new(6, 0, 2, 3),       // one entry more than there is
        new(5, 0, 2, 3),       // filled exactly: the files are counted
        new(4, 0, 2, 2),       // the files do not fit
        new(3, 0, 2, 1),
        new(2, 0, 2, 0),       // the folders take the whole page
        new(1, 0, 1, 0),
        new(100, 1, 1, 3),     // starts at the second folder
        new(100, 2, 0, 3),     // starts at the first file
        new(100, 3, 0, 2),     // starts at the second file: the list does not hold the first one
        new(100, 4, 0, 1),
        new(100, 5, 0, 0),     // starts past the last entry
        new(2, 3, 0, 2),
        new(1, 4, 0, 1)
    ];

    [Fact]
    public async Task Total_OnEveryPage_IsAllTheEntriesOfTheFolder()
    {
        // Arrange
        var parent = await CreateFolder("Autotest Listing Total", FolderType.USER, Owner);
        await CreateFolder("Autotest Listing Total Folder 1", parent.Id);
        await CreateFolder("Autotest Listing Total Folder 2", parent.Id);
        await CreateFile("Autotest Listing Total 1.docx", parent.Id);
        await CreateFile("Autotest Listing Total 2.docx", parent.Id);
        await CreateFile("Autotest Listing Total 3.docx", parent.Id);

        // Act
        var listed = new List<(int Total, int Folders, int Files)>();

        foreach (var page in _pages)
        {
            var listing = await Listing(parent.Id, page.Count, page.StartIndex);
            listed.Add((listing.Total, listing.Folders.Count, listing.Files.Count));
        }

        // Assert
        listed.Should().Equal(_pages.Select(p => (5, p.Folders, p.Files)));
    }

    [Fact]
    public async Task Total_FilesOfASubfolder_AreNotCounted()
    {
        // Arrange: one file next to a folder that holds three, so the folder's own counter of files is above the
        // count of the files the listing matches
        var parent = await CreateFolder("Autotest Listing Total Nested", FolderType.USER, Owner);
        var inner = await CreateFolder("Autotest Listing Total Inner", parent.Id);
        await CreateFile("Autotest Listing Total Outer.docx", parent.Id);
        await CreateFile("Autotest Listing Total Inner 1.docx", inner.Id);
        await CreateFile("Autotest Listing Total Inner 2.docx", inner.Id);
        await CreateFile("Autotest Listing Total Inner 3.docx", inner.Id);

        // Act: a page the counter says may be filled, and one it says cannot be
        var narrow = await Listing(parent.Id, 3, 0);
        var wide = await Listing(parent.Id, 100, 0);

        // Assert
        (narrow.Total, narrow.Folders.Count, narrow.Files.Count).Should().Be((2, 1, 1));
        (wide.Total, wide.Folders.Count, wide.Files.Count).Should().Be((2, 1, 1));
    }

    [Fact]
    public async Task Total_WithAFilterOfTheEntryKind_IsTheMatchingEntries()
    {
        // Arrange
        var parent = await CreateFolder("Autotest Listing Total Filter", FolderType.USER, Owner);
        await CreateFolder("Autotest Listing Total Filter Folder", parent.Id);
        await CreateFile("Autotest Listing Total Filter 1.docx", parent.Id);
        await CreateFile("Autotest Listing Total Filter 2.xlsx", parent.Id);
        await CreateFile("Autotest Listing Total Filter 3.xlsx", parent.Id);

        // Act
        var files = await Listing(parent.Id, 100, 0, FilterType.FilesOnly);
        var folders = await Listing(parent.Id, 100, 0, FilterType.FoldersOnly);
        var spreadsheets = await Listing(parent.Id, 100, 0, FilterType.SpreadsheetsOnly);
        var oneSpreadsheet = await Listing(parent.Id, 1, 0, FilterType.SpreadsheetsOnly);

        // Assert
        (files.Total, files.Folders.Count, files.Files.Count).Should().Be((3, 0, 3));
        (folders.Total, folders.Folders.Count, folders.Files.Count).Should().Be((1, 1, 0));
        (spreadsheets.Total, spreadsheets.Folders.Count, spreadsheets.Files.Count).Should().Be((2, 0, 2));
        (oneSpreadsheet.Total, oneSpreadsheet.Folders.Count, oneSpreadsheet.Files.Count).Should().Be((2, 0, 1));
    }

    [Fact]
    public async Task Total_InARoomWithAStoredOrder_IsAllTheEntriesOfTheRoom()
    {
        // Arrange: a room with indexing lists its entries in their stored order, which the list of the files is
        // joined to and their count is not
        var room = await CreateVirtualRoom("Autotest Listing Total Indexed");
        await CreateFolder("Autotest Listing Total Indexed Folder", room.Id);
        await CreateFile("Autotest Listing Total Indexed 1.docx", room.Id);
        await CreateFile("Autotest Listing Total Indexed 2.docx", room.Id);

        // Act
        var wide = await Listing(room.Id, 100, 0);
        var narrow = await Listing(room.Id, 2, 0);

        // Assert
        (wide.Total, wide.Folders.Count, wide.Files.Count).Should().Be((3, 1, 2));
        (narrow.Total, narrow.Folders.Count, narrow.Files.Count).Should().Be((3, 1, 1));
    }

    [Fact]
    public async Task Total_AFolderTheCallerIsDeniedIn_IsNeitherListedNorCounted()
    {
        // Arrange: a shared folder with two folders and a file; the reader is denied one of the folders
        await _filesClient.Authenticate(Owner);
        var parent = await CreateFolderInMy("Autotest Listing Total Shared", Owner);
        var open = await CreateFolder("Autotest Listing Total Open", parent.Id);
        var denied = await CreateFolder("Autotest Listing Total Denied", parent.Id);
        await CreateFile("Autotest Listing Total Shared.docx", parent.Id);
        var reader = await InviteContact(EmployeeType.User);
        await ShareFolder(parent.Id, reader.Id, FileShare.Read);
        await ShareFolder(denied.Id, reader.Id, FileShare.Restrict);

        // Act: a page that holds every folder, one the folders fill, and one that starts past them; the last two
        // also without subfolders, where the count of the folders is the shortcut query
        await _filesClient.Authenticate(reader);
        var whole = await Listing(parent.Id, null, null);
        var filled = await Listing(parent.Id, 1, 0);
        var past = await Listing(parent.Id, 100, 1);
        var filledFlat = await Listing(parent.Id, 1, 0, withSubFolders: false);
        var pastFlat = await Listing(parent.Id, 100, 1, withSubFolders: false);

        // Assert
        whole.Folders.OfType<FolderDto>().Select(f => f.Id).Should().Equal(open.Id);
        (whole.Total, whole.Folders.Count, whole.Files.Count).Should().Be((2, 1, 1));
        (filled.Total, filled.Folders.Count, filled.Files.Count).Should().Be((2, 1, 0));
        (past.Total, past.Folders.Count, past.Files.Count).Should().Be((2, 0, 1));
        (filledFlat.Total, filledFlat.Folders.Count, filledFlat.Files.Count).Should().Be((2, 1, 0));
        (pastFlat.Total, pastFlat.Folders.Count, pastFlat.Files.Count).Should().Be((2, 0, 1));
    }

    private async Task ShareFolder(int folderId, Guid userId, FileShare access)
    {
        var request = new SecurityInfoSimpleRequestDto { Share = [new FileShareParams { ShareTo = userId, Access = access }] };

        await _sharingApi.SetFolderSecurityInfoAsync(folderId, request, TestContext.Current.CancellationToken);
    }

    private async Task<FolderContentDto> Listing(int folderId, int? count, int? startIndex, FilterType? filterType = null, bool? withSubFolders = null)
    {
        return (await _foldersApi.GetFolderByFolderIdAsync(folderId, filterType: filterType, withSubFolders: withSubFolders, count: count, startIndex: startIndex,
            cancellationToken: TestContext.Current.CancellationToken)).Response;
    }
}
