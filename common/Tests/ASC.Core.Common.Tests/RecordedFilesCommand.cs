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
/// The command a query of <see cref="FilesDbContext"/> sends to MySQL, recorded before it is sent: no database is asked.
/// </summary>
internal static class RecordedFilesCommand
{
    private static readonly CommandRecorder _recorder = new();
    private static readonly ClosedConnection _closedConnection = new();
    private static readonly ClosedTransaction _closedTransaction = new();

    // one model for all contexts: a compiled query runs with the model it was compiled against only
    private static readonly Lazy<IModel> _model = new(() =>
    {
        using var context = new FilesDbContext(ProviderOptions().Options);

        return context.Model;
    });

    public static async Task<RecordedCommandException> RecordAsync(Func<FilesDbContext, Task> run)
    {
        await using var context = new FilesDbContext(Options().Options);

        return await Assert.ThrowsAsync<RecordedCommandException>(() => run(context));
    }

    public static DbContextOptionsBuilder<FilesDbContext> Options()
    {
        return Options(_recorder);
    }

    /// <summary>The options of a context whose connection is never opened; an interceptor has to answer its commands.</summary>
    public static DbContextOptionsBuilder<FilesDbContext> ClosedOptions()
    {
        return ProviderOptions().UseModel(_model.Value);
    }

    /// <summary>
    /// The options of a context that retries a failed operation as the contexts of the services do (the values of
    /// <c>BaseDbContext</c>). Its connection is never opened and its transactions begin and commit without a database,
    /// unless one of the given interceptors decides otherwise.
    /// </summary>
    public static DbContextOptionsBuilder<FilesDbContext> RetryingOptions(params IInterceptor[] interceptors)
    {
        return new DbContextOptionsBuilder<FilesDbContext>()
            .EnableServiceProviderCaching(false)
            .UseMySql("Server=localhost;Database=none;User ID=none", ServerVersion.Parse("8.4.0-mysql"), providerOptions => providerOptions
                .UseMicrosoftJson()
                .EnableRetryOnFailure(maxRetryCount: 15, maxRetryDelay: TimeSpan.FromSeconds(30), errorNumbersToAdd: null))
            .UseModel(_model.Value)
            .AddInterceptors(_closedConnection, _closedTransaction)
            .AddInterceptors(interceptors);
    }

    private static DbContextOptionsBuilder<FilesDbContext> Options(IInterceptor recorder)
    {
        return ClosedOptions().AddInterceptors(recorder);
    }

    private static DbContextOptionsBuilder<FilesDbContext> ProviderOptions()
    {
        return new DbContextOptionsBuilder<FilesDbContext>()
            .EnableServiceProviderCaching(false)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .UseMySql("Server=localhost;Database=none;User ID=none", ServerVersion.Parse("8.4.0-mysql"), providerOptions => providerOptions.UseMicrosoftJson())
            .AddInterceptors(_closedConnection, _closedTransaction);
    }

    /// <summary>
    /// Runs statements that follow one another: every command is recorded with its text and its number of parameters, a
    /// read gets the rows <paramref name="answer"/> gives for its text, and a write changes nothing.
    /// </summary>
    public static async Task<List<RecordedCommandException>> RunAsync(Func<string, DataTable> answer, Func<FilesDbContext, Task> run)
    {
        var commands = new List<RecordedCommandException>();

        await using var context = new FilesDbContext(Options(new AnsweringRecorder(commands, answer)).Options);
        await run(context);

        return commands;
    }

    private sealed class AnsweringRecorder(List<RecordedCommandException> commands, Func<string, DataTable> answer) : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            return new ValueTask<InterceptionResult<DbDataReader>>(InterceptionResult<DbDataReader>.SuppressWithResult(answer(Record(command)).CreateDataReader()));
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Record(command);

            return new ValueTask<InterceptionResult<int>>(InterceptionResult<int>.SuppressWithResult(0));
        }

        private string Record(DbCommand command)
        {
            var sql = command.CommandText.ReplaceLineEndings(" ");
            commands.Add(new RecordedCommandException(sql, command.Parameters.Count));

            return sql;
        }
    }

    private sealed class CommandRecorder : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            throw new RecordedCommandException(command.CommandText.ReplaceLineEndings(" "), command.Parameters.Count);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            throw new RecordedCommandException(command.CommandText.ReplaceLineEndings(" "), command.Parameters.Count);
        }
    }

    /// <summary>
    /// A transaction of a connection that is never opened: it begins and commits without a database, so the commands
    /// inside it reach the interceptor that answers them. The provider takes a transaction of its own type only, and that
    /// type has no public constructor and asks an open connection for its session, so the object is made without one.
    /// </summary>
    private sealed class ClosedTransaction : DbTransactionInterceptor
    {
        public override ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(DbConnection connection, TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result, CancellationToken cancellationToken = default)
        {
            var transaction = (DbTransaction)RuntimeHelpers.GetUninitializedObject(typeof(MySqlTransaction));
            typeof(MySqlTransaction).GetProperty(nameof(MySqlTransaction.Connection), BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)!.SetValue(transaction, connection);

            return new ValueTask<InterceptionResult<DbTransaction>>(InterceptionResult<DbTransaction>.SuppressWithResult(transaction));
        }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            return new ValueTask<InterceptionResult>(InterceptionResult.Suppress());
        }

        public override ValueTask<InterceptionResult> TransactionRollingBackAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            return new ValueTask<InterceptionResult>(InterceptionResult.Suppress());
        }
    }

    private sealed class ClosedConnection : DbConnectionInterceptor
    {
        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            return new ValueTask<InterceptionResult>(InterceptionResult.Suppress());
        }

        public override ValueTask<InterceptionResult> ConnectionClosingAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
        {
            return new ValueTask<InterceptionResult>(InterceptionResult.Suppress());
        }
    }
}

/// <summary>Carries the command the provider was about to send; throwing it ends the query before any database is asked.</summary>
internal sealed class RecordedCommandException(string sql, int parameters) : Exception
{
    public string Sql => sql;
    public int Parameters => parameters;
}
