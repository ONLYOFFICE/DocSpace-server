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
// design elements, icons, logos, and text, are the property of
// Ascensio System SIA and are protected by copyright and trademark laws.
// These elements may not be used in derivative works or modified in any way
// without prior written permission from Ascensio System SIA.
//
// Pursuant to Section 7 § 3(b) of the License you must retain the original
// Product logo when distributing the program. Pursuant to Section 7 § 3(e) we
// decline to grant you any rights under trademark law for use of our trademarks.
//
// SPDX-License-Identifier: AGPL-3.0-only

namespace ASC.Files.Tests.Tests._06_Operations.CheckMoveCopy;

/// <summary>
/// A preflight (<c>GET /files/fileops/move</c>, <c>GET /files/fileops/checkdestfolder</c>) has to agree with the
/// operation it announces. The contract used here is the answer of the real copy on the same input, which is why each
/// test first lets the operation speak.
/// </summary>
[Trait("Category", "Operations")]
public class PreflightAgreesWithOperationTests(
    AspireAppFixture fixture)
    : CheckMoveCopyTestBase(fixture)
{
    [Fact]
    public async Task CheckMove_ContentTrue_ReportsTheClashesThatTheRealCopyResolves()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var myDocs = await GetUserFolderIdAsync(Owner);
        var source = await CreateFolder("Autotest Content Source", myDocs);
        var dest = await CreateFolder("Autotest Content Dest", myDocs);
        var sourceA = await CreateFile("a.docx", source.Id);
        var sourceB = await CreateFile("b.docx", source.Id);
        await CreateFile("a.docx", dest.Id);
        await CreateFile("b.docx", dest.Id);
        var untouched = await TitlesIn(dest.Id);

        // Premise 1: addressing the same files by id, the preflight does see both clashes
        var byId = await CheckMoveOrCopy(destFolderId: dest.Id, fileIds: [sourceA.Id, sourceB.Id]);
        byId.Titles.Should().BeEquivalentTo(["a.docx", "b.docx"]);

        // Premise 2: the real copy of the folder content treats them as clashes too: with Skip it leaves the destination as it was
        await _filesOperationsApi.CopyBatchItemsAsync(
            new BatchRequestDto
            {
                DestFolderId = new BatchRequestDtoAllOfDestFolderId(dest.Id),
                ConflictResolveType = FileConflictResolveType.Skip,
                FolderIds = [new BatchRequestDtoAllOfFolderIds(source.Id)],
                FileIds = [],
                DeleteAfter = false,
                Content = true
            },
            TestContext.Current.CancellationToken);
        await WaitLongOperation();

        (await TitlesIn(dest.Id)).Should().BeEquivalentTo(untouched);
        untouched.Should().HaveCount(2);

        // Act
        var preflight = await CheckMoveOrCopy(destFolderId: dest.Id, folderIds: [source.Id], content: true);

        // Assert - content=true used to be ignored and the preflight answered an empty list despite the clashes
        preflight.StatusCode.Should().Be(HttpStatusCode.OK);
        preflight.Titles.Should().BeEquivalentTo(["a.docx", "b.docx"]);
    }

    [Fact]
    public async Task CheckDestFolder_RepeatedFileId_DoesNotTurnAllAllowedIntoPartAllowed()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var myDocs = await GetUserFolderIdAsync(Owner);
        var file = await CreateFile("Autotest Dest Repeated.docx", myDocs);
        var room = await CreateCustomRoom("Autotest Dest Repeated Room");

        // Premise: the same file listed once is fully accepted
        var once = await _filesOperationsApi.CheckMoveOrCopyDestFolderAsync(
            fileIds: Ids(file.Id), destFolderId: room.Id.ToString(CultureInfo.InvariantCulture), cancellationToken: TestContext.Current.CancellationToken);
        once.Response.Result.Should().Be(CheckDestFolderResult.AllAllowed);

        // Act
        var twice = await _filesOperationsApi.CheckMoveOrCopyDestFolderAsync(
            fileIds: Ids(file.Id, file.Id), destFolderId: room.Id.ToString(CultureInfo.InvariantCulture), cancellationToken: TestContext.Current.CancellationToken);

        // Assert - the repeated id used to count as a refused file
        twice.Response.Result.Should().Be(CheckDestFolderResult.AllAllowed);
        twice.Response.Files.Select(f => f.Title).Should().Equal(file.Title);
    }

    private static List<string> Ids(params int[] ids)
    {
        return [.. ids.Select(id => id.ToString(CultureInfo.InvariantCulture))];
    }

    private async Task<List<string>> TitlesIn(int folderId)
    {
        var (files, folders) = await FolderListing.ReadAsync(_foldersApi, folderId, TestContext.Current.CancellationToken);

        return [.. files.Select(f => f.Title), .. folders.Select(f => f.Title)];
    }
}
