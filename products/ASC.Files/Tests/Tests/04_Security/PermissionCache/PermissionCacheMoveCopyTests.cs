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

namespace ASC.Files.Tests.Tests._04_Security.PermissionCache;

/// <summary>
/// Move and copy (SEC-007d), by room membership only: a file that lives in a room is readable by that room's members and by no one
/// else, wherever the file was before. Individual shares across a move or a copy are not asserted: the API documents nothing
/// about them.
/// </summary>
[Trait("Category", "Security")]
[Trait("Feature", "PermissionCache")]
public class PermissionCacheMoveCopyTests(AspireAppFixture fixture) : PermissionCacheTestBase(fixture)
{
    private sealed record Scene(Actor User, Actor Admin, string MarkerA, string MarkerC, int RoomA, int RoomB, int RoomC, int FileA, int FileC);

    /// <summary>Rooms A and B (each with its own member) and an independent room C with a file of its own.</summary>
    private async Task<Scene> CreateScene(string stamp)
    {
        var (user, admin) = await EnrolActors();
        var markerA = $"<p>move A {stamp}</p>";
        var markerC = $"<p>move C {stamp}</p>";
        var roomA = await CreateEditingRoom($"Autotest Move A {stamp}");
        var roomB = await CreateEditingRoom($"Autotest Move B {stamp}");
        var roomC = await CreateEditingRoom($"Autotest Move C {stamp}");
        var fileA = await HtmlInFolder(roomA, $"Autotest Move File {stamp}", markerA);
        var fileC = await HtmlInFolder(roomC, $"Autotest Move Other {stamp}", markerC);

        // The User belongs to A and C, the RoomAdmin to B and C.
        await SetMember(roomA, user, FileShare.Editing);
        await SetMember(roomB, admin, FileShare.Editing);
        await SetMember(roomC, user, FileShare.Editing);
        await SetMember(roomC, admin, FileShare.Editing);

        return new Scene(user, admin, markerA, markerC, roomA, roomB, roomC, fileA, fileC);
    }

    private async Task<int> FolderOf(int fileId)
    {
        return (await GetFile(fileId)).FolderId;
    }

    private async Task<List<int>> FilesIn(int folderId)
    {
        var (files, _) = await _06_Operations.FolderListing.ReadAsync(_foldersApi, folderId, TestContext.Current.CancellationToken);

        return [.. files.Select(f => f.Id).Order()];
    }

    /// <summary>
    /// The listing of a folder, read again for up to 10 s until <paramref name="done"/> holds; the last listing is returned as it
    /// is. The run of 2026-12-21 listed room B empty right after the move while the file already named B as its folder.
    /// </summary>
    private async Task<List<int>> FilesInWithin(int folderId, Func<List<int>, bool> done)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        var ids = await FilesIn(folderId);

        while (!done(ids) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(250, TestContext.Current.CancellationToken);
            ids = await FilesIn(folderId);
        }

