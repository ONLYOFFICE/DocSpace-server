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
/// How the database providers write a list that a query takes (<c>ids.Contains(row.Id)</c>), with the provider options
/// <c>InstallerOptionsAction.OptionsAction</c> sets and with each <see cref="ParameterTranslationMode"/> on top of them.
/// No database is needed: the command is recorded before it is sent. Each context of these tests builds its own
/// internal service provider, so the mode of one test is not the mode of another.
/// </summary>
public class EfCollectionParameterTranslationTests
{
    private static readonly CommandRecorder _recorder = new();
    private static readonly ClosedConnection _closedConnection = new();

    [Theory]
    [InlineData(null, false)]
    [InlineData(null, true)]
    [InlineData(ParameterTranslationMode.Constant, false)]
    [InlineData(ParameterTranslationMode.Constant, true)]
    public async Task MySql_ByDefaultAndAsConstant_TheListIsWrittenIntoTheStatement(ParameterTranslationMode? mode, bool compiled)
    {
        var none = await RecordAsync(MySql(mode), ContainsQuery(compiled, 0));
        var one = await RecordAsync(MySql(mode), ContainsQuery(compiled, 1));
        var three = await RecordAsync(MySql(mode), ContainsQuery(compiled, 3));
        var thousand = await RecordAsync(MySql(mode), ContainsQuery(compiled, 1000));

        none.Sql.Should().EndWith("WHERE FALSE");
        one.Sql.Should().EndWith("WHERE `r`.`Id` = 1");
        three.Sql.Should().EndWith("WHERE `r`.`Id` IN (1, 2, 3)");
        thousand.Sql.Should().Contain("WHERE `r`.`Id` IN (1, 2, 3, ").And.EndWith(", 999, 1000)");
        new[] { none.Parameters, one.Parameters, three.Parameters, thousand.Parameters }.Should().AllBeEquivalentTo(0);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(5, 5)]
    [InlineData(6, 10)]
    [InlineData(11, 20)]
    [InlineData(100, 100)]
    [InlineData(151, 200)]
    [InlineData(1000, 1000)]
    [InlineData(2001, 2200)]
    public async Task MySql_AsMultipleParameters_TheListIsAParameterPerValue_PaddedToARoundCount(int values, int expectedParameters)
    {
        var plain = await RecordAsync(MySql(ParameterTranslationMode.MultipleParameters), ContainsQuery(false, values));
        var compiled = await RecordAsync(MySql(ParameterTranslationMode.MultipleParameters), ContainsQuery(true, values));

        plain.Parameters.Should().Be(expectedParameters);
        plain.Sql.Should().Contain("@ids1").And.NotContain("= 1").And.NotContain("IN (1");
        compiled.Parameters.Should().Be(expectedParameters);
        compiled.Sql.Should().Contain("@list1").And.NotContain("= 1").And.NotContain("IN (1");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MySql_AsMultipleParameters_AnEmptyListAndAListOfThree(bool compiled)
    {
        var name = compiled ? "list" : "ids";

        var none = await RecordAsync(MySql(ParameterTranslationMode.MultipleParameters), ContainsQuery(compiled, 0));
        var three = await RecordAsync(MySql(ParameterTranslationMode.MultipleParameters), ContainsQuery(compiled, 3));

        none.Sql.Should().EndWith("WHERE FALSE");
        none.Parameters.Should().Be(0);
        three.Sql.Should().EndWith($"WHERE `r`.`Id` IN (@{name}1, @{name}2, @{name}3)");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MySql_AsOneParameter_TheQueryIsRefused(bool compiled)
    {
        await using var context = new ListContext(MySql(ParameterTranslationMode.Parameter).Options);

        var run = () => ContainsQuery(compiled, 3)(context);

        (await run.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*Primitive collections support has not been enabled*");
    }

    [Theory]
    [InlineData(5, 5)]
    [InlineData(6, 10)]
    public async Task MySql_ByDefault_EfMultipleParametersOfOneQuery_SendsParameters(int values, int expectedParameters)
    {
        var ids = Enumerable.Range(1, values).ToList();

        var recorded = await RecordAsync(MySql(null), context => context.Rows.Where(r => Microsoft.EntityFrameworkCore.EF.MultipleParameters(ids).Contains(r.Id)).ToListAsync());

        recorded.Parameters.Should().Be(expectedParameters);
        recorded.Sql.Should().Contain("@ids1").And.NotContain("IN (1");
    }

    [Fact]
    public async Task MySql_EfMultipleParameters_InACompiledQuery_IsRefused()
    {
        var query = Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery((ListContext context, IEnumerable<int> list) => context.Rows.Where(r => Microsoft.EntityFrameworkCore.EF.MultipleParameters(list).Contains(r.Id)));
        await using var context = new ListContext(MySql(null).Options);

        var run = async () =>
        {
            await foreach (var _ in query(context, [1, 2, 3]))
            {
            }
        };

        (await run.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*not supported when using compiled queries*");
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(null, true)]
    [InlineData(ParameterTranslationMode.Parameter, false)]
    [InlineData(ParameterTranslationMode.Parameter, true)]
    public async Task PostgreSql_ByDefaultAndAsOneParameter_TheListIsOneArrayParameter(ParameterTranslationMode? mode, bool compiled)
    {
        var none = await RecordAsync(PostgreSql(mode), ContainsQuery(compiled, 0));
        var three = await RecordAsync(PostgreSql(mode), ContainsQuery(compiled, 3));
        var thousand = await RecordAsync(PostgreSql(mode), ContainsQuery(compiled, 1000));

        none.Sql.Should().EndWith("WHERE r.\"Id\" = ANY (@" + (compiled ? "list" : "ids") + ")");
        three.Sql.Should().Be(none.Sql);
        thousand.Sql.Should().Be(none.Sql);
        new[] { none.Parameters, three.Parameters, thousand.Parameters }.Should().AllBeEquivalentTo(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PostgreSql_AsMultipleParameters_TheListIsAParameterPerValue_PaddedToARoundCount(bool compiled)
    {
        var name = compiled ? "list" : "ids";

        var three = await RecordAsync(PostgreSql(ParameterTranslationMode.MultipleParameters), ContainsQuery(compiled, 3));
        var eight = await RecordAsync(PostgreSql(ParameterTranslationMode.MultipleParameters), ContainsQuery(compiled, 8));

        three.Sql.Should().EndWith($"WHERE r.\"Id\" IN (@{name}1, @{name}2, @{name}3)");
        three.Parameters.Should().Be(3);
        eight.Parameters.Should().Be(10);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PostgreSql_AsConstant_TheListIsWrittenIntoTheStatement(bool compiled)
    {
        var three = await RecordAsync(PostgreSql(ParameterTranslationMode.Constant), ContainsQuery(compiled, 3));

        three.Sql.Should().EndWith("WHERE r.\"Id\" IN (1, 2, 3)");
        three.Parameters.Should().Be(0);
    }

    /// <summary>The MySQL options of <c>InstallerOptionsAction.OptionsAction</c>, plus the mode under test.</summary>
    private static readonly int[] _fixedIds = [4, 8, 15];

    [Fact]
    public async Task MySql_AStaticArrayOfACompiledQuery_IsWrittenIntoTheStatement()
    {
        // what the suspicious-login reads rest on (LoginEventsQueries: the action lists are static fields)
        var query = Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery((ListContext context, int except) => context.Rows.Where(r => _fixedIds.Contains(r.Id) && r.Id != except));

        var recorded = await RecordAsync(MySql(null), async context =>
        {
            await foreach (var _ in query(context, 8))
            {
            }
        });

        recorded.Sql.Should().Contain("IN (4, 8, 15)");
        recorded.Parameters.Should().Be(1);
    }

    private static DbContextOptionsBuilder<ListContext> MySql(ParameterTranslationMode? mode)
    {
        return new DbContextOptionsBuilder<ListContext>()
            .EnableServiceProviderCaching(false)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .UseMySql("Server=localhost;Database=none;User ID=none", ServerVersion.Parse("8.4.0-mysql"), providerOptions =>
            {
                providerOptions.EnableRetryOnFailure(maxRetryCount: 15, maxRetryDelay: TimeSpan.FromSeconds(30), errorNumbersToAdd: null);
                providerOptions.UseMicrosoftJson();

                if (mode is { } value)
                {
                    providerOptions.UseParameterizedCollectionMode(value);
                }
            })
            .AddInterceptors(_recorder, _closedConnection);
    }

    /// <summary>The PostgreSQL options of <c>InstallerOptionsAction.OptionsAction</c>, plus the mode under test.</summary>
    private static DbContextOptionsBuilder<ListContext> PostgreSql(ParameterTranslationMode? mode)
    {
        return new DbContextOptionsBuilder<ListContext>()
            .EnableServiceProviderCaching(false)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .UseNpgsql("Host=localhost;Database=none;Username=none", providerOptions =>
            {
                if (mode is { } value)
                {
                    providerOptions.UseParameterizedCollectionMode(value);
                }
            })
            .AddInterceptors(_recorder, _closedConnection);
    }

    /// <summary>A query by a list of <paramref name="values"/> ids, named <c>ids</c> in a plain query and <c>list</c> in a compiled one.</summary>
    private static Func<ListContext, Task> ContainsQuery(bool compiled, int values)
    {
        var ids = Enumerable.Range(1, values).ToList();

        if (!compiled)
        {
            return context => context.Rows.Where(r => ids.Contains(r.Id)).ToListAsync();
        }

        var query = Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery((ListContext context, IEnumerable<int> list) => context.Rows.Where(r => list.Contains(r.Id)));

        return async context =>
        {
            await foreach (var _ in query(context, ids))
            {
            }
        };
    }

    private static async Task<RecordedCommandException> RecordAsync(DbContextOptionsBuilder<ListContext> options, Func<ListContext, Task> run)
    {
        await using var context = new ListContext(options.Options);

        return await Assert.ThrowsAsync<RecordedCommandException>(() => run(context));
    }

    private sealed class ListRow
    {
        public int Id { get; set; }
    }

    private sealed class ListContext(DbContextOptions<ListContext> options) : DbContext(options)
    {
        public DbSet<ListRow> Rows => Set<ListRow>();
    }

    /// <summary>Carries the command the provider was about to send; throwing it ends the query before any database is asked.</summary>
    private sealed class RecordedCommandException(string sql, int parameters) : Exception
    {
        public string Sql => sql;
        public int Parameters => parameters;
    }

    private sealed class CommandRecorder : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            throw new RecordedCommandException(command.CommandText.ReplaceLineEndings(" "), command.Parameters.Count);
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
