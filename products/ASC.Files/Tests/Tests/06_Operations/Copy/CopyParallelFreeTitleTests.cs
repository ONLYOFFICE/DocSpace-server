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
/// Copies that run at the same time into one folder and keep both entries
/// (<see cref="FileConflictResolveType.Duplicate"/>): each copy gets a title of its own.
/// </summary>
[Trait("Category", "Operations")]
[Trait("Feature", "Files")]
public class CopyParallelFreeTitleTests(
    AspireAppFixture fixture)
    : CopyTestBase(fixture)
{
    private const int Operations = 6;
    private const int EntriesPerOperation = 4;

    [Fact]
    public async Task CopyFiles_InParallelWithDuplicate_GivesEveryCopyItsOwnTitle()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var source = await CreateFolderInMy("Autotest parallel copy files source", Owner);
        var destination = await CreateFolderInMy("Autotest parallel copy files destination", Owner);

        var fileIds = new List<int>();
        for (var i = 0; i < EntriesPerOperation; i++)
        {
            fileIds.Add((await CreateFile($"Autotest parallel copy {i}.docx", source.Id)).Id);
        }

        // Act
        await CopyInParallel(BuildCopyRequest(destination.Id, FileConflictResolveType.Duplicate, fileIds: fileIds));

        // Assert
        var titles = FileTitles(await GetFolderContent(destination.Id));

        titles.Should().HaveCount(Operations * EntriesPerOperation);
        titles.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task CopyFolders_InParallelWithDuplicate_GivesEveryCopyItsOwnTitle()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var source = await CreateFolderInMy("Autotest parallel copy folders source", Owner);
        var destination = await CreateFolderInMy("Autotest parallel copy folders destination", Owner);

        var folderIds = new List<int>();
        for (var i = 0; i < EntriesPerOperation; i++)
        {
            folderIds.Add((await CreateFolder($"Autotest parallel copy {i}", source.Id)).Id);
        }

        // Act
        await CopyInParallel(BuildCopyRequest(destination.Id, FileConflictResolveType.Duplicate, folderIds: folderIds));

        // Assert
        var titles = FolderTitles(await GetFolderContent(destination.Id));

        titles.Should().HaveCount(Operations * EntriesPerOperation);
        titles.Should().OnlyHaveUniqueItems();
    }

    /// <summary>
    /// Starts the same copy <see cref="Operations"/> times at once and waits for every operation to finish.
    /// </summary>
    private async Task CopyInParallel(BatchRequestDto request)
    {
        var started = await Task.WhenAll(Enumerable.Range(0, Operations)
            .Select(_ => _filesOperationsApi.CopyBatchItemsAsync(request, TestContext.Current.CancellationToken)));

        foreach (var operation in started)
        {
            await WaitLongOperation(StartedOperation(operation.Response)?.Id, TimeSpan.FromSeconds(60));
        }
    }
}
