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
namespace ASC.Files.Tests.Tests._01_Files.Deletion;

/// <summary>
/// The file counts of the folders a file leaves and of the trash once the file is moved to the trash. The size the
/// move takes along is covered by the used space tests (<c>FilesUsedSpaceTests</c>).
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "Files")]
public class FileTrashCountersTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task DeleteFileToTrash_FolderWithTwoFiles_FileCountsFollowTheMove()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var parent = await CreateFolderInMy("Autotest Trash Counters Parent", Owner);
        var folder = await CreateFolder("Autotest Trash Counters", parent.Id);
        var kept = await CreateFile("trash_counters_kept.docx", folder.Id);
        var trashed = await CreateFile("trash_counters_trashed.docx", folder.Id);
        var trashId = await GetTrashFolderIdAsync(Owner);
        var trashBefore = await FilesCountAsync(trashId);

        (await FilesCountAsync(folder.Id)).Should().Be(2, "the premise: both files are counted in their folder");
        (await FilesCountAsync(parent.Id)).Should().Be(2, "the premise: a folder counts the files of its subfolders");

        // Act
        var results = (await _filesApi.DeleteFileAsync(trashed.Id, new DeleteFileRequest { Immediately = false }, true, TestContext.Current.CancellationToken)).Response;
        if (results.Any(r => !r.Finished))
        {
            results = await WaitLongOperation(StartedOperation(results)?.Id);
        }

        // Assert
        results.Should().NotContain(x => !string.IsNullOrEmpty(x.Error));
        (await FilesCountAsync(folder.Id)).Should().Be(1, "the folder no longer counts the file that left it");
        (await FilesCountAsync(parent.Id)).Should().Be(1, "neither does the folder above it");
        (await FilesCountAsync(trashId)).Should().Be(trashBefore + 1, "the trash counts the file it received");
        (await GetFile(kept.Id)).FolderId.Should().Be(folder.Id, "the other file stays where it was");
    }

    private async Task<int> FilesCountAsync(int folderId)
    {
        return (await _foldersApi.GetFolderInfoAsync(folderId, TestContext.Current.CancellationToken)).Response.FilesCount;
    }
}
