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

namespace ASC.Files.Tests.Tests._06_Operations;

/// <summary>
/// Shared by the folder tree suites of the copy, move and delete operations: a folder with files and a subfolder
/// built in a room or in My documents, a folder with a file another member locked or has open in the editor, and
/// the reads the three suites assert on (the counters of a folder, its listing, the quota rows of the portal).
/// </summary>
public abstract class FolderTreeTestBase(AspireAppFixture fixture) : BaseTest(fixture)
{
    protected const int FilesInTree = 12;
    protected const int FilesInInner = 8;
    protected const int Files = FilesInTree + FilesInInner;
    protected const int Folders = 2;

    protected const string LockedMessage = "The file is currently locked by another user";

    protected static long UsersQuota(Dictionary<string, long> rows)
    {
        return rows.Where(r => r.Key != Guid.Empty.ToString()).Sum(r => r.Value);
    }

    protected sealed record Tree(FolderDto Folder, FolderDto Inner, List<string> Titles, List<string> InnerTitles, long Size);

    protected async Task<(FolderDto Source, FolderDto Destination)> ContainersAsync(bool inRooms)
    {
        return inRooms
            ? (await CreateCustomRoom("Autotest Tree Source Room"), await CreateCustomRoom("Autotest Tree Destination Room"))
            : (await CreateFolderInMy("Autotest Tree Source", Owner), await CreateFolderInMy("Autotest Tree Destination", Owner));
    }

    protected async Task<Tree> TreeAsync(int parentId)
    {
        var folder = await CreateFolder("Autotest Tree", parentId);
        var inner = await CreateFolder("Autotest Tree Inner", folder.Id);

        var files = await Task.WhenAll(Enumerable.Range(1, FilesInTree).Select(i => CreateFile($"Autotest Tree {i}.docx", folder.Id)));
        var innerFiles = await Task.WhenAll(Enumerable.Range(1, FilesInInner).Select(i => CreateFile($"Autotest Tree Inner {i}.docx", inner.Id)));

        var size = files.Concat(innerFiles).Sum(f => f.PureContentLength ?? 0);
        size.Should().BePositive();

        return new Tree(folder, inner, files.Select(f => f.Title).ToList(), innerFiles.Select(f => f.Title).ToList(), size);
    }

    protected async Task FinishedWithoutErrorAsync(List<FileOperationDto> results)
    {
        if (results.Count == 0 || results.Exists(r => !r.Finished))
        {
            results = await WaitLongOperation(StartedOperation(results)?.Id) ?? [];
        }

        results.Should().NotBeEmpty().And.OnlyContain(r => r.Finished && string.IsNullOrEmpty(r.Error));
    }

    protected async Task<FolderDto> FolderAsync(int folderId)
    {
        return (await _foldersApi.GetFolderInfoAsync(folderId, TestContext.Current.CancellationToken)).Response;
    }

    protected async Task<FolderContentDto> ContentAsync(int folderId)
    {
        return (await _foldersApi.GetFolderByFolderIdAsync(folderId, cancellationToken: TestContext.Current.CancellationToken)).Response;
    }

    protected async Task HoldsTheTreeAsync(int containerId, Tree tree, bool isRoom)
    {
        var container = await FolderAsync(containerId);
        container.FilesCount.Should().Be(Files);
        container.FoldersCount.Should().Be(Folders);

        if (isRoom)
        {
            container.UsedSpace.Should().Be(tree.Size);
        }
    }

    protected async Task HoldsNothingAsync(int containerId, bool isRoom)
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

    protected async Task ListsTheTreeAsync(int folderId, Tree tree)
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

    protected async Task<Dictionary<string, long>> FilesQuotaAsync()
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

    protected sealed record Held(FolderDto Folder, FolderDto Destination, FileDto Free, FileDto? Locked, List<string> Titles);

    /// <summary>
    /// A room with a folder of three files and an empty destination folder. The owner locks one file and opens another
    /// in the editor, as asked; the client is left acting as a second manager of the room, for whom both are held.
    /// </summary>
    protected async Task<Held> HeldAsync(bool locked, bool edited)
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

    protected async Task StaysAsync(Held held)
    {
        (await ContentAsync(held.Folder.Id)).Files.Select(f => f.Title).Should().BeEquivalentTo(held.Titles);

        var destination = await ContentAsync(held.Destination.Id);
        destination.Files.Should().BeEmpty();
        destination.Folders.Should().BeEmpty();
    }

    protected static BatchRequestDto Request(int destinationId, int? folderId = null, int? fileId = null)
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
    protected async Task<string?> ErrorOfAsync(List<FileOperationDto> results)
    {
        if (results.Count == 0 || results.Exists(r => !r.Finished))
        {
            results = await WaitLongOperation(StartedOperation(results)?.Id) ?? [];
        }

        results.Should().NotBeEmpty().And.OnlyContain(r => r.Finished);

        return results.Select(r => r.Error).FirstOrDefault(e => !string.IsNullOrEmpty(e));
    }
}
