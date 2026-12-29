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

namespace ASC.Data.Backup.Core.Tests;

/// <summary>
/// Covers the ids <see cref="RestoreDbModuleTask"/> gives the new rows of a table with an integer id
/// (<see cref="IntegerIdCounter"/>, the counter the task itself drives): the rows that wait in the batch are not in
/// the table yet, so the highest id of the table alone would hand one of their ids out again. They wait there with
/// ids when an attempt of the part failed after it numbered them.
/// </summary>
[Trait("Category", "Backup")]
[Trait("Feature", "Restore")]
public class RestoreDbModuleTaskIntegerIdTests
{
    [Theory]
    [InlineData(10, 0, 11)]
    [InlineData(10, 9, 11)]
    [InlineData(10, 10, 11)]
    [InlineData(10, 11, 12)]
    [InlineData(10, 60, 61)]
    public void Next_RowsWaitingInTheBatch_AreCountedWithTheTable(int inTable, int waiting, int expected)
    {
        var ids = new IntegerIdCounter();
        ids.Waits(waiting);
        ids.TableEndsAt(inTable);

        ids.Next().Should().Be(expected);
    }

    [Fact]
    public void Next_RowsWithoutIds_GetTheIdsAfterTheTable()
    {
        var ids = new IntegerIdCounter();
        ids.NeedsTheTable.Should().BeTrue();
        ids.TableEndsAt(100);

        var given = new List<int>();
        for (var i = 0; i < 3; i++)
        {
            ids.NeedsTheTable.Should().BeFalse();
            given.Add(ids.Next());
            ids.Waits(given[^1]);
        }

        given.Should().Equal(101, 102, 103);
    }

    /// <summary>
    /// The retried part of the finding: the table ends at 100, the first row has no id yet, two rows kept 102 and 103
    /// from the attempt that failed, and one more row without an id follows them. The rows that wait are counted at
    /// every new id, not only when the table is read.
    /// </summary>
    [Fact]
    public void Next_RowWithoutAnIdAfterRowsThatKeptTheirs_GetsAnIdNoneOfThemHolds()
    {
        var ids = new IntegerIdCounter();
        ids.TableEndsAt(100);

        var first = ids.Next();
        ids.Waits(first);
        ids.Waits(102);
        ids.Waits(103);

        var next = ids.Next();

        first.Should().Be(101);
        next.Should().Be(104);
    }

    /// <summary>
    /// After a full batch went into the table the table is read again, and it may still end below the rows that have
    /// waited since: a batch that was not full when it was sent, because the next row did not fit, leaves the counter
    /// as it is.
    /// </summary>
    [Fact]
    public void Next_AfterAFullBatchWentIntoTheTable_ReadsTheTableAndStillCountsTheRowsThatWaited()
    {
        var ids = new IntegerIdCounter();
        ids.TableEndsAt(100);
        ids.Waits(ids.Next());
        ids.Waits(105);

        ids.BatchInserted();

        ids.NeedsTheTable.Should().BeTrue();
        ids.TableEndsAt(101);
        ids.Next().Should().Be(106);
    }
}
