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

namespace ASC.Identity.Tests.Stores;

/// <summary>
/// What the pruning pass removes, on the stand database. The pass is not narrowed to the test's rows, so the test
/// checks only its own application's rows and runs in the collection that keeps database tests apart.
/// </summary>
[Collection(IdentityDatabase.Collection)]
public sealed class GrantPrunerTests : IAsyncLifetime
{
    private readonly List<string> _applicationIds = [];
    private ServiceProvider? _provider;
    private int _tenantId;

    private ServiceProvider Provider => _provider!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        if (string.IsNullOrEmpty(IdentityDatabase.ConnectionString))
        {
            return;
        }

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:default:name"] = "default",
                ["ConnectionStrings:default:connectionString"] = IdentityDatabase.ConnectionString,
                ["ConnectionStrings:default:providerName"] = IdentityDatabase.ProviderName
            })
            .Build();

        _provider = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddLogging()
            .AddSingleton<EFLoggerFactory>()
            .AddSingleton<IDistributedLockProvider, InMemoryLockProvider>()
            .AddIdentityServices(configuration)
            .BuildServiceProvider();

        await using var context = await ContextAsync();
        _tenantId = await context.Set<ASC.Core.Common.EF.Model.DbTenant>().OrderBy(t => t.Id).Select(t => t.Id).FirstAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (_provider == null)
        {
            return;
        }

        await using (var context = await ContextAsync())
        {
            string[] ids = [.. _applicationIds];
            await context.DeleteApplicationTokensAsync(ids);
            await context.DeleteApplicationAuthorizationsAsync(ids);
            await context.Applications.Where(a => _applicationIds.Contains(a.Id!)).ExecuteDeleteAsync(Ct);
        }

        await _provider.DisposeAsync();
    }

    [Fact]
    public async Task Prune_RemovesWhatNoTokenUsedWithinThirtyDays_AndKeepsTheRest()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var now = DateTime.UtcNow;
        var application = await CreateApplicationAsync();

        var oldConsent = await CreateAuthorizationAsync(application, AuthorizationTypes.Permanent, Statuses.Valid, now.AddDays(-40));
        var youngConsent = await CreateAuthorizationAsync(application, AuthorizationTypes.Permanent, Statuses.Valid, now.AddDays(-29));
        var refreshedRecently = await CreateAuthorizationAsync(application, AuthorizationTypes.Permanent, Statuses.Valid, now.AddDays(-40));
        var recentToken = await CreateTokenAsync(application, refreshedRecently, now.AddDays(-5), now.AddDays(55));
        var redeemedOldToken = await CreateTokenAsync(application, refreshedRecently, now.AddDays(-40), now.AddDays(20), Statuses.Redeemed);
        var expiredOldToken = await CreateTokenAsync(application, refreshedRecently, now.AddDays(-40), now.AddDays(-35));
        var usedRecently = await CreateAuthorizationAsync(application, AuthorizationTypes.Permanent, Statuses.Valid, now.AddDays(-40));
        var recentlyExpiredToken = await CreateTokenAsync(application, usedRecently, now.AddDays(-5), now.AddDays(-4));
        var neverExpiring = await CreateAuthorizationAsync(application, AuthorizationTypes.Permanent, Statuses.Valid, now.AddDays(-40));
        var tokenWithoutExpiry = await CreateTokenAsync(application, neverExpiring, now.AddDays(-40), null);
        var stillValidToken = await CreateAuthorizationAsync(application, AuthorizationTypes.Permanent, Statuses.Valid, now.AddDays(-40));
        var longToken = await CreateTokenAsync(application, stillValidToken, now.AddDays(-40), now.AddDays(20));
        var expiredLongAgo = await CreateAuthorizationAsync(application, AuthorizationTypes.Permanent, Statuses.Valid, now.AddDays(-40));
        var expiredToken = await CreateTokenAsync(application, expiredLongAgo, now.AddDays(-40), now.AddDays(-35));
        var revoked = await CreateAuthorizationAsync(application, AuthorizationTypes.Permanent, Statuses.Revoked, now.AddDays(-40));
        var tokenOfRevoked = await CreateTokenAsync(application, revoked, now.AddDays(-40), now.AddDays(20));
        var adHoc = await CreateAuthorizationAsync(application, AuthorizationTypes.AdHoc, Statuses.Valid, now.AddDays(-40));
        var user = Guid.NewGuid().ToString();
        var usedThroughACode = await CreateAuthorizationAsync(application, AuthorizationTypes.Permanent, Statuses.Valid, now.AddDays(-40), user);
        var code = await CreateAuthorizationAsync(application, AuthorizationTypes.AdHoc, Statuses.Valid, now.AddDays(-40), user);
        var tokenOfTheCode = await CreateTokenAsync(application, code, now.AddDays(-40), now.AddDays(20));

        await using (var scope = Provider.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<GrantPruner>().PruneAsync(now, Ct);
        }

        await using var context = await ContextAsync();
        var authorizations = await context.Authorizations.Where(a => a.ApplicationId == application.Id).Select(a => a.Id).ToListAsync(Ct);
        var tokens = await context.Tokens.Where(t => t.ApplicationId == application.Id).Select(t => t.Id).ToListAsync(Ct);

        authorizations.Should().BeEquivalentTo([youngConsent, refreshedRecently, usedRecently, neverExpiring, stillValidToken, usedThroughACode, code]);
        authorizations.Should().NotContain([oldConsent, expiredLongAgo, revoked, adHoc]);
        tokens.Should().BeEquivalentTo([recentToken, recentlyExpiredToken, tokenWithoutExpiry, longToken, tokenOfTheCode]);
        tokens.Should().NotContain([expiredToken, redeemedOldToken, expiredOldToken, tokenOfRevoked]);
    }

    /// <summary>A pass of batches of one row removes what a pass of one statement did, and keeps the rest.</summary>
    [Fact]
    public async Task Prune_InBatchesOfOneRow_RemovesEveryUnusedRow_AndKeepsTheRest()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var now = DateTime.UtcNow;
        var application = await CreateApplicationAsync();
        var kept = await CreateAuthorizationAsync(application, AuthorizationTypes.Permanent, Statuses.Valid, now.AddDays(-1));
        var keptToken = await CreateTokenAsync(application, kept, now.AddDays(-1), now.AddDays(20));
        for (var i = 0; i < 3; i++)
        {
            await CreateTokenAsync(application, kept, now.AddDays(-40), now.AddDays(-35));
            await CreateAuthorizationAsync(application, AuthorizationTypes.AdHoc, Statuses.Valid, now.AddDays(-40));
            await CreateAuthorizationAsync(application, AuthorizationTypes.Permanent, Statuses.Valid, now.AddDays(-40));
        }

        await using (var scope = Provider.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<GrantPruner>().PruneAsync(now, batchSize: 1, Ct);
        }

        await using var context = await ContextAsync();
        (await context.Authorizations.Where(a => a.ApplicationId == application.Id).Select(a => a.Id).ToListAsync(Ct)).Should().Equal(kept);
        (await context.Tokens.Where(t => t.ApplicationId == application.Id).Select(t => t.Id).ToListAsync(Ct)).Should().Equal(keptToken);
    }

    /// <summary>The stopping token is checked before a batch: a pass stopped at once removes nothing, and says so.</summary>
    [Fact]
    public async Task Prune_Stopped_RemovesNothingMore_AndLogsWhatItRemoved()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var now = DateTime.UtcNow;
        var application = await CreateApplicationAsync();
        var old = await CreateAuthorizationAsync(application, AuthorizationTypes.Permanent, Statuses.Valid, now.AddDays(-40));
        var log = new PrunerLogger();
        var pruner = new GrantPruner(Provider.GetRequiredService<IDbContextFactory<IdentityDbContext>>(), Settings(), log);
        using var stopped = new CancellationTokenSource();
        await stopped.CancelAsync();

        await pruner.Invoking(p => p.PruneAsync(now, stopped.Token)).Should().ThrowAsync<OperationCanceledException>();

        await using var context = await ContextAsync();
        (await context.Authorizations.AnyAsync(a => a.Id == old, Ct)).Should().BeTrue();
        log.Messages.Should().ContainSingle().Which.Should().StartWith("The pruning stopped before its end, after removing 0 tokens, 0 authorizations and 0 consents");
    }

    /// <summary>Why the pass has a token query of its own; once this turns red, OpenIddict's pruning works on MySQL.</summary>
    [Fact]
    public async Task OpenIddictTokenPruning_FailsOnMySql()
    {
        IdentityDatabase.SkipWithoutDatabase();
        Assert.SkipWhen(IdentityDatabase.IsPostgreSql, "the refusal is MySQL's");
        await using var scope = Provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();

        Exception? failure = null;
        try
        {
            await manager.PruneAsync(DateTimeOffset.UtcNow.AddDays(-30), Ct);
        }
        catch (Exception e)
        {
            failure = e;
        }

        failure.Should().NotBeNull();
        failure!.ToString().Should().Contain("LIMIT & IN/ALL/ANY/SOME subquery");
    }

    [Fact]
    public async Task Pass_WhoseLockAnotherNodeHolds_IsSkipped_AndAFailedPass_DoesNotStopTheService()
    {
        var busyLog = new RecordingLogger();
        var failingLog = new RecordingLogger();
        var scopes = new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        var busy = new GrantPruningService(scopes,
            new ThrowingLockProvider(new DistributedLockException(LockStatus.NotAcquired, GrantPruningService.LockName, 0)),
            Settings(), TimeProvider.System, busyLog);
        var failing = new GrantPruningService(scopes, new ThrowingLockProvider(new InvalidOperationException("database down")),
            Settings(), TimeProvider.System, failingLog);

        await busy.Invoking(s => s.RunOnceAsync(Ct)).Should().NotThrowAsync();
        await failing.Invoking(s => s.RunOnceAsync(Ct)).Should().NotThrowAsync();

        busyLog.Levels.Should().Equal(LogLevel.Debug);
        failingLog.Levels.Should().Equal(LogLevel.Error);
    }

    private static IdentitySettings Settings()
    {
        return IdentitySettings.Read(new ConfigurationBuilder().Build(), NullLogger.Instance);
    }

    private async Task<OAuthApplication> CreateApplicationAsync()
    {
        await using var scope = Provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var application = new OAuthApplication { TenantId = _tenantId, CreatedBy = Guid.NewGuid(), CreatedOn = DateTime.UtcNow, ModifiedOn = DateTime.UtcNow };
        await manager.PopulateAsync(application, new OpenIddictApplicationDescriptor
        {
            ClientId = Guid.NewGuid().ToString(),
            ClientType = ClientTypes.Public,
            DisplayName = "prune"
        }, Ct);
        await manager.CreateAsync(application, Ct);
        _applicationIds.Add(application.Id!);

        return application;
    }

    private async Task<string> CreateAuthorizationAsync(OAuthApplication application, string type, string status, DateTime at, string? subject = null)
    {
        await using var scope = Provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>();
        var authorization = new OAuthAuthorization { TenantId = _tenantId, ModifiedOn = at };
        await manager.PopulateAsync(authorization, new OpenIddictAuthorizationDescriptor
        {
            ApplicationId = application.Id,
            Subject = subject ?? Guid.NewGuid().ToString(),
            Type = type,
            Status = status,
            CreationDate = at
        }, Ct);
        await manager.CreateAsync(authorization, Ct);

        return authorization.Id!;
    }

    private async Task<string> CreateTokenAsync(OAuthApplication application, string authorizationId, DateTime createdAt, DateTime? expiresAt, string status = Statuses.Valid)
    {
        await using var scope = Provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        var authorizations = scope.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>();

        // A token is the user's, as the tokens of a code or a refresh are.
        var subject = await authorizations.GetSubjectAsync((await authorizations.FindByIdAsync(authorizationId, Ct))!, Ct);
        var token = await manager.CreateAsync(new OpenIddictTokenDescriptor
        {
            ApplicationId = application.Id,
            AuthorizationId = authorizationId,
            Subject = subject,
            Type = TokenTypeHints.RefreshToken,
            Status = status,
            CreationDate = createdAt,
            ExpirationDate = expiresAt
        }, Ct);

        return (await manager.GetIdAsync(token, Ct))!;
    }

    private async Task<IdentityDbContext> ContextAsync()
    {
        return await Provider.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync(Ct);
    }

    private sealed class PrunerLogger : ILogger<GrantPruner>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Messages.Add(formatter(state, exception));
        }
    }

    private sealed class RecordingLogger : ILogger<GrantPruningService>
    {
        public List<LogLevel> Levels { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Levels.Add(logLevel);
        }
    }

    private sealed class ThrowingLockProvider(Exception exception) : IDistributedLockProvider
    {
        public Task<IDistributedLockHandle> TryAcquireLockAsync(string resource, TimeSpan timeout = default, bool throwIfNotAcquired = true, CancellationToken cancellationToken = default)
        {
            return Task.FromException<IDistributedLockHandle>(exception);
        }

        public Task<IDistributedLockHandle> TryAcquireFairLockAsync(string resource, TimeSpan timeout = default, bool throwIfNotAcquired = true, CancellationToken cancellationToken = default)
        {
            return Task.FromException<IDistributedLockHandle>(exception);
        }
    }
}
