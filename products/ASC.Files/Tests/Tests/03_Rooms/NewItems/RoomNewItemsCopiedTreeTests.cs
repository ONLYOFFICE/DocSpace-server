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


namespace ASC.Files.Tests.Tests._03_Rooms.NewItems;

/// <summary>
/// A folder with files and a subfolder copied or moved into a room by one operation: every file of it is new for a
/// member of the room, and for nobody who brought it there.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "NewItems")]
public class RoomNewItemsCopiedTreeTests(AspireAppFixture fixture) : RoomNewItemsTestBase(fixture)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TreeBroughtIntoRoom_EveryFileIsNewForAMemberAndNotForTheOwner(bool move)
    {
        // Arrange
        var (room, member) = await CreateRoomWithVisitor("Autotest New Tree Room", FileShare.Read);
        var source = await CreateFolderInMy("Autotest New Tree Source", Owner);
        var folder = await CreateFolder("Autotest New Tree", source.Id);
        var inner = await CreateFolder("Autotest New Tree Inner", folder.Id);
        var files = await Task.WhenAll(Enumerable.Range(1, 3).Select(i => CreateFile($"Autotest New Tree {i}.docx", folder.Id)));
        var innerFiles = await Task.WhenAll(Enumerable.Range(1, 2).Select(i => CreateFile($"Autotest New Tree Inner {i}.docx", inner.Id)));
        var titles = files.Concat(innerFiles).Select(f => f.Title).ToList();

        BatchRequestDto request = new()
        {
            DestFolderId = new BatchRequestDtoAllOfDestFolderId(room.Id),
            ConflictResolveType = FileConflictResolveType.Skip,
            FileIds = [],
            FolderIds = [new BatchRequestDtoAllOfFolderIds(folder.Id)],
            DeleteAfter = false,
            Content = false,
            ReturnSingleOperation = true
        };

        // Act
        var results = move
            ? (await _filesOperationsApi.MoveBatchItemsAsync(request, TestContext.Current.CancellationToken)).Response
            : (await _filesOperationsApi.CopyBatchItemsAsync(request, TestContext.Current.CancellationToken)).Response;

        if (results.Count == 0 || results.Exists(r => !r.Finished))
        {
            results = await WaitLongOperation(StartedOperation(results)?.Id) ?? [];
        }

        results.Should().NotBeEmpty().And.OnlyContain(r => r.Finished && string.IsNullOrEmpty(r.Error));

        // Assert
        await _filesClient.Authenticate(member);
        var news = await PollNewsTitles(room.Id, found => titles.TrueForAll(found.Contains));
        news.Should().BeEquivalentTo(titles);

        // asked after the marks of the member were seen: the marks are written by a queued task
        await _filesClient.Authenticate(Owner);
        TitlesOf((await _roomsApi.GetNewRoomItemsAsync(room.Id, TestContext.Current.CancellationToken)).Response).Should().BeEmpty();
    }
}
