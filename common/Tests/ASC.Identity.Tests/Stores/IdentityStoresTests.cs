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

using OpenIddict.Abstractions;

using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ASC.Identity.Tests.Stores;

/// <summary>
/// The service's OpenIddict stores, through the managers: authorizations and tokens hold their application by its id,
/// which in SaaS names an application kept outside this database (design decision 25).
/// </summary>
[Collection(IdentityDatabase.Collection)]
public sealed class IdentityStoresTests : IAsyncLifetime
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
                ["ConnectionStrings:default:providerName"] = "MySql.Data.MySqlClient"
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
    public async Task Authorization_ForAnApplicationKeptElsewhere_IsStoredWithItsId_AndFoundByIt()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var applicationId = ForeignApplicationId();
        var user = Guid.NewGuid().ToString();
        var authorizationId = await CreateAuthorizationAsync(applicationId, user);

        await using var scope = Provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>();
        var found = await manager.FindAsync(user, applicationId, Statuses.Valid, AuthorizationTypes.Permanent, ["files:read"], Ct).ToListAsync(Ct);
        // The store itself, since the manager filters the scopes again.
        var store = scope.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationStore<OAuthAuthorization>>();
        var wider = await store.FindAsync(user, applicationId, Statuses.Valid, AuthorizationTypes.Permanent, ["files:read", "files:write"], Ct).ToListAsync(Ct);
        var byId = await manager.FindByIdAsync(authorizationId, Ct);

        found.Should().ContainSingle();
        (await manager.GetIdAsync(found[0], Ct)).Should().Be(authorizationId);
        wider.Should().BeEmpty("the consent covers files:read alone");
        (await manager.GetApplicationIdAsync(byId!, Ct)).Should().Be(applicationId);
    }

    [Fact]
    public async Task Token_ForAnApplicationKeptElsewhere_IsStoredWithItsId_AndFoundByIt()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var applicationId = ForeignApplicationId();
        var user = Guid.NewGuid().ToString();
        var authorizationId = await CreateAuthorizationAsync(applicationId, user);
        var tokenId = await CreateTokenAsync(applicationId, authorizationId, user);

        await using var scope = Provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        var ofClient = await manager.FindAsync(user, applicationId, Statuses.Valid, null, Ct).ToListAsync(Ct);
        var ofAuthorization = await manager.FindByAuthorizationIdAsync(authorizationId, Ct).ToListAsync(Ct);
        var byId = await manager.FindByIdAsync(tokenId, Ct);

        ofClient.Should().ContainSingle();
        ofAuthorization.Should().ContainSingle();
        (await manager.GetApplicationIdAsync(byId!, Ct)).Should().Be(applicationId);
        (await manager.GetAuthorizationIdAsync(byId!, Ct)).Should().Be(authorizationId);
    }

    [Fact]
    public async Task DeletingAnApplication_DeletesItsAuthorizationsAndTokens_AndNoOthers()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var deleted = await CreateApplicationAsync();
        var kept = await CreateApplicationAsync();
        var user = Guid.NewGuid().ToString();
        var authorization = await CreateAuthorizationAsync(deleted, user);
        await CreateTokenAsync(deleted, authorization, user);
        await CreateTokenAsync(deleted, null, user);
        var keptAuthorization = await CreateAuthorizationAsync(kept, user);
        var keptToken = await CreateTokenAsync(kept, keptAuthorization, user);

        await using (var scope = Provider.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            await manager.DeleteAsync((await manager.FindByIdAsync(deleted, Ct))!, Ct);
        }

        await using var context = await ContextAsync();
        (await context.Applications.AnyAsync(a => a.Id == deleted, Ct)).Should().BeFalse();
        (await context.Authorizations.Where(a => a.Subject == user).Select(a => a.Id).ToListAsync(Ct)).Should().Equal(keptAuthorization);
        (await context.Tokens.Where(t => t.Subject == user).Select(t => t.Id).ToListAsync(Ct)).Should().Equal(keptToken);
    }

    [Fact]
    public async Task RevokeByApplicationId_RevokesTheAuthorizationsAndTokensOfThatApplicationOnly()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var revoked = ForeignApplicationId();
        var kept = ForeignApplicationId();
        var user = Guid.NewGuid().ToString();
        var authorization = await CreateAuthorizationAsync(revoked, user);
        var token = await CreateTokenAsync(revoked, authorization, user);
        var alreadyRevoked = await CreateTokenAsync(revoked, null, user, Statuses.Revoked);
        var keptAuthorization = await CreateAuthorizationAsync(kept, user);
        var keptToken = await CreateTokenAsync(kept, keptAuthorization, user);

        await using (var scope = Provider.CreateAsyncScope())
        {
            (await scope.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>().RevokeByApplicationIdAsync(revoked, Ct)).Should().Be(1);
            (await scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>().RevokeByApplicationIdAsync(revoked, Ct)).Should().Be(1, "a token revoked before is left as it is");
        }

        await using var context = await ContextAsync();
        (await context.Authorizations.Where(a => a.Subject == user).ToDictionaryAsync(a => a.Id!, a => a.Status, Ct))
            .Should().BeEquivalentTo(new Dictionary<string, string> { [authorization] = Statuses.Revoked, [keptAuthorization] = Statuses.Valid });
        (await context.Tokens.Where(t => t.Subject == user).ToDictionaryAsync(t => t.Id!, t => t.Status, Ct))
            .Should().BeEquivalentTo(new Dictionary<string, string> { [token] = Statuses.Revoked, [alreadyRevoked] = Statuses.Revoked, [keptToken] = Statuses.Valid });
    }

    /// <summary>An application id no row of this database holds; recorded so that its grants are deleted afterwards.</summary>
    private string ForeignApplicationId()
    {
        var id = Guid.NewGuid().ToString();
        _applicationIds.Add(id);

        return id;
    }

    private async Task<string> CreateApplicationAsync()
    {
        await using var scope = Provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var application = new OAuthApplication { TenantId = _tenantId, CreatedOn = DateTime.UtcNow, CreatedBy = Guid.NewGuid() };
        await manager.PopulateAsync(application, new OpenIddictApplicationDescriptor
        {
            ClientId = Guid.NewGuid().ToString(),
            ClientType = ClientTypes.Public,
            DisplayName = nameof(IdentityStoresTests)
        }, Ct);
        await manager.CreateAsync(application, Ct);
        _applicationIds.Add(application.Id!);

        return application.Id!;
    }

    private async Task<string> CreateAuthorizationAsync(string applicationId, string subject)
    {
        await using var scope = Provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>();
        var authorization = new OAuthAuthorization { TenantId = _tenantId, ModifiedOn = DateTime.UtcNow };
        var descriptor = new OpenIddictAuthorizationDescriptor
        {
            ApplicationId = applicationId,
            Subject = subject,
            Type = AuthorizationTypes.Permanent,
            Status = Statuses.Valid,
            CreationDate = DateTimeOffset.UtcNow
        };
        descriptor.Scopes.Add("files:read");
        await manager.PopulateAsync(authorization, descriptor, Ct);
        await manager.CreateAsync(authorization, Ct);

        return authorization.Id!;
    }

    private async Task<string> CreateTokenAsync(string applicationId, string? authorizationId, string subject, string status = Statuses.Valid)
    {
        await using var scope = Provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        var token = await manager.CreateAsync(new OpenIddictTokenDescriptor
        {
            ApplicationId = applicationId,
            AuthorizationId = authorizationId,
            Subject = subject,
            Type = TokenTypeIdentifiers.RefreshToken,
            Status = status,
            CreationDate = DateTimeOffset.UtcNow,
            ExpirationDate = DateTimeOffset.UtcNow.AddMinutes(5)
        }, Ct);

        return (await manager.GetIdAsync(token, Ct))!;
    }

    private async Task<IdentityDbContext> ContextAsync()
    {
        return await Provider.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync(Ct);
    }
}
