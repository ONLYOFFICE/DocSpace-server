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


namespace ASC.Files.Tests.Tests._04_Security;

/// <summary>
/// The marks the Shared with me section (<c>GET files/{folderId}</c> of the section root) shows on its files to the
/// account they are shared with: its own favorite, never the favorite of the account that shared the file. The section
/// reads the marks of its files with the read a folder listing uses; this case pins whose marks that read returns here.
/// </summary>
[Trait("Category", "Security")]
[Trait("Feature", "Sharing")]
public class SharedWithMeFileMarksTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    private const int FavoriteFlag = (int)FileStatus.IsFavorite;

    [Fact]
    public async Task SharedFiles_FavoritesOfTheOwnerAndOfTheAccountTheyAreSharedWith_ShowThatAccountItsOwnOnly()
    {
        // Arrange: two files of the owner shared with a user; the owner makes the first a favorite, the user the second
        var ofOwner = await CreateFileInMy("Autotest Shared Marks Owner.docx", Owner);
        var ofUser = await CreateFileInMy("Autotest Shared Marks User.docx", Owner);
        var user = await InviteContact(EmployeeType.User);

        foreach (var file in new[] { ofOwner, ofUser })
        {
            var request = new SecurityInfoSimpleRequestDto { Share = [new FileShareParams { ShareTo = user.Id, Access = FileShare.Read }] };
            await _sharingApi.SetFileSecurityInfoAsync(file.Id, request, TestContext.Current.CancellationToken);
        }

        await _filesApi.ToggleFileFavoriteAsync(ofOwner.Id, true, TestContext.Current.CancellationToken);

        await _filesClient.Authenticate(user);
        await _filesApi.ToggleFileFavoriteAsync(ofUser.Id, true, TestContext.Current.CancellationToken);

        // Act
        var sectionId = await GetShareFolderIdAsync(user);
        var section = (await _foldersApi.GetFolderByFolderIdAsync(sectionId, cancellationToken: TestContext.Current.CancellationToken)).Response;
        var seenByUser = section.Files.OfType<FileDto>().ToList();

        // Assert
        seenByUser.Select(f => f.Id).Should().Contain([ofOwner.Id, ofUser.Id]);
        Favorite(seenByUser, ofUser.Id).Should().BeTrue();
        Favorite(seenByUser, ofOwner.Id).Should().BeFalse();
    }

    private static bool Favorite(List<FileDto> files, int fileId)
    {
        return ((int)(files.Single(f => f.Id == fileId).FileStatus ?? FileStatus.None) & FavoriteFlag) != 0;
    }
}
