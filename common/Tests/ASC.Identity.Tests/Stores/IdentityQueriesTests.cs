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

using ASC.Common.Logging;
using ASC.Common.Threading.DistributedLock.Abstractions;
using ASC.Common.Threading.DistributedLock.InMemoryLock;
using ASC.Core.Common.EF;
using ASC.Identity.Core.EF;
using ASC.Identity.Core.EF.Model;
using ASC.Identity.Extensions;

using FluentAssertions;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using OpenIddict.Abstractions;

using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ASC.Identity.Tests.Stores;

/// <summary>
/// The rows each compiled query of <see cref="IdentityDbContext"/> returns. The tests narrow every query to
/// creators and users of their own, since other tests of the collection keep rows in the same portal.
/// </summary>
[Collection(IdentityDatabase.Collection)]
public sealed class IdentityQueriesTests : IAsyncLifetime
{
    private static readonly DateTime _second = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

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

        _provider = new ServiceCollection()
            .AddSingleton(Configuration())
            .AddLogging()
            .AddSingleton<EFLoggerFactory>()
            .AddSingleton<IDistributedLockProvider, InMemoryLockProvider>()
            .AddIdentityServices(Configuration())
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
    public async Task ApplicationAsync_FindsTheApplicationOfThePortalByItsClientId_AndNothingElse()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var application = await CreateApplicationAsync(Guid.NewGuid(), _second);
        await using var context = await ContextAsync();

        var found = await context.ApplicationAsync(_tenantId, application.ClientId!);
        var ofAnotherPortal = await context.ApplicationAsync(_tenantId + 100000, application.ClientId!);
        var unknown = await context.ApplicationAsync(_tenantId, Guid.NewGuid().ToString());

