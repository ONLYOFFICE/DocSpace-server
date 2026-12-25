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

namespace ASC.Core.Common.Tests;

/// <summary>
/// The rows of <c>files_knowledge_website</c> kept in memory for a <see cref="FilesDbContext"/>: the commands of the
/// queries are answered from them, no database is asked. A row is matched by its id or room, by its mark and, when the
/// command asks for it, by the time of the mark and by its state, so a command that lost one of these conditions changes the row here too. A read of
/// the files whose vectors are to be deleted finds <see cref="MarkedFiles"/>, a read of another table finds nothing.
/// </summary>
internal sealed class StoredKnowledgeWebsites : IDbContextFactory<FilesDbContext>
{
    public const int TenantId = 1;

    // one model for every context: a compiled query runs on the contexts of one model only
    private static readonly DbContextOptions<FilesDbContext> _options = RecordedFilesCommand.ClosedOptions()
        .EnableServiceProviderCaching()
        .AddInterceptors(new Answers())
        .Options;

    private static readonly ConditionalWeakTable<DbContext, StoredKnowledgeWebsites> _owners = [];

    public StoredKnowledgeWebsites(params StoredKnowledgeWebsite[] rows)
    {
        Rows = [.. rows];
    }

    public List<StoredKnowledgeWebsite> Rows { get; }

    /// <summary>The files marked in <c>files_file_vectorization</c>.</summary>
    public List<int> MarkedFiles { get; init; } = [];

    /// <summary>The updates and the deletes of the websites sent, in order.</summary>
    public List<string> Writes { get; } = [];

    /// <summary>Runs before a write is applied: what the rest of the system looks like at that moment.</summary>
    public Action? BeforeWrite { get; set; }

    /// <summary>Runs before a read of the websites, or of the marked files when there are some, is answered.</summary>
    public Action? BeforeRead { get; set; }

    /// <summary>Thrown by every read while it is set.</summary>
    public Exception? ReadFailure { get; set; }

    public FilesDbContext CreateDbContext()
    {
        var context = new FilesDbContext(_options);
        _owners.Add(context, this);

        return context;
    }

    private DataTableReader Read(DbCommand command)
    {
        if (ReadFailure is not null)
        {
            throw ReadFailure;
        }

        if (MarkedFiles.Count > 0 && command.CommandText.Contains("`files_file_vectorization`", StringComparison.Ordinal))
        {
            BeforeRead?.Invoke();

            return ReadMarkedFiles(command);
        }

        if (!IsOfWebsites(command))
        {
            return new DataTable { Locale = CultureInfo.InvariantCulture }.CreateDataReader();
        }

        BeforeRead?.Invoke();

        if (command.CommandText.StartsWith("SELECT EXISTS", StringComparison.Ordinal))
        {
            var exists = new DataTable { Locale = CultureInfo.InvariantCulture };
            exists.Columns.Add("exists", typeof(bool));
            exists.Rows.Add(Matched(command).Count > 0);

            return exists.CreateDataReader();
        }

        var columns = Columns(command);
        var table = new DataTable { Locale = CultureInfo.InvariantCulture };

        foreach (var column in columns)
        {
            table.Columns.Add(column, new StoredKnowledgeWebsite().Value(column).Type);
        }

        foreach (var row in Matched(command))
        {
            table.Rows.Add([.. columns.Select(column => row.Value(column).Value ?? DBNull.Value)]);
        }

        return table.CreateDataReader();
    }

    private DataTableReader ReadMarkedFiles(DbCommand command)
    {
        var columns = Columns(command);
        var table = new DataTable { Locale = CultureInfo.InvariantCulture };

        foreach (var column in columns)
        {
            table.Columns.Add(column, column.EndsWith("_on", StringComparison.Ordinal) ? typeof(DateTime) : typeof(int));
        }

        foreach (var file in MarkedFiles)
        {
            table.Rows.Add([.. columns.Select(column => column switch
            {
                "tenant_id" => TenantId,
                "file_id" => file,
                _ => column.EndsWith("_on", StringComparison.Ordinal) ? DateTime.UnixEpoch : (object)0
            })]);
        }

        return table.CreateDataReader();
    }

    private static List<string> Columns(DbCommand command)
    {
        var select = command.CommandText[..command.CommandText.IndexOf("FROM", StringComparison.Ordinal)];

        return [.. Regex.Matches(select, @"`\w+`\.`(\w+)`").Select(m => m.Groups[1].Value)];
    }

