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
/// <c>PUT /api/2.0/files/fileops/bulkdownload</c> — what the finished job hands out: each test downloads the
/// result from <c>url</c> and checks its name, its bytes and, for an archive, its entries. The other classes of
/// this folder stop at the address.
/// </summary>
[Trait("Category", "Operations")]
[Trait("Feature", "Files")]
public class BulkDownloadContentTests(
    AspireAppFixture fixture)
    : BulkDownloadTestBase(fixture)
{
    [Fact]
    public async Task BulkDownload_SingleFile_DownloadsTheFileItself()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var file = await CreateFileInMy("Autotest BulkDownload Content Single.docx", Owner);
        var source = await SourceBytes(file.Id);

        // Act
        var result = await DownloadResult(new DownloadRequestDto(fileIds: [new(file.Id)], folderIds: [], fileConvertIds: []) { ReturnSingleOperation = true });

        // Assert
        result.Status.Should().Be(200);
        result.FileName.Should().Be(file.Title);
        result.Bytes.Should().Equal(source);
    }

    [Fact]
    public async Task BulkDownload_SingleFileConvertedToPdf_DownloadsThePdf()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var file = await CreateFileInMy("Autotest BulkDownload Content Pdf.docx", Owner);

        // Act
        var result = await DownloadResult(new DownloadRequestDto(
            fileConvertIds: [new DownloadRequestItemDto(new DownloadRequestItemDtoKey(file.Id), "pdf")], folderIds: [], fileIds: []) { ReturnSingleOperation = true });

        // Assert
        result.Status.Should().Be(200);
        result.FileName.Should().Be("Autotest BulkDownload Content Pdf.pdf");
        IsPdf(result.Bytes).Should().BeTrue("the file is converted, not renamed");
    }

    /// <summary>
    /// Bug 85075: an empty <c>value</c> of <c>fileConvertIds</c> asks for no conversion, so the file comes back under
    /// its own name with its own bytes, as from <c>fileIds</c>.
    /// </summary>
    [Fact]
    [Trait("Bug", "85075")]
    public async Task BulkDownload_FileConvertIdsEmptyValue_DownloadsTheFileItself()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var file = await CreateFileInMy("Autotest BulkDownload Content Empty.docx", Owner);
        var source = await SourceBytes(file.Id);

        // Act
        var result = await DownloadResult(new DownloadRequestDto(
            fileConvertIds: [new DownloadRequestItemDto(new DownloadRequestItemDtoKey(file.Id), string.Empty)], folderIds: [], fileIds: []) { ReturnSingleOperation = true });

        // Assert
        result.Status.Should().Be(200);
        result.FileName.Should().Be(file.Title);
        result.Bytes.Should().Equal(source);
    }

    [Fact]
    public async Task BulkDownload_TwoFiles_DownloadsAnArchiveOfBoth()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var first = await CreateFileInMy("Autotest BulkDownload Content A.docx", Owner);
        var second = await CreateFileInMy("Autotest BulkDownload Content B.docx", Owner);
        var firstSource = await SourceBytes(first.Id);
        var secondSource = await SourceBytes(second.Id);

        // Act
        var result = await DownloadResult(new DownloadRequestDto(fileIds: [new(first.Id), new(second.Id)], folderIds: [], fileConvertIds: []) { ReturnSingleOperation = true });

        // Assert
        result.Status.Should().Be(200);
        result.FileName.Should().EndWith(".zip");
        var entries = await ReadZipEntries(result.Bytes);
        entries.Should().NotBeNull("two files come back as an archive");
        entries!.Select(e => e.Name).Should().BeEquivalentTo([first.Title, second.Title]);
        entries!.Single(e => e.Name == first.Title).Bytes.Should().Equal(firstSource);
        entries!.Single(e => e.Name == second.Title).Bytes.Should().Equal(secondSource);
    }

    [Fact]
    public async Task BulkDownload_TwoFilesOneConverted_ArchiveHoldsThePdfUnderItsNewName()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var converted = await CreateFileInMy("Autotest BulkDownload Content C.docx", Owner);
        var kept = await CreateFileInMy("Autotest BulkDownload Content D.docx", Owner);
        var keptSource = await SourceBytes(kept.Id);

        // Act
        var result = await DownloadResult(new DownloadRequestDto(
            fileConvertIds: [new DownloadRequestItemDto(new DownloadRequestItemDtoKey(converted.Id), "pdf")],
            fileIds: [new(kept.Id)],
            folderIds: []) { ReturnSingleOperation = true });

        // Assert
        result.Status.Should().Be(200);
        var entries = await ReadZipEntries(result.Bytes);
        entries.Should().NotBeNull("two files come back as an archive");
        entries!.Select(e => e.Name).Should().BeEquivalentTo(["Autotest BulkDownload Content C.pdf", kept.Title]);
        IsPdf(entries!.Single(e => e.Name == "Autotest BulkDownload Content C.pdf").Bytes).Should().BeTrue("the entry is converted, not renamed");
        entries!.Single(e => e.Name == kept.Title).Bytes.Should().Equal(keptSource);
    }

    [Fact]
    public async Task BulkDownload_SingleFolder_DownloadsAnArchiveNamedAfterIt()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var folder = await CreateFolderInMy("Autotest BulkDownload Content Folder", Owner);
        var file = await CreateFile("Autotest BulkDownload Content In Folder.docx", folder.Id);
        var source = await SourceBytes(file.Id);

        // Act
        var result = await DownloadResult(new DownloadRequestDto(folderIds: [new(folder.Id)], fileIds: [], fileConvertIds: []) { ReturnSingleOperation = true });

        // Assert
        result.Status.Should().Be(200);
        result.FileName.Should().Be(folder.Title + ".zip");
        var entries = await ReadZipEntries(result.Bytes);
        entries.Should().NotBeNull("a folder comes back as an archive");
        entries!.Should().ContainSingle().Which.Name.Should().Be(file.Title, "the archive is named after the folder, its entries lie at its root");
        entries![0].Bytes.Should().Equal(source);
    }

    /// <summary>
    /// With the account's "download as .tar.gz" setting on, the selection comes back as a .tar.gz archive whose entries
    /// hold the bytes of the files, a file inside a selected folder under the folder's name.
    /// </summary>
    [Fact]
    public async Task BulkDownload_FilesAndFolderAsTarGz_DownloadsAnArchiveWithTheirBytes()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var first = await CreateFileInMy("Autotest BulkDownload Content Tar A.docx", Owner);
        var second = await CreateFileInMy("Autotest BulkDownload Content Tar Б.docx", Owner);
        var folder = await CreateFolderInMy("Autotest BulkDownload Content Tar Folder", Owner);
        var inner = await CreateFile("Autotest BulkDownload Content Tar In Folder.docx", folder.Id);
        var firstSource = await SourceBytes(first.Id);
        var secondSource = await SourceBytes(second.Id);
        var innerSource = await SourceBytes(inner.Id);
        await _filesSettingsApi.ChangeDownloadZipAsync(new DisplayRequestDto(true), TestContext.Current.CancellationToken);

        // Act
        var result = await DownloadResult(new DownloadRequestDto(fileIds: [new(first.Id), new(second.Id)], folderIds: [new(folder.Id)], fileConvertIds: []) { ReturnSingleOperation = true });

        // Assert
        result.Status.Should().Be(200);
        result.FileName.Should().EndWith(".tar.gz");
        var entries = await ReadTarGzEntries(result.Bytes);
        var innerName = $"{folder.Title}/{inner.Title}";
        entries.Select(e => e.Name).Should().BeEquivalentTo([first.Title, second.Title, innerName]);
        entries.Single(e => e.Name == first.Title).Bytes.Should().Equal(firstSource);
        entries.Single(e => e.Name == second.Title).Bytes.Should().Equal(secondSource);
        entries.Single(e => e.Name == innerName).Bytes.Should().Equal(innerSource);
    }

    /// <summary>Starts the bulk download, waits for it to finish without an error and fetches its <c>url</c>.</summary>
    /// <summary>
    /// The name in the address of the result is one the server wrote there: another value is refused with 400,
    /// whether it is no base64 at all or base64 of bytes the server did not encrypt.
    /// </summary>
    [Theory]
    [InlineData("not-a-name")]
    [InlineData("bm90LWEtbmFtZQ==")]
    public async Task BulkDownload_AddressWithANameTheServerDidNotWrite_Returns400(string name)
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var first = await CreateFileInMy("Autotest BulkDownload Content Name A.docx", Owner);
        var second = await CreateFileInMy("Autotest BulkDownload Content Name B.docx", Owner);
        var results = (await _filesOperationsApi.BulkDownloadAsync(
            new DownloadRequestDto(fileIds: [new(first.Id), new(second.Id)], folderIds: [], fileConvertIds: []) { ReturnSingleOperation = true },
            cancellationToken: TestContext.Current.CancellationToken)).Response;
        var operation = await WaitForBulkDownload(results);
        const string parameter = "filename=";
        var start = operation.Url.IndexOf(parameter, StringComparison.Ordinal);
        start.Should().BeGreaterThan(0, "control: the address carries the name");
        var end = operation.Url.IndexOf('&', start);
        var url = operation.Url[..(start + parameter.Length)] + Uri.EscapeDataString(name) + (end < 0 ? "" : operation.Url[end..]);
        (await Fetch(operation.Url)).Status.Should().Be(200, "control: the address as issued downloads");

        // Act
        var fetched = await Fetch(url);

        // Assert
        fetched.Status.Should().Be(400);
    }

    private async Task<Fetched> DownloadResult(DownloadRequestDto request)
    {
        var results = (await _filesOperationsApi.BulkDownloadAsync(request, cancellationToken: TestContext.Current.CancellationToken)).Response;

        var operation = await WaitForBulkDownload(results);
        operation.Finished.Should().BeTrue();
        operation.Error.Should().BeEmpty();
        operation.Url.Should().NotBeNullOrEmpty();

        return await Fetch(operation.Url);
    }

    /// <summary>The stored bytes of a file, fetched through its presigned address.</summary>
    private async Task<byte[]> SourceBytes(int fileId)
    {
        var url = (await _filesApi.GetPresignedUriAsync(fileId, TestContext.Current.CancellationToken)).Response;
        var fetched = await Fetch(url);
        fetched.Status.Should().Be(200, "control: the source file downloads");

        return fetched.Bytes;
    }

    private static bool IsPdf(byte[] bytes) => bytes.Length > 4 && bytes[0] == '%' && bytes[1] == 'P' && bytes[2] == 'D' && bytes[3] == 'F';
}