        found!.Id.Should().Be(application.Id);
        ofAnotherPortal.Should().BeNull();
        unknown.Should().BeNull();
    }

    /// <summary>Two applications of one second: the page goes on by the client id, none is lost or repeated.</summary>
    [Fact]
    public async Task ApplicationsAsync_PagesNewestFirst_ByTheCreationSecondThenTheClientId_ForOneCreator()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var creator = Guid.NewGuid();
        var older = await CreateApplicationAsync(creator, _second);
        var first = await CreateApplicationAsync(creator, _second.AddMinutes(1));
        var second = await CreateApplicationAsync(creator, _second.AddMinutes(1));
        var other = await CreateApplicationAsync(Guid.NewGuid(), _second.AddMinutes(1));
        var sameSecond = new[] { first, second }.OrderByDescending(a => a.ClientId, StringComparer.Ordinal).ToList();
        await using var context = await ContextAsync();

        var page = await context.ApplicationsAsync(_tenantId, creator, null, null, 2).ToListAsync(Ct);
        var last = page[^1];
        var next = await context.ApplicationsAsync(_tenantId, creator, last.CreatedOn, last.ClientId, 2).ToListAsync(Ct);
        var ofAll = await context.ApplicationsAsync(_tenantId, null, null, null, 10000).ToListAsync(Ct);

        page.Select(a => a.Id).Should().Equal(sameSecond[0].Id, sameSecond[1].Id);
        next.Select(a => a.Id).Should().Equal(older.Id);
        ofAll.Select(a => a.Id).Should().Contain([older.Id, first.Id, second.Id, other.Id]);
    }

    [Fact]
    public async Task ApplicationsCountAsync_CountsTheApplicationsOfACreator_OrOfThePortal()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var creator = Guid.NewGuid();
        await CreateApplicationAsync(creator, _second);
        await CreateApplicationAsync(creator, _second);
        await CreateApplicationAsync(Guid.NewGuid(), _second);
        await using var context = await ContextAsync();

        var ofCreator = await context.ApplicationsCountAsync(_tenantId, creator);
        var ofPortal = await context.ApplicationsCountAsync(_tenantId, null);
        var ofNobody = await context.ApplicationsCountAsync(_tenantId, Guid.NewGuid());

        ofCreator.Should().Be(2);
        ofPortal.Should().BeGreaterThanOrEqualTo(3);
        ofNobody.Should().Be(0);
    }

    [Fact]
    public async Task ApplicationIdsAsync_ListsTheApplicationsOfACreator_OrOfThePortal()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var creator = Guid.NewGuid();
        var mine = await CreateApplicationAsync(creator, _second);
        var other = await CreateApplicationAsync(Guid.NewGuid(), _second);
        await using var context = await ContextAsync();

        var ofCreator = await context.ApplicationIdsAsync(_tenantId, creator).ToListAsync(Ct);
        var ofPortal = await context.ApplicationIdsAsync(_tenantId, null).ToListAsync(Ct);
        var ofAnotherPortal = await context.ApplicationIdsAsync(_tenantId + 100000, null).ToListAsync(Ct);

        ofCreator.Should().Equal(mine.Id);
        ofPortal.Should().Contain([mine.Id, other.Id]);
        ofAnotherPortal.Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteApplicationsAsync_DeletesTheNamedApplicationsOfThePortal_AndLeavesTheirAuthorizations()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var deleted = await CreateApplicationAsync(Guid.NewGuid(), _second);
        var kept = await CreateApplicationAsync(Guid.NewGuid(), _second);
        var user = Guid.NewGuid().ToString();
        await CreateAuthorizationAsync(deleted, user, AuthorizationTypes.Permanent, Statuses.Valid, _second);
        await using var context = await ContextAsync();

        var ofAnotherPortal = await context.DeleteApplicationsAsync(_tenantId + 100000, [deleted.Id!]);
        var count = await context.DeleteApplicationsAsync(_tenantId, [deleted.Id!]);

        ofAnotherPortal.Should().Be(0);
        count.Should().Be(1);
        (await context.Applications.AnyAsync(a => a.Id == deleted.Id, Ct)).Should().BeFalse();
        (await context.Applications.AnyAsync(a => a.Id == kept.Id, Ct)).Should().BeTrue();
        (await context.Authorizations.CountAsync(a => a.Subject == user, Ct)).Should().Be(1, "an authorization holds its application by id and is deleted on its own");
    }

    [Fact]
    public async Task DeleteApplicationGrants_DeleteTheTokensAndAuthorizationsOfTheApplications_AndNoOthers()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var deleted = await CreateApplicationAsync(Guid.NewGuid(), _second);
        var kept = await CreateApplicationAsync(Guid.NewGuid(), _second);
        var user = Guid.NewGuid().ToString();
        var authorization = await CreateAuthorizationAsync(deleted, user, AuthorizationTypes.Permanent, Statuses.Valid, _second);
        var keptAuthorization = await CreateAuthorizationAsync(kept, user, AuthorizationTypes.Permanent, Statuses.Valid, _second);
        await CreateTokenAsync(deleted.Id!, authorization, user);
        await CreateTokenAsync(deleted.Id!, null, user);
        var keptToken = await CreateTokenAsync(kept.Id!, keptAuthorization, user);
        await using var context = await ContextAsync();

        var tokens = await context.DeleteApplicationTokensAsync([deleted.Id!]);
        var authorizations = await context.DeleteApplicationAuthorizationsAsync([deleted.Id!]);

        tokens.Should().Be(2, "the token without an authorization goes too");
        authorizations.Should().Be(1);
        (await context.Authorizations.Where(a => a.Subject == user).Select(a => a.Id).ToListAsync(Ct)).Should().Equal(keptAuthorization);
        (await context.Tokens.Where(t => t.Subject == user).Select(t => t.Id).ToListAsync(Ct)).Should().Equal(keptToken);
    }

    [Fact]
    public async Task AuthorizationQueriesOfTheStore_MatchEveryFilterGiven_AndTrackWhatTheyRead()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var application = await CreateApplicationAsync(Guid.NewGuid(), _second);
        var another = await CreateApplicationAsync(Guid.NewGuid(), _second);
        var user = Guid.NewGuid().ToString();
        var consent = await CreateAuthorizationAsync(application, user, AuthorizationTypes.Permanent, Statuses.Valid, _second);
        var adHoc = await CreateAuthorizationAsync(application, user, AuthorizationTypes.AdHoc, Statuses.Valid, _second);
        var revoked = await CreateAuthorizationAsync(application, user, AuthorizationTypes.Permanent, Statuses.Revoked, _second);
        var ofAnotherClient = await CreateAuthorizationAsync(another, user, AuthorizationTypes.Permanent, Statuses.Valid, _second);
        await using var context = await ContextAsync();

        var exact = await context.AuthorizationsAsync(user, application.Id, Statuses.Valid, AuthorizationTypes.Permanent).ToListAsync(Ct);
        var ofClient = await context.AuthorizationsAsync(null, application.Id, null, null).ToListAsync(Ct);
        var ofUser = await context.AuthorizationsAsync(user, null, null, null).ToListAsync(Ct);
        var byId = await context.AuthorizationAsync(consent);

        exact.Select(a => a.Id).Should().Equal(consent);
        ofClient.Select(a => a.Id).Should().BeEquivalentTo([consent, adHoc, revoked]);
        ofUser.Select(a => a.Id).Should().BeEquivalentTo([consent, adHoc, revoked, ofAnotherClient]);
        byId!.ApplicationId.Should().Be(application.Id);
        context.Entry(byId).State.Should().Be(EntityState.Unchanged, "OpenIddict changes what its store reads, on a context that does not track by default");
        context.Entry(exact[0]).State.Should().Be(EntityState.Unchanged);
    }

    [Fact]
    public async Task RevokeAuthorizationsAsync_RevokesWhatMatchesEveryFilterGiven()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var application = await CreateApplicationAsync(Guid.NewGuid(), _second);
        var another = await CreateApplicationAsync(Guid.NewGuid(), _second);
        var user = Guid.NewGuid().ToString();
        var revoked = await CreateAuthorizationAsync(application, user, AuthorizationTypes.Permanent, Statuses.Valid, _second);
        var kept = await CreateAuthorizationAsync(another, user, AuthorizationTypes.Permanent, Statuses.Valid, _second);
        await using var context = await ContextAsync();
        var keptToken = (await context.Authorizations.SingleAsync(a => a.Id == kept, Ct)).ConcurrencyToken;

        var count = await context.RevokeAuthorizationsAsync(user, application.Id, null, null, "token-1", Ct);
        var ofClientAlone = await context.RevokeAuthorizationsAsync(null, application.Id, null, null, "token-1", Ct);

        count.Should().Be(1);
        ofClientAlone.Should().Be(1, "the client alone narrows it to the one row");
        var rows = await context.Authorizations.Where(a => a.Id == revoked || a.Id == kept).ToDictionaryAsync(a => a.Id!, a => (a.Status, a.ConcurrencyToken), Ct);
        rows[revoked].Should().Be((Statuses.Revoked, "token-1"));
        rows[kept].Should().Be((Statuses.Valid, keptToken));
    }

    [Fact]
    public async Task TokenQueriesOfTheStore_MatchEveryFilterGiven_WithTheAuthorization_AndTrackWhatTheyRead()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var application = await CreateApplicationAsync(Guid.NewGuid(), _second);
        var another = await CreateApplicationAsync(Guid.NewGuid(), _second);
        var user = Guid.NewGuid().ToString();
        var authorization = await CreateAuthorizationAsync(application, user, AuthorizationTypes.Permanent, Statuses.Valid, _second);
        var token = await CreateTokenAsync(application.Id!, authorization, user, referenceId: "ref-" + Guid.NewGuid());
        var withoutAuthorization = await CreateTokenAsync(application.Id!, null, user);
        var ofAnotherClient = await CreateTokenAsync(another.Id!, null, user);
        await using var context = await ContextAsync();
        // The token manager stores a hash of the reference id, and its store is asked for that hash.
        var reference = await context.Tokens.Where(t => t.Id == token).Select(t => t.ReferenceId).SingleAsync(Ct);

        var ofAuthorization = await context.TokensAsync(null, null, authorization, null, null).ToListAsync(Ct);
        var ofClient = await context.TokensAsync(user, application.Id, null, Statuses.Valid, TokenTypeIdentifiers.Private.AuthorizationCode).ToListAsync(Ct);
        var ofUser = await context.TokensAsync(user, null, null, null, null).ToListAsync(Ct);
        var byId = await context.TokenAsync(token);
        var byReference = await context.TokenByReferenceIdAsync(reference);

        ofAuthorization.Select(t => t.Id).Should().Equal(token);
        ofAuthorization[0].Authorization!.Id.Should().Be(authorization);
        ofClient.Select(t => t.Id).Should().BeEquivalentTo([token, withoutAuthorization]);
        ofUser.Select(t => t.Id).Should().BeEquivalentTo([token, withoutAuthorization, ofAnotherClient]);
        byId!.ApplicationId.Should().Be(application.Id);
        byId.Authorization!.Id.Should().Be(authorization);
        byReference!.Id.Should().Be(token);
        context.Entry(byId).State.Should().Be(EntityState.Unchanged);
        context.Entry(ofUser[0]).State.Should().Be(EntityState.Unchanged);
    }

    [Fact]
    public async Task RevokeTokensAsync_RevokesWhatMatches_AndLeavesTheRevokedOnesWhenAsked()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var application = await CreateApplicationAsync(Guid.NewGuid(), _second);
        var another = await CreateApplicationAsync(Guid.NewGuid(), _second);
        var user = Guid.NewGuid().ToString();
        var valid = await CreateTokenAsync(application.Id!, null, user);
        var alreadyRevoked = await CreateTokenAsync(application.Id!, null, user, Statuses.Revoked);
        var ofAnotherClient = await CreateTokenAsync(another.Id!, null, user);
        await using var context = await ContextAsync();

        var skipping = await context.RevokeTokensAsync(null, application.Id, null, null, null, skipRevoked: true, "token-1", Ct);
        var all = await context.RevokeTokensAsync(null, application.Id, null, null, null, skipRevoked: false, "token-2", Ct);

        skipping.Should().Be(1);
        all.Should().Be(2);
        var rows = await context.Tokens.Where(t => t.Subject == user).ToDictionaryAsync(t => t.Id!, t => t.Status, Ct);
        rows.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            [valid] = Statuses.Revoked,
            [alreadyRevoked] = Statuses.Revoked,
            [ofAnotherClient] = Statuses.Valid
        });
    }

    [Fact]
    public async Task ConsentsAsync_ListsTheValidPermanentAuthorizationsOfAUser_LastChangedFirst_WithTheirApplications()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var application = await CreateApplicationAsync(Guid.NewGuid(), _second);
        var user = Guid.NewGuid().ToString();
        var newer = await CreateAuthorizationAsync(application, user, AuthorizationTypes.Permanent, Statuses.Valid, _second.AddMinutes(2));
        var older = await CreateAuthorizationAsync(application, user, AuthorizationTypes.Permanent, Statuses.Valid, _second);
        await CreateAuthorizationAsync(application, user, AuthorizationTypes.Permanent, Statuses.Revoked, _second.AddMinutes(1));
        await CreateAuthorizationAsync(application, user, AuthorizationTypes.AdHoc, Statuses.Valid, _second.AddMinutes(1));
        await CreateAuthorizationAsync(application, Guid.NewGuid().ToString(), AuthorizationTypes.Permanent, Statuses.Valid, _second.AddMinutes(1));
        await using var context = await ContextAsync();

        var page = await context.ConsentsAsync(_tenantId, user, null, 1).ToListAsync(Ct);
        var next = await context.ConsentsAsync(_tenantId, user, page[^1].ModifiedOn, 10).ToListAsync(Ct);
        var ofAnotherPortal = await context.ConsentsAsync(_tenantId + 100000, user, null, 10).ToListAsync(Ct);

        page.Select(a => a.Id).Should().Equal(newer);
        page[0].ApplicationId.Should().Be(application.Id);
        next.Select(a => a.Id).Should().Equal(older);
        ofAnotherPortal.Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteAuthorizationsAsync_DeletesEveryAuthorizationOfAUserForOneClient_AndNoOtherOne()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var application = await CreateApplicationAsync(Guid.NewGuid(), _second);
        var another = await CreateApplicationAsync(Guid.NewGuid(), _second);
        var user = Guid.NewGuid().ToString();
        var otherUser = Guid.NewGuid().ToString();
        await CreateAuthorizationAsync(application, user, AuthorizationTypes.Permanent, Statuses.Valid, _second);
        await CreateAuthorizationAsync(application, user, AuthorizationTypes.AdHoc, Statuses.Valid, _second);
        var ofAnotherClient = await CreateAuthorizationAsync(another, user, AuthorizationTypes.Permanent, Statuses.Valid, _second);
        var ofAnotherUser = await CreateAuthorizationAsync(application, otherUser, AuthorizationTypes.Permanent, Statuses.Valid, _second);
        await using var context = await ContextAsync();

        var count = await context.DeleteAuthorizationsAsync(_tenantId, user, application.Id!);

        count.Should().Be(2);
        (await context.Authorizations.Where(a => a.Subject == user || a.Subject == otherUser).Select(a => a.Id).ToListAsync(Ct))
            .Should().BeEquivalentTo([ofAnotherClient, ofAnotherUser]);
    }

    [Fact]
    public async Task DeleteSubjectAuthorizationsAsync_DeletesEveryAuthorizationTheUserHolds_AndNoOtherOne()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var application = await CreateApplicationAsync(Guid.NewGuid(), _second);
        var another = await CreateApplicationAsync(Guid.NewGuid(), _second);
        var user = Guid.NewGuid().ToString();
        var otherUser = Guid.NewGuid().ToString();
        await CreateAuthorizationAsync(application, user, AuthorizationTypes.Permanent, Statuses.Valid, _second);
        await CreateAuthorizationAsync(application, user, AuthorizationTypes.AdHoc, Statuses.Valid, _second);
        await CreateAuthorizationAsync(another, user, AuthorizationTypes.Permanent, Statuses.Revoked, _second);
        var ofAnotherUser = await CreateAuthorizationAsync(application, otherUser, AuthorizationTypes.Permanent, Statuses.Valid, _second);
        await using var context = await ContextAsync();

        var count = await context.DeleteSubjectAuthorizationsAsync(_tenantId, user);

        count.Should().Be(3);
        (await context.Authorizations.Where(a => a.Subject == user || a.Subject == otherUser).Select(a => a.Id).ToListAsync(Ct))
            .Should().Equal(ofAnotherUser);
    }

    [Fact]
    public async Task ScopeQueries_ReadTheSeededCatalogue()
    {
        IdentityDatabase.SkipWithoutDatabase();
        await using var context = await ContextAsync();

        var names = await context.ScopeNamesAsync().ToListAsync(Ct);
        var scopes = await context.ScopesAsync().ToListAsync(Ct);

        names.Should().Contain(["accounts:read", "accounts:write", "accounts.self:read", "accounts.self:write", "ai:read", "ai:write", "files:read", "files:write", "openid", "rooms:read", "rooms:write"]);
        scopes.Select(s => s.Name).Should().BeEquivalentTo(names);
        scopes.Single(s => s.Name == "files:read").Group.Should().Be("files");
    }

    [Fact]
    public async Task KeysAsync_ReadsTheStoredKeys_OldestFirst()
    {
        IdentityDatabase.SkipWithoutDatabase();
        await using var context = await ContextAsync();
        var older = new OAuthKey { Id = "q-" + Guid.NewGuid().ToString("N")[..30], Use = OAuthKey.Encryption, Value = "x", CreatedOn = new DateTime(2001, 1, 2, 0, 0, 0, DateTimeKind.Utc) };
        var newer = new OAuthKey { Id = "q-" + Guid.NewGuid().ToString("N")[..30], Use = OAuthKey.Encryption, Value = "x", CreatedOn = new DateTime(2001, 1, 3, 0, 0, 0, DateTimeKind.Utc) };
        context.Keys.AddRange(newer, older);
        await context.SaveChangesAsync(Ct);

        try
        {
            var ids = await context.KeysAsync().Select(k => k.Id).ToListAsync(Ct);

            ids.Should().ContainInOrder(older.Id, newer.Id);
        }
        finally
        {
            await context.Keys.Where(k => k.Id == older.Id || k.Id == newer.Id).ExecuteDeleteAsync(Ct);
        }
    }

    /// <summary>What the host's warm-up does at start: every compiled query runs once and none logs a warning.</summary>
    [Fact]
    public async Task Warmup_RunsEveryCompiledQuery_WithoutAWarning()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var logger = new RecordingLogger();

        await new WarmupBaseDbContextStartupTask(Provider, logger).ExecuteAsync(Ct);

        logger.Warnings.Should().BeEmpty();
    }

    private async Task<OAuthApplication> CreateApplicationAsync(Guid createdBy, DateTime createdOn)
    {
        await using var scope = Provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var application = new OAuthApplication { TenantId = _tenantId, CreatedOn = createdOn, CreatedBy = createdBy };
        await manager.PopulateAsync(application, new OpenIddictApplicationDescriptor
        {
            ClientId = Guid.NewGuid().ToString(),
            ClientType = ClientTypes.Public,
            DisplayName = nameof(IdentityQueriesTests)
        }, Ct);
        await manager.CreateAsync(application, Ct);
        _applicationIds.Add(application.Id!);

        return application;
    }

    private async Task<string> CreateAuthorizationAsync(OAuthApplication application, string subject, string type, string status, DateTime modifiedOn)
    {
        await using var scope = Provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>();
        var authorization = new OAuthAuthorization { TenantId = _tenantId, ModifiedOn = modifiedOn };
        await manager.PopulateAsync(authorization, new OpenIddictAuthorizationDescriptor
        {
            ApplicationId = application.Id,
            Subject = subject,
            Type = type,
            Status = status,
            CreationDate = modifiedOn
        }, Ct);
        await manager.CreateAsync(authorization, Ct);

        return authorization.Id!;
    }

    private async Task<string> CreateTokenAsync(string applicationId, string? authorizationId, string subject, string status = Statuses.Valid, string? referenceId = null)
    {
        await using var scope = Provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        var token = await manager.CreateAsync(new OpenIddictTokenDescriptor
        {
            ApplicationId = applicationId,
            AuthorizationId = authorizationId,
            ReferenceId = referenceId,
            Subject = subject,
            Type = TokenTypeIdentifiers.Private.AuthorizationCode,
            Status = status,
            CreationDate = _second,
            ExpirationDate = _second.AddMinutes(1)
        }, Ct);

        return (await manager.GetIdAsync(token, Ct))!;
    }

    private async Task<IdentityDbContext> ContextAsync()
    {
        return await Provider.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync(Ct);
    }

    private static IConfiguration Configuration()
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:default:name"] = "default",
                ["ConnectionStrings:default:connectionString"] = IdentityDatabase.ConnectionString,
                ["ConnectionStrings:default:providerName"] = "MySql.Data.MySqlClient"
            })
            .Build();
    }

    private sealed class RecordingLogger : ILogger<WarmupBaseDbContextStartupTask>
    {
        public List<string> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Warning)
            {
                Warnings.Add(formatter(state, exception) + " " + exception?.Message);
            }
        }
    }
}
