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

namespace ASC.People.Tests.Tests._06_Photos;

/// <summary>
/// Images with extreme proportions as a profile photo. Fitted into the 1280 x 1280 frame of the original photo, a
/// 1 x 5000 image used to get the width 0, so its resize failed: the upload answered <c>success</c> false and the
/// thumbnails action, reached with such a file through the temporary folder, answered 500 after it had removed the
/// current photo. The narrow side is now at least 1, and such an image becomes the avatar like any other.
/// </summary>
[Trait("Category", "Photos")]
public class PhotoElongatedImageTests(
    AspireAppFixture fixture)
    : PhotosTestBase(fixture)
{
    [Theory]
    [InlineData(1, 5000)]
    [InlineData(5000, 1)]
    public async Task UploadMemberPhoto_ElongatedImageWithAutosave_ReplacesAvatar(int width, int height)
    {
        // Arrange
        var member = await InviteContact(EmployeeType.User);
        await _peopleClient.Authenticate(member);
        var before = (await _photosApi.GetMemberPhotoAsync(member.Id.ToString(), TestContext.Current.CancellationToken)).Response;

        // Act
        var result = await UploadPhotoAsync(member, member.Id, CreatePngBytes(width, height));

        // Assert
        result.Success.Should().BeTrue(result.Message);
        var after = (await _photosApi.GetMemberPhotoAsync(member.Id.ToString(), TestContext.Current.CancellationToken)).Response;
        PathOf(after.Original).Should().NotBe(PathOf(before.Original));
    }

    [Fact]
    public async Task CreateMemberPhotoThumbnails_FromElongatedTempFile_MakesItTheAvatar()
    {
        // Arrange
        var member = await InviteContact(EmployeeType.User);
        await _peopleClient.Authenticate(member);
        var before = (await _photosApi.GetMemberPhotoAsync(member.Id.ToString(), TestContext.Current.CancellationToken)).Response;
        await using var stream = new MemoryStream(CreatePngBytes(1, 5000));
        var upload = (await _photosApi.UploadMemberPhotoAsync(
            member.Id.ToString(),
            new FileParameter("strip.png", "image/png", stream),
            autosave: false,
            TestContext.Current.CancellationToken)).Response;
        upload.Success.Should().BeTrue(upload.Message);

        // Act
        var result = (await _photosApi.CreateMemberPhotoThumbnailsAsync(
            member.Id.ToString(),
            new ThumbnailsRequest(tmpFile: upload.Data.ToString()!.Trim('"'), x: 0, y: 0, width: 0, height: 0),
            TestContext.Current.CancellationToken)).Response;

        // Assert
        PathOf(result.Original).Should().NotBe(PathOf(before.Original));
        var after = (await _photosApi.GetMemberPhotoAsync(member.Id.ToString(), TestContext.Current.CancellationToken)).Response;
        PathOf(after.Original).Should().Be(PathOf(result.Original));
    }

    /// <summary>A photo URL without the <c>hash</c> query the server appends for caching.</summary>
    private static string PathOf(string url)
    {
        var index = url.IndexOf("?hash=", StringComparison.Ordinal);

        return index < 0 ? url : url[..index];
    }
}
