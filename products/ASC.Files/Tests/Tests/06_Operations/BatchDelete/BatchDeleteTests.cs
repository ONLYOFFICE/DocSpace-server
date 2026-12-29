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
/// <c>PUT /api/2.0/files/fileops/delete</c> — functional coverage: moving a file/folder to Trash,
/// permanent deletion, deleting a folder with files inside, a mixed batch of files and folders, an
/// empty selection, a non-existent file id, and deleting a file that is already in Trash. Access
/// control lives in <see cref="BatchDeletePermissionsTests"/>.
/// </summary>
[Trait("Category", "Operations")]
[Trait("Feature", "Files")]
public class BatchDeleteTests(
    AspireAppFixture fixture)
    : BatchDeleteTestBase(fixture)
{
    [Fact]
    public async Task DeleteBatchItems_MoveFileToTrash_AppearsInTrashAndLeavesSource()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var folderId = await GetUserFolderIdAsync(Owner);
        const string fileName = "Autotest Delete ToTrash File.docx";
        var file = await CreateFile(fileName, folderId);

        // Act
        var results = (await _filesOperationsApi.DeleteBatchItemsAsync(
            new DeleteBatchRequestDto { FileIds = [new(file.Id)], Immediately = false, ReturnSingleOperation = true },
            TestContext.Current.CancellationToken)).Response;

        // Assert
        var operation = await WaitForBatchDelete(results);
        operation.Operation.Should().Be(FileOperationType.Delete);

        (await TrashContainsFileTitleAsync(fileName)).Should().BeTrue();
        (await FolderContainsFileTitleAsync(folderId, fileName)).Should().BeFalse();
    }

    [Fact]
    public async Task DeleteBatchItems_PermanentDelete_NotInTrashOrSource()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var folderId = await GetUserFolderIdAsync(Owner);
        const string fileName = "Autotest Delete Permanent File.docx";
        var file = await CreateFile(fileName, folderId);

        // Act
        var results = (await _filesOperationsApi.DeleteBatchItemsAsync(
            new DeleteBatchRequestDto { FileIds = [new(file.Id)], Immediately = true, ReturnSingleOperation = true },
            TestContext.Current.CancellationToken)).Response;

        // Assert
        var operation = await WaitForBatchDelete(results);
        operation.Operation.Should().Be(FileOperationType.Delete);

        (await TrashContainsFileTitleAsync(fileName)).Should().BeFalse();
        (await FolderContainsFileTitleAsync(folderId, fileName)).Should().BeFalse();
    }

    [Fact]
    public async Task DeleteBatchItems_MoveFolderToTrash_AppearsInTrash()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        const string folderTitle = "Autotest Delete FolderToTrash";
        var folder = await CreateFolderInMy(folderTitle, Owner);

        // Act
        var results = (await _filesOperationsApi.DeleteBatchItemsAsync(
            new DeleteBatchRequestDto { FolderIds = [new(folder.Id)], Immediately = false, ReturnSingleOperation = true },
            TestContext.Current.CancellationToken)).Response;

        // Assert
        var operation = await WaitForBatchDelete(results);
        operation.Operation.Should().Be(FileOperationType.Delete);

        (await TrashContainsFolderTitleAsync(folderTitle)).Should().BeTrue();
    }

    [Fact]
    public async Task DeleteBatchItems_PermanentDeleteFolderWithFiles_RemovedFromSource()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var parentId = await GetUserFolderIdAsync(Owner);
        const string folderTitle = "Autotest Delete FolderWithFiles";
        var folder = await CreateFolder(folderTitle, parentId);
        await CreateFile("Autotest Delete InnerFile.docx", folder.Id);

        // Act
        var results = (await _filesOperationsApi.DeleteBatchItemsAsync(
            new DeleteBatchRequestDto { FolderIds = [new(folder.Id)], Immediately = true, ReturnSingleOperation = true },
            TestContext.Current.CancellationToken)).Response;

        // Assert
        var operation = await WaitForBatchDelete(results);
        operation.Operation.Should().Be(FileOperationType.Delete);

        (await FolderContainsFolderTitleAsync(parentId, folderTitle)).Should().BeFalse();
    }

    [Fact]
    public async Task DeleteBatchItems_MultipleFilesAndFolders_AllRemovedFromSource()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var parentId = await GetUserFolderIdAsync(Owner);

        const string fileName1 = "Autotest Batch Delete File1.docx";
        const string fileName2 = "Autotest Batch Delete File2.docx";
        const string folderTitle = "Autotest Batch Delete Folder1";

        var file1 = await CreateFile(fileName1, parentId);
        var file2 = await CreateFile(fileName2, parentId);
        var folder1 = await CreateFolder(folderTitle, parentId);

        // Act
        var results = (await _filesOperationsApi.DeleteBatchItemsAsync(
            new DeleteBatchRequestDto { FileIds = [new(file1.Id), new(file2.Id)], FolderIds = [new(folder1.Id)], Immediately = true, ReturnSingleOperation = true },
            TestContext.Current.CancellationToken)).Response;

        // Assert
        var operation = await WaitForBatchDelete(results);
        operation.Operation.Should().Be(FileOperationType.Delete);

        (await FolderContainsFileTitleAsync(parentId, fileName1)).Should().BeFalse();
        (await FolderContainsFileTitleAsync(parentId, fileName2)).Should().BeFalse();
        (await FolderContainsFolderTitleAsync(parentId, folderTitle)).Should().BeFalse();
    }

    [Fact]
    public async Task DeleteBatchItems_EmptySelection_Accepted()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);

        // Act
        var results = (await _filesOperationsApi.DeleteBatchItemsAsync(
            new DeleteBatchRequestDto { FileIds = [], FolderIds = [], Immediately = true, ReturnSingleOperation = true },
            TestContext.Current.CancellationToken)).Response;

        // Assert - an empty selection is a legal (if pointless) request, and must not throw.
        results.Should().NotBeNull();
    }

    [Fact]
    public async Task DeleteBatchItems_NonExistentFileId_ReturnsNotFound()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);

        // Act & Assert
        var exception = await Assert.ThrowsAsync<ApiException>(async () => await _filesOperationsApi.DeleteBatchItemsAsync(
            new DeleteBatchRequestDto { FileIds = [new(999999999)], Immediately = true, ReturnSingleOperation = true },
            TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(404);
    }

    [Fact]
    public async Task DeleteBatchItems_FileAlreadyInTrash_PermanentlyDeletesAndRemovesFromTrash()
    {
        // Catches: double-delete must work -- move to trash, then delete permanently from trash.
        // Arrange
        await _filesClient.Authenticate(Owner);
        const string fileName = "Autotest Delete FromTrash File.docx";
        var file = await CreateFileInMy(fileName, Owner);

        var moveResults = (await _filesOperationsApi.DeleteBatchItemsAsync(
            new DeleteBatchRequestDto { FileIds = [new(file.Id)], Immediately = false, ReturnSingleOperation = true },
            TestContext.Current.CancellationToken)).Response;
        await WaitForBatchDelete(moveResults);

        // Act
        var results = (await _filesOperationsApi.DeleteBatchItemsAsync(
            new DeleteBatchRequestDto { FileIds = [new(file.Id)], Immediately = true, ReturnSingleOperation = true },
            TestContext.Current.CancellationToken)).Response;

        // Assert
        var operation = await WaitForBatchDelete(results);
        operation.Operation.Should().Be(FileOperationType.Delete);

        (await TrashContainsFileTitleAsync(fileName)).Should().BeFalse();
    }

    /// <summary>
    /// Several files go to the trash in one transaction, a single one goes by itself, and both leave the same: the
    /// folder each came from, no access of the others, the counters of the folders, a restore with the same id.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteBatchItems_FilesOfTwoFoldersToTrash_LeaveTheSameTogetherAndOneByOne(bool together)
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var firstFolder = await CreateFolderInMy("Autotest Delete Together First", Owner);
        var secondFolder = await CreateFolder("Autotest Delete Together Second", firstFolder.Id);
        var shared = await CreateFile("Autotest Delete Together Shared.docx", firstFolder.Id);
        var plain = await CreateFile("Autotest Delete Together Plain.xlsx", firstFolder.Id);
        var nested = await CreateFile("Autotest Delete Together Nested.docx", secondFolder.Id);
        var kept = await CreateFile("Autotest Delete Together Kept.docx", secondFolder.Id);
        FileDto[] files = [shared, plain, nested];

        var user = await InviteContact(EmployeeType.User);
        await _sharingApi.SetFileSecurityInfoAsync(
            shared.Id,
            new SecurityInfoSimpleRequestDto { Share = [new FileShareParams { ShareTo = user.Id, Access = FileShare.Read }], Notify = false },
            TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(user);
        (await _filesApi.GetFileInfoAsync(shared.Id, cancellationToken: TestContext.Current.CancellationToken)).Response.Id.Should().Be(shared.Id);
        await _filesClient.Authenticate(Owner);

        // Act
        FileDto[][] requests = together ? [files] : [.. files.Select(f => new[] { f })];
        foreach (var request in requests)
        {
            DeleteBatchRequestDto body = new() { FileIds = [], Immediately = false, ReturnSingleOperation = true };
            foreach (var file in request)
            {
                body.FileIds.Add(new(file.Id));
            }

            if (together)
            {
                // a file listed twice goes to the trash once
                body.FileIds.Add(new(shared.Id));
            }

            var results = (await _filesOperationsApi.DeleteBatchItemsAsync(body, TestContext.Current.CancellationToken)).Response;
            (await WaitForBatchDelete(results)).Error.Should().BeNullOrEmpty();
        }

        // Assert
        var trash = (await _foldersApi.GetTrashFolderAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;
        trash.Files.OfType<FileDto>().Where(f => files.Any(x => x.Id == f.Id)).Select(f => (f.Id, f.OriginId, f.Title)).Should().BeEquivalentTo(
            new[] { (shared.Id, firstFolder.Id, shared.Title), (plain.Id, firstFolder.Id, plain.Title), (nested.Id, secondFolder.Id, nested.Title) });

        (await _foldersApi.GetFolderInfoAsync(firstFolder.Id, TestContext.Current.CancellationToken)).Response.FilesCount.Should().Be(1);
        (await _foldersApi.GetFolderInfoAsync(secondFolder.Id, TestContext.Current.CancellationToken)).Response.FilesCount.Should().Be(1);
        (await FolderContainsFileTitleAsync(secondFolder.Id, kept.Title)).Should().BeTrue();

        var space = (await _foldersApi.GetFilesUsedSpaceAsync(TestContext.Current.CancellationToken)).Response;
        space.TrashUsedSpace.UsedSpace.Should().Be(files.Sum(f => f.PureContentLength ?? 0));

        await _filesClient.Authenticate(user);
        var exception = await Assert.ThrowsAsync<ApiException>(async () => await _filesApi.GetFileInfoAsync(shared.Id, cancellationToken: TestContext.Current.CancellationToken));
        exception.ErrorCode.Should().Be(403);
        exception.ErrorContent!.ToString().Should().Contain("You don't have enough permission to view the file");

        await _filesClient.Authenticate(Owner);
        var moved = (await _filesOperationsApi.MoveBatchItemsAsync(
            new BatchRequestDto
            {
                DestFolderId = new(firstFolder.Id),
                ConflictResolveType = FileConflictResolveType.Skip,
                FileIds = [new(shared.Id), new(plain.Id), new(nested.Id)],
                FolderIds = [],
                ReturnSingleOperation = true
            }, TestContext.Current.CancellationToken)).Response;
        await WaitLongOperation(StartedOperation(moved)?.Id);

        var restored = (await _foldersApi.GetFolderByFolderIdAsync(firstFolder.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;
        restored.Files.OfType<FileDto>().Select(f => f.Id).Should().BeEquivalentTo(files.Select(f => f.Id));
        restored.Current.FilesCount.Should().Be(4);
    }

    /// <summary>
    /// The same for the files of rooms: they leave the counters of the room and its order, are not counted in the space
    /// of the user, and keep their access, so a link to the file works again after the restore.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteBatchItems_FilesOfRoomsToTrash_LeaveTheSameTogetherAndOneByOne(bool together)
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Delete Together Room");
        var folder = await CreateFolder("Autotest Delete Together Room Folder", room.Id);
        var otherRoom = await CreateCustomRoom("Autotest Delete Together Other Room");
        var linked = await CreateFile("Autotest Delete Together Linked.docx", room.Id);
        var nested = await CreateFile("Autotest Delete Together Nested.docx", folder.Id);
        var other = await CreateFile("Autotest Delete Together Other.xlsx", otherRoom.Id);
        await CreateFile("Autotest Delete Together Kept.docx", folder.Id);
        FileDto[] files = [linked, nested, other];
        var link = (await _filesApi.GetFilePrimaryExternalLinkAsync(linked.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;
        var spaceBefore = (await _foldersApi.GetFilesUsedSpaceAsync(TestContext.Current.CancellationToken)).Response;

        // Act
        FileDto[][] requests = together ? [files] : [.. files.Select(f => new[] { f })];
        foreach (var request in requests)
        {
            DeleteBatchRequestDto body = new() { FileIds = [], Immediately = false, ReturnSingleOperation = true };
            foreach (var file in request)
            {
                body.FileIds.Add(new(file.Id));
            }

            var results = (await _filesOperationsApi.DeleteBatchItemsAsync(body, TestContext.Current.CancellationToken)).Response;
            (await WaitForBatchDelete(results)).Error.Should().BeNullOrEmpty();
        }

        // Assert
        var trash = (await _foldersApi.GetTrashFolderAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;
        trash.Files.OfType<FileDto>().Where(f => files.Any(x => x.Id == f.Id)).Select(f => (f.Id, f.OriginId, f.Title)).Should().BeEquivalentTo(
            new[] { (linked.Id, room.Id, linked.Title), (nested.Id, folder.Id, nested.Title), (other.Id, otherRoom.Id, other.Title) });

        (await _foldersApi.GetFolderInfoAsync(room.Id, TestContext.Current.CancellationToken)).Response.FilesCount.Should().Be(1);
        (await _foldersApi.GetFolderInfoAsync(folder.Id, TestContext.Current.CancellationToken)).Response.FilesCount.Should().Be(1);
        (await _foldersApi.GetFolderInfoAsync(otherRoom.Id, TestContext.Current.CancellationToken)).Response.FilesCount.Should().Be(0);

        var space = (await _foldersApi.GetFilesUsedSpaceAsync(TestContext.Current.CancellationToken)).Response;
        space.TrashUsedSpace.UsedSpace.Should().Be(files.Sum(f => f.PureContentLength ?? 0));
        space.RoomsUsedSpace.UsedSpace.Should().Be(spaceBefore.RoomsUsedSpace.UsedSpace - files.Sum(f => f.PureContentLength ?? 0));
        // the quota of the user leaves out the files that came from a room, told by this tag
        (await FilesTaggedFromRoomAsync(files.Select(f => f.Id))).Should().BeEquivalentTo(files.Select(f => f.Id.ToString()));

        var moved = (await _filesOperationsApi.MoveBatchItemsAsync(
            new BatchRequestDto
            {
                DestFolderId = new(room.Id),
                ConflictResolveType = FileConflictResolveType.Skip,
                FileIds = [new(linked.Id)],
                FolderIds = [],
                ReturnSingleOperation = true
            }, TestContext.Current.CancellationToken)).Response;
        await WaitLongOperation(StartedOperation(moved)?.Id);

        var linkAfter = (await _filesApi.GetFilePrimaryExternalLinkAsync(linked.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;
        linkAfter.SharedLink.Id.Should().Be(link.SharedLink.Id);
        (await _foldersApi.GetFolderInfoAsync(room.Id, TestContext.Current.CancellationToken)).Response.FilesCount.Should().Be(2);
    }

    /// <summary>
    /// The contents of files deleted together are taken off the quota once for an owner: the rows of the portal and of
    /// both owners go back to what they were before the files were created.
    /// </summary>
    [Fact]
    public async Task DeleteBatchItems_FilesOfTwoOwnersImmediately_ReturnTheQuotaOfThePortalAndOfBoth()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var user = await InviteContact(EmployeeType.User);
        var room = await CreateCustomRoom("Autotest Delete Quota Room");
        await _roomsApi.SetRoomSecurityAsync(
            room.Id,
            new RoomInvitationRequest { Invitations = [new RoomInvitation { Id = user.Id, Access = FileShare.ContentCreator }], Notify = false },
            TestContext.Current.CancellationToken);
        await CreateFile("Autotest Delete Quota Kept.docx", room.Id);
        await _filesClient.Authenticate(user);
        await CreateFile("Autotest Delete Quota Kept User.docx", room.Id);
        var before = await FilesQuotaAsync();

        await _filesClient.Authenticate(Owner);
        List<int> fileIds = [(await CreateFile("Autotest Delete Quota First.docx", room.Id)).Id, (await CreateFile("Autotest Delete Quota Second.xlsx", room.Id)).Id];
        await _filesClient.Authenticate(user);
        fileIds.Add((await CreateFile("Autotest Delete Quota Third.docx", room.Id)).Id);
        fileIds.Add((await CreateFile("Autotest Delete Quota Fourth.pptx", room.Id)).Id);
        (await FilesQuotaAsync()).Should().NotBeEquivalentTo(before);

        // Act
        await _filesClient.Authenticate(Owner);
        DeleteBatchRequestDto body = new() { FileIds = [], Immediately = true, ReturnSingleOperation = true };
        foreach (var fileId in fileIds)
        {
            body.FileIds.Add(new(fileId));
        }

        var results = (await _filesOperationsApi.DeleteBatchItemsAsync(body, TestContext.Current.CancellationToken)).Response;
        (await WaitForBatchDelete(results)).Error.Should().BeNullOrEmpty();

        // Assert
        (await FilesQuotaAsync()).Should().BeEquivalentTo(before);
    }

    /// <summary>
    /// A file somebody else moves to another folder while the batch is being written is not taken for a moved one and
    /// is not sent to the trash from the folder it is in now: the batch gives way, the files still in their folder go
    /// one by one, the operation reports the moved one as not found, and the counters of the folders match what is in
    /// them. The other move is played by a transaction of the test, which holds the row until the deletion waits for it.
    /// </summary>
    [Fact]
    public async Task DeleteBatchItems_FileMovedByAnotherWriteMeanwhile_StaysWhereItWasMovedAndCountersMatchTheContents()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Delete Meanwhile Room");
        var source = await CreateFolder("Autotest Delete Meanwhile Source", room.Id);
        var other = await CreateFolder("Autotest Delete Meanwhile Other", room.Id);
        List<int> fileIds = [];
        for (var i = 0; i < 3; i++)
        {
            fileIds.Add((await CreateFile($"Autotest Delete Meanwhile {i}.docx", source.Id)).Id);
        }

        DeleteBatchRequestDto body = new() { FileIds = [.. fileIds.Select(id => new DeleteBatchRequestDtoAllOfFileIds(id))], Immediately = false, ReturnSingleOperation = true };

        List<FileOperationDto> results;
        await using (var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken))
        {
            await using var transaction = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);
            await using var move = connection.CreateCommand();
            move.Transaction = transaction;
            move.CommandText =
                $"UPDATE files_file SET folder_id = {other.Id} WHERE id = {fileIds[^1]} AND tenant_id = {TenantId}";
            await move.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);

            // Act
            results = (await _filesOperationsApi.DeleteBatchItemsAsync(body, TestContext.Current.CancellationToken)).Response;
            await Fixture.WaitForLockWaitAsync(["files_file", source.Id.ToString(), fileIds[^1].ToString()], TestContext.Current.CancellationToken);

            move.CommandText =
                $"""
                UPDATE files_folder SET filesCount = filesCount - 1 WHERE id = {source.Id};
                UPDATE files_folder SET filesCount = filesCount + 1 WHERE id = {other.Id};
                """;
            await move.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        (await WaitForBatchDelete(results)).Error.Should().Be("The required file was not found");

        // Assert
        var trash = (await _foldersApi.GetTrashFolderAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;
        trash.Files.OfType<FileDto>().Select(f => f.Id).Should().BeEquivalentTo(fileIds[..^1]);
        var moved = (await _foldersApi.GetFolderByFolderIdAsync(other.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;
        moved.Files.OfType<FileDto>().Select(f => f.Id).Should().Equal(fileIds[^1]);
        (await _foldersApi.GetFolderInfoAsync(source.Id, TestContext.Current.CancellationToken)).Response.FilesCount.Should().Be(0);
        (await _foldersApi.GetFolderInfoAsync(other.Id, TestContext.Current.CancellationToken)).Response.FilesCount.Should().Be(1);
        (await _foldersApi.GetFolderInfoAsync(room.Id, TestContext.Current.CancellationToken)).Response.FilesCount.Should().Be(1);
    }

    /// <summary>The space of the file contents as it is stored: the row of the portal and the rows of the accounts.</summary>
    private async Task<Dictionary<string, long>> FilesQuotaAsync()
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT user_id, counter FROM tenants_quotarow WHERE tenant = @tenant AND path = '/files/'";
        command.Parameters.AddWithValue("@tenant", TenantId);

        var rows = new Dictionary<string, long>();
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            rows[reader.GetGuid(0).ToString()] = reader.GetInt64(1);
        }

        return rows;
    }

    private async Task<List<string>> FilesTaggedFromRoomAsync(IEnumerable<int> fileIds)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText =
            $"""
            SELECT l.entry_id FROM files_tag t JOIN files_tag_link l ON l.tenant_id = t.tenant_id AND l.tag_id = t.id
            WHERE t.flag = {(int)TagType.FromRoom} AND l.entry_type = 2 AND l.entry_id IN ({string.Join(',', fileIds.Select(id => $"'{id}'"))})
            """;

        var ids = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            ids.Add(reader.GetString(0));
        }

        return ids;
    }
}
