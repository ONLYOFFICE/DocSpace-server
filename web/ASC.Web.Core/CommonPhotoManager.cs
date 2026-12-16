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

using ImageMagick.Drawing;

namespace ASC.Web.Core;

public static class CommonPhotoManager
{
    public static MagickImage DoThumbnail(MagickImage image, IMagickGeometry size)
    {
        var width = size.Width;
        var height = size.Height;
        var realWidth = image.Width;
        var realHeight = image.Height;

        var maxSide = realWidth > realHeight ? realWidth : realHeight;
        var minSide = realWidth < realHeight ? realWidth : realHeight;

        var alignWidth = minSide == realWidth;

        var scaleFactor = alignWidth ? realWidth / (1.0 * width) : realHeight / (1.0 * height);

        if (scaleFactor < 1)
        {
            scaleFactor = 1;
        }

        var finalWidth = (uint)(realWidth / scaleFactor);
        var finalHeight = (uint)(realHeight / scaleFactor);

        var thumbnail = new MagickImage(MagickColors.None, width, height);

        image.Resize(finalWidth, finalHeight);

        new Drawables()
            .Draw(image)
            .Draw(thumbnail);

        return thumbnail;
    }

    /// <summary>
    /// The size an image of <paramref name="width"/> x <paramref name="height"/> is scaled to so that it fits
    /// <paramref name="maxWidth"/> x <paramref name="maxHeight"/> with its proportions kept. A side that is within
    /// its bound keeps its length. A side that would round to 0 is 1: ImageMagick reads a 0 as "not given", and a
    /// resize with <c>FillArea</c> then fails (a 1 x 5000 image fitted into 1280 x 1280 would be 0 x 1280).
    /// </summary>
    public static (uint Width, uint Height) FitSize(uint width, uint height, uint maxWidth, uint maxHeight)
    {
        if (width > maxWidth && height > maxHeight)
        {
            if (width > height)
            {
                height = Scale(height, maxWidth, width);
                width = maxWidth;
            }
            else
            {
                width = Scale(width, maxHeight, height);
                height = maxHeight;
            }
        }

        if (width > maxWidth && height <= maxHeight)
        {
            height = Scale(height, maxWidth, width);
            width = maxWidth;
        }

        if (width <= maxWidth && height > maxHeight)
        {
            width = Scale(width, maxHeight, height);
            height = maxHeight;
        }

        return (width, height);

        static uint Scale(uint side, uint bound, uint otherSide)
        {
            return Math.Max(1u, (uint)(side * (double)bound / otherSide + 0.5));
        }
    }

    public static async Task<byte[]> SaveToBytes(IMagickImage img, MagickFormat imageFormat = MagickFormat.Png)
    {
        using var memoryStream = new MemoryStream();
        await img.WriteAsync(memoryStream, imageFormat);
        return memoryStream.ToArray();
    }

    public static string GetImgFormatName(MagickFormat format)
    {
        return format.ToString().ToLower();
    }
}