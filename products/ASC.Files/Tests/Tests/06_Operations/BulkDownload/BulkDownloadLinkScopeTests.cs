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

namespace ASC.Files.Tests.Tests._06_Operations.BulkDownload;

/// <summary>
/// <c>PUT /api/2.0/files/fileops/bulkdownload</c> by the holder of a link to one file of a room. One call checks its
/// entries one after another, and the right the link gives on its own file must not answer for the entries next to it.
/// </summary>
[Trait("Category", "Operations")]
[Trait("Feature", "Files")]
public class BulkDownloadLinkScopeTests(
    AspireAppFixture fixture)
    : BulkDownloadTestBase(fixture)
{
    /// <summary>
    /// The order of the ids in the request does not decide which file the operation checks first: it reads the files of
    /// a call with one query. What the test decides is which of the two files is the older one, so the cases differ by
    /// that: the linked file is created before its neighbour in one and after it in the other.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BulkDownload_LinkToOneFileOfARoom_DoesNotTakeItsNeighbour(bool linkedCreatedFirst)
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest BulkDownload Link Scope Room");
        var first = await CreateFile(linkedCreatedFirst ? "Autotest Linked File.docx" : "Autotest Neighbour File.docx", room.Id);
        var second = await CreateFile(linkedCreatedFirst ? "Autotest Neighbour File.docx" : "Autotest Linked File.docx", room.Id);
        var (linked, neighbour) = linkedCreatedFirst ? (first, second) : (second, first);
        var token = await CreateLinkAsync(linked);

        // Act
        var names = await DownloadAsVisitorAsync(token, fileIds: [linked.Id, neighbour.Id], folderIds: []);

        // Assert
        first.Id.Should().BeLessThan(second.Id, "setup: the file created first is the one with the lower id");
        names.Should().Equal([linked.Title], "the link opens its own file and not the neighbour");
    }

    /// <summary>
    /// The folders of a call are checked after its files, so the folder next to the linked file is checked when the
    /// right of the link has been read for that file.
    /// </summary>
    [Fact]
    public async Task BulkDownload_LinkToOneFileOfARoom_DoesNotTakeTheFolderNextToIt()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest BulkDownload Link Scope Folder Room");
        var linked = await CreateFile("Autotest Linked File.docx", room.Id);
        var folder = await CreateFolder("Autotest Neighbour Folder", room.Id);
        await CreateFile("Autotest File In Neighbour Folder.docx", folder.Id);
        var token = await CreateLinkAsync(linked);

        // Act
        var names = await DownloadAsVisitorAsync(token, fileIds: [linked.Id], folderIds: [folder.Id]);

        // Assert
        names.Should().Equal([linked.Title], "the link opens its own file: neither the folder next to it nor what lies in that folder");
    }

    private async Task<string> CreateLinkAsync(FileDto file)
    {
        var link = (await _filesApi.CreateFilePrimaryExternalLinkAsync(file.Id, new FileLinkRequest(access: FileShare.Read), TestContext.Current.CancellationToken)).Response;

        return link.SharedLink.RequestToken;
    }

    /// <summary>
    /// The names of everything in the archive a signed-in account that is no member of the room gets for the entries
    /// with the link, the folders of the archive included.
    /// </summary>
    private async Task<List<string>> DownloadAsVisitorAsync(string token, int[] fileIds, int[] folderIds)
    {
        var visitor = await InviteContact(EmployeeType.User);
        await _filesClient.Authenticate(visitor);
        _filesClient.DefaultRequestHeaders.TryAddWithoutValidation(HttpRequestExtensions.RequestTokenHeader, token);

        try
        {
            var request = new DownloadRequestDto(
                fileIds: [.. fileIds.Select(id => new DownloadRequestDtoAllOfFileIds(id))],
                folderIds: [.. folderIds.Select(id => new DownloadRequestDtoAllOfFolderIds(id))],
                fileConvertIds: []) { ReturnSingleOperation = true };
            var results = (await _filesOperationsApi.BulkDownloadAsync(request, cancellationToken: TestContext.Current.CancellationToken)).Response;
            var operation = await WaitForBulkDownload(results);

            operation.Url.Should().NotBeNullOrEmpty();
            var bytes = (await Fetch(operation.Url)).Bytes;
            (bytes.Length > 2 && bytes[0] == 'P' && bytes[1] == 'K').Should().BeTrue("two entries were asked for, so the answer is an archive");

            using var archive = new ZipArchive(new MemoryStream(bytes));

            return [.. archive.Entries.Select(e => e.FullName)];
        }
        finally
        {
            _filesClient.DefaultRequestHeaders.Remove(HttpRequestExtensions.RequestTokenHeader);
        }
    }
}
