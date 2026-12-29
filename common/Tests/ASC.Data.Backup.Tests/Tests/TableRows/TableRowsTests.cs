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

namespace ASC.Data.Backup.Tests.Tests.TableRows;

/// <summary>
/// Covers what a dump of the server and a restore rest on in the database itself: which rows of a table a dump reads,
/// and which ids the rows of one INSERT get. The tables are temporary, so they end with the connection.
/// </summary>
[Trait("Category", "Backup")]
[Trait("Feature", "Backup")]
public class TableRowsTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    [Fact]
    public async Task Dump_TableWithAWideGapInTheIds_HasTheRowsAfterTheGap()
    {
        // Arrange
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            CREATE TEMPORARY TABLE autotest_dump_gap (id INT NOT NULL AUTO_INCREMENT PRIMARY KEY, title VARCHAR(16));
            INSERT INTO autotest_dump_gap VALUES (1, 'before'), (10000000, 'after');
            """;
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

        try
        {
            // Act
            var rows = await TableDumpWriter.DumpAsync(connection, "autotest_dump_gap", ["`id`", "`title`"], path, 60);

            // Assert
            rows.Should().Be(2);
            (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Should().Contain("(1,'before')").And.Contain("(10000000,'after')");
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// The database gives the rows of one INSERT consecutive ids from LAST_INSERT_ID() on, one step apart. A restore
    /// computes the new ids of a batch this way, and the rows of other tables refer to them.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task InsertOfSeveralRows_NewIdsComputedFromTheFirst_AreTheOnesInTheTable(int step)
    {
        // Arrange
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText =
            $"""
            SET SESSION auto_increment_increment = {step};
            CREATE TEMPORARY TABLE autotest_new_ids (id INT NOT NULL AUTO_INCREMENT PRIMARY KEY, old_id INT NOT NULL);
            INSERT INTO autotest_new_ids (old_id) VALUES (900);
            """;
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);

        var batch = new InsertBatch(InsertBatch.MaxRows);
        for (var oldId = 30; oldId > 0; oldId -= 7)
        {
            batch.Add(new PreparedRow(["old_id"], new Dictionary<string, object> { ["old_id"] = oldId }), oldId);
        }

        // Act
        command.CommandText = $"INSERT INTO autotest_new_ids (old_id) VALUES {string.Join(',', batch.OldIds.Select(id => $"({id})"))}";
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        command.CommandText = "SELECT LAST_INSERT_ID()";
        var firstId = Convert.ToInt32(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT @@auto_increment_increment";
        var readStep = Convert.ToInt32(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));

        // Assert
        var stored = new List<(object, int)>();
        command.CommandText = "SELECT old_id, id FROM autotest_new_ids WHERE old_id <> 900 ORDER BY id";
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            stored.Add((reader.GetInt32(0), reader.GetInt32(1)));
        }

        stored.Should().HaveCount(5);
        batch.GetNewIds(firstId, readStep).Should().Equal(stored);
    }

    /// <summary>
    /// The same while other connections insert into the table: every statement of each writer still gets consecutive
    /// ids from its own LAST_INSERT_ID() on. The table is a real one, since a temporary table has one writer; it is
    /// dropped at the end.
    /// </summary>
    [Fact]
    public async Task InsertOfSeveralRows_WhileOtherConnectionsInsert_NewIdsComputedFromTheFirstAreTheOnesInTheTable()
    {
        // Arrange
        const int writers = 4;
        const int statements = 20;
        const int rowsPerStatement = 25;
        var table = $"autotest_new_ids_{Guid.NewGuid():N}";

        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"CREATE TABLE {table} (id INT NOT NULL AUTO_INCREMENT PRIMARY KEY, statement INT NOT NULL, old_id INT NOT NULL)";
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);

        try
        {
            // Act
            var computed = (await Task.WhenAll(Enumerable.Range(0, writers).Select(writer => Task.Run(async () =>
            {
                var ofWriter = new Dictionary<int, List<(object, int)>>();
                await using var own = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
                await using var insert = own.CreateCommand();

                for (var number = 0; number < statements; number++)
                {
                    var statement = writer * statements + number;
                    var batch = new InsertBatch(InsertBatch.MaxRows);
                    for (var oldId = rowsPerStatement; oldId > 0; oldId--)
                    {
                        batch.Add(new PreparedRow(["old_id"], new Dictionary<string, object> { ["old_id"] = oldId }), oldId);
                    }

                    insert.CommandText = $"INSERT INTO {table} (statement, old_id) VALUES {string.Join(',', batch.OldIds.Select(id => $"({statement},{id})"))}";
                    await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
                    insert.CommandText = "SELECT LAST_INSERT_ID()";
                    var firstId = Convert.ToInt32(await insert.ExecuteScalarAsync(TestContext.Current.CancellationToken));
                    insert.CommandText = "SELECT @@auto_increment_increment";
                    var step = Convert.ToInt32(await insert.ExecuteScalarAsync(TestContext.Current.CancellationToken));

                    ofWriter[statement] = batch.GetNewIds(firstId, step).ToList();
                }

                return ofWriter;
            }, TestContext.Current.CancellationToken)))).SelectMany(ofWriter => ofWriter).ToDictionary(pair => pair.Key, pair => pair.Value);

            // Assert
            var stored = new Dictionary<int, List<(object, int)>>();
            command.CommandText = $"SELECT statement, old_id, id FROM {table} ORDER BY id";
            await using (var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken))
            {
                while (await reader.ReadAsync(TestContext.Current.CancellationToken))
                {
                    var statement = reader.GetInt32(0);
                    if (!stored.TryGetValue(statement, out var rows))
                    {
                        stored[statement] = rows = [];
                    }

                    rows.Add((reader.GetInt32(1), reader.GetInt32(2)));
                }
            }

            stored.Should().HaveCount(writers * statements);
            stored.Values.Should().OnlyContain(rows => rows.Count == rowsPerStatement);
            foreach (var (statement, rows) in computed)
            {
                rows.Should().Equal(stored[statement], "the rows of statement {0} have the ids computed from its first one", statement);
            }
        }
        finally
        {
            // without the token of the test: the table is dropped also when the test was cancelled
            command.CommandText = $"DROP TABLE IF EXISTS {table}";
            await command.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }
}
