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
/// The statement that sends several files to the trash (<c>FilesDbContext.UpdateTrashedFilesAsync</c>). A file of the
/// trash gets no thumbnail, and the delete operation writes no status of its own for the files of a batch: it rests on
/// this statement taking the waiting status off in the same write that moves the rows.
/// </summary>
public class TrashedFilesQueriesTests
{
    [Fact]
    public async Task UpdateTrashedFilesAsync_MovesTheRowsAndTakesTheWaitingThumbnailOff_InOneStatement()
    {
        var recorded = await RecordedFilesCommand.RecordAsync(context => context.UpdateTrashedFilesAsync(1, [5, 6], [7], 9, Guid.NewGuid(), DateTime.UtcNow));

        var waiting = ((int)Thumbnail.Waiting).ToString(CultureInfo.InvariantCulture);
        var notRequired = ((int)Thumbnail.NotRequired).ToString(CultureInfo.InvariantCulture);

        recorded.Sql.Should().StartWith("UPDATE `files_file`");
        recorded.Sql.Should().Contain("`folder_id` = @");
        Regex.IsMatch(recorded.Sql, $@"`thumb` = CASE\s+WHEN `(\w+)`\.`current_version` AND \(`\1`\.`thumb` = {waiting}\) THEN {notRequired}\s+ELSE `\1`\.`thumb`\s+END")
            .Should().BeTrue(recorded.Sql);
    }
}
