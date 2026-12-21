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

namespace ASC.Web.Api.Tests.Tests._02_Settings.Sso;

/// <summary>
/// What EF Core and MySqlConnector throw when a write of <c>webstudio_settings</c> fails the way a save or a reset of
/// the single sign-on settings can fail, and the cause <see cref="SettingsSaveFailures.Classify"/> reads from it: the
/// decision behind the 409, 400 and 503 of both actions. The contexts are built with the options the services use
/// (<see cref="InstallerOptionsAction"/>) on the stack's MySQL, and write the rows the way
/// <c>SettingsManager</c> does: <c>AddOrUpdateAsync</c> for a save, a read and a remove for a reset. PostgreSQL is
/// not run, as the stack has none. Each test writes rows of its own portal under a settings id of its own.
/// </summary>
[Trait("Category", "Settings")]
public class SsoSettingsWriteFailureTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    [Fact]
    public async Task TwoFirstSaves_TheSecondInsert_ThrowsDuplicateKeyReadAsConflict()
    {
        // Arrange: both saves find no row, as two first saves at the same moment do.
        var options = await ServiceOptionsAsync();
        var id = Guid.NewGuid();
        await using var first = new WebstudioDbContext(options);
        await using var second = new WebstudioDbContext(options);
        await SaveAsync(first, id, "{\"a\":1}");
        await SaveAsync(second, id, "{\"a\":2}");
        await first.SaveChangesAsync(TestContext.Current.CancellationToken);

        try
        {
            // Act
            var exception = await Assert.ThrowsAsync<DbUpdateException>(async () => await second.SaveChangesAsync(TestContext.Current.CancellationToken));

            // Assert
            exception.InnerException.Should().BeOfType<MySqlException>().Which.ErrorCode.Should().Be(MySqlErrorCode.DuplicateKeyEntry);
            SettingsSaveFailures.Classify(exception).Should().Be(SettingsSaveFailure.Conflict);
        }
        finally
        {
            await DeleteRowAsync(id);
        }
    }

    [Fact]
    public async Task ResetOfARowAnotherResetDeleted_ThrowsConcurrencyExceptionReadAsConflict()
    {
        // Arrange: both resets read the row, then one deletes it.
        var options = await ServiceOptionsAsync();
        var id = await StoreRowAsync(options, "{\"a\":1}");
        await using var first = new WebstudioDbContext(options);
        await using var second = new WebstudioDbContext(options);
        first.WebstudioSettings.Remove(await first.WebStudioSettingsAsync(TenantId, id, Guid.Empty));
        second.WebstudioSettings.Remove(await second.WebStudioSettingsAsync(TenantId, id, Guid.Empty));
        await first.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var exception = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(async () => await second.SaveChangesAsync(TestContext.Current.CancellationToken));

        // Assert
        SettingsSaveFailures.Classify(exception).Should().Be(SettingsSaveFailure.Conflict);
        (await ReadDataAsync(options, id)).Should().BeNull();
    }

    [Fact]
    public async Task SaveOverARowAResetDeleted_ThrowsConcurrencyExceptionReadAsConflict()
    {
        // Arrange: the save finds the row, then a reset deletes it before the save writes.
        var options = await ServiceOptionsAsync();
        var id = await StoreRowAsync(options, "{\"a\":1}");
        await using var save = new WebstudioDbContext(options);
        await using var reset = new WebstudioDbContext(options);
        await SaveAsync(save, id, "{\"a\":3}");
        reset.WebstudioSettings.Remove(await reset.WebStudioSettingsAsync(TenantId, id, Guid.Empty));
        await reset.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var exception = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(async () => await save.SaveChangesAsync(TestContext.Current.CancellationToken));

        // Assert
        SettingsSaveFailures.Classify(exception).Should().Be(SettingsSaveFailure.Conflict);
        (await ReadDataAsync(options, id)).Should().BeNull();
    }

    // The nearest case that must keep working next to the two above: the row has no concurrency token, so a write
    // that still finds it succeeds although another save changed it after the read.
    [Fact]
    public async Task TwoSavesOverAStoredRow_BothSucceedAndTheLaterOneWins()
    {
        // Arrange: both saves find the stored row.
        var options = await ServiceOptionsAsync();
        var id = await StoreRowAsync(options, "{\"a\":1}");

        try
        {
            await using var first = new WebstudioDbContext(options);
            await using var second = new WebstudioDbContext(options);
            await SaveAsync(first, id, "{\"a\":2}");
            await SaveAsync(second, id, "{\"a\":3}");

            // Act
            await first.SaveChangesAsync(TestContext.Current.CancellationToken);
            await second.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert
            (await ReadDataAsync(options, id)).Should().Be("{\"a\":3}");
        }
        finally
        {
            await DeleteRowAsync(id);
        }
    }

    [Fact]
    public async Task ValueOneByteOverTheColumn_ThrowsDataTooLongReadAsTooLarge_AndAValueOfTheLimitIsStored()
    {
        // Arrange
        var options = await ServiceOptionsAsync();
        var stored = Guid.NewGuid();
        var refused = Guid.NewGuid();

        try
        {
            await using (var context = new WebstudioDbContext(options))
            {
                await SaveAsync(context, stored, JsonStringOfBytes(SettingsSaveFailures.MaxStoredBytes));
                await context.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            await using var over = new WebstudioDbContext(options);
            await SaveAsync(over, refused, JsonStringOfBytes(SettingsSaveFailures.MaxStoredBytes + 1));

            // Act
            var exception = await Assert.ThrowsAsync<DbUpdateException>(async () => await over.SaveChangesAsync(TestContext.Current.CancellationToken));

            // Assert
            exception.InnerException.Should().BeOfType<MySqlException>().Which.ErrorCode.Should().Be(MySqlErrorCode.DataTooLong);
            SettingsSaveFailures.Classify(exception).Should().Be(SettingsSaveFailure.TooLarge);
            (await ReadDataAsync(options, stored)).Should().HaveLength(SettingsSaveFailures.MaxStoredBytes);
        }
        finally
        {
            await DeleteRowAsync(stored);
        }
    }

    // The services retry 15 times with a growing delay (InstallerOptionsAction). The test lowers only the count and
    // the delay of the same retry strategy, so that it does not wait out the back-off.
    [Fact]
    public async Task DatabaseThatDoesNotAnswer_ThrowsRetryLimitExceededReadAsUnavailable()
    {
        // Arrange: a port no server listens on, with the version of the stack's server so that nothing detects it.
        var connectionString = await Fixture.GetDatabaseConnectionStringAsync(TestContext.Current.CancellationToken);
        var serverVersion = await ServerVersion.AutoDetectAsync(connectionString, TestContext.Current.CancellationToken);
        var closed = new MySqlConnectionStringBuilder(connectionString) { Server = "127.0.0.1", Port = ClosedPort(), ConnectionTimeout = 5 }.ConnectionString;
        var builder = ServiceOptionsBuilder(closed, serverVersion.ToString());
        MySqlDbContextOptionsBuilderExtensions.UseMySql(builder, closed, serverVersion, o =>
            o.EnableRetryOnFailure(maxRetryCount: 1, maxRetryDelay: TimeSpan.FromMilliseconds(100), errorNumbersToAdd: null));
        await using var context = new WebstudioDbContext(builder.Options);
        context.WebstudioSettings.Add(Row(Guid.NewGuid(), "{}"));

        // Act
        var exception = await Assert.ThrowsAsync<RetryLimitExceededException>(async () => await context.SaveChangesAsync(TestContext.Current.CancellationToken));

        // Assert
        exception.InnerException.Should().BeOfType<MySqlException>().Which.IsTransient.Should().BeTrue();
        SettingsSaveFailures.Classify(exception).Should().Be(SettingsSaveFailure.Unavailable);
    }

    /// <summary>The options of a <see cref="WebstudioDbContext"/> as the services build them for the stack's database.</summary>
    private async Task<WebstudioDbContextOptions> ServiceOptionsAsync()
    {
        var connectionString = await Fixture.GetDatabaseConnectionStringAsync(TestContext.Current.CancellationToken);

        return ServiceOptionsBuilder(connectionString, null).Options;
    }

    private static WebstudioDbContextOptionsBuilder ServiceOptionsBuilder(string connectionString, string? serverVersion)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:0:name"] = "default",
                ["ConnectionStrings:0:connectionString"] = connectionString,
                ["ConnectionStrings:0:providerName"] = "MySql.Data.MySqlClient",
                ["mysqlServerVersion"] = serverVersion
            })
            .Build();

        var builder = new WebstudioDbContextOptionsBuilder();
        new InstallerOptionsAction("current", "default").OptionsAction(new OptionsServices(configuration), builder);

        return builder;
    }

    private DbWebstudioSettings Row(Guid id, string data)
    {
        return new DbWebstudioSettings { TenantId = TenantId, Id = id, UserId = Guid.Empty, Data = data, LastModified = DateTime.UtcNow };
    }

    /// <summary>The save of <c>SettingsManager</c>: an insert when no row is found, otherwise an update.</summary>
    private async Task SaveAsync(WebstudioDbContext context, Guid id, string data)
    {
        await BaseDbContextExtension.AddOrUpdateAsync<DbWebstudioSettings, WebstudioDbContext>(context, q => q.WebstudioSettings, Row(id, data));
    }

    private async Task<Guid> StoreRowAsync(WebstudioDbContextOptions options, string data)
    {
        var id = Guid.NewGuid();
        await using var context = new WebstudioDbContext(options);
        context.WebstudioSettings.Add(Row(id, data));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        return id;
    }

    private async Task<string?> ReadDataAsync(WebstudioDbContextOptions options, Guid id)
    {
        await using var context = new WebstudioDbContext(options);

        return (await context.WebStudioSettingsAsync(TenantId, id, Guid.Empty))?.Data;
    }

    private async Task DeleteRowAsync(Guid id)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM webstudio_settings WHERE TenantID = @tenant AND LOWER(ID) = @id";
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@id", id.ToString().ToLowerInvariant());
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>A JSON string of ASCII letters that takes exactly <paramref name="bytes"/> bytes, quotes included.</summary>
    private static string JsonStringOfBytes(int bytes)
    {
        return "\"" + new string('a', bytes - 2) + "\"";
    }

    private static uint ClosedPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        return (uint)port;
    }

    /// <summary>The two services <see cref="InstallerOptionsAction"/> asks for: the configuration and the EF logger.</summary>
    private sealed class OptionsServices(IConfiguration configuration) : IServiceProvider
    {
        // Static: its Dispose does nothing, and the options of every context of the class keep it.
        private static readonly EFLoggerFactory _loggerFactory = new(NullLoggerFactory.Instance);

        public object? GetService(Type serviceType)
        {
            if (serviceType == typeof(IConfiguration))
            {
                return configuration;
            }

            return serviceType == typeof(EFLoggerFactory) ? _loggerFactory : null;
        }
    }
}
