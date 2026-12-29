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

namespace ASC.Data.Backup.Tasks.Data;

/// <summary>
/// Writes the rows of a table the way <see cref="DataTable.WriteXml(Stream, XmlWriteMode)"/> with
/// <see cref="XmlWriteMode.WriteSchema"/> writes the whole table, holding only a part of the rows in memory.
/// </summary>
internal static class TableXmlWriter
{
    internal const int RowsInMemory = 1000;

    private const string RootEnd = "</NewDataSet>";

    /// <param name="reader">The rows, read to the end.</param>
    /// <param name="tableName">The name of the row elements.</param>
    /// <param name="output">An empty seekable stream; its position ends after the document.</param>
    /// <param name="prepare">Called with each part of the rows before it is written.</param>
    public static async Task WriteAsync(DbDataReader reader, string tableName, Stream output, Action<DataTable> prepare)
    {
        using var data = CreateTable(reader, tableName);
        var values = new object[reader.FieldCount];
        var first = true;
        bool hasRow;

        do
        {
            while ((hasRow = await reader.ReadAsync()) && data.Rows.Count < RowsInMemory)
            {
                AddRow();
            }

            if (first || data.Rows.Count > 0)
            {
                prepare(data);
                WritePart(data, output, first);
                data.Clear();
                first = false;
            }

            if (hasRow)
            {
                AddRow();
            }
        } while (hasRow);

        void AddRow()
        {
            reader.GetValues(values);
            data.Rows.Add(values);
        }
    }

    private static DataTable CreateTable(DbDataReader reader, string tableName)
    {
        var data = new DataTable(tableName);

        for (var i = 0; i < reader.FieldCount; i++)
        {
            var column = data.Columns.Add(reader.GetName(i), reader.GetFieldType(i));
            if (column.DataType == typeof(DateTime))
            {
                column.DateTimeMode = DataSetDateTime.Unspecified;
            }
        }

        return data;
    }

    private static void WritePart(DataTable data, Stream output, bool first)
    {
        if (first)
        {
            data.WriteXml(output, XmlWriteMode.WriteSchema);

            return;
        }

        // the part is a document of its own: its rows and its closing tag go in place of the closing tag written last.
        // It is written with the schema too, which is cut off: without the schema the root element has another name
        using var part = new MemoryStream();
        data.WriteXml(part, XmlWriteMode.WriteSchema);

        var bytes = part.GetBuffer().AsSpan(0, (int)part.Length);
        var schemaEnd = Encoding.UTF8.GetBytes("</xs:schema>" + Environment.NewLine);
        var start = bytes.IndexOf(schemaEnd);
        if (start < 0)
        {
            throw new InvalidOperationException($"The rows of the table {data.TableName} have no schema before them");
        }

        output.SetLength(output.Length - RootEnd.Length);
        output.Position = output.Length;
        output.Write(bytes[(start + schemaEnd.Length)..]);
    }
}
