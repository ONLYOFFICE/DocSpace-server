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
/// The decisions by which a folder listing takes the length of a list for a count instead of asking the count. For the
/// folders, once their page has been read (<c>EntryManager.FoldersPageIsTheirCount</c>). For the files,
/// before the list is read (<c>EntryManager.FilesListMayBeTheirCount</c>) and once it has been read
/// (<c>EntryManager.FilesListIsWhole</c>). The cases stand at the boundaries of each term: a page the folder's own
/// counter can fill by one file or misses by one, a list that fills its page or is one file short, a list that does
/// not start at the first file, no page limit, and each filter and order that makes the count another query.
/// </summary>
public class FolderListingFilesCountTests
{
    // The page of folders as their count (EntryManager.FoldersPageIsTheirCount): a page one folder short of its size
    // and a full one, a page with no size and of size 0, a page that starts past the first folder with folders and
    // without.
    [Theory]
    [InlineData(0, 25, 3, true)]
    [InlineData(0, 25, 24, true)]
    [InlineData(0, 25, 25, false)]
    [InlineData(0, 25, 0, true)]
    [InlineData(0, 1, 0, true)]
    [InlineData(0, 1, 1, false)]
    [InlineData(0, -1, 1000, true)]
    [InlineData(0, -1, 0, true)]
    [InlineData(0, 0, 0, false)]
    [InlineData(5, 25, 3, true)]
    [InlineData(5, 25, 1, true)]
    [InlineData(5, 25, 0, false)]
    [InlineData(1, 25, 0, false)]
    [InlineData(5, 25, 25, false)]
    [InlineData(5, -1, 2, true)]
    [InlineData(5, -1, 0, false)]
    public void FoldersPageIsTheirCount_ListAndCountAreOneQuery_DependsOnWhetherThePageHoldsTheLastFolder(int from, int count, int foldersRead, bool expected)
    {
        EntryManager.FoldersPageIsTheirCount(false, SortedByType.AZ, from, count, foldersRead).Should().Be(expected);
    }

    [Theory]
    [InlineData(true, SortedByType.AZ)]
    [InlineData(false, SortedByType.CustomOrder)]
    public void FoldersPageIsTheirCount_CountIsAnotherQuery_IsFalse(bool containingMyFiles, SortedByType sortedBy)
    {
        EntryManager.FoldersPageIsTheirCount(containingMyFiles, sortedBy, 0, 25, 3).Should().BeFalse();
    }

    [Theory]
    [InlineData(25, 3, true)]
    [InlineData(25, 24, true)]
    [InlineData(25, 25, false)]
    [InlineData(25, 26, false)]
    [InlineData(1, 0, true)]
    [InlineData(1, 1, false)]
    [InlineData(-1, 1000, true)]
    [InlineData(0, 0, false)]
    [InlineData(0, 5, false)]
    public void FilesListMayBeTheirCount_NoFilterOfItsOwn_DependsOnWhetherThePageCanBeFilled(int filesCount, int filesOfParent, bool expected)
    {
        EntryManager.FilesListMayBeTheirCount(AdditionalFilterOption.All, false, SortedByType.AZ, filesCount, filesOfParent)
            .Should().Be(expected);
    }

    [Theory]
    [InlineData(AdditionalFilterOption.MyFilesAndFolders, false, SortedByType.AZ)]
    [InlineData(AdditionalFilterOption.FfrStartedForms, false, SortedByType.AZ)]
    [InlineData(AdditionalFilterOption.All, true, SortedByType.AZ)]
    [InlineData(AdditionalFilterOption.All, false, SortedByType.CustomOrder)]
    public void FilesListMayBeTheirCount_CountIsAnotherQuery_IsFalse(AdditionalFilterOption filter, bool applyFormStepFilter, SortedByType sortedBy)
    {
        EntryManager.FilesListMayBeTheirCount(filter, applyFormStepFilter, sortedBy, 25, 3).Should().BeFalse();
    }

    [Theory]
    [InlineData(0, 25, 3, true)]
    [InlineData(0, 25, 24, true)]
    [InlineData(0, 25, 25, false)]
    [InlineData(1, 25, 3, false)]
    [InlineData(0, -1, 1000, true)]
    [InlineData(5, -1, 10, false)]
    [InlineData(0, 0, 0, false)]
    public void FilesListIsWhole_StartsAtTheFirstFileAndDoesNotFillItsPage(int filesOffset, int filesCount, int filesRead, bool expected)
    {
        EntryManager.FilesListIsWhole(filesOffset, filesCount, filesRead).Should().Be(expected);
    }
}
