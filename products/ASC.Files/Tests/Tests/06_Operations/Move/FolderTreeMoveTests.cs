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

namespace ASC.Files.Tests.Tests._06_Operations.Move;

/// <summary>
/// A folder with files and a subfolder moved as a whole, inside a section and across the border of a room: what the
/// folders above it count and whose quota holds its bytes. A move of a file another member locked, and of a folder
/// around a file open in the editor, is refused by the check made before the operation is queued and leaves
/// everything where it was; the same manager moves a file nobody holds.
/// </summary>
[Trait("Category", "Operations")]
[Trait("Feature", "FileOperations")]
public class FolderTreeMoveTests(AspireAppFixture fixture) : FolderTreeTestBase(fixture)
{
    /// <summary>
    /// A moved tree leaves the source empty and arrives whole, under the same ids, and nothing is added to the quota.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MoveFolderTree_SourceLosesItAndTheDestinationCountsEveryFile(bool inRooms)
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var (source, destination) = await ContainersAsync(inRooms);
        var tree = await TreeAsync(source.Id);
        var quotaBefore = await FilesQuotaAsync();

        // Act
        var results = (await _filesOperationsApi.MoveBatchItemsAsync(Request(destination.Id, tree.Folder.Id), TestContext.Current.CancellationToken)).Response;
        await FinishedWithoutErrorAsync(results);

        // Assert
        await HoldsTheTreeAsync(destination.Id, tree, inRooms);
        await HoldsNothingAsync(source.Id, inRooms);

        (await ContentAsync(destination.Id)).Folders.OfType<FolderDto>().Single().Id.Should().Be(tree.Folder.Id);
        await ListsTheTreeAsync(tree.Folder.Id, tree);

        (await FilesQuotaAsync()).Should().BeEquivalentTo(quotaBefore);
    }

    /// <summary>
    /// A tree moved from My documents into a room stops counting in the quota of its owner, and one moved out of a
    /// room starts to: the bytes of the portal stay what they were.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MoveFolderTree_AcrossTheRoomBorder_TheUsersQuotaFollowsIt(bool intoRoom)
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Tree Border Room");
        var my = await CreateFolderInMy("Autotest Tree Border", Owner);
        var (source, destination) = intoRoom ? (my, room) : (room, my);
        var tree = await TreeAsync(source.Id);
        var quotaBefore = await FilesQuotaAsync();

        // Act
        var results = (await _filesOperationsApi.MoveBatchItemsAsync(Request(destination.Id, tree.Folder.Id), TestContext.Current.CancellationToken)).Response;
        await FinishedWithoutErrorAsync(results);

        // Assert
        await HoldsTheTreeAsync(destination.Id, tree, isRoom: intoRoom);
        await HoldsNothingAsync(source.Id, isRoom: !intoRoom);

        var quotaAfter = await FilesQuotaAsync();
        quotaAfter[Guid.Empty.ToString()].Should().Be(quotaBefore[Guid.Empty.ToString()]);
        (UsersQuota(quotaAfter) - UsersQuota(quotaBefore)).Should().Be(intoRoom ? -tree.Size : tree.Size);
    }

    [Fact]
    public async Task MoveFile_LockedByAnother_IsRefusedAndStays()
    {
        // Arrange
        var held = await HeldAsync(locked: true, edited: false);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _filesOperationsApi.MoveBatchItemsAsync(Request(held.Destination.Id, fileId: held.Locked!.Id), TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(403);
        exception.ErrorContent!.ToString().Should().Contain("Access denied");
        await StaysAsync(held);
    }

    [Fact]
    public async Task MoveFolder_WithAFileOpenedForEditing_IsRefusedAndStays()
    {
        // Arrange
        var held = await HeldAsync(locked: false, edited: true);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _filesOperationsApi.MoveBatchItemsAsync(Request(held.Destination.Id, folderId: held.Folder.Id), TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(403);
        exception.ErrorContent!.ToString().Should().Contain("Access denied");
        await StaysAsync(held);
    }

    [Fact]
    public async Task MoveFile_HeldByNobody_IsMovedByTheSameManager()
    {
        // Arrange
        var held = await HeldAsync(locked: true, edited: true);

        // Act
        var error = await ErrorOfAsync((await _filesOperationsApi.MoveBatchItemsAsync(Request(held.Destination.Id, fileId: held.Free.Id), TestContext.Current.CancellationToken)).Response);

        // Assert
        error.Should().BeNull();
        (await ContentAsync(held.Destination.Id)).Files.Select(f => f.Title).Should().BeEquivalentTo([held.Free.Title]);
        (await ContentAsync(held.Folder.Id)).Files.Select(f => f.Title).Should().BeEquivalentTo(held.Titles.Where(t => t != held.Free.Title));
    }
}
