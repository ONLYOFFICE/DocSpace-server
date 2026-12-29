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
/// What the order of the quota row updates rests on in the database itself (<c>DbQuotaService.InLockOrder</c> updates
/// the row of the portal last): a row updated in a transaction stays locked until that transaction commits, whatever
/// it does afterwards, and another writer of the row waits until then. Lives next to the other tests of the database's
/// own behaviour. The table is a real one, since two connections write it; it is dropped at the end.
/// </summary>
[Trait("Category", "Backup")]
[Trait("Feature", "Backup")]
public class RowLockTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    [Fact]
    public async Task UpdateOfARow_InATransactionThatGoesOn_KeepsAnotherWriterOfTheRowWaitingUntilTheCommit()
    {
        // Arrange
        var table = $"autotest_row_lock_{Guid.NewGuid():N}";

        await using var first = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var firstCommand = first.CreateCommand();
        firstCommand.CommandText =
            $"""
            CREATE TABLE {table} (id INT NOT NULL PRIMARY KEY, counter INT NOT NULL);
            INSERT INTO {table} (id, counter) VALUES (1, 0), (2, 0);
            """;
        await firstCommand.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);

        try
        {
            await using var second = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
            await using var secondCommand = second.CreateCommand();
            secondCommand.CommandText = $"UPDATE {table} SET counter = counter + 10 WHERE id = 1";

            // Act
            firstCommand.CommandText = $"START TRANSACTION; UPDATE {table} SET counter = counter + 1 WHERE id = 1";
            await firstCommand.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);

            var otherWriter = secondCommand.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            await Fixture.WaitForLockWaitAsync([table], TestContext.Current.CancellationToken);

            firstCommand.CommandText = $"UPDATE {table} SET counter = counter + 1 WHERE id = 2";
            await firstCommand.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            await Fixture.WaitForLockWaitAsync([table], TestContext.Current.CancellationToken);
            otherWriter.IsCompleted.Should().BeFalse("the row stays locked while its transaction goes on");

            firstCommand.CommandText = "COMMIT";
            await firstCommand.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            await otherWriter.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

            // Assert
            firstCommand.CommandText = $"SELECT counter FROM {table} WHERE id = 1";
            Convert.ToInt32(await firstCommand.ExecuteScalarAsync(TestContext.Current.CancellationToken)).Should().Be(11);
        }
        finally
        {
            // without the token of the test: the table is dropped also when the test was cancelled
            await using var cleanup = await Fixture.OpenDatabaseAsync(CancellationToken.None);
            await using var drop = cleanup.CreateCommand();
            drop.CommandText = $"DROP TABLE IF EXISTS {table}";
            await drop.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }
}
