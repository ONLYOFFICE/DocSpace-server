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

namespace ASC.Files.Tests.Tests._02_Folders.Favorites;

/// <summary>
/// The <c>isFavorite</c> mark of the folders a listing (<c>GET files/{folderId}</c>) returns, of the listed folder
/// itself, of the rooms of the rooms listing (<c>GET files/rooms</c>) and of the levels of a folder path
/// (<c>GET files/folder/{folderId}/path</c>): it belongs to the calling account only, and a folder that is not a
/// favorite carries no mark at all. A listing reads the marks of its folders together with the marks of its files,
/// the rooms listing together with the pins; these cases pin what those reads have to return for each kind of entry.
/// The three endpoints are one scenario group here, the mark of a folder wherever a folder is listed, which is why
/// the class is not split by endpoint.
/// </summary>
[Trait("Category", "Folders")]
[Trait("Feature", "Favorites")]
public class FavoriteMarkInListingTests(
    AspireAppFixture fixture)
    : FavoritesTestBase(fixture)
{
    [Fact]
    public async Task ListedFolder_FavoriteOfTheOwner_IsMarkedForTheOwnerOnly()
    {
        // Arrange: a folder in a room, a favorite of the owner, and a member who reads the room
        var room = await CreateCustomRoom("Autotest Room Favorite Mark");
        var folder = await CreateFolder("Autotest Owner Favorite Folder", room.Id);
        await AddFoldersToFavorites(folder.Id);

        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        // Act
        var ownerMark = (await ListedFolder(room.Id, folder.Id)).IsFavorite;

        await _filesClient.Authenticate(member);
        var memberMark = (await ListedFolder(room.Id, folder.Id)).IsFavorite;

        // Assert
        ownerMark.Should().BeTrue();
        memberMark.Should().BeNull();
    }

    [Fact]
    public async Task CurrentFolder_FavoriteOfTheOwner_IsMarkedForTheOwnerOnly()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest Room Favorite Current");
        var folder = await CreateFolder("Autotest Owner Favorite Current", room.Id);
        await AddFoldersToFavorites(folder.Id);

        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        // Act
        var ownerMark = (await Listing(folder.Id)).Current.IsFavorite;

        await _filesClient.Authenticate(member);
        var memberMark = (await Listing(folder.Id)).Current.IsFavorite;

        // Assert
        ownerMark.Should().BeTrue();
        memberMark.Should().BeNull();
    }

    [Fact]
    public async Task ListedFolders_NotFavorites_CarryNoMark()
    {
        // Arrange: two folders, one of them a favorite
        var parent = await CreateFolder("Autotest Favorite Mark Parent", FolderType.USER, Owner);
        var favorite = await CreateFolder("Autotest Favorite Mark Yes", parent.Id);
        var plain = await CreateFolder("Autotest Favorite Mark No", parent.Id);
        await AddFoldersToFavorites(favorite.Id);

        // Act
        var favoriteMark = (await ListedFolder(parent.Id, favorite.Id)).IsFavorite;
        var plainMark = (await ListedFolder(parent.Id, plain.Id)).IsFavorite;

        // Assert: a folder that is not a favorite has no mark, as before, not false
        favoriteMark.Should().BeTrue();
        plainMark.Should().BeNull();
    }

    [Fact]
    public async Task PathEntry_FavoriteOfTheOwner_IsMarkedForTheOwnerOnly()
    {
        // Arrange: a favorite folder with a plain folder inside, so that the path has a marked and an unmarked level
        var room = await CreateCustomRoom("Autotest Room Favorite Path");
        var favorite = await CreateFolder("Autotest Owner Favorite Path", room.Id);
        var inner = await CreateFolder("Autotest Favorite Path Inner", favorite.Id);
        await AddFoldersToFavorites(favorite.Id);

        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        // Act
        var ownerPath = await Path(inner.Id);

        await _filesClient.Authenticate(member);
        var memberPath = await Path(inner.Id);

        // Assert: the path marks the levels of the whole chain at once; only the favorite level carries the mark
        ownerPath.Single(e => e.Id == favorite.Id).IsFavorite.Should().BeTrue();
        ownerPath.Single(e => e.Id == inner.Id).IsFavorite.Should().BeNull();
        ownerPath.Single(e => e.Id == room.Id).IsFavorite.Should().BeNull();
        memberPath.Single(e => e.Id == favorite.Id).IsFavorite.Should().BeNull();
    }

    [Fact]
    public async Task ListedFolderWithSubfoldersAndFiles_FavoritesOfTheOwner_ShowEachMarkToTheOwnerOnly()
    {
        // Arrange: a folder with two subfolders and two files; the owner marks the folder, one subfolder and one file
        var room = await CreateCustomRoom("Autotest Favorite Both Kinds");
        var folder = await CreateFolder("Autotest Favorite Both Kinds Folder", room.Id);
        var favoriteFolder = await CreateFolder("Autotest Favorite Both Kinds Sub Yes", folder.Id);
        var plainFolder = await CreateFolder("Autotest Favorite Both Kinds Sub No", folder.Id);
        var favoriteFile = await CreateFile("Autotest Favorite Both Kinds Yes.docx", folder.Id);
        var plainFile = await CreateFile("Autotest Favorite Both Kinds No.docx", folder.Id);
        await AddFoldersToFavorites(folder.Id, favoriteFolder.Id);
        await ToggleFavorite(favoriteFile.Id);

        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        // Act
        var seenByOwner = Marks(await Listing(folder.Id));

        await _filesClient.Authenticate(member);
        var seenByMember = Marks(await Listing(folder.Id));

        // Assert: the listed folder, its subfolders and its files, each kind by its own ids
        seenByOwner.Current.Should().BeTrue();
        seenByOwner.Folders.Should().Equal(new Dictionary<int, bool?> { [favoriteFolder.Id] = true, [plainFolder.Id] = null });
        seenByOwner.Files.Should().Equal(new Dictionary<int, bool> { [favoriteFile.Id] = true, [plainFile.Id] = false });

        seenByMember.Current.Should().BeNull();
        seenByMember.Folders.Should().Equal(new Dictionary<int, bool?> { [favoriteFolder.Id] = null, [plainFolder.Id] = null });
        seenByMember.Files.Should().Equal(new Dictionary<int, bool> { [favoriteFile.Id] = false, [plainFile.Id] = false });
    }

    [Fact]
    public async Task ListedFolderWithFilesOnly_FavoriteOfTheOwner_ShowsTheMarkOfTheFolderToTheOwnerOnly()
    {
        // Arrange: a favorite folder of the owner that holds a file and no subfolder
        var room = await CreateCustomRoom("Autotest Favorite Files Only");
        var folder = await CreateFolder("Autotest Favorite Files Only Folder", room.Id);
        await CreateFile("Autotest Favorite Files Only.docx", folder.Id);
        await AddFoldersToFavorites(folder.Id);

        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        // Act
        var ownerMark = (await Listing(folder.Id)).Current.IsFavorite;

        await _filesClient.Authenticate(member);
        var memberMark = (await Listing(folder.Id)).Current.IsFavorite;

        // Assert
        ownerMark.Should().BeTrue();
        memberMark.Should().BeNull();
    }

    [Fact]
    public async Task ListedRooms_FavoriteAndPinOfTheOwner_ShowBothMarksToTheOwnerOnly()
    {
        // Arrange: two rooms of the owner, the first a favorite and pinned, and a member of both
        var marked = await CreateCustomRoom("Autotest Favorite Room Yes");
        var plain = await CreateCustomRoom("Autotest Favorite Room No");
        await AddFoldersToFavorites(marked.Id);
        await _roomsApi.PinRoomAsync(marked.Id, TestContext.Current.CancellationToken);

        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(marked.Id, member, FileShare.Read);
        await InviteToRoom(plain.Id, member, FileShare.Read);

        // Act
        var seenByOwner = await ListedRooms();

        await _filesClient.Authenticate(member);
        var seenByMember = await ListedRooms();

        // Assert: (favorite, pinned) of each room
        seenByOwner[marked.Id].Should().Be((true, true));
        seenByOwner[plain.Id].Should().Be(((bool?)null, false));
        seenByMember[marked.Id].Should().Be(((bool?)null, false));
        seenByMember[plain.Id].Should().Be(((bool?)null, false));
    }

    private async Task<Dictionary<int, (bool? Favorite, bool Pinned)>> ListedRooms()
    {
        var listing = (await _roomsApi.GetRoomsFolderAsync(searchArea: SearchArea.Active, cancellationToken: TestContext.Current.CancellationToken)).Response;

        return listing.Folders.OfType<FolderDto>().ToDictionary(r => r.Id, r => (r.IsFavorite, r.Pinned == true));
    }

    private static (bool? Current, Dictionary<int, bool?> Folders, Dictionary<int, bool> Files) Marks(FolderContentDto listing)
    {
        return (
            listing.Current.IsFavorite,
            listing.Folders.OfType<FolderDto>().ToDictionary(f => f.Id, f => f.IsFavorite),
            listing.Files.OfType<FileDto>().ToDictionary(f => f.Id, f => ((int)(f.FileStatus ?? FileStatus.None) & (int)FileStatus.IsFavorite) != 0));
    }

    private async Task<List<FolderDto>> Path(int folderId)
    {
        var path = (await _foldersApi.GetFolderPathAsync(folderId, TestContext.Current.CancellationToken)).Response;

        return path.OfType<FolderDto>().ToList();
    }

    private async Task<FolderContentDto> Listing(int folderId)
    {
        return (await _foldersApi.GetFolderByFolderIdAsync(folderId, cancellationToken: TestContext.Current.CancellationToken)).Response;
    }

    private async Task<FolderDto> ListedFolder(int parentId, int folderId)
    {
        var listed = (await Listing(parentId)).Folders.OfType<FolderDto>().SingleOrDefault(f => f.Id == folderId);

        listed.Should().NotBeNull();

        return listed!;
    }
}
