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
/// The marks a folder listing (<c>GET files/{folderId}</c>) shows on its files, by the account that asks: a lock is
/// shown to every account that lists the file, and so is a custom filter, a favorite and a "new" mark only to the account they belong to. The
/// listing reads the marks of all its files in one query; these cases pin whose marks that query has to return.
/// </summary>
[Trait("Category", "Folders")]
[Trait("Feature", "Listing")]
public class FolderListingFileMarksTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    private const int NewFlag = (int)FileStatus.IsNew;
    private const int FavoriteFlag = (int)FileStatus.IsFavorite;

    [Fact]
    public async Task ListedFiles_LockedByOneAccountAndFavoritesOfTwo_ShowTheLockToBothAndEachFavoriteToItsAccount()
    {
        // Arrange: the owner locks the first file and makes it a favorite, the member makes the second one a favorite
        var room = await CreateCustomRoom("Autotest Listing Marks");
        var ofOwner = await CreateFile("Autotest Listing Marks Owner.docx", room.Id);
        var ofMember = await CreateFile("Autotest Listing Marks Member.docx", room.Id);
        var plain = await CreateFile("Autotest Listing Marks Plain.docx", room.Id);

        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        await _filesApi.LockFileAsync(ofOwner.Id, new LockFileRequest(true), TestContext.Current.CancellationToken);
        await _filesApi.ToggleFileFavoriteAsync(ofOwner.Id, true, TestContext.Current.CancellationToken);

        await _filesClient.Authenticate(member);
        await _filesApi.ToggleFileFavoriteAsync(ofMember.Id, true, TestContext.Current.CancellationToken);

        // Act
        var seenByMember = await ListedFiles(room.Id);

        await _filesClient.Authenticate(Owner);
        var seenByOwner = await ListedFiles(room.Id);

        // Assert: (locked, favorite) of each file
        (Locked(seenByOwner, ofOwner.Id), Favorite(seenByOwner, ofOwner.Id)).Should().Be((true, true));
        (Locked(seenByOwner, ofMember.Id), Favorite(seenByOwner, ofMember.Id)).Should().Be((false, false));
        (Locked(seenByOwner, plain.Id), Favorite(seenByOwner, plain.Id)).Should().Be((false, false));

        (Locked(seenByMember, ofOwner.Id), Favorite(seenByMember, ofOwner.Id)).Should().Be((true, false));
        (Locked(seenByMember, ofMember.Id), Favorite(seenByMember, ofMember.Id)).Should().Be((false, true));
        (Locked(seenByMember, plain.Id), Favorite(seenByMember, plain.Id)).Should().Be((false, false));
    }

    [Fact]
    public async Task ListedFile_NewForAMember_IsMarkedNewForThatMemberOnly()
    {
        // Arrange: a member who has opened the room, and a file the owner creates after that
        var room = await CreateCustomRoom("Autotest Listing New Mark");
        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        await _filesClient.Authenticate(member);
        await ListedFiles(room.Id);

        await _filesClient.Authenticate(Owner);
        var file = await CreateFile("Autotest Listing New Mark.docx", room.Id);

        // Act: the mark is written after the file is created, so the member's listing is read until it carries it.
        // The owner's listing is read after that: read sooner, it would show no mark whoever the mark was for.
        await _filesClient.Authenticate(member);
        var seenByMember = await PollListedFiles(room.Id, files => HasFlag(files, file.Id, NewFlag));

        await _filesClient.Authenticate(Owner);
        var seenByOwner = await ListedFiles(room.Id);

        // Assert
        HasFlag(seenByMember, file.Id, NewFlag).Should().BeTrue();
        HasFlag(seenByOwner, file.Id, NewFlag).Should().BeFalse();
    }

    [Fact]
    public async Task ListedSpreadsheet_CustomFilterOfAMember_IsShownToEveryoneAndNamesTheMemberToTheOthers()
    {
        // Arrange: the member switches the filter on for one of two spreadsheets
        var room = await CreateCustomRoom("Autotest Listing Filter");
        var filtered = await CreateFile("Autotest Listing Filter On.xlsx", room.Id);
        var plain = await CreateFile("Autotest Listing Filter Off.xlsx", room.Id);

        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Editing);

        await _filesClient.Authenticate(member);
        await _filesApi.SetCustomFilterTagAsync(filtered.Id, new CustomFilterRequest(true), TestContext.Current.CancellationToken);

        // Act
        var seenByMember = await ListedFiles(room.Id);

        await _filesClient.Authenticate(Owner);
        var seenByOwner = await ListedFiles(room.Id);
        var memberName = (await _profilesApi.GetProfileByUserIdAsync(member.Id.ToString(), TestContext.Current.CancellationToken)).Response.DisplayName;

        // Assert: the one who set the filter is not named to themselves
        Filter(seenByMember, filtered.Id).Should().Be((true, null));
        Filter(seenByMember, plain.Id).Should().Be((false, null));

        memberName.Should().NotBeNullOrEmpty();
        Filter(seenByOwner, filtered.Id).Should().Be((true, memberName));
        Filter(seenByOwner, plain.Id).Should().Be((false, null));
    }

    private static (bool Enabled, string? By) Filter(List<FileDto> files, int fileId)
    {
        var file = files.Single(f => f.Id == fileId);

        return (file.CustomFilterEnabled == true, file.CustomFilterEnabledBy);
    }

    private async Task<List<FileDto>> ListedFiles(int folderId)
    {
        var listing = (await _foldersApi.GetFolderByFolderIdAsync(folderId, cancellationToken: TestContext.Current.CancellationToken)).Response;

        return listing.Files.OfType<FileDto>().ToList();
    }

    private async Task<List<FileDto>> PollListedFiles(int folderId, Func<List<FileDto>, bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            var files = await ListedFiles(folderId);

            if (until(files) || DateTime.UtcNow >= deadline)
            {
                return files;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }

    private static bool Locked(List<FileDto> files, int fileId)
    {
        return files.Single(f => f.Id == fileId).Locked == true;
    }

    private static bool Favorite(List<FileDto> files, int fileId)
    {
        return HasFlag(files, fileId, FavoriteFlag);
    }

    private static bool HasFlag(List<FileDto> files, int fileId, int flag)
    {
        return ((int)(files.Single(f => f.Id == fileId).FileStatus ?? FileStatus.None) & flag) != 0;
    }
}
