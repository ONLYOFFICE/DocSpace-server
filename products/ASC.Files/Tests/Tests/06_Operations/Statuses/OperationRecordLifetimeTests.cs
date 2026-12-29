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

namespace ASC.Files.Tests.Tests._06_Operations.Statuses;

/// <summary>
/// How long the record of a finished operation can be read by its id: until the first clean-up of the queue later
/// than its keeping time after the end, a minute for a copy. A class of its own, as it waits for that long.
/// </summary>
[Trait("Category", "Operations")]
[Trait("Feature", "Files")]
[SlowClass]
public class OperationRecordLifetimeTests(
    AspireAppFixture fixture)
    : OperationFlowTestBase(fixture)
{
    [Fact]
    public async Task GetOperationStatuses_FinishedRecordReadById_IsDroppedAboutAMinuteAfterTheEnd()
    {
        // Arrange
        var myDocs = await GetUserFolderIdAsync(Owner);
        var file = await CreateFile("Autotest Status Lifetime.docx", myDocs);
        var room = await CreateCustomRoom("Autotest Status Lifetime Room");
        var op = Started(await StartCopyOfFile(file.Id, room.Id), FileOperationType.Copy);
        await FinishedRecord(op.Id);

        // Act
        var sinceTheEnd = Stopwatch.StartNew();

        while ((await GetStatuses(op.Id)).Count > 0 && sinceTheEnd.Elapsed < TimeSpan.FromSeconds(180))
        {
            await Task.Delay(1000, TestContext.Current.CancellationToken);
        }

        // Assert - the end is seen within a poll or two after it; the upper bound leaves room for a late pass of the
        // clean-up on a busy stand, and is below the two minutes a download is kept for
        sinceTheEnd.Elapsed.Should().BeGreaterThan(TimeSpan.FromSeconds(50)).And.BeLessThan(TimeSpan.FromSeconds(115));
        (await GetStatuses()).Should().BeEmpty();
    }
}
