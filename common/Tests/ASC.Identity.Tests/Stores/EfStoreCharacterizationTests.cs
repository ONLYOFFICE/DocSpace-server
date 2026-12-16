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
using ASC.Core.Common.EF;
using ASC.Identity.Core.EF;
using ASC.Identity.Core.EF.Model;
using ASC.Identity.Extensions;

using FluentAssertions;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using OpenIddict.Abstractions;

using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ASC.Identity.Tests.Stores;

/// <summary>
/// What the OpenIddict EF Core stores do on MySQL with the service's own registration (pooled context, no
/// tracking by default, a retrying execution strategy). The tests need the database of a stand with the
/// <c>identity_oauth_*</c> tables: its connection string in IDENTITY_TESTS_MYSQL, and they are skipped without it.
/// Pruning is not limited to the rows of a test, so the stand must hold no authorizations worth keeping.
/// </summary>
[Collection(IdentityDatabase.Collection)]
public sealed class EfStoreCharacterizationTests : IAsyncLifetime
{
    private static readonly string? _connectionString = Environment.GetEnvironmentVariable("IDENTITY_TESTS_MYSQL");

    private readonly List<string> _applicationIds = [];
    private ServiceProvider? _provider;
    private int _tenantId;

    private ServiceProvider Provider => _provider!;

