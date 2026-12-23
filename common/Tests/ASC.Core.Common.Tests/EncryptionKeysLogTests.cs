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
/// The key sets <see cref="EncryptionLoginProvider"/> reads: a set that cannot be decrypted is null and is written to the
/// log at its first read, then once per interval for its owner, whichever read meets it.
/// </summary>
public class EncryptionKeysLogTests
{
    private const int TenantId = 1;
    private static readonly Guid _firstUser = Guid.NewGuid();
    private static readonly Guid _secondUser = Guid.NewGuid();

    [Fact]
    public async Task GetKeysAsync_SetThatCannotBeDecrypted_IsLoggedOnceForItsOwner()
    {
        await using var services = CreateServices();
        var provider = services.GetRequiredService<EncryptionLoginProvider>();

        (await provider.GetKeysAsync(_firstUser)).Should().BeNull();
        (await provider.GetKeysAsync(_firstUser)).Should().BeNull();

        services.GetRequiredService<ErrorLogger>().Errors.Should().ContainSingle().Which.Should().Contain(_firstUser.ToString());
    }

    [Fact]
    public async Task GetKeysAsync_OfSeveralUsers_SetsThatCannotBeDecrypted_AreLoggedOnceForEachOwner()
    {
        await using var services = CreateServices();
        var provider = services.GetRequiredService<EncryptionLoginProvider>();

        await provider.GetKeysAsync(_firstUser);
        for (var i = 0; i < 2; i++)
        {
            var keySets = await provider.GetKeysAsync([_firstUser, _secondUser]);
            keySets.Should().BeEquivalentTo(new Dictionary<Guid, string?> { [_firstUser] = null, [_secondUser] = null });
        }

        services.GetRequiredService<ErrorLogger>().Errors.Should().SatisfyRespectively(
            first => first.Should().Contain(_firstUser.ToString()),
            second => second.Should().Contain(_secondUser.ToString()));
    }

    private static ServiceProvider CreateServices()
    {
        var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);
        tenantManager.SetCurrentTenant(new Tenant { Id = TenantId });

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMemoryCache((IConnectionMultiplexer)null!);
        services.AddSingleton(tenantManager);
        services.AddSingleton<AuthContext>(_ => null!);
        services.AddSingleton(new InstanceCrypto(new MachinePseudoKeys(new ConfigurationBuilder().Build())));
        services.AddSingleton<IDbContextFactory<AccountLinkContext>, UnreadableKeySets>();
        services.AddSingleton<ErrorLogger>();
        services.AddSingleton<ILogger<EncryptionLoginProvider>>(r => r.GetRequiredService<ErrorLogger>());
        services.AddSingleton<AccountLinker>();
        services.AddSingleton<EncryptionLoginProvider>();

        return services.BuildServiceProvider();
    }

    /// <summary>A store where both users have a key set that is no encrypted text; no database is asked.</summary>
    private sealed class UnreadableKeySets : DbCommandInterceptor, IDbContextFactory<AccountLinkContext>
    {
        // One set of options for the class: a compiled query runs only on the model it met first.
        private static readonly DbContextOptions<AccountLinkContext> _options = new DbContextOptionsBuilder<AccountLinkContext>()
            .UseMySql("Server=localhost;Database=none;User ID=none", ServerVersion.Parse("8.4.0-mysql"))
            .AddInterceptors(new UnreadableKeySets(), new ClosedConnection())
            .Options;

        public AccountLinkContext CreateDbContext()
        {
            return new AccountLinkContext(_options);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            // The rows in the columns the query names, in its order.
            var columns = Regex.Matches(command.CommandText[..command.CommandText.IndexOf("FROM", StringComparison.Ordinal)], @"\.`(\w+)`").Select(m => m.Groups[1].Value).ToList();
            var table = new DataTable();
            columns.ForEach(c => table.Columns.Add(c, c == "linked" ? typeof(DateTime) : typeof(string)));

            foreach (var userId in new[] { _firstUser, _secondUser })
            {
                var row = table.NewRow();
                foreach (var column in columns)
                {
                    row[column] = column switch
                    {
                        "id" => userId.ToString(),
                        "linked" => DateTime.UnixEpoch,
                        "profile" => new LoginProfile { Id = userId.ToString(), Provider = ProviderConstants.Encryption, Name = "unreadable" }.ToString(),
                        _ => ProviderConstants.Encryption
                    };
                }

                table.Rows.Add(row);
            }

            return new ValueTask<InterceptionResult<DbDataReader>>(InterceptionResult<DbDataReader>.SuppressWithResult(table.CreateDataReader()));
        }
    }

    private sealed class ErrorLogger : ILogger<EncryptionLoginProvider>
    {
        public List<string> Errors { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return logLevel == LogLevel.Error;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Errors.Add(formatter(state, exception));
        }
    }
}
