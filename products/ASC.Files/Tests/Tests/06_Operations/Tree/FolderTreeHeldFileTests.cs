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


namespace ASC.Files.Tests.Tests._06_Operations.Tree;

/// <summary>
/// A file that another member locked or has open in the editor: a copy takes it along; a move of the file, a move of
/// the folder around an edited file and a delete of the folder are refused and leave everything where it was. A move
/// is refused by the check made before the operation is queued, a delete by the check of the folder's files at the
/// start of the operation; the same manager moves a file nobody holds.
/// </summary>
[Trait("Category", "Operations")]
[Trait("Feature", "FileOperations")]
public class FolderTreeHeldFileTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    private const string LockedMessage = "The file is currently locked by another user";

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

    private sealed record Held(FolderDto Folder, FolderDto Destination, FileDto Free, FileDto? Locked, List<string> Titles);

    /// <summary>
    /// A room with a folder of three files and an empty destination folder. The owner locks one file and opens another
    /// in the editor, as asked; the client is left acting as a second manager of the room, for whom both are held.
    /// </summary>
    private async Task<Held> HeldAsync(bool locked, bool edited)
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Held Room");
        var folder = await CreateFolder("Autotest Held", room.Id);
        var destination = await CreateFolder("Autotest Held Destination", room.Id);

        var free = await CreateFile("Autotest Held Free.docx", folder.Id);
        var lockedFile = await CreateFile("Autotest Held Locked.docx", folder.Id);
        var editedFile = await CreateFile("Autotest Held Edited.docx", folder.Id);

        if (locked)
        {
            await _filesApi.LockFileAsync(lockedFile.Id, new LockFileRequest(true), TestContext.Current.CancellationToken);
        }

        if (edited)
        {
            await _filesApi.StartEditFileAsync(editedFile.Id, new StartEditRequest(editingAlone: true), TestContext.Current.CancellationToken);
        }

        var manager = await InviteContact(EmployeeType.RoomAdmin);
        await InviteToRoom(room.Id, manager, FileShare.RoomManager);
        await _filesClient.Authenticate(manager);

        return new Held(folder, destination, free, locked ? lockedFile : null, [free.Title, lockedFile.Title, editedFile.Title]);
    }

    private async Task StaysAsync(Held held)
    {
        (await ContentAsync(held.Folder.Id)).Files.Select(f => f.Title).Should().BeEquivalentTo(held.Titles);

        var destination = await ContentAsync(held.Destination.Id);
        destination.Files.Should().BeEmpty();
        destination.Folders.Should().BeEmpty();
    }

    private static BatchRequestDto Request(int destinationId, int? folderId = null, int? fileId = null)
    {
        return new BatchRequestDto
        {
            DestFolderId = new BatchRequestDtoAllOfDestFolderId(destinationId),
            ConflictResolveType = FileConflictResolveType.Skip,
            FileIds = fileId is { } file ? [new BatchRequestDtoAllOfFileIds(file)] : [],
            FolderIds = folderId is { } folder ? [new BatchRequestDtoAllOfFolderIds(folder)] : [],
            DeleteAfter = false,
            Content = false,
            ReturnSingleOperation = true
        };
    }

    /// <summary>The error the finished operation reports, or null when it reports none.</summary>
    private async Task<string?> ErrorOfAsync(List<FileOperationDto> results)
    {
        if (results.Count == 0 || results.Exists(r => !r.Finished))
        {
            results = await WaitLongOperation(StartedOperation(results)?.Id) ?? [];
        }

        results.Should().NotBeEmpty().And.OnlyContain(r => r.Finished);

        return results.Select(r => r.Error).FirstOrDefault(e => !string.IsNullOrEmpty(e));
    }

    private async Task<FolderContentDto> ContentAsync(int folderId)
    {
        return (await _foldersApi.GetFolderByFolderIdAsync(folderId, cancellationToken: TestContext.Current.CancellationToken)).Response;
    }
}
