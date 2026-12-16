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

namespace ASC.Files.Tests.Tests._01_Files.ImageDimensions;

/// <summary>
/// <c>dimensions</c> of a file: the size of an image in pixels, read from the content of the file. The server keeps
/// a size it has read for that state of the file, so a repeated request answers the same size and a new version of
/// the file with another size answers the new one; a file that is not an image has none.
/// </summary>
[Trait("Category", "Functional")]
[Trait("Feature", "Files")]
public class ImageDimensionsTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task GetFileInfo_ImageFile_ReturnsItsSizeInPixelsOnEveryRequest()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var uploaded = await UploadToMy(CreateBmp(7, 3), "autotest-dimensions.bmp");

        // Act
        var first = (await _filesApi.GetFileInfoAsync(uploaded.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;
        var second = (await _filesApi.GetFileInfoAsync(uploaded.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        first.Dimensions.Should().BeEquivalentTo(new ImageSizeDto(height: 3, width: 7));
        second.Dimensions.Should().BeEquivalentTo(new ImageSizeDto(height: 3, width: 7));
    }

    [Fact]
    public async Task GetFileInfo_NewVersionOfAnImageWithAnotherSize_ReturnsTheNewSize()
    {
        // Arrange
        const string fileName = "autotest-dimensions-version.bmp";
        await _filesClient.Authenticate(Owner);
        var first = await UploadToMy(CreateBmp(7, 3), fileName);
        var before = (await _filesApi.GetFileInfoAsync(first.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Act
        var second = await UploadToMy(CreateBmp(5, 9), fileName, createNewIfExist: false);
        var after = (await _filesApi.GetFileInfoAsync(first.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        second.Id.Should().Be(first.Id);
        before.Dimensions.Should().BeEquivalentTo(new ImageSizeDto(height: 3, width: 7));
        after.Version.Should().BeGreaterThan(before.Version);
        after.Dimensions.Should().BeEquivalentTo(new ImageSizeDto(height: 9, width: 5));
    }

    [Fact]
    public async Task GetFileInfo_FileThatIsNotAnImage_HasNoDimensions()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var uploaded = await UploadToMy("not an image"u8.ToArray(), "autotest-dimensions.txt");

        // Act
        var file = (await _filesApi.GetFileInfoAsync(uploaded.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        file.Dimensions.Should().BeNull();
    }

    private async Task<FileDto> UploadToMy(byte[] content, string fileName, bool? createNewIfExist = null)
    {
        var file = new FileParameter(fileName, "application/octet-stream", new MemoryStream(content));
        var wrapper = await _foldersApi.UploadFileToMyAsync(
            createNewIfExist: createNewIfExist,
            file: file,
            cancellationToken: TestContext.Current.CancellationToken);

        return wrapper.Response[0];
    }

    // An uncompressed 24-bit BMP of the given size, every pixel black: a 54-byte header and rows padded to 4 bytes.
    private static byte[] CreateBmp(int width, int height)
    {
        var rowSize = (width * 3 + 3) / 4 * 4;
        var pixelsSize = rowSize * height;

        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true))
        {
            writer.Write((byte)'B');
            writer.Write((byte)'M');
            writer.Write(54 + pixelsSize);
            writer.Write(0);
            writer.Write(54);
            writer.Write(40);
            writer.Write(width);
            writer.Write(height);
            writer.Write((short)1);
            writer.Write((short)24);
            writer.Write(0);
            writer.Write(pixelsSize);
            writer.Write(2835);
            writer.Write(2835);
            writer.Write(0);
            writer.Write(0);
            writer.Write(new byte[pixelsSize]);
        }

        return stream.ToArray();
    }
}
