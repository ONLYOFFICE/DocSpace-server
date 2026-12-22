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

namespace ASC.Files.Tests.Tests._01_Files.Create;

/// <summary>
/// A creation whose transaction the database refuses once (a deadlock) is run again and succeeds: the file exists
/// once and its folder counts it once.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "Files")]
public class FileCreateRetryTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    // more rows than a creation writes: of two transactions that wait for each other the database rolls back the one
    // that changed fewer rows, and that has to be the creation
    private const int BlockerRows = 300;

    [Fact]
    public async Task CreateFile_TransactionLosesADeadlock_IsRunAgainAndCreatesTheFileOnce()
    {
        Assert.SkipWhen(Fixture.MainDatabaseOnPostgreSql,
            "The deadlock is built on MySQL: its process list and its choice of the transaction to roll back");

        // Arrange
        var ct = TestContext.Current.CancellationToken;

        await _filesClient.Authenticate(Owner);
        var folder = await CreateFolderInMy("Autotest create retry", Owner);

        await using var probeDb = await Fixture.CreateDbContextAsync<FilesDbContext>(ct);
        await using var blockerDb = await Fixture.CreateDbContextAsync<FilesDbContext>(ct);

        // plain connections: the test holds locks and reads the process list, which LINQ cannot express
        var probe = probeDb.Database.GetDbConnection();
        var blocker = blockerDb.Database.GetDbConnection();

        await probe.OpenAsync(ct);
        await blocker.OpenAsync(ct);

        var tenantId = Convert.ToInt32(await ScalarAsync(probe, "SELECT tenant_id FROM files_folder WHERE id = @folder", ("@folder", folder.Id)));
        var blockerId = Convert.ToInt64(await ScalarAsync(blocker, "SELECT CONNECTION_ID()"));

        await using var transaction = await blocker.BeginTransactionAsync(ct);

        await ExecuteAsync(blocker, transaction,
            """
            INSERT INTO files_tag (tenant_id, name, owner, flag)
            WITH RECURSIVE seq(n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM seq WHERE n < @rows)
            SELECT @tenantId, CONCAT('autotest-create-retry-', n), @owner, 0 FROM seq
            """,
            ("@rows", BlockerRows), ("@tenantId", tenantId), ("@owner", Guid.NewGuid().ToString()));

        // the row of the folder, which the creation writes in its transaction after the row of the file
        await ExecuteAsync(blocker, transaction, "SELECT id FROM files_folder WHERE id = @folder FOR UPDATE", ("@folder", folder.Id));

        // Act
        var creation = CreateFile("Autotest create retry.docx", folder.Id);

        // the creation has written the row of its file and waits for the row of the folder: its statement stays in the
        // list of the running ones (the lock tables of the server are switched off on the stand)
        await WaitAsync(async () => Convert.ToInt64(await ScalarAsync(probe,
            """
            SELECT COUNT(*) FROM information_schema.processlist
            WHERE id <> @blocker AND command = 'Query' AND info LIKE 'UPDATE `files_folder`%modified_on%'
                AND info REGEXP CONCAT('IN \\([^)]*\\b', @folder, '\\b[^)]*\\)')
            """,
            ("@blocker", blockerId), ("@folder", folder.Id))) > 0, "the creation waits for the row of the folder", ct);

        await ExecuteAsync(probe, null, "SET SESSION TRANSACTION ISOLATION LEVEL READ UNCOMMITTED");
        var pendingId = Convert.ToInt32(await ScalarAsync(probe,
            "SELECT id FROM files_file WHERE tenant_id = @tenantId AND folder_id = @folder", ("@tenantId", tenantId), ("@folder", folder.Id)));

        pendingId.Should().BeGreaterThan(0, "the row of the file is written, not committed");

        // asking for the row the creation holds closes the circle; the database rolls the creation back, and only
        // then this read gets its answer: no row
        var lockedRow = await ScalarAsync(blocker, transaction,
            "SELECT id FROM files_file WHERE tenant_id = @tenantId AND id = @id AND version = 1 FOR UPDATE", ("@tenantId", tenantId), ("@id", pendingId));

        lockedRow.Should().BeNull("the transaction of the creation was rolled back");

        await transaction.RollbackAsync(ct);

        var file = await creation;

        // Assert
        file.Id.Should().Be(pendingId);
        file.FolderId.Should().Be(folder.Id);

        var content = (await _foldersApi.GetFolderByFolderIdAsync(folder.Id, cancellationToken: ct)).Response;

        content.Files.Should().ContainSingle();

        Convert.ToInt32(await ScalarAsync(probe, "SELECT COUNT(*) FROM files_file WHERE tenant_id = @tenantId AND folder_id = @folder",
            ("@tenantId", tenantId), ("@folder", folder.Id))).Should().Be(1);
        Convert.ToInt32(await ScalarAsync(probe, "SELECT filesCount FROM files_folder WHERE id = @folder", ("@folder", folder.Id)))
            .Should().Be(1, "the refused attempt left nothing in the counter");
        Convert.ToInt64(await ScalarAsync(probe, "SELECT counter FROM files_folder WHERE id = @folder", ("@folder", folder.Id)))
            .Should().Be(file.PureContentLength!.Value, "the size of the content is counted once");
    }

    private static Task<object?> ScalarAsync(DbConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        return ScalarAsync(connection, null, sql, parameters);
    }

    private static async Task<object?> ScalarAsync(DbConnection connection, DbTransaction? transaction, string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = Command(connection, transaction, sql, parameters);

        var result = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);

        return result is DBNull ? null : result;
    }

    private static async Task ExecuteAsync(DbConnection connection, DbTransaction? transaction, string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = Command(connection, transaction, sql, parameters);

        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static DbCommand Command(DbConnection connection, DbTransaction? transaction, string sql, (string Name, object Value)[] parameters)
    {
        var command = connection.CreateCommand();

        command.CommandText = sql;
        command.Transaction = transaction;
        command.CommandTimeout = 60;

        foreach (var (name, value) in parameters)
        {
            var parameter = command.CreateParameter();

            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }

        return command;
    }

    private static async Task WaitAsync(Func<Task<bool>> condition, string what, CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (!await condition())
        {
            (DateTime.UtcNow < deadline).Should().BeTrue(what);

            await Task.Delay(50, cancellationToken);
        }
    }
}
