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
/// Covers which tables a restore writes several rows at a time, and when a batch is written.
/// </summary>
[Trait("Category", "Backup")]
[Trait("Feature", "Restore")]
public class InsertBatchTests
{
    private static PreparedRow Row(object value, params string[] columns)
    {
        return new PreparedRow(columns, columns.ToDictionary(c => c, _ => value));
    }

    public static TheoryData<TableInfo, RelationInfo[], int> Tables => new()
    {
        { new TableInfo("files_security", "tenant_id"), [], InsertBatch.MaxRows },
        { new TableInfo("audit_events", "tenant_id", "id"), [new RelationInfo("audit_events", "id", "files_audit_reference", "audit_event_id")], InsertBatch.MaxRows },
        { new TableInfo("files_file", "tenant_id", "id", IdType.Integer), [], InsertBatch.MaxRows },
        { new TableInfo("core_acl", "tenant") { InsertMethod = InsertMethod.Ignore }, [], InsertBatch.MaxRows },
        // a row needs the new id of its parent
        { new TableInfo("files_folder", "tenant_id", "id"), [new RelationInfo("files_folder", "id", "files_folder", "parent_id")], 1 },
        // the rows of the child table are updated after each row
        { new TableInfo("core_user", "tenant", "id", IdType.Guid), [new RelationInfo("core_user", "id", "tenants_tenants", "owner_id", null, null, RelationImportance.Low)], 1 },
        // a skipped or replaced row would shift the ids of the rows after it
        { new TableInfo("t", "tenant_id", "id") { InsertMethod = InsertMethod.Ignore }, [], 1 },
        { new TableInfo("t", "tenant_id", "id") { InsertMethod = InsertMethod.Replace }, [], 1 }
    };

    [Theory(DisableDiscoveryEnumeration = true)]
    [MemberData(nameof(Tables))]
    public void GetMaxRows_ByTable(TableInfo table, RelationInfo[] relations, int expected)
    {
        InsertBatch.GetMaxRows(table, relations).Should().Be(expected);
    }

    [Fact]
    public void IsFull_AtTheRowLimit()
    {
        var batch = new InsertBatch(2);

        batch.Add(Row(1, "id"), 1);
        batch.IsFull.Should().BeFalse();

        batch.Add(Row(2, "id"), 2);
        batch.IsFull.Should().BeTrue();

        batch.Clear();
        batch.IsFull.Should().BeFalse();
        batch.Rows.Should().BeEmpty();
        batch.OldIds.Should().BeEmpty();
    }

    [Fact]
    public void IsFull_AtTheLengthLimit()
    {
        var batch = new InsertBatch(InsertBatch.MaxRows);

        batch.Add(Row(new string('a', (int)InsertBatch.MaxLength - 1), "text"), 1);
        batch.IsFull.Should().BeFalse();

        batch.Add(Row("a", "text"), 2);
        batch.IsFull.Should().BeTrue();
    }

    [Fact]
    public void Fits_RowThatWouldPassTheLengthLimit_OnlyInABatchOfItsOwn()
    {
        var batch = new InsertBatch(InsertBatch.MaxRows);
        var large = Row(new string('a', (int)InsertBatch.MaxLength + 1), "text");
        batch.Fits(large).Should().BeTrue();

        batch.Add(Row("a", "text"), 1);

        batch.Fits(large).Should().BeFalse();
        batch.Fits(Row(new string('a', (int)InsertBatch.MaxLength - 1), "text")).Should().BeTrue();
    }

    [Fact]
    public void Fits_OnlyTheSameColumns()
    {
        var batch = new InsertBatch(InsertBatch.MaxRows);
        batch.Fits(Row(1, "id")).Should().BeTrue();

        batch.Add(Row(1, "id", "title"), 1);

        batch.Fits(Row(2, "id", "title")).Should().BeTrue();
        batch.Fits(Row(2, "id")).Should().BeFalse();
        batch.Fits(Row(2, "id", "text")).Should().BeFalse();
    }
}
