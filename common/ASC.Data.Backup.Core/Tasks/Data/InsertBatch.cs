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
/// The rows of a table collected for one INSERT: a statement per row makes a restore wait for the database once or
/// twice for each of its rows.
/// </summary>
internal sealed class InsertBatch(int maxRows)
{
    internal const int MaxRows = 200;

    // The characters of the texts and the bytes of the binary values of a batch: a bound on what one statement
    // carries, not the size of the statement, which the encoding and the escaping of the values make larger. A row
    // larger than this goes alone.
    internal const long MaxLength = 1024 * 1024;

    private readonly List<PreparedRow> _rows = [];
    private readonly List<object> _oldIds = [];
    private long _length;

    public IReadOnlyList<PreparedRow> Rows => _rows;
    public IReadOnlyList<object> OldIds => _oldIds;
    public bool IsFull => _rows.Count >= maxRows || _length >= MaxLength;

    /// <summary>
    /// How many rows of a table one statement may hold. A table that refers to itself is written row by row: a row needs
    /// the new id of its parent. So is one whose rows other tables are updated after, and one with ids given by the
    /// database whose INSERT may skip or replace a row: only a plain INSERT gives its rows consecutive ids.
    /// </summary>
    public static int GetMaxRows(TableInfo table, IEnumerable<RelationInfo> relations)
    {
        var rowByRow = relations.Any(r => string.Equals(r.ParentTable, table.Name, StringComparison.InvariantCultureIgnoreCase)
                                          && (r.IsSelfRelation() || r.Importance == RelationImportance.Low))
                       || (table.HasIdColumn() && table.IdType == IdType.Autoincrement && table.InsertMethod != InsertMethod.Insert);

        return rowByRow ? 1 : MaxRows;
    }

    public bool Fits(PreparedRow row)
    {
        return _rows.Count == 0 || (_length + GetLength(row) <= MaxLength && _rows[0].Columns.AsSpan().SequenceEqual(row.Columns));
    }

    public void Add(PreparedRow row, object oldId)
    {
        _rows.Add(row);
        _oldIds.Add(oldId);
        _length += GetLength(row);
    }

    private static long GetLength(PreparedRow row)
    {
        return row.Values.Values.Sum(value => value switch { string s => s.Length, byte[] b => (long)b.Length, _ => 0 });
    }

    /// <summary>
    /// The new id of each old one after the INSERT of a table whose ids the database gives: the rows of one plain INSERT
    /// get consecutive ids, <paramref name="step"/> apart.
    /// </summary>
    /// <param name="firstId">The id of the first row, the one LAST_INSERT_ID() returns.</param>
    /// <param name="step">The auto_increment_increment of the connection.</param>
    public IEnumerable<(object OldId, int NewId)> GetNewIds(int firstId, int step)
    {
        return _oldIds.Select((oldId, i) => (oldId, firstId + i * step));
    }

    public void Clear()
    {
        _rows.Clear();
        _oldIds.Clear();
        _length = 0;
    }
}
