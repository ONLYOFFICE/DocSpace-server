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
/// The statements of the share reads whose cost must not grow with the portal or with the members of a room. What they
/// return is tested end to end by the Files suite: the records of <c>SharesWithInherited</c> by
/// <c>InheritedAccessListTests</c>, the flags the others are read for by <c>ShareFlagsOfManyRecordsTests</c> and
/// <c>RoomsFolderPageShareFlagsTests</c>.
/// </summary>
public class ShareQueriesTests
{
    /// <summary>The records of the entry and those of the folders above it are two statements: no index answers an OR of the two.</summary>
    [Fact]
    public async Task SharesWithInherited_ReadsTheTwoKindsOfRecordsApart()
    {
        var recorded = await RecordedFilesCommand.RecordAsync(context => context.SharesWithInherited(1, "5", FileEntryType.Folder, 2).ToListAsync());

        recorded.Sql.Should().Contain("UNION ALL").And.NotContain(" OR ");
    }

    /// <summary>The text of the statement is the same for every entry: what differs between two entries is a parameter.</summary>
    [Fact]
    public async Task SharesWithInherited_TakesThePortalAndTheEntryAsParameters()
    {
        var recorded = await RecordedFilesCommand.RecordAsync(context => context.SharesWithInherited(1001, "1002", FileEntryType.File, 1003).ToListAsync());

        recorded.Sql.Should().NotContain("1001").And.NotContain("1002").And.NotContain("1003");
        recorded.Sql.Should().NotContain($"`entry_type` = {(int)FileEntryType.File}");
    }

    [Fact]
    public async Task FolderShareInfosAsync_ReturnsEachKindOfRecordOnce()
    {
        var recorded = await RecordedFilesCommand.RecordAsync(async context => await context.FolderShareInfosAsync(1, [2]).ToListAsync());

        recorded.Sql.Should().Contain("SELECT DISTINCT");
    }

    /// <summary>The records come joined to the row of the folder, so each of them repeats all its columns.</summary>
    [Fact]
    public async Task DbFolderQueryWithSharedAsync_ReturnsEachKindOfRecordOnce()
    {
        var recorded = await RecordedFilesCommand.RecordAsync(context => context.DbFolderQueryWithSharedAsync(1, 2));

        recorded.Sql.Should().Contain("SELECT DISTINCT");
    }

    [Fact]
    public async Task DbFileQueryAsync_ReturnsEachKindOfRecordOnce()
    {
        var recorded = await RecordedFilesCommand.RecordAsync(context => context.DbFileQueryAsync(1, Guid.NewGuid(), 2));

        recorded.Sql.Should().Contain("SELECT DISTINCT");
    }

    [Fact]
    public async Task DbFileQueryByFileVersionAsync_ReturnsEachKindOfRecordOnce()
    {
        var recorded = await RecordedFilesCommand.RecordAsync(context => context.DbFileQueryByFileVersionAsync(1, Guid.NewGuid(), 2, 1));

        recorded.Sql.Should().Contain("SELECT DISTINCT");
    }
}