    private int Write(DbCommand command)
    {
        if (!IsOfWebsites(command))
        {
            return 0;
        }

        BeforeWrite?.Invoke();
        Writes.Add(command.CommandText);

        var matched = Matched(command);

        if (command.CommandText.StartsWith("DELETE", StringComparison.Ordinal))
        {
            matched.ForEach(row => Rows.Remove(row));
        }
        else
        {
            var set = command.CommandText[..command.CommandText.IndexOf("WHERE", StringComparison.Ordinal)];
            var written = Regex.Match(set, @"`vectorization_status` = (?<value>\d+|@\w+|`\w+`\.`vectorization_status`)").Groups["value"].Value;

            // a status written back from its own column changes nothing: the statement only locks the rows; a
            // statement that writes no status (a mark, its date) leaves it as well
            if (written.Length > 0 && !written.EndsWith("`vectorization_status`", StringComparison.Ordinal))
            {
                var status = (VectorizationStatus)Convert.ToInt32(written.StartsWith('@') ? command.Parameters[written].Value : written, CultureInfo.InvariantCulture);
                matched.ForEach(row => row.Status = status);
            }
        }

        return matched.Count;
    }

    private List<StoredKnowledgeWebsite> Matched(DbCommand command)
    {
        var where = command.CommandText[command.CommandText.IndexOf("WHERE", StringComparison.Ordinal)..];
        var ids = Ids(command, where, "id");
        var roomIds = Ids(command, where, "room_id");
        var marked = where.Contains("`deleted_on` IS NOT NULL", StringComparison.Ordinal);
        var markedUntil = MarkedUntil(command, where);
        var onlyInProgress = where.Contains("`vectorization_status` = 0", StringComparison.Ordinal);

        return
        [
            .. Rows.Where(row => (ids is null || ids.Contains(row.Id)) &&
                                 (roomIds is null || roomIds.Contains(row.RoomId)) &&
                                 row.Deleted == marked &&
                                 (markedUntil is null || row.DeletedOn <= markedUntil) &&
                                 (!onlyInProgress || row.Status == VectorizationStatus.InProgress))
        ];
    }

    private static bool IsOfWebsites(DbCommand command)
    {
        return command.CommandText.Contains("`files_knowledge_website`", StringComparison.Ordinal);
    }

    private static DateTime? MarkedUntil(DbCommand command, string where)
    {
        var condition = Regex.Match(where, @"`\w+`\.`deleted_on` <= (?<value>@\w+)");

        return condition.Success ? Convert.ToDateTime(command.Parameters[condition.Groups["value"].Value].Value, CultureInfo.InvariantCulture) : null;
    }

    private static List<int>? Ids(DbCommand command, string where, string column)
    {
        var condition = Regex.Match(where, $@"`\w+`\.`{column}` (?:= (?<value>@?\w+)|IN \((?<value>[^)]*)\))");
        if (!condition.Success)
        {
            return Regex.IsMatch(where, $@"`\w+`\.`{column}`") ? throw new NotSupportedException($"The condition on {column} was not understood: {where}") : null;
        }

        return
        [
            .. condition.Groups["value"].Value.Split(',', StringSplitOptions.TrimEntries)
                .Select(value => value.StartsWith('@') ? command.Parameters[value].Value : value)
                .Select(value => Convert.ToInt32(value, CultureInfo.InvariantCulture))
        ];
    }

    private sealed class Answers : DbCommandInterceptor
    {
        private static StoredKnowledgeWebsites Owner(CommandEventData eventData)
        {
            return _owners.TryGetValue(eventData.Context!, out var owner) ? owner : throw new InvalidOperationException("The context was not created here");
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            return new ValueTask<InterceptionResult<DbDataReader>>(InterceptionResult<DbDataReader>.SuppressWithResult(Owner(eventData).Read(command)));
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            return new ValueTask<InterceptionResult<int>>(InterceptionResult<int>.SuppressWithResult(Owner(eventData).Write(command)));
        }
    }
}

internal sealed class StoredKnowledgeWebsite
{
    public int Id { get; init; }
    public int RoomId { get; init; }
    public string Url { get; init; } = "url";
    public string? Title { get; init; } = "title";
    public Guid CreateBy { get; init; }
    public DateTime CreateOn { get; init; } = DateTime.UnixEpoch;
    public VectorizationStatus Status { get; set; }
    public bool Deleted { get; set; }
    public DateTime DeletedOn { get; init; } = DateTime.UnixEpoch;

    public (Type Type, object? Value) Value(string column)
    {
        return column switch
        {
            "id" => (typeof(int), Id),
            "tenant_id" => (typeof(int), StoredKnowledgeWebsites.TenantId),
            "room_id" => (typeof(int), RoomId),
            "url" => (typeof(string), Url),
            "title" => (typeof(string), Title),
            "vectorization_status" => (typeof(int), (int)Status),
            "create_by" => (typeof(string), CreateBy.ToString()),
            "create_on" => (typeof(DateTime), CreateOn),
            "deleted_on" => (typeof(DateTime), Deleted ? DeletedOn : null),
            _ => (typeof(string), column)
        };
    }
}
