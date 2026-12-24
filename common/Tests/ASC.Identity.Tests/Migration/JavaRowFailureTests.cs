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

namespace ASC.Identity.Tests.Migration;

/// <summary>Which failure of a row the Java data migrator records as a refusal once the row's wait has ended.</summary>
public class JavaRowFailureTests
{
    public static TheoryData<Exception, bool> Failures => new()
    {
        { new FormatException(), true },
        { new JsonException(), true },
        { new ArgumentNullException("value"), true },
        { new CryptographicException(), true },
        { new InvalidCastException(), true },
        { new OverflowException(), true },
        { new OpenIddictExceptions.ValidationException("invalid", []), true },
        { new DbUpdateException("data too long", new TestDbException("22001")), true },
        { new DbUpdateException("duplicate key", new TestDbException("23000")), true },
        { new TestDbException("23505"), true },
        { new DbUpdateException("deadlock", new TestDbException("40001")), false },
        { new DbUpdateException("general error", new TestDbException("HY000")), false },
        { new DbUpdateException("no state", new TestDbException(null)), false },
        { new DbUpdateException("no inner"), false },
        { new TimeoutException(), false },
        { new IOException(), false },
        { new HttpRequestException(), false },
        { new AmazonServiceException("internal error"), false },
        { new InvalidOperationException(), false }
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public void Failure_IsARefusal_OnlyWhenItComesFromTheRowsData(Exception failure, bool lasting)
    {
        JavaDataMigrator.IsLasting(failure).Should().Be(lasting);
    }

    /// <summary>The errors of the real provider: a value too long, a duplicate key, a server that does not answer.</summary>
    [Fact]
    public async Task DatabaseErrors_OfTheRealProvider_AreARefusal_OnlyForTheRowsData()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var cancellationToken = TestContext.Current.CancellationToken;
        await using DbConnection connection = IdentityDatabase.IsPostgreSql
            ? new NpgsqlConnection(IdentityDatabase.ConnectionString)
            : new MySqlConnection(IdentityDatabase.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await ExecuteAsync(connection, "CREATE TEMPORARY TABLE java_row_failure (v varchar(2) PRIMARY KEY)", cancellationToken);
        await ExecuteAsync(connection, "INSERT INTO java_row_failure VALUES ('a')", cancellationToken);

        var tooLong = await FailureAsync(connection, "INSERT INTO java_row_failure VALUES ('abc')", cancellationToken);
        var duplicate = await FailureAsync(connection, "INSERT INTO java_row_failure VALUES ('a')", cancellationToken);
        await using DbConnection unreachable = IdentityDatabase.IsPostgreSql
            ? new NpgsqlConnection(new NpgsqlConnectionStringBuilder(IdentityDatabase.ConnectionString) { Port = 1, Timeout = 1 }.ConnectionString)
            : new MySqlConnection(new MySqlConnectionStringBuilder(IdentityDatabase.ConnectionString!) { Port = 1, ConnectionTimeout = 1 }.ConnectionString);
        var lost = await Record.ExceptionAsync(() => unreachable.OpenAsync(cancellationToken));

        JavaDataMigrator.IsLasting(new DbUpdateException("too long", tooLong)).Should().BeTrue();
        JavaDataMigrator.IsLasting(new DbUpdateException("duplicate", duplicate)).Should().BeTrue();
        lost.Should().BeAssignableTo<DbException>();
        JavaDataMigrator.IsLasting(new DbUpdateException("lost", lost)).Should().BeFalse();
    }

    private static async Task ExecuteAsync(DbConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<Exception> FailureAsync(DbConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        var failure = await Record.ExceptionAsync(() => command.ExecuteNonQueryAsync(cancellationToken));
        failure.Should().NotBeNull(sql);
        return failure!;
    }

    private sealed class TestDbException(string? sqlState) : DbException("test")
    {
        public override string? SqlState => sqlState;
    }
}
