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
/// How the provider writes a row of another table selected with <c>FirstOrDefault()</c> inside a projection
/// (<c>.claude/rules/ef-compiled-queries.md</c>, "A row of another table"): the whole row becomes a derived table
/// numbered with <c>ROW_NUMBER()</c> over every row of that table, one column of it stays a subquery per row. No
/// database is asked: the command is recorded before it is sent.
/// </summary>
public class EfFirstOrDefaultTranslationTests
{
    private static readonly CommandRecorder _recorder = new();
    private static readonly ClosedConnection _closedConnection = new();

    [Fact]
    public async Task MySql_ARowOfAnotherTableByFirstOrDefault_IsADerivedTableNumberedOverThatWholeTable()
    {
        var recorded = await RecordAsync(context => context.Rooms
            .Select(r => new { r.Id, Settings = context.Settings.Where(s => s.RoomId == r.Id).FirstOrDefault() })
            .ToListAsync());

        recorded.Sql.Should().Contain("LEFT JOIN (").And.Contain("ROW_NUMBER() OVER(PARTITION BY");
    }

    [Fact]
    public async Task MySql_AColumnOfAnotherTableByFirstOrDefault_IsASubqueryPerRow()
    {
        var recorded = await RecordAsync(context => context.Rooms
            .Select(r => new { r.Id, Indexing = context.Settings.Where(s => s.RoomId == r.Id).Select(s => s.Indexing).FirstOrDefault() })
            .ToListAsync());

        recorded.Sql.Should().NotContain("ROW_NUMBER()").And.Contain("LIMIT 1");
    }

    [Fact]
    public async Task MySql_ARowOfAnotherTableByAJoinOnItsKey_HasNeither()
    {
        var recorded = await RecordAsync(context => context.Rooms
            .GroupJoin(context.Settings, r => r.Id, s => s.RoomId, (r, settings) => new { r, settings })
            .SelectMany(x => x.settings.DefaultIfEmpty(), (x, s) => new { x.r.Id, Settings = s })
            .ToListAsync());

        recorded.Sql.Should().Contain("LEFT JOIN").And.NotContain("ROW_NUMBER()").And.NotContain("LIMIT 1");
    }

    private static async Task<RecordedCommandException> RecordAsync(Func<RoomContext, Task> run)
    {
        var options = new DbContextOptionsBuilder<RoomContext>()
            .EnableServiceProviderCaching(false)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .UseMySql("Server=localhost;Database=none;User ID=none", ServerVersion.Parse("8.4.0-mysql"), providerOptions => providerOptions.UseMicrosoftJson())
            .AddInterceptors(_recorder, _closedConnection);

        await using var context = new RoomContext(options.Options);

        return await Assert.ThrowsAsync<RecordedCommandException>(() => run(context));
    }

    private sealed class RoomRow
    {
        public int Id { get; set; }
    }

    private sealed class RoomSettingsRow
    {
        public int RoomId { get; set; }
        public bool Indexing { get; set; }
    }

    private sealed class RoomContext(DbContextOptions<RoomContext> options) : DbContext(options)
    {
        public DbSet<RoomRow> Rooms => Set<RoomRow>();
        public DbSet<RoomSettingsRow> Settings => Set<RoomSettingsRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<RoomSettingsRow>().HasKey(s => s.RoomId);
        }
    }

    /// <summary>Carries the command the provider was about to send; throwing it ends the query before any database is asked.</summary>
    private sealed class RecordedCommandException(string sql) : Exception
    {
        public string Sql => sql;
    }

    private sealed class CommandRecorder : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            throw new RecordedCommandException(command.CommandText.ReplaceLineEndings(" "));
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
