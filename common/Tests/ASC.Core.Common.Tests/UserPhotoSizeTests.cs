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

namespace ASC.Core.Common.Tests;

/// <summary>
/// How a profile photo and a room logo are scaled to their frame (<c>CommonPhotoManager.FitSize</c>), what ImageMagick
/// does with the sizes it gets, and which failures of an image a photo action answers with 400
/// (<c>PhotoImageErrors.ImageErrorText</c>). An image of 1 x 5000 fitted into 1280 x 1280 used to get the width 0,
/// which made the resize of a profile photo fail; the thumbnails action had then already removed the current photo.
/// </summary>
/// <remarks>
/// The disk limit of ImageMagick is set for the whole test process: the failing resize asks for a pixel cache of tens of
/// gigabytes, which under the limit is refused before anything is written. No other test of this project uses ImageMagick.
/// </remarks>
public class UserPhotoSizeTests
{
    private static readonly OriginalPhotoFrame _frame = new(1280, 1280);

    static UserPhotoSizeTests()
    {
        ImageMagick.ResourceLimits.Disk = 1UL << 30;
    }

    public static TheoryData<uint, uint, uint, uint> Sizes => new()
    {
        { 1, 5000, 1, 1280 },
        { 5000, 1, 1280, 1 },
        { 1, 2560, 1, 1280 },
        { 1, 2561, 1, 1280 },
        { 4000, 3000, 1280, 960 },
        { 3000, 10, 1280, 4 },
        { 1281, 1281, 1280, 1280 },
        { 200, 200, 200, 200 }
    };

    [Theory]
    [MemberData(nameof(Sizes))]
    public void FitSize_KeepsProportionsAndNoSideBelowOne(uint width, uint height, uint expectedWidth, uint expectedHeight)
    {
        // Act
        var size = ASC.Web.Core.CommonPhotoManager.FitSize(width, height, _frame.Width, _frame.Height);

        // Assert
        size.Should().Be((expectedWidth, expectedHeight));
    }

    [Fact]
    public async Task PreparePhoto_StripOfOnePixel_IsPreparedWithTheWidthOne()
    {
        // Arrange
        var photoManager = new ASC.Web.Core.Users.UserPhotoManager(null, null, null, null, null, null, null, null, null);

        // Act
        var photo = await photoManager.PreparePhotoAsync(Png(1, 5000));

        // Assert
        (photo.Width, photo.Height).Should().Be((1u, 1280u));
        using var stored = new ImageMagick.MagickImage(photo.Data);
        (stored.Width, stored.Height).Should().Be((1u, 5000u), "a resize with FillArea does not shrink the long side of a strip");
    }

    [Fact]
    public async Task RoomLogo_StripOfOnePixel_IsScaledIntoTheFrame()
    {
        // Act
        var data = await ASC.Web.Core.Users.UserPhotoThumbnailManager.TryParseImage(Png(1, 5000), -1, new ImageMagick.MagickGeometry(1280, 1280));

        // Assert
        using var logo = new ImageMagick.MagickImage(data);
        (logo.Width, logo.Height).Should().Be((1u, 1280u));
    }

    /// <summary>The failure the width 0 caused: ImageMagick reads 0 as "not given" and asks for a huge pixel cache.</summary>
    [Fact]
    public void MagickResize_FillAreaWithWidthZero_FailsOnThePixelCache()
    {
        // Arrange
        using var image = new ImageMagick.MagickImage(ImageMagick.MagickColors.Red, 1, 5000);

        // Act
        var act = () => image.Resize(new ImageMagick.MagickGeometry(0, 1280) { FillArea = true });

        // Assert
        act.Should().Throw<ImageMagick.MagickCacheErrorException>();
    }

    [Theory]
    [InlineData(1u, 5000u, 1u, 1280u)]
    [InlineData(5000u, 1u, 1280u, 1u)]
    public void MagickResize_FillAreaWithSideOne_KeepsTheImage(uint width, uint height, uint geometryWidth, uint geometryHeight)
    {
        // Arrange
        using var image = new ImageMagick.MagickImage(ImageMagick.MagickColors.Red, width, height);

        // Act
        image.Resize(new ImageMagick.MagickGeometry(geometryWidth, geometryHeight) { FillArea = true });

        // Assert
        (image.Width, image.Height).Should().Be((width, height));
    }

    /// <summary>The room logo resizes without FillArea, where 0 and 1 give the same image: the fix changes no logo.</summary>
    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    public void MagickResize_WithoutFillArea_FitsTheStripIntoTheFrame(uint geometryWidth)
    {
        // Arrange
        using var image = new ImageMagick.MagickImage(ImageMagick.MagickColors.Red, 1, 5000);

        // Act
        image.Resize(geometryWidth, 1280);

        // Assert
        (image.Width, image.Height).Should().Be((1u, 1280u));
    }

    // the neutral texts of PeopleResource, which the test project cannot reach; the calls run under the invariant culture
    private const string UnknownType = "Unknown image file type";
    private const string SizeTooLarge = "Image size is too large";

    public static TheoryData<Exception, string> ImageFailures => new()
    {
        { new ASC.Web.Core.Users.UnknownImageFormatException(), UnknownType },
        { new ASC.Web.Core.Users.ImageWeightLimitException(), "Image file size is too large" },
        { new ASC.Web.Core.Users.ImageSizeLimitException(), SizeTooLarge },
        { new ImageMagick.MagickResourceLimitErrorException("cache resources exhausted"), SizeTooLarge },
        { new ImageMagick.MagickCacheErrorException("unable to extend cache"), UnknownType },
        { new ImageMagick.MagickMissingDelegateErrorException("no decode delegate"), UnknownType }
    };

    [Theory]
    [MemberData(nameof(ImageFailures))]
    public void ImageErrorText_FailureOfTheImage_IsTheTextOfA400(Exception failure, string expected)
    {
        // Arrange
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

        // Act
        var text = ASC.People.Api.PhotoImageErrors.ImageErrorText(failure);

        // Assert
        text.Should().Be(expected);
    }

    [Fact]
    public void BadRequest_FailureOfTheImage_CarriesTheTextAndTheCause()
    {
        // Arrange
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        var failure = new ImageMagick.MagickCacheErrorException("unable to extend cache");

        // Act
        var badRequest = ASC.People.Api.PhotoImageErrors.BadRequest(failure);

        // Assert
        badRequest.Message.Should().Be(UnknownType);
        badRequest.InnerException.Should().BeSameAs(failure);
    }

    public static TheoryData<Exception> OtherFailures =>
    [
        new IOException("The disk is full"),
        new ArgumentException("The path is not valid"),
        new InvalidOperationException("The photo was not saved")
    ];

    [Theory]
    [MemberData(nameof(OtherFailures))]
    public void ImageErrorText_OtherFailure_IsNotMapped(Exception failure)
    {
        // Act
        var text = ASC.People.Api.PhotoImageErrors.ImageErrorText(failure);

        // Assert
        text.Should().BeNull();
    }

    private static byte[] Png(uint width, uint height)
    {
        using var image = new ImageMagick.MagickImage(ImageMagick.MagickColors.Red, width, height);
        image.Format = ImageMagick.MagickFormat.Png;

        return image.ToByteArray();
    }

    private sealed record OriginalPhotoFrame(uint Width, uint Height);
}
