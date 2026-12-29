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

namespace ASC.Files.Tests.Tests._06_Operations.Copy;

/// <summary>
/// A folder with files and a subfolder copied as a whole, through a room and through My documents: what the folders
/// above it count, what the room and the portal hold, and what the result lists. A copy also takes along a file that
/// another member locked or has open in the editor.
/// </summary>
[Trait("Category", "Operations")]
[Trait("Feature", "FileOperations")]
public class FolderTreeCopyTests(AspireAppFixture fixture) : FolderTreeTestBase(fixture)
{
    /// <summary>
    /// A copied tree arrives whole: the destination counts every file and both folders, a room holds their bytes, the
    /// portal holds them twice, and the source stays as it was.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CopyFolderTree_DestinationCountsEveryFileAndTheSourceStays(bool inRooms)
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var (source, destination) = await ContainersAsync(inRooms);
        var tree = await TreeAsync(source.Id);
        var quotaBefore = await FilesQuotaAsync();

        // Act
        var results = (await _filesOperationsApi.CopyBatchItemsAsync(Request(destination.Id, tree.Folder.Id), TestContext.Current.CancellationToken)).Response;
        await FinishedWithoutErrorAsync(results);

        // Assert
        await HoldsTheTreeAsync(destination.Id, tree, inRooms);
        await HoldsTheTreeAsync(source.Id, tree, inRooms);

        var copy = (await ContentAsync(destination.Id)).Folders.OfType<FolderDto>().Single();
        copy.Id.Should().NotBe(tree.Folder.Id);
        await ListsTheTreeAsync(copy.Id, tree);
        await ListsTheTreeAsync(tree.Folder.Id, tree);

        var quotaAfter = await FilesQuotaAsync();
        (quotaAfter[Guid.Empty.ToString()] - quotaBefore[Guid.Empty.ToString()]).Should().Be(tree.Size);
    }

    [Fact]
    public async Task CopyFolder_WithALockedAndAnEditedFile_CopiesEveryFile()
    {
        // Arrange
        var held = await HeldAsync(locked: true, edited: true);

        // Act
        var error = await ErrorOfAsync((await _filesOperationsApi.CopyBatchItemsAsync(Request(held.Destination.Id, folderId: held.Folder.Id), TestContext.Current.CancellationToken)).Response);

        // Assert
        error.Should().BeNull();

        var copy = (await ContentAsync(held.Destination.Id)).Folders.OfType<FolderDto>().Should().ContainSingle().Subject;
        copy.Id.Should().NotBe(held.Folder.Id);
        (await ContentAsync(copy.Id)).Files.Select(f => f.Title).Should().BeEquivalentTo(held.Titles);
        (await ContentAsync(held.Folder.Id)).Files.Select(f => f.Title).Should().BeEquivalentTo(held.Titles);
    }

    [Fact]
    public async Task CopyFile_LockedByAnother_IsCopied()
    {
        // Arrange
        var held = await HeldAsync(locked: true, edited: false);

        // Act
        var error = await ErrorOfAsync((await _filesOperationsApi.CopyBatchItemsAsync(Request(held.Destination.Id, fileId: held.Locked!.Id), TestContext.Current.CancellationToken)).Response);

        // Assert
        error.Should().BeNull();
        (await ContentAsync(held.Destination.Id)).Files.Select(f => f.Title).Should().BeEquivalentTo([held.Locked.Title]);
        (await ContentAsync(held.Folder.Id)).Files.Select(f => f.Title).Should().BeEquivalentTo(held.Titles);
    }
}
