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
/// A folder listing (<c>GET files/{folderId}</c>) that asks for the stored order of the entries
/// (<c>sortBy=CustomOrder</c>). Only the entries of a room with indexing have a stored order. The lists of the
/// listing are joined to it and the total is not, so a folder without one answered with empty lists next to a total
/// that counted every entry, and the sort was remembered for the listings that name none. These cases pin both
/// sides: a folder without a stored order is listed by title, a room with indexing in its stored order.
/// </summary>
[Trait("Category", "Folders")]
[Trait("Feature", "Listing")]
public class FolderListingStoredOrderSortTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    private const string StoredOrder = "CustomOrder";

    // The order the entries are created in: it differs from the order by title and from its reverse.
    private static readonly string[] _created = ["B", "A", "C"];
    private static readonly string[] _byTitle = ["A", "B", "C"];

    [Fact]
    public async Task SortByStoredOrder_InAFolderOfMyDocuments_ListsEveryEntryByTitle()
    {
        // Arrange
        var parent = await CreateFolder("Autotest Stored Order My", FolderType.USER, Owner);
        await CreateFolders("Autotest Stored Order My Folder", parent.Id);
        await CreateFiles("Autotest Stored Order My File", parent.Id);

        // Act
        var ascending = await Listing(parent.Id, StoredOrder, SortOrder.Ascending);
        var descending = await Listing(parent.Id, StoredOrder, SortOrder.Descending);

        // Assert
        ascending.Total.Should().Be(6);
        FolderTitles(ascending).Should().Equal(Titles("Autotest Stored Order My Folder", _byTitle));
        FileTitles(ascending).Should().Equal(Titles("Autotest Stored Order My File", _byTitle, ".docx"));

        descending.Total.Should().Be(6);
        FolderTitles(descending).Should().Equal(Titles("Autotest Stored Order My Folder", _byTitle.Reverse()));
        FileTitles(descending).Should().Equal(Titles("Autotest Stored Order My File", _byTitle.Reverse(), ".docx"));
    }

    [Fact]
    public async Task SortByStoredOrder_InARoomWithoutIndexing_ListsEveryEntryByTitle()
    {
        // Arrange
        var room = await CreateVirtualRoom("Autotest Stored Order Plain Room", indexing: false);
        await CreateFiles("Autotest Stored Order Plain", room.Id);

        // Act
        var listing = await Listing(room.Id, StoredOrder, SortOrder.Ascending);

        // Assert
        listing.Total.Should().Be(3);
        FileTitles(listing).Should().Equal(Titles("Autotest Stored Order Plain", _byTitle, ".docx"));
    }

    [Fact]
    public async Task SortByStoredOrder_InARoomWithIndexing_ListsTheFilesInTheirStoredOrder()
    {
        // Arrange: an entry of a room with indexing takes the next index of its folder when it is created
        var room = await CreateVirtualRoom("Autotest Stored Order Indexed Room");
        await CreateFiles("Autotest Stored Order Indexed", room.Id);

        // Act
        var listing = await Listing(room.Id, StoredOrder, SortOrder.Ascending);

        // Assert
        listing.Total.Should().Be(3);
        FileTitles(listing).Should().Equal(Titles("Autotest Stored Order Indexed", _created, ".docx"));
    }

    [Fact]
    public async Task SortByStoredOrder_InAnArchivedRoomWithIndexing_ListsTheFilesInTheirStoredOrder()
    {
        // Arrange: an archived room keeps its indexing and the order of its entries; the listing of the archive is
        // not given the room, so the room is looked up for the room itself and for a folder inside it
        var room = await CreateVirtualRoom("Autotest Stored Order Archived Room");
        var inner = await CreateFolder("Autotest Stored Order Archived Folder", room.Id);
        await CreateFiles("Autotest Stored Order Archived", room.Id);
        await CreateFiles("Autotest Stored Order Archived Inner", inner.Id);
        await ArchiveRoom(room.Id);

        // Act
        var ofRoom = await Listing(room.Id, StoredOrder, SortOrder.Ascending);
        var ofFolder = await Listing(inner.Id, StoredOrder, SortOrder.Ascending);

        // Assert
        ofRoom.Total.Should().Be(4);
        FileTitles(ofRoom).Should().Equal(Titles("Autotest Stored Order Archived", _created, ".docx"));
        ofFolder.Total.Should().Be(3);
        FileTitles(ofFolder).Should().Equal(Titles("Autotest Stored Order Archived Inner", _created, ".docx"));
    }

    [Fact]
    public async Task SortByStoredOrder_InAnArchivedRoomWithoutIndexing_ListsEveryEntryByTitle()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest Stored Order Archived Plain Room");
        await CreateFiles("Autotest Stored Order Archived Plain", room.Id);
        await ArchiveRoom(room.Id);

        // Act
        var listing = await Listing(room.Id, StoredOrder, SortOrder.Ascending);

        // Assert
        listing.Total.Should().Be(3);
        FileTitles(listing).Should().Equal(Titles("Autotest Stored Order Archived Plain", _byTitle, ".docx"));
    }

    [Fact]
    public async Task SortByStoredOrder_InTheTrash_ListsEveryEntryByTitle()
    {
        // Arrange: an entry loses its stored order when it is moved to the trash, and a folder of My documents never
        // had one
        foreach (var title in Titles("Autotest Stored Order Trash", _created))
        {
            var folder = await CreateFolderInMy(title, Owner);
            var operation = (await _foldersApi.DeleteFolderAsync(folder.Id, new DeleteFolderRequest(deleteAfter: false, immediately: false), TestContext.Current.CancellationToken)).Response;
            await WaitLongOperation(StartedOperation(operation)?.Id);
        }

        var trashId = await GetTrashFolderIdAsync(Owner);

        // Act
        var listing = await Listing(trashId, StoredOrder, SortOrder.Ascending);

        // Assert
        listing.Total.Should().Be(3);
        FolderTitles(listing).Should().Equal(Titles("Autotest Stored Order Trash", _byTitle));
    }

    [Fact]
    public async Task SortByStoredOrder_IsNotRememberedAsTheSortOfLaterListings()
    {
        // Arrange: the sort a listing names is remembered for the listings that name none
        var parent = await CreateFolder("Autotest Stored Order Remembered", FolderType.USER, Owner);
        await CreateFiles("Autotest Stored Order Remembered", parent.Id);
        await Listing(parent.Id, "AZ", SortOrder.Ascending);

        // Act: descending, so a remembered direction shows in the order of the later listing as well
        await Listing(parent.Id, StoredOrder, SortOrder.Descending);
        var later = await Listing(parent.Id);

        // Assert
        later.Total.Should().Be(3);
        FileTitles(later).Should().Equal(Titles("Autotest Stored Order Remembered", _byTitle, ".docx"));
    }

    private async Task CreateFolders(string prefix, int parentId)
    {
        foreach (var title in Titles(prefix, _created))
        {
            await CreateFolder(title, parentId);
        }
    }

    private async Task CreateFiles(string prefix, int parentId)
    {
        foreach (var title in Titles(prefix, _created, ".docx"))
        {
            await CreateFile(title, parentId);
        }
    }

    private async Task<FolderContentDto> Listing(int folderId, string? sortBy = null, SortOrder? sortOrder = null)
    {
        return (await _foldersApi.GetFolderByFolderIdAsync(folderId, sortBy: sortBy, sortOrder: sortOrder, cancellationToken: TestContext.Current.CancellationToken)).Response;
    }

    private static IEnumerable<string> Titles(string prefix, IEnumerable<string> suffixes, string extension = "")
    {
        return suffixes.Select(suffix => $"{prefix} {suffix}{extension}");
    }

    private static IEnumerable<string> FolderTitles(FolderContentDto listing)
    {
        return listing.Folders.OfType<FolderDto>().Select(folder => folder.Title);
    }

    private static IEnumerable<string> FileTitles(FolderContentDto listing)
    {
        return listing.Files.OfType<FileDto>().Select(file => file.Title);
    }
}
