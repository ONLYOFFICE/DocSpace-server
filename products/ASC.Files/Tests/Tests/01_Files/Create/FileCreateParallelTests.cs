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

namespace ASC.Files.Tests.Tests._01_Files.Create;

/// <summary>
/// New files created at the same moment: each gets an id of its own and every creation succeeds, also when the
/// creations outnumber the ids one reservation covers.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "Files")]
public class FileCreateParallelTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    private const int Files = 40;

    [Fact]
    public async Task CreateFiles_InParallel_GiveEveryFileItsOwnId()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var folder = await CreateFolderInMy("Autotest parallel create", Owner);

        // Act
        var created = await Task.WhenAll(Enumerable.Range(0, Files).Select(
            i => CreateFile($"Autotest parallel create {i}.docx", folder.Id)));

        // Assert
        created.Select(f => f.Id).Should().OnlyHaveUniqueItems();
        created.Should().OnlyContain(f => f.Id > 0 && f.Version == 1 && f.FolderId == folder.Id);

        var content = (await _foldersApi.GetFolderByFolderIdAsync(folder.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;

        content.Files.Should().HaveCount(Files);
    }

    [Fact]
    public async Task CreateFiles_InTwoFoldersInParallel_NoIdIsGivenTwice()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var first = await CreateFolderInMy("Autotest parallel create first", Owner);
        var second = await CreateFolderInMy("Autotest parallel create second", Owner);

        // Act
        var created = await Task.WhenAll(Enumerable.Range(0, Files).Select(
            i => CreateFile($"Autotest parallel create {i}.docx", i % 2 == 0 ? first.Id : second.Id)));

        // Assert
        created.Select(f => f.Id).Should().OnlyHaveUniqueItems();

        var newFile = await CreateFile("Autotest parallel create after.docx", first.Id);

        created.Select(f => f.Id).Should().NotContain(newFile.Id);
    }
}
