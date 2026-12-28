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
/// A folder with files and a subfolder, copied, moved and deleted as a whole: what the folders above it count, what
/// the room and the portal hold, and what the result lists. The same tree goes through a room and through My documents.
/// </summary>
[Trait("Category", "Operations")]
[Trait("Feature", "FileOperations")]
public class FolderTreeOperationsTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    private const int FilesInTree = 12;
    private const int FilesInInner = 8;
    private const int Files = FilesInTree + FilesInInner;
    private const int Folders = 2;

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

    private static long UsersQuota(Dictionary<string, long> rows)
    {
        return rows.Where(r => r.Key != Guid.Empty.ToString()).Sum(r => r.Value);
    }

    private sealed record Tree(FolderDto Folder, FolderDto Inner, List<string> Titles, List<string> InnerTitles, long Size);

    private async Task<(FolderDto Source, FolderDto Destination)> ContainersAsync(bool inRooms)
    {
        return inRooms
            ? (await CreateCustomRoom("Autotest Tree Source Room"), await CreateCustomRoom("Autotest Tree Destination Room"))
            : (await CreateFolderInMy("Autotest Tree Source", Owner), await CreateFolderInMy("Autotest Tree Destination", Owner));
    }

    private async Task<Tree> TreeAsync(int parentId)
    {
        var folder = await CreateFolder("Autotest Tree", parentId);
        var inner = await CreateFolder("Autotest Tree Inner", folder.Id);

        var files = await Task.WhenAll(Enumerable.Range(1, FilesInTree).Select(i => CreateFile($"Autotest Tree {i}.docx", folder.Id)));
        var innerFiles = await Task.WhenAll(Enumerable.Range(1, FilesInInner).Select(i => CreateFile($"Autotest Tree Inner {i}.docx", inner.Id)));

        var size = files.Concat(innerFiles).Sum(f => f.PureContentLength ?? 0);
        size.Should().BePositive();

        return new Tree(folder, inner, files.Select(f => f.Title).ToList(), innerFiles.Select(f => f.Title).ToList(), size);
    }

    private static BatchRequestDto Request(int destinationId, int folderId)
    {
        return new BatchRequestDto
        {
            DestFolderId = new BatchRequestDtoAllOfDestFolderId(destinationId),
            ConflictResolveType = FileConflictResolveType.Skip,
            FileIds = [],
            FolderIds = [new BatchRequestDtoAllOfFolderIds(folderId)],
            DeleteAfter = false,
            Content = false,
            ReturnSingleOperation = true
        };
    }

    private async Task FinishedWithoutErrorAsync(List<FileOperationDto> results)
    {
        if (results.Count == 0 || results.Exists(r => !r.Finished))
        {
            results = await WaitLongOperation(StartedOperation(results)?.Id) ?? [];
        }

        results.Should().NotBeEmpty().And.OnlyContain(r => r.Finished && string.IsNullOrEmpty(r.Error));
    }

    private async Task<FolderDto> FolderAsync(int folderId)
    {
        return (await _foldersApi.GetFolderInfoAsync(folderId, TestContext.Current.CancellationToken)).Response;
    }

    private async Task<FolderContentDto> ContentAsync(int folderId)
    {
        return (await _foldersApi.GetFolderByFolderIdAsync(folderId, cancellationToken: TestContext.Current.CancellationToken)).Response;
    }

    private async Task HoldsTheTreeAsync(int containerId, Tree tree, bool isRoom)
    {
        var container = await FolderAsync(containerId);
        container.FilesCount.Should().Be(Files);
        container.FoldersCount.Should().Be(Folders);

        if (isRoom)
        {
            container.UsedSpace.Should().Be(tree.Size);
        }
    }

    private async Task HoldsNothingAsync(int containerId, bool isRoom)
    {
        var container = await FolderAsync(containerId);
        container.FilesCount.Should().Be(0);
        container.FoldersCount.Should().Be(0);

        if (isRoom)
        {
            container.UsedSpace.Should().Be(0);
        }

        var content = await ContentAsync(containerId);
        content.Folders.Should().BeEmpty();
        content.Files.Should().BeEmpty();
    }

    private async Task ListsTheTreeAsync(int folderId, Tree tree)
    {
        var folder = await FolderAsync(folderId);
        folder.FilesCount.Should().Be(Files);
        folder.FoldersCount.Should().Be(1);

        var content = await ContentAsync(folderId);
        content.Files.Select(f => f.Title).Should().BeEquivalentTo(tree.Titles);

        var inner = content.Folders.OfType<FolderDto>().Single();
        inner.FilesCount.Should().Be(FilesInInner);
        (await ContentAsync(inner.Id)).Files.Select(f => f.Title).Should().BeEquivalentTo(tree.InnerTitles);
    }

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
}