    public async ValueTask InitializeAsync()
    {
        if (string.IsNullOrEmpty(_connectionString))
        {
            return;
        }

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:default:name"] = "default",
                ["ConnectionStrings:default:connectionString"] = _connectionString,
                ["ConnectionStrings:default:providerName"] = "MySql.Data.MySqlClient"
            })
            .Build();

        _provider = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddLogging()
            .AddSingleton<EFLoggerFactory>()
            .AddIdentityServices(configuration)
            .BuildServiceProvider();

        await using var context = await _provider.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync();
        _tenantId = await context.Set<ASC.Core.Common.EF.Model.DbTenant>().OrderBy(t => t.Id).Select(t => t.Id).FirstAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_provider == null)
        {
            return;
        }

        // Deleting an application takes its authorizations and tokens with it.
        foreach (var id in _applicationIds)
        {
            await using var scope = Provider.CreateAsyncScope();
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            var application = await manager.FindByIdAsync(id);
            if (application != null)
            {
                await manager.DeleteAsync(application);
            }
        }

        await _provider.DisposeAsync();
    }

    /// <summary>
    /// The moment a token was used is kept in whole seconds, and MySQL rounds the fraction: a moment past the half is
    /// stored as the next second, so a used refresh token is still within the zero leeway until that second.
    /// </summary>
    [Fact]
    public async Task Token_RedemptionDate_IsRoundedToTheSecondOnMySql()
    {
        SkipWithoutDatabase();
        var applicationId = await CreateApplicationAsync();
        var authorizationId = await CreateAuthorizationAsync(applicationId, AuthorizationTypes.Permanent, Statuses.Valid, DateTimeOffset.UtcNow);
        var tokenId = await CreateTokenAsync(applicationId, authorizationId);
        var factory = Provider.GetRequiredService<IDbContextFactory<IdentityDbContext>>();

        await using (var context = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            var token = await context.Tokens.SingleAsync(t => t.Id == tokenId, TestContext.Current.CancellationToken);
            token.RedemptionDate = new DateTime(2026, 12, 16, 10, 0, 0, 700, DateTimeKind.Utc);
            context.Tokens.Update(token);
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var check = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var stored = await check.Tokens.Where(t => t.Id == tokenId).Select(t => t.RedemptionDate).SingleAsync(TestContext.Current.CancellationToken);

        stored.Should().Be(new DateTime(2026, 12, 16, 10, 0, 1, DateTimeKind.Utc));
    }

    [Fact]
    public async Task Token_RedeemedFromTwoScopesAtOnce_IsRedeemedOnce()
    {
        SkipWithoutDatabase();

        var applicationId = await CreateApplicationAsync();
        var authorizationId = await CreateAuthorizationAsync(applicationId, AuthorizationTypes.Permanent, Statuses.Valid, DateTimeOffset.UtcNow);
        var tokenId = await CreateTokenAsync(applicationId, authorizationId);

        await using var first = Provider.CreateAsyncScope();
        await using var second = Provider.CreateAsyncScope();
        var firstManager = first.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        var secondManager = second.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();

        // Both read the token while it is valid, as two exchanges of one code do.
        var firstToken = await firstManager.FindByIdAsync(tokenId, TestContext.Current.CancellationToken);
        var secondToken = await secondManager.FindByIdAsync(tokenId, TestContext.Current.CancellationToken);

        var results = await Task.WhenAll(
            firstManager.TryRedeemAsync(firstToken!, TestContext.Current.CancellationToken).AsTask(),
            secondManager.TryRedeemAsync(secondToken!, TestContext.Current.CancellationToken).AsTask());

        results.Count(redeemed => redeemed).Should().Be(1);

        await using var check = Provider.CreateAsyncScope();
        var checkManager = check.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        var stored = await checkManager.FindByIdAsync(tokenId, TestContext.Current.CancellationToken);
        (await checkManager.HasStatusAsync(stored!, Statuses.Redeemed, TestContext.Current.CancellationToken)).Should().BeTrue();
    }

    [Fact]
    public async Task Token_ReadBeforeAnotherScopeRedeemedIt_IsNotRedeemedAgain()
    {
        SkipWithoutDatabase();

        var applicationId = await CreateApplicationAsync();
        var authorizationId = await CreateAuthorizationAsync(applicationId, AuthorizationTypes.Permanent, Statuses.Valid, DateTimeOffset.UtcNow);
        var tokenId = await CreateTokenAsync(applicationId, authorizationId);

        await using var first = Provider.CreateAsyncScope();
        await using var second = Provider.CreateAsyncScope();
        var firstManager = first.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        var secondManager = second.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();

        var firstToken = await firstManager.FindByIdAsync(tokenId, TestContext.Current.CancellationToken);
        var secondToken = await secondManager.FindByIdAsync(tokenId, TestContext.Current.CancellationToken);

        (await firstManager.TryRedeemAsync(firstToken!, TestContext.Current.CancellationToken)).Should().BeTrue();
        (await secondManager.TryRedeemAsync(secondToken!, TestContext.Current.CancellationToken)).Should().BeFalse("its copy carries the concurrency token of before the first redemption");
    }

    [Fact]
    public async Task RevokedToken_IsNoLongerValid_ForAnotherScope()
    {
        SkipWithoutDatabase();

        var applicationId = await CreateApplicationAsync();
        var authorizationId = await CreateAuthorizationAsync(applicationId, AuthorizationTypes.Permanent, Statuses.Valid, DateTimeOffset.UtcNow);
        var tokenId = await CreateTokenAsync(applicationId, authorizationId);

        await using (var scope = Provider.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
            var token = await manager.FindByIdAsync(tokenId, TestContext.Current.CancellationToken);
            (await manager.TryRevokeAsync(token!, TestContext.Current.CancellationToken)).Should().BeTrue();
        }

        await using var check = Provider.CreateAsyncScope();
        var checkManager = check.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        var stored = await checkManager.FindByIdAsync(tokenId, TestContext.Current.CancellationToken);
        (await checkManager.HasStatusAsync(stored!, Statuses.Valid, TestContext.Current.CancellationToken)).Should().BeFalse();
        (await checkManager.HasStatusAsync(stored!, Statuses.Revoked, TestContext.Current.CancellationToken)).Should().BeTrue();
    }

    [Fact]
    public async Task Prune_RemovesOldAdHocAndRevokedAuthorizations_AndKeepsAValidPermanentOne()
    {
        SkipWithoutDatabase();

        var old = DateTimeOffset.UtcNow.AddDays(-31);
        var applicationId = await CreateApplicationAsync();
        var adHocOld = await CreateAuthorizationAsync(applicationId, AuthorizationTypes.AdHoc, Statuses.Valid, old);
        var revokedOld = await CreateAuthorizationAsync(applicationId, AuthorizationTypes.Permanent, Statuses.Revoked, old);
        var permanentOld = await CreateAuthorizationAsync(applicationId, AuthorizationTypes.Permanent, Statuses.Valid, old);
        var adHocRecent = await CreateAuthorizationAsync(applicationId, AuthorizationTypes.AdHoc, Statuses.Valid, DateTimeOffset.UtcNow.AddDays(-1));

        await using (var scope = Provider.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>();
            await manager.PruneAsync(DateTimeOffset.UtcNow.AddDays(-30), TestContext.Current.CancellationToken);
        }

        await using var check = Provider.CreateAsyncScope();
        var checkManager = check.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>();
        (await checkManager.FindByIdAsync(adHocOld, TestContext.Current.CancellationToken)).Should().BeNull();
        (await checkManager.FindByIdAsync(revokedOld, TestContext.Current.CancellationToken)).Should().BeNull();
        (await checkManager.FindByIdAsync(permanentOld, TestContext.Current.CancellationToken)).Should().NotBeNull("a consent is a valid permanent authorization, and OpenIddict does not prune those");
        (await checkManager.FindByIdAsync(adHocRecent, TestContext.Current.CancellationToken)).Should().NotBeNull();
    }

    /// <summary>
    /// Why the service prunes authorizations with a query of its own: OpenIddict removes an old ad-hoc authorization
    /// with a token that is still valid, the refresh token of a code included.
    /// </summary>
    [Fact]
    public async Task Prune_RemovesAnOldAdHocAuthorization_WithATokenThatIsStillValid()
    {
        SkipWithoutDatabase();

        var applicationId = await CreateApplicationAsync();
        var adHoc = await CreateAuthorizationAsync(applicationId, AuthorizationTypes.AdHoc, Statuses.Valid, DateTimeOffset.UtcNow.AddDays(-31));
        var token = await CreateTokenAsync(applicationId, adHoc, TokenTypeIdentifiers.RefreshToken, DateTimeOffset.UtcNow.AddDays(30));

        await using (var scope = Provider.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>();
            await manager.PruneAsync(DateTimeOffset.UtcNow.AddDays(-30), TestContext.Current.CancellationToken);
        }

        await using var check = Provider.CreateAsyncScope();
        (await check.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>().FindByIdAsync(adHoc, TestContext.Current.CancellationToken)).Should().BeNull();
        (await check.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>().FindByIdAsync(token, TestContext.Current.CancellationToken)).Should().BeNull();
    }

    private static void SkipWithoutDatabase()
    {
        Assert.SkipWhen(string.IsNullOrEmpty(_connectionString), "IDENTITY_TESTS_MYSQL is not set");
    }

    private async Task<string> CreateApplicationAsync()
    {
        await using var scope = Provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();

        // The entity is created here, not from the descriptor alone: the tenant is a required foreign key.
        var application = new OAuthApplication { TenantId = _tenantId, CreatedOn = DateTime.UtcNow, CreatedBy = Guid.NewGuid() };
        await manager.PopulateAsync(application, new OpenIddictApplicationDescriptor
        {
            ClientId = Guid.NewGuid().ToString(),
            ClientType = ClientTypes.Public,
            DisplayName = "EfStoreCharacterizationTests"
        });
        await manager.CreateAsync(application);

        _applicationIds.Add(application.Id!);

        return application.Id!;
    }

    private async Task<string> CreateAuthorizationAsync(string applicationId, string type, string status, DateTimeOffset created)
    {
        await using var scope = Provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>();

        var authorization = new OAuthAuthorization { TenantId = _tenantId, ModifiedOn = created.UtcDateTime };
        await manager.PopulateAsync(authorization, new OpenIddictAuthorizationDescriptor
        {
            ApplicationId = applicationId,
            Subject = Guid.NewGuid().ToString(),
            Type = type,
            Status = status,
            CreationDate = created
        });
        await manager.CreateAsync(authorization);

        return authorization.Id!;
    }

    private async Task<string> CreateTokenAsync(string applicationId, string authorizationId)
    {
        return await CreateTokenAsync(applicationId, authorizationId, TokenTypeIdentifiers.Private.AuthorizationCode, DateTimeOffset.UtcNow.AddMinutes(1));
    }

    private async Task<string> CreateTokenAsync(string applicationId, string authorizationId, string type, DateTimeOffset expires)
    {
        await using var scope = Provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();

        var token = await manager.CreateAsync(new OpenIddictTokenDescriptor
        {
            ApplicationId = applicationId,
            AuthorizationId = authorizationId,
            Subject = Guid.NewGuid().ToString(),
            Type = type,
            Status = Statuses.Valid,
            CreationDate = DateTimeOffset.UtcNow,
            ExpirationDate = expires
        });

        return (await manager.GetIdAsync(token))!;
    }
}
