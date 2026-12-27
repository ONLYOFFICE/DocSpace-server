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
/// Writes the rows of a table as the REPLACE statements of a dump, a row per line, straight from the reader: no more
/// than one row is held in memory.
/// </summary>
internal static class TableDumpWriter
{
    internal const int RowsInStatement = 5000;

    /// <summary>
    /// Writes every row of the table. One statement reads it whole: read by pages of ids, the table ended at the first
    /// page without rows, and the rows after a gap in the ids were left out of the dump.
    /// </summary>
    /// <returns>The number of rows written.</returns>
    public static async Task<long> DumpAsync(DbConnection connection, string tableName, IReadOnlyCollection<string> columns, string path, int timeout)
    {
        await using var command = connection.CreateCommand().WithTimeout(timeout);
        command.CommandText = $"select {string.Join(',', columns)} from `{tableName}`";
        await using var reader = await command.ExecuteReaderAsync();

        return await WriteAsync(reader, tableName, columns, path);
    }

    /// <summary>
    /// The file is created with the first row; a table without rows leaves none.
    /// </summary>
    /// <returns>The number of rows written.</returns>
    public static async Task<long> WriteAsync(DbDataReader reader, string tableName, IReadOnlyCollection<string> columns, string path)
    {
        if (!await reader.ReadAsync())
        {
            return 0;
        }

        await using var text = new StreamWriter(path, false);
        await using var json = new JsonTextWriter(text);
        json.QuoteChar = '\'';
        json.DateFormatString = "yyyy-MM-dd HH:mm:ss";

        var serializer = new NewtonsoftSerializer();
        var values = new object[reader.FieldCount];
        var rows = 0L;
        bool hasNext;

        do
        {
            if (rows % RowsInStatement == 0)
            {
                text.WriteLine($"REPLACE INTO `{tableName}` ({string.Join(",", columns)}) VALUES ");
            }

            reader.GetValues(values);
            WriteRow(text, json, serializer, values);
            rows++;

            hasNext = await reader.ReadAsync();
            text.WriteLine(hasNext && rows % RowsInStatement != 0 ? "," : ";");
        } while (hasNext);

        return rows;
    }

    private static void WriteRow(StreamWriter text, JsonTextWriter json, NewtonsoftSerializer serializer, object[] values)
    {
        text.Write('(');

        for (var i = 0; i < values.Length; i++)
        {
            if (i != 0)
            {
                text.Write(',');
            }

            switch (values[i])
            {
                case byte[] { Length: > 0 } bytes:
                    text.Write("0x");
                    text.Write(Convert.ToHexStringLower(bytes));
                    break;
                case string s:
                    text.Write('\'');
                    text.Write(s.Replace("\\", "\\\\").Replace("\r", "\\r").Replace("'", "\\'").Replace("\n", "\\n"));
                    text.Write('\'');
                    break;
                default:
                    serializer.Serialize(json, values[i]);
                    break;
            }
        }

        text.Write(')');
    }
}
