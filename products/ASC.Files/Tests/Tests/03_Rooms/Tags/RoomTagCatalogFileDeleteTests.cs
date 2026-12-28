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

namespace ASC.Files.Tests.Tests._03_Rooms.Tags;

[Trait("Category", "Rooms")]
public class RoomTagCatalogFileDeleteTests(
    AspireAppFixture fixture)
    : RoomsPermissionsTestBase(fixture)
{
    [Fact]
    public async Task TagOfTheCatalogWithoutRooms_StaysWhenAFileWithoutTagsIsDeleted()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        const string tagName = "Autotest Catalog Tag Kept";
        await _roomsApi.CreateRoomTagAsync(new CreateTagRequestDto(tagName), TestContext.Current.CancellationToken);
        const string fileName = "Autotest Catalog Tag File.docx";
        var file = await CreateFileInMy(fileName, Owner);

        // Act: the file was never opened, marked or put anywhere, so it has no tag of its own
        DeleteBatchRequestDto body = new() { FolderIds = [], FileIds = [new(file.Id)], Immediately = true, ReturnSingleOperation = true };
        var results = (await _filesOperationsApi.DeleteBatchItemsAsync(body, TestContext.Current.CancellationToken)).Response;
        if (results.Count == 0 || results.Exists(r => !r.Finished))
        {
            results = await WaitLongOperation(StartedOperation(results)?.Id) ?? [];
        }

        // Assert
        results.Should().NotBeEmpty().And.OnlyContain(r => r.Finished && string.IsNullOrEmpty(r.Error));

        var content = (await _foldersApi.GetFolderByFolderIdAsync(file.FolderId, cancellationToken: TestContext.Current.CancellationToken)).Response;
        content.Files.Exists(f => f.Title == fileName).Should().BeFalse("the delete removed the file");

        var list = (await _roomsApi.GetRoomTagsInfoAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;
        list.Should().Contain(tagName);
    }
}
