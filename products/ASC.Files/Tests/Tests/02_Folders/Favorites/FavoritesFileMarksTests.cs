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
/// The marks the Favorites section (<c>GET files/@favorites</c>) shows on its files, by the account that asks: the
/// section holds the favorites of that account only, and names the account that locked one of them to every other
/// account (the section does not show the lock flag itself). The section reads the marks of its files with the read a
/// folder listing uses; this case pins whose marks that read returns here.
/// </summary>
[Trait("Category", "Folders")]
[Trait("Feature", "Favorites")]
public class FavoritesFileMarksTests(
    AspireAppFixture fixture)
    : FavoritesTestBase(fixture)
{
    private const int FavoriteFlag = (int)FileStatus.IsFavorite;

    [Fact]
    public async Task FavoriteFiles_OfTwoAccountsOneOfThemLocked_ShowEachAccountItsOwnFavoritesAndNameTheLockerToTheOther()
    {
        // Arrange: both accounts make the shared file a favorite and the owner locks it; the owner alone makes the
        // other file a favorite
        var room = await CreateCustomRoom("Autotest Favorites Marks");
        var ofBoth = await CreateFile("Autotest Favorites Marks Both.docx", room.Id);
        var ofOwner = await CreateFile("Autotest Favorites Marks Owner.docx", room.Id);

        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        await _filesApi.LockFileAsync(ofBoth.Id, new LockFileRequest(true), TestContext.Current.CancellationToken);
        await ToggleFavorite(ofBoth.Id);
        await ToggleFavorite(ofOwner.Id);

        await _filesClient.Authenticate(member);
        await ToggleFavorite(ofBoth.Id);

        // Act: the section is read until it holds what the account made a favorite
        var seenByMember = Files(await PollFavorites(f => Files(f).Any(r => r.Id == ofBoth.Id)));

        await _filesClient.Authenticate(Owner);
        var seenByOwner = Files(await PollFavorites(f => Files(f).Any(r => r.Id == ofBoth.Id) && Files(f).Any(r => r.Id == ofOwner.Id)));

        // Assert: (locked by another account, favorite) of each file; the owner's own favorite is absent from the
        // member's section
        seenByOwner.Select(f => f.Id).Should().Contain([ofBoth.Id, ofOwner.Id]);
        (LockedByAnother(seenByOwner, ofBoth.Id), Favorite(seenByOwner, ofBoth.Id)).Should().Be((false, true));
        (LockedByAnother(seenByOwner, ofOwner.Id), Favorite(seenByOwner, ofOwner.Id)).Should().Be((false, true));

        seenByMember.Select(f => f.Id).Should().Contain(ofBoth.Id);
        seenByMember.Select(f => f.Id).Should().NotContain(ofOwner.Id);
        (LockedByAnother(seenByMember, ofBoth.Id), Favorite(seenByMember, ofBoth.Id)).Should().Be((true, true));
    }

    private static List<FileDto> Files(FolderContentDto content)
    {
        return content.Files.OfType<FileDto>().ToList();
    }

    private static bool LockedByAnother(List<FileDto> files, int fileId)
    {
        return !string.IsNullOrEmpty(files.Single(f => f.Id == fileId).LockedBy);
    }

    private static bool Favorite(List<FileDto> files, int fileId)
    {
        return ((int)(files.Single(f => f.Id == fileId).FileStatus ?? FileStatus.None) & FavoriteFlag) != 0;
    }
}
