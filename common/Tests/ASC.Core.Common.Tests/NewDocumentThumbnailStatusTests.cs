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
/// A new document is stored with its final thumbnail status when the template has no thumbnails to copy: the write
/// that followed the copy then has nothing to change, and it cost a commit of its own.
/// </summary>
public sealed class NewDocumentThumbnailStatusTests
{
    [Fact]
    public void TemplateWithoutThumbnail_IsStoredAsNotRequired()
    {
        FileStorageService.NewDocumentThumbnailStatus(sizes: 3, templateHasThumbnail: false).Should().Be(Thumbnail.NotRequired);
        FileStorageService.NewDocumentThumbnailStatus(sizes: 1, templateHasThumbnail: false).Should().Be(Thumbnail.NotRequired);
    }

    [Fact]
    public void TemplateWithThumbnail_IsStoredAsCreatingUntilTheCopyEnds()
    {
        FileStorageService.NewDocumentThumbnailStatus(sizes: 3, templateHasThumbnail: true).Should().Be(Thumbnail.Creating);
    }

    [Fact]
    public void NoSizesConfigured_KeepsTheCopyStepThatEndsAsCreated()
    {
        // with no sizes the copy step copies nothing and counts "all of them": the document ends as Created, as before
        FileStorageService.NewDocumentThumbnailStatus(sizes: 0, templateHasThumbnail: false).Should().Be(Thumbnail.Creating);
    }
}
