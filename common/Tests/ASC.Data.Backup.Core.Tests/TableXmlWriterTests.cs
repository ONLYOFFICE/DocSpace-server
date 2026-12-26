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
/// The data file of a table is written by parts of its rows. A restore reads the archives of both versions, so the
/// file has to be the one <see cref="DataTable.WriteXml(Stream, XmlWriteMode)"/> writes for the whole table.
/// </summary>
[Trait("Category", "Backup")]
[Trait("Feature", "Backup")]
public class TableXmlWriterTests
{
    private static DataTable CreateTable(int rows)
    {
        var table = new DataTable("audit_events");
        table.Columns.Add("id", typeof(int));
        table.Columns.Add("title", typeof(string));
        table.Columns.Add("date", typeof(DateTime)).DateTimeMode = DataSetDateTime.Unspecified;
        table.Columns.Add("removed", typeof(bool));
        table.Columns.Add("size", typeof(long));
        table.Columns.Add("rate", typeof(decimal));
        table.Columns.Add("content", typeof(byte[]));

        for (var i = 0; i < rows; i++)
        {
            table.Rows.Add(
                i,
                i % 3 == 0 ? DBNull.Value : $"<NewDataSet> & </xs:schema>\n\"{i}\" \u0416 </NewDataSet>",
                new DateTime(2026, 12, 25, 10, 0, 0).AddSeconds(i),
                i % 2 == 0,
                i * 10_000_000_000L,
                i / 4m,
                i % 5 == 0 ? DBNull.Value : new byte[] { 1, 2, (byte)i });
        }

        return table;
    }

    private static byte[] WriteWhole(DataTable table)
    {
        using var stream = new MemoryStream();
        table.WriteXml(stream, XmlWriteMode.WriteSchema);

        return stream.ToArray();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(TableXmlWriter.RowsInMemory)]
    [InlineData(TableXmlWriter.RowsInMemory + 1)]
    [InlineData(TableXmlWriter.RowsInMemory * 3 + 7)]
    public async Task Write_ByParts_IsTheFileOfTheWholeTable(int rows)
    {
        // Arrange
        using var table = CreateTable(rows);
        await using var reader = table.CreateDataReader();
        using var output = new MemoryStream();

        // Act
        await TableXmlWriter.WriteAsync(reader, table.TableName, output, _ => { });

        // Assert
        Encoding.UTF8.GetString(output.ToArray()).Should().Be(Encoding.UTF8.GetString(WriteWhole(table)));
        output.Position.Should().Be(output.Length);
    }

    [Fact]
    public async Task Write_RowsArePreparedPartByPart_EachRowOnceAndNoMoreThanTheLimitAtATime()
    {
        // Arrange
        const int rows = TableXmlWriter.RowsInMemory * 2 + 5;
        using var table = CreateTable(rows);
        await using var reader = table.CreateDataReader();
        using var output = new MemoryStream();
        var parts = new List<int>();

        // Act
        await TableXmlWriter.WriteAsync(reader, table.TableName, output, data =>
        {
            parts.Add(data.Rows.Count);
            foreach (DataRow row in data.Rows)
            {
                row["title"] = "prepared " + row["id"];
            }
        });

        // Assert
        parts.Should().Equal(TableXmlWriter.RowsInMemory, TableXmlWriter.RowsInMemory, 5);

        output.Position = 0;
        DataRowInfoReader.ReadFromStream(output).Select(r => (string)r["title"])
            .Should().Equal(Enumerable.Range(0, rows).Select(i => "prepared " + i));
    }
}
