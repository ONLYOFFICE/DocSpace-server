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


namespace ASC.Files.Tests.Tests._01_Files.Recent;

/// <summary>
/// The marks the Recent section (<c>GET files/recent</c>, then <c>GET files/{folderId}</c>) shows on its files, by the
/// account that asks: the name of the account that locked a file to every other account that has the file in its
/// Recent (the section does not show the lock flag itself), a favorite only to the account that made it. The section
/// reads the marks of its files with the read a folder listing uses; this case pins whose marks that read returns here.
/// </summary>
[Trait("Category", "Features")]
[Trait("Feature", "Recent")]
public class RecentFileMarksTests(
    AspireAppFixture fixture)
    : RecentTestBase(fixture)
{
    private const int FavoriteFlag = (int)FileStatus.IsFavorite;

    [Fact]
    public async Task RecentFiles_LockedByOneAccountAndFavoritesOfTwo_NameTheLockerToTheOtherAndShowEachFavoriteToItsAccount()
    {
        // Arrange: the owner locks the first file and makes it a favorite, the member makes the second one a favorite,
        // and each of them has both files in Recent
        var room = await CreateCustomRoom("Autotest Recent Marks");
        var ofOwner = await CreateFile("Autotest Recent Marks Owner.docx", room.Id);
        var ofMember = await CreateFile("Autotest Recent Marks Member.docx", room.Id);

        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        await _filesApi.LockFileAsync(ofOwner.Id, new LockFileRequest(true), TestContext.Current.CancellationToken);
        await _filesApi.ToggleFileFavoriteAsync(ofOwner.Id, true, TestContext.Current.CancellationToken);
        await AddToRecent(ofOwner.Id, ofMember.Id);

        await _filesClient.Authenticate(member);
        await _filesApi.ToggleFileFavoriteAsync(ofMember.Id, true, TestContext.Current.CancellationToken);
        await AddToRecent(ofOwner.Id, ofMember.Id);

        // Act: a file is added to Recent after the request returns, so each section is read until it holds both
        var seenByMember = await RecentFiles(ofOwner.Id, ofMember.Id);

        await _filesClient.Authenticate(Owner);
        var seenByOwner = await RecentFiles(ofOwner.Id, ofMember.Id);

        // Assert: (locked by another account, favorite) of each file
        seenByOwner.Select(f => f.Id).Should().Contain([ofOwner.Id, ofMember.Id]);
        seenByMember.Select(f => f.Id).Should().Contain([ofOwner.Id, ofMember.Id]);

        (LockedByAnother(seenByOwner, ofOwner.Id), Favorite(seenByOwner, ofOwner.Id)).Should().Be((false, true));
        (LockedByAnother(seenByOwner, ofMember.Id), Favorite(seenByOwner, ofMember.Id)).Should().Be((false, false));

        (LockedByAnother(seenByMember, ofOwner.Id), Favorite(seenByMember, ofOwner.Id)).Should().Be((true, false));
        (LockedByAnother(seenByMember, ofMember.Id), Favorite(seenByMember, ofMember.Id)).Should().Be((false, true));
    }

    private async Task AddToRecent(params int[] fileIds)
    {
        foreach (var fileId in fileIds)
        {
            await _filesApi.AddFileToRecentAsync(fileId, cancellationToken: TestContext.Current.CancellationToken);
        }
    }

    private async Task<List<FileDto>> RecentFiles(params int[] expected)
    {
        var recent = await PollRecentUntil(r => expected.All(id => r.Files.OfType<FileDto>().Any(f => f.Id == id)), TimeSpan.FromSeconds(30));

        return recent.Files.OfType<FileDto>().ToList();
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
