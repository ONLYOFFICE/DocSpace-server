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

namespace ASC.Files.Tests.Tests._06_Operations.BatchDelete;

/// <summary>
/// A folder with files and a subfolder deleted as a whole, to the trash and for good, from a room and from My
/// documents: what the folder above it counts and what the quota holds. A delete of a folder with a file another
/// member locked or has open in the editor is refused by the check of the folder's files at the start of the
/// operation and leaves everything where it was.
/// </summary>
[Trait("Category", "Operations")]
[Trait("Feature", "FileOperations")]
public class FolderTreeDeleteTests(AspireAppFixture fixture) : FolderTreeTestBase(fixture)
{
    /// <summary>
    /// A tree deleted to the trash leaves the source empty, is in the trash with every file, and still counts in the
    /// quota. The content of a folder in the trash cannot be listed, so the trash is asked for the folder itself.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteFolderTree_ToTrash_SourceLosesItAndTheTrashHoldsItWhole(bool inRooms)
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var (source, _) = await ContainersAsync(inRooms);
        var tree = await TreeAsync(source.Id);
        var quotaBefore = await FilesQuotaAsync();

        // Act
        DeleteBatchRequestDto body = new() { FolderIds = [new(tree.Folder.Id)], FileIds = [], Immediately = false, ReturnSingleOperation = true };
        var results = (await _filesOperationsApi.DeleteBatchItemsAsync(body, TestContext.Current.CancellationToken)).Response;
        await FinishedWithoutErrorAsync(results);

        // Assert
        await HoldsNothingAsync(source.Id, inRooms);

        var trash = (await _foldersApi.GetTrashFolderAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;
        var trashed = trash.Folders.OfType<FolderDto>().Should().ContainSingle(f => f.Id == tree.Folder.Id).Subject;
        trashed.FilesCount.Should().Be(Files);
        trashed.FoldersCount.Should().Be(1);

        (await FilesQuotaAsync()).Should().BeEquivalentTo(quotaBefore);
    }

    /// <summary>
    /// A tree deleted for good leaves the source empty and gives the quota back: every row is what it was before the
    /// tree was created.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteFolderTree_Immediately_SourceLosesItAndTheQuotaReturns(bool inRooms)
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var (source, _) = await ContainersAsync(inRooms);
        await CreateFile("Autotest Tree Kept.docx", source.Id);
        var quotaBefore = await FilesQuotaAsync();
        var kept = await FolderAsync(source.Id);
        var tree = await TreeAsync(source.Id);
        (await FilesQuotaAsync()).Should().NotBeEquivalentTo(quotaBefore);

        // Act
        DeleteBatchRequestDto body = new() { FolderIds = [new(tree.Folder.Id)], FileIds = [], Immediately = true, ReturnSingleOperation = true };
        var results = (await _filesOperationsApi.DeleteBatchItemsAsync(body, TestContext.Current.CancellationToken)).Response;
        await FinishedWithoutErrorAsync(results);

        // Assert
        var left = await FolderAsync(source.Id);
        left.FilesCount.Should().Be(kept.FilesCount);
        left.FoldersCount.Should().Be(kept.FoldersCount);

        var content = await ContentAsync(source.Id);
        content.Folders.Should().BeEmpty();
        content.Files.Should().ContainSingle();

        (await FilesQuotaAsync()).Should().BeEquivalentTo(quotaBefore);
    }

    /// <summary>
    /// A tree deleted for good from a room gives the room its used space back. It does not: the delete operation
    /// lowers the size of the folders above a deleted file only in My documents, the trash and the archive, so the
    /// room keeps counting the deleted files (release 4.1.0 has the same code). Registered as Q7 in
    /// <c>openspec/deviations.md</c>, the number the mark below carries until the tracker has one.
    /// </summary>
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "Q7")]
    public async Task DeleteFolderTree_ImmediatelyFromRoom_RoomUsedSpaceReturns()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var (source, _) = await ContainersAsync(inRooms: true);
        await CreateFile("Autotest Tree Kept.docx", source.Id);
        var kept = await FolderAsync(source.Id);
        var tree = await TreeAsync(source.Id);
        (await FolderAsync(source.Id)).UsedSpace.Should().Be(kept.UsedSpace + tree.Size);

        // Act
        DeleteBatchRequestDto body = new() { FolderIds = [new(tree.Folder.Id)], FileIds = [], Immediately = true, ReturnSingleOperation = true };
        var results = (await _filesOperationsApi.DeleteBatchItemsAsync(body, TestContext.Current.CancellationToken)).Response;
        await FinishedWithoutErrorAsync(results);

        // Assert
        (await FolderAsync(source.Id)).UsedSpace.Should().Be(kept.UsedSpace);
    }

    [Fact]
    public async Task DeleteFolderToTrash_WithAFileLockedByAnother_IsRefusedAndStays()
    {
        // Arrange
        var held = await HeldAsync(locked: true, edited: false);

        // Act
        DeleteBatchRequestDto body = new() { FolderIds = [new(held.Folder.Id)], FileIds = [], Immediately = false, ReturnSingleOperation = true };
        var error = await ErrorOfAsync((await _filesOperationsApi.DeleteBatchItemsAsync(body, TestContext.Current.CancellationToken)).Response);

        // Assert
        error.Should().Be(LockedMessage);
        await StaysAsync(held);
    }

    [Fact]
    public async Task DeleteFolderToTrash_WithAFileOpenedForEditing_IsRefusedAndStays()
    {
        // Arrange
        var held = await HeldAsync(locked: false, edited: true);

        // Act
        DeleteBatchRequestDto body = new() { FolderIds = [new(held.Folder.Id)], FileIds = [], Immediately = false, ReturnSingleOperation = true };
        var error = await ErrorOfAsync((await _filesOperationsApi.DeleteBatchItemsAsync(body, TestContext.Current.CancellationToken)).Response);

        // Assert
        error.Should().Be("Cannot delete the file because it is opened for editing");
        await StaysAsync(held);
    }
}