        return ids;
    }

    private async Task Run(bool move, int fileId, int destFolderId)
    {
        var request = new BatchRequestDto
        {
            ReturnSingleOperation = true,
            DestFolderId = new(destFolderId),
            ConflictResolveType = FileConflictResolveType.Skip,
            DeleteAfter = move,
            FileIds = [new(fileId)],
            FolderIds = []
        };

        var started = move
            ? await _filesOperationsApi.MoveBatchItemsAsync(request, TestContext.Current.CancellationToken)
            : await _filesOperationsApi.CopyBatchItemsAsync(request, TestContext.Current.CancellationToken);

        // Waited for by its own id. A move that finished before the first status read is no longer listed (the run of
        // 2026-12-21 got an empty list twice), so the answer of the start stands for it then; the callers check where the
        // file ended up.
        started.Response.Should().NotBeEmpty("the start answers with its operation");
        var statuses = await WaitLongOperation(StartedOperation(started.Response)!.Id);

        if (statuses is not { Count: > 0 })
        {
            statuses = started.Response;
        }

        statuses.Should().OnlyContain(s => string.IsNullOrEmpty(s.Error), "the job ends without an error");
    }

    [Fact]
    public async Task CopyBatchItems_CopyIntoAnotherRoom_IsOpenedByThatRoomsMembersAndTheSourceAndEverythingElseKeepTheirRights()
    {
        // Arrange
        var s = await CreateScene(Guid.NewGuid().ToString("N")[..10]);
        await ExpectReads(s.User, s.FileA, s.MarkerA, "before");
        await ExpectDenied(s.Admin, s.FileA, "before");
        var roomCBefore = await FilesInWithin(s.RoomC, ids => ids.Contains(s.FileC));
        var roomABefore = await FilesInWithin(s.RoomA, ids => ids.Contains(s.FileA));

        // Act
        await Run(move: false, s.FileA, s.RoomB);

        // Assert
        var copyId = (await FilesIn(s.RoomB)).Should().ContainSingle("the finished job names the copy").Which;
        copyId.Should().NotBe(s.FileA, "a copy is a new file");

        // The copy lives in room B and B's member reads it; A's member, who is not in B, is refused the copy.
        (await FolderOf(copyId)).Should().Be(s.RoomB);
        await ExpectReads(s.Admin, copyId, s.MarkerA, "copy, B's member");
        await ExpectDenied(s.User, copyId, "copy, A's member");

        // The source stays where it was with its readers unchanged.
        (await FolderOf(s.FileA)).Should().Be(s.RoomA);
        await ExpectReads(s.User, s.FileA, s.MarkerA, "source after copy");
        await ExpectDenied(s.Admin, s.FileA, "source after copy");
        (await FilesIn(s.RoomA)).Should().Equal(roomABefore);

        // The independent room C is untouched.
        (await FilesIn(s.RoomC)).Should().Equal(roomCBefore);
        await ExpectReads(s.User, s.FileC, s.MarkerC, "room C");
        await ExpectReads(s.Admin, s.FileC, s.MarkerC, "room C");
    }

    [Fact]
    public async Task MoveBatchItems_FileMovedToAnotherRoom_FollowsThatRoomsMembersAtOnce()
    {
        // Arrange
        var s = await CreateScene(Guid.NewGuid().ToString("N")[..10]);
        await ExpectReads(s.User, s.FileA, s.MarkerA, "before");
        await ExpectDenied(s.Admin, s.FileA, "before");
        var roomCBefore = await FilesInWithin(s.RoomC, ids => ids.Contains(s.FileC));

        // Act
        await Run(move: true, s.FileA, s.RoomB);

        // Assert - the file is in room B, listed there and no longer in A.
        (await FolderOf(s.FileA)).Should().Be(s.RoomB);
        (await FilesInWithin(s.RoomB, ids => ids.Contains(s.FileA))).Should().Contain(s.FileA);
        (await FilesInWithin(s.RoomA, ids => !ids.Contains(s.FileA))).Should().NotContain(s.FileA);

        // B's member reads it and A's member no longer does.
        await ExpectReads(s.Admin, s.FileA, s.MarkerA, "after the move");
        await ExpectDenied(s.User, s.FileA, "after the move");

        // The independent room C is untouched.
        (await FilesIn(s.RoomC)).Should().Equal(roomCBefore);
        await ExpectReads(s.User, s.FileC, s.MarkerC, "room C");
        await ExpectReads(s.Admin, s.FileC, s.MarkerC, "room C");
    }

    [Fact]
    public async Task MoveBatchItems_FileMovedInsideItsRoom_KeepsTheSameReadersAndNobodyGainsIt()
    {
        // Arrange
        var stamp = Guid.NewGuid().ToString("N")[..10];
        var s = await CreateScene(stamp);
        var sub = await CreateFolder($"Autotest Move Sub {stamp}", s.RoomA);
        await ExpectReads(s.User, s.FileA, s.MarkerA, "before");
        await ExpectDenied(s.Admin, s.FileA, "before");
        var roomCBefore = await FilesInWithin(s.RoomC, ids => ids.Contains(s.FileC));
        var roomBBefore = await FilesIn(s.RoomB);

        // Act
        await Run(move: true, s.FileA, sub.Id);

        // Assert
        (await FolderOf(s.FileA)).Should().Be(sub.Id);
        await ExpectReads(s.User, s.FileA, s.MarkerA, "in the subfolder");
        await ExpectDenied(s.Admin, s.FileA, "in the subfolder");

        // The independent rooms are untouched, in content and for both readers.
        (await FilesIn(s.RoomC)).Should().Equal(roomCBefore);
        (await FilesIn(s.RoomB)).Should().Equal(roomBBefore);
        await ExpectReads(s.User, s.FileC, s.MarkerC, "room C");
        await ExpectReads(s.Admin, s.FileC, s.MarkerC, "room C");
    }
}
