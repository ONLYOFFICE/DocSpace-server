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
/// Covers the data file of a table in a dump of the whole server: the text of its values and where one statement ends
/// and the next begins.
/// </summary>
[Trait("Category", "Backup")]
[Trait("Feature", "Backup")]
public sealed class TableDumpWriterTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    public void Dispose()
    {
        File.Delete(_path);
    }

    [Fact]
    public async Task Write_EveryKindOfValue_IsWrittenAsSqlLiteral()
    {
        // Arrange
        using var table = new DataTable();
        table.Columns.Add("id", typeof(int));
        table.Columns.Add("title", typeof(string));
        table.Columns.Add("date", typeof(DateTime));
        table.Columns.Add("removed", typeof(bool));
        table.Columns.Add("rate", typeof(decimal));
        table.Columns.Add("content", typeof(byte[]));
        table.Rows.Add(1, "it's a \\ line\r\nbreak", new DateTime(2026, 12, 25, 9, 8, 7), true, 1.5m, new byte[] { 0, 171 });
        table.Rows.Add(2, DBNull.Value, DBNull.Value, false, DBNull.Value, Array.Empty<byte>());
        await using var reader = table.CreateDataReader();

        // Act
        var rows = await TableDumpWriter.WriteAsync(reader, "t", ["`id`", "`title`"], _path);

        // Assert
        rows.Should().Be(2);
        (await File.ReadAllLinesAsync(_path, TestContext.Current.CancellationToken)).Should().Equal(
            "REPLACE INTO `t` (`id`,`title`) VALUES ",
            @"(1,'it\'s a \\ line\r\nbreak','2026-12-25 09:08:07',true,1.5,0x00ab),",
            "(2,null,null,false,null,'');");
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(TableDumpWriter.RowsInStatement, 1)]
    [InlineData(TableDumpWriter.RowsInStatement + 1, 2)]
    [InlineData(TableDumpWriter.RowsInStatement * 2, 2)]
    public async Task Write_ManyRows_AreSplitIntoStatementsTheRestoreReads(int rows, int statements)
    {
        // Arrange: ids with a gap wider than a statement, the way a long-lived table has them
        using var table = new DataTable();
        table.Columns.Add("id", typeof(int));
        for (var i = 0; i < rows; i++)
        {
            table.Rows.Add(i < rows / 2 ? i : i + 1_000_000);
        }

        await using var reader = table.CreateDataReader();

        // Act
        await TableDumpWriter.WriteAsync(reader, "t", ["`id`"], _path);

        // Assert
        using var text = new StreamReader(_path);
        var read = new List<string>();
        await foreach (var statement in RestorePortalTask.ReadDumpStatementsAsync(text))
        {
            read.Add(statement);
        }

        read.Should().HaveCount(statements);
        read.Sum(s => s.Split("(").Length - 2).Should().Be(rows);
    }

    [Fact]
    public async Task Write_NoRows_LeavesNoFile()
    {
        // Arrange
        using var table = new DataTable();
        table.Columns.Add("id", typeof(int));
        await using var reader = table.CreateDataReader();

        // Act
        var rows = await TableDumpWriter.WriteAsync(reader, "t", ["`id`"], _path);

        // Assert
        rows.Should().Be(0);
        File.Exists(_path).Should().BeFalse();
    }
}
