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

namespace ASC.Files.Tests.Tests._01_Files.Create;

/// <summary>
/// What a new file leaves on the folders above it: the count of files, the size and the date and author of the last
/// change, on every folder of the path up to the room and on no folder beside it.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "Files")]
public class FileCreateParentFoldersTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    private const int Files = 20;

    [Fact]
    public async Task CreateFile_InSubfolderOfRoom_FoldersAboveGetItsCountSizeAndDate()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest parent folders room");
        var folder = await CreateFolder("Autotest parent folders", room.Id);
        var subfolder = await CreateFolder("Autotest parent folders sub", folder.Id);
        var sibling = await CreateFolder("Autotest parent folders sibling", room.Id);
        var member = await InviteContact(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.ContentCreator);
        var usedBefore = (await FolderAsync(room.Id)).UsedSpace;
        var siblingBefore = await FolderAsync(sibling.Id);

        // The dates are stored to the second: the file gets a second later than the one the folders were created in.
        await Task.Delay(TimeSpan.FromMilliseconds(1100), TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(member);

        // Act
        var created = await CreateFile("Autotest parent folders.docx", subfolder.Id);

        // Assert
        await _filesClient.Authenticate(Owner);
        var file = await GetFile(created.Id);

        file.PureContentLength.Should().BeGreaterThan(0, "the premise: the new file has content");

        foreach (var id in new[] { subfolder.Id, folder.Id, room.Id })
        {
            var above = await FolderAsync(id);

            above.FilesCount.Should().Be(1, "every folder of the path counts the file");
            above.Updated.UtcTime.Should().Be(file.Updated.UtcTime, "every folder of the path takes the date of the file");
            above.UpdatedBy.Id.Should().Be(member.Id, "and the author of the file");
        }

        (await FolderAsync(room.Id)).UsedSpace.Should().Be(usedBefore + file.PureContentLength, "the room counts the size of the file once");

        var siblingAfter = await FolderAsync(sibling.Id);

        siblingAfter.FilesCount.Should().Be(0, "a folder beside the path counts nothing");
        siblingAfter.Updated.UtcTime.Should().Be(siblingBefore.Updated.UtcTime, "and keeps its date");
        siblingAfter.UpdatedBy.Id.Should().Be(Owner.Id, "and its author");
    }

    [Fact]
    public async Task CreateFiles_InTwoSubfoldersInParallel_FoldersAboveCountEveryFile()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest parent folders parallel room");
        var first = await CreateFolder("Autotest parent folders first", room.Id);
        var second = await CreateFolder("Autotest parent folders second", room.Id);
        var usedBefore = (await FolderAsync(room.Id)).UsedSpace;

        // Act
        var created = await Task.WhenAll(Enumerable.Range(0, Files).Select(
            i => CreateFile($"Autotest parent folders {i}.docx", i % 2 == 0 ? first.Id : second.Id)));

        // Assert
        var size = created.Sum(f => f.PureContentLength);

        size.Should().BeGreaterThan(0, "the premise: the new files have content");
        (await FolderAsync(first.Id)).FilesCount.Should().Be(Files / 2);
        (await FolderAsync(second.Id)).FilesCount.Should().Be(Files / 2);

        var roomAfter = await FolderAsync(room.Id);

        roomAfter.FilesCount.Should().Be(Files, "the room counts the files of both folders, none of them lost");
        roomAfter.UsedSpace.Should().Be(usedBefore + size, "and the size of each");
    }

    private async Task<FolderDto> FolderAsync(int folderId)
    {
        return (await _foldersApi.GetFolderInfoAsync(folderId, TestContext.Current.CancellationToken)).Response;
    }
}
