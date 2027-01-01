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

namespace ASC.Data.Stress.Core;

/// <summary>
/// Collects the rows of one table and writes them with one INSERT per <c>batchSize</c> rows. The values are written
/// into the statement as they are given: the caller passes numbers, and text through <see cref="Text"/> or
/// <see cref="Date"/>.
/// </summary>
public sealed class BulkInsert(MySqlConnection connection, string table, string columns, int batchSize) : IAsyncDisposable
{
    private readonly StringBuilder _rows = new();
    private int _pending;

    /// <summary>The rows written so far, the ones of the batch not sent yet left out.</summary>
    public long Written { get; private set; }

    public async Task AddAsync(string values, CancellationToken cancellationToken)
    {
        _rows.Append(_pending == 0 ? "(" : ",(").Append(values).Append(')');

        if (++_pending >= batchSize)
        {
            await FlushAsync(cancellationToken);
        }
    }

    public async Task FlushAsync(CancellationToken cancellationToken)
    {
        if (_pending == 0)
        {
            return;
        }

        await using var command = connection.CreateCommand();
        command.CommandText = $"INSERT INTO `{table}` ({columns}) VALUES {_rows}";
        command.CommandTimeout = 600;
        await command.ExecuteNonQueryAsync(cancellationToken);

        Written += _pending;
        _pending = 0;
        _rows.Clear();
    }

    public async ValueTask DisposeAsync()
    {
        await FlushAsync(CancellationToken.None);
    }

    public static string Text(string value)
    {
        return "'" + MySqlHelper.EscapeString(value) + "'";
    }

    public static string Date(DateTime value)
    {
        return "'" + value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "'";
    }
}
