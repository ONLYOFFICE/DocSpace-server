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
/// <c>PUT /api/2.0/files/fileops/bulkdownload</c> by the holder of a link to one file of a room. The files of one call
/// are checked one after another, and the right the link gives on its own file must not answer for the file next to it.
/// </summary>
[Trait("Category", "Operations")]
[Trait("Feature", "Files")]
public class BulkDownloadLinkScopeTests(
    AspireAppFixture fixture)
    : BulkDownloadTestBase(fixture)
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BulkDownload_LinkToOneFileOfARoom_DoesNotTakeItsNeighbour(bool linkedFirst)
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest BulkDownload Link Scope Room");
        var linked = await CreateFile("Autotest Linked File.docx", room.Id);
        var neighbour = await CreateFile("Autotest Neighbour File.docx", room.Id);
        var link = (await _filesApi.CreateFilePrimaryExternalLinkAsync(linked.Id, new FileLinkRequest(access: FileShare.Read), TestContext.Current.CancellationToken)).Response;

        var visitor = await InviteContact(EmployeeType.User);
        await _filesClient.Authenticate(visitor);
        _filesClient.DefaultRequestHeaders.TryAddWithoutValidation(HttpRequestExtensions.RequestTokenHeader, link.SharedLink.RequestToken);

        try
        {
            // Act
            int[] fileIds = linkedFirst ? [linked.Id, neighbour.Id] : [neighbour.Id, linked.Id];
            var results = (await _filesOperationsApi.BulkDownloadAsync(
                new DownloadRequestDto(fileIds: [.. fileIds.Select(id => new DownloadRequestDtoAllOfFileIds(id))], folderIds: [], fileConvertIds: []) { ReturnSingleOperation = true },
                cancellationToken: TestContext.Current.CancellationToken)).Response;
            var operation = await WaitForBulkDownload(results);

            // Assert
            operation.Url.Should().NotBeNullOrEmpty();
            var entries = await ReadZipEntries((await Fetch(operation.Url)).Bytes);
            entries.Should().NotBeNull("two files come back as an archive");
            entries!.Select(e => e.Name).Should().Equal([linked.Title], "the link opens its own file and not the neighbour");
        }
        finally
        {
            _filesClient.DefaultRequestHeaders.Remove(HttpRequestExtensions.RequestTokenHeader);
        }
    }
}
