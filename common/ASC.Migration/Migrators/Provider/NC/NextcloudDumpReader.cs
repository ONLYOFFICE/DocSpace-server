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

namespace ASC.Migration.Core.Migrators.Provider.NC;

/// <summary>
/// Reads the rows of one table out of a database dump line by line, so that the memory it takes depends on the rows
/// the caller keeps and on the longest line, not on the size of the dump.
/// </summary>
internal static partial class NextcloudDumpReader
{
    /// <summary>
    /// The rows of a table as the dump lists them, each row as its values in column order with NULL as the text
    /// "NULL", or null when the dump has no data for the table. A MySQL or MariaDB dump holds them in one or more
    /// INSERT statements (mysqldump starts a new one when a statement reaches its buffer size), a PostgreSQL dump in
    /// a COPY block. A statement is taken only where it begins a line: the same text inside a value is data. A value
    /// in quotes is one value whatever it holds (a comma, a bracket, an escaped quote), and comes without its quotes
    /// and escapes.
    /// </summary>
    /// <param name="dumpFile">The path of the dump.</param>
    /// <param name="tableName">The table without a schema.</param>
    /// <param name="select">What to keep of a row; a row it returns null for is skipped.</param>
    public static List<T> ReadRows<T>(string dumpFile, string tableName, Func<string[], T> select) where T : class
    {
        var insert = $"INSERT INTO `{tableName}` VALUES";
        // pg_dump writes the rows after "COPY schema.table (columns) FROM stdin;", one per line with the values
        // separated by tabs, and ends them with a line "\."
        var copy = new Regex($@"^COPY (?:""?\w+""?\.)?""?{tableName}""? \([^)]*\) FROM stdin;[ \t]*$");

        List<T> rows = null;
        List<T> statement = null;
        var inCopy = false;

        using var reader = new StreamReader(dumpFile);
        while (reader.ReadLine() is { } line)
        {
            if (inCopy)
            {
                if (line == @"\.")
                {
                    inCopy = false;
                }
                else
                {
                    Add(rows, line.Split('\t').Select(UnescapeCopyValue).ToArray());
                }

                continue;
            }

            // a statement that begins while another is open: the dump broke the open one off, and it is left out
            if (statement != null && line.StartsWith("INSERT INTO ", StringComparison.Ordinal))
            {
                statement = null;
            }

            var position = 0;
            if (statement == null)
            {
                if (!line.StartsWith(insert, StringComparison.Ordinal))
                {
                    if (line.StartsWith("COPY ", StringComparison.Ordinal) && copy.IsMatch(line))
                    {
                        inCopy = true;
                        rows ??= [];
                    }

                    continue;
                }

                position = insert.Length;
                statement = [];
            }

            // A dump writes the rows of an INSERT either on its line or one per line after VALUES. A line break inside
            // a value is escaped in a dump, so a row never goes over a line, and the statement ends at the ";" after
            // its last row. One the dump breaks off is left out.
            var open = statement;
            if (ReadInsertRows(line, position, values => Add(open, values)))
            {
                rows ??= [];
                rows.AddRange(statement);
                statement = null;
            }
        }

        return rows;

        void Add(List<T> target, string[] values)
        {
            if (select(values) is { } row)
            {
                target.Add(row);
            }
        }
    }

    /// <summary>
    /// Reads the rows of an INSERT that a line holds from a position on, and says whether the statement ends on this
    /// line. A row the line breaks off is not passed on, and the statement stays open then.
    /// </summary>
    private static bool ReadInsertRows(string line, int position, Action<string[]> add)
    {
        var values = new List<string>();
        var value = new StringBuilder();
        var i = position;

        while (i < line.Length)
        {
            if (line[i] == ';')
            {
                return true;
            }

            // the commas and the spaces between the rows
            if (line[i] != '(')
            {
                i++;
                continue;
            }

            i++;
            values.Clear();

            while (true)
            {
                value.Clear();

                while (i < line.Length && line[i] == ' ')
                {
                    i++;
                }

                // a value is text in quotes, text without them (a number, NULL), or a prefix before the quotes
                while (i < line.Length && line[i] != ',' && line[i] != ')')
                {
                    if (line[i] != '\'')
                    {
                        value.Append(line[i++]);
                        continue;
                    }

                    i++;
                    if (!ReadQuoted(line, ref i, value))
                    {
                        return false;
                    }
                }

                if (i == line.Length)
                {
                    return false;
                }

                values.Add(value.ToString());

                if (line[i++] == ')')
                {
                    break;
                }
            }

            add(values.ToArray());
        }

        return false;
    }

    /// <summary>
    /// Appends the text in quotes that begins at a position, as MySQL writes it: a quote inside is doubled or
    /// follows a backslash, and a backslash begins an escape. False when the line ends before the closing quote.
    /// </summary>
    private static bool ReadQuoted(string line, ref int i, StringBuilder value)
    {
        while (i < line.Length)
        {
            var c = line[i++];

            if (c == '\\' && i < line.Length)
            {
                value.Append(line[i++] switch
                {
                    '0' => '\0',
                    'b' => '\b',
                    'n' => '\n',
                    'r' => '\r',
                    't' => '\t',
                    'Z' => '\u001a',
                    var escaped => escaped
                });
            }
            else if (c != '\'')
            {
                value.Append(c);
            }
            else if (i < line.Length && line[i] == '\'')
            {
                value.Append('\'');
                i++;
            }
            else
            {
                return true;
            }
        }

        return false;
    }

    private static string UnescapeCopyValue(string value)
    {
        if (value == @"\N")
        {
            return "NULL";
        }

        if (!value.Contains('\\'))
        {
            return value;
        }

        var result = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] != '\\' || i == value.Length - 1)
            {
                result.Append(value[i]);
                continue;
            }

            i++;
            result.Append(value[i] switch
            {
                'b' => '\b',
                'f' => '\f',
                'n' => '\n',
                'r' => '\r',
                't' => '\t',
                'v' => '\v',
                _ => value[i]
            });
        }

        return result.ToString();
    }
}
