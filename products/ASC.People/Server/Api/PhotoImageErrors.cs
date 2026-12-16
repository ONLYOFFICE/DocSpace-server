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

namespace ASC.People.Api;

/// <summary>
/// The answer to an image a photo action could not use.
/// </summary>
public static class PhotoImageErrors
{
    /// <summary>
    /// The message of the 400 for an exception that says the image is the caller's fault, or null for any other
    /// exception. The photo manager reports an empty or unreadable image and a too large one with its own
    /// exceptions, but turns only an ArgumentException and an OutOfMemoryException of the decoding into one of them;
    /// ImageMagick reports content it cannot read or process with its own exceptions (a page that is not an image gives
    /// MagickMissingDelegateErrorException). A resource limit means the image is too large, any other ImageMagick
    /// exception that it is not an image ImageMagick can use.
    /// </summary>
    public static string ImageErrorText(Exception exception)
    {
        return exception switch
        {
            ASC.Web.Core.Users.UnknownImageFormatException => PeopleResource.ErrorUnknownFileImageType,
            ImageWeightLimitException => PeopleResource.ErrorImageWeightLimit,
            ImageSizeLimitException => PeopleResource.ErrorImageSizetLimit,
            ImageMagick.MagickResourceLimitErrorException => PeopleResource.ErrorImageSizetLimit,
            ImageMagick.MagickException => PeopleResource.ErrorUnknownFileImageType,
            _ => null
        };
    }

    /// <summary>
    /// The 400 for an exception that <see cref="ImageErrorText"/> maps. The callers catch each mapped type by name, so
    /// that an exception of any other type keeps its own answer.
    /// </summary>
    public static ArgumentException BadRequest(Exception exception)
    {
        return new ArgumentException(ImageErrorText(exception), exception);
    }
}
