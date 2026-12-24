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
/// The clients in the DynamoDB table (identity:clients:store dynamodb) through the OpenIddict managers, with the grants in the
/// stand's database: DynamoDB local in IDENTITY_TESTS_DYNAMODB and <see cref="IdentityDatabase"/>.
/// </summary>
[Collection(IdentityDatabase.Collection)]
public sealed class DynamoApplicationStoreTests : IAsyncLifetime
{
    private const string JavaSecret = "dynamo-tests-encryption-secret";

    private readonly List<string> _clientIds = [];
    private readonly List<string> _javaRows = [];
    private IAmazonDynamoDB? _client;
    private ServiceProvider? _provider;
    private string _tableName = "";
    private int _tenantId;

    private ServiceProvider Provider => _provider!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        if (string.IsNullOrEmpty(IdentityDatabase.ConnectionString) || string.IsNullOrEmpty(IdentityDynamoDb.ServiceUrl))
        {
            return;
        }

        _client = IdentityDynamoDb.CreateClient();
        _tableName = await IdentityDynamoDb.CreateTableAsync(_client, Ct);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:default:name"] = "default",
                ["ConnectionStrings:default:connectionString"] = IdentityDatabase.ConnectionString,
                ["ConnectionStrings:default:providerName"] = IdentityDatabase.ProviderName,
                ["identity:clients:store"] = "dynamodb",
                ["identity:dynamodb:table"] = _tableName,
                ["identity:dynamodb:serviceUrl"] = IdentityDynamoDb.ServiceUrl,
                ["identity:dynamodb:accessKey"] = "local",
                ["identity:dynamodb:secretKey"] = "local",
                ["identity:dynamodb:encryptionSecret"] = JavaSecret
            })
            .Build();

        // The host registers FusionCache; here the table gets a cache of its own.
        _provider = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddLogging()
            .AddSingleton<EFLoggerFactory>()
            .AddSingleton<IDistributedLockProvider, InMemoryLockProvider>()
            .AddSingleton(new DynamoClients(_client, _tableName, IdentityDynamoDb.NewCache(), NullLogger.Instance))
            .AddIdentityServices(configuration)
            .BuildServiceProvider();

        await using var context = await ContextAsync();
        _tenantId = await context.Set<ASC.Core.Common.EF.Model.DbTenant>().OrderBy(t => t.Id).Select(t => t.Id).FirstAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (_provider != null)
        {
            await using (var context = await ContextAsync())
            {
                foreach (var clientId in _javaRows)
                {
                    await context.Database.ExecuteSqlAsync($"DELETE FROM identity_consent_scopes WHERE registered_client_id = {clientId}", Ct);
                    await context.Database.ExecuteSqlAsync($"DELETE FROM identity_consents WHERE registered_client_id = {clientId}", Ct);
                    await context.Database.ExecuteSqlAsync($"DELETE FROM identity_clients WHERE client_id = {clientId}", Ct);
                    await context.Database.ExecuteSqlAsync($"DELETE FROM identity_oauth_java_moves WHERE client_id = {clientId}", Ct);
                }

                string[] ids = [.. _clientIds];
                await context.DeleteApplicationTokensAsync(ids);
                await context.DeleteApplicationAuthorizationsAsync(ids);
            }

            await _provider.DisposeAsync();
        }

        if (_client != null)
        {
            await _client.DeleteTableAsync(_tableName, Ct);
            _client.Dispose();
        }
    }

    [Fact]
    public void Store_IsTheDynamoDbOne_AndTheManagerTheServices()
    {
        SkipWithoutBoth();
        using var scope = Provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationStore<OAuthApplication>>().Should().BeOfType<DynamoApplicationStore>();
        scope.ServiceProvider.GetRequiredService<OpenIddictApplicationManager<OAuthApplication>>().Should().BeOfType<IdentityApplicationManager>();
        scope.ServiceProvider.GetRequiredService<IClientDirectory>().Should().BeOfType<DynamoClientDirectory>();
    }

    [Fact]
    public async Task CreatedClient_KeepsItsSecretEncryptedWithTheJavaParameters_AndTheManagerChecksIt()
    {
        SkipWithoutBoth();
        var clientId = await CreateClientAsync("the secret");

        var item = await _client!.GetItemAsync(_tableName, new() { ["client_id"] = new() { S = clientId } }, Ct);
        JavaCiphertext.Decrypt(item.Item["client_secret"].S, JavaSecret).Should().Be("the secret");
        item.Item["tenant_id"].N.Should().Be(_tenantId.ToString(System.Globalization.CultureInfo.InvariantCulture));

        await using var scope = Provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var application = (await manager.FindByClientIdAsync(clientId, Ct))!;
        (await manager.ValidateClientSecretAsync(application, "the secret", Ct)).Should().BeTrue();
        (await manager.ValidateClientSecretAsync(application, "another secret", Ct)).Should().BeFalse();
        (await manager.GetIdAsync(application, Ct)).Should().Be(clientId, "the Java format has no id but the client id");
    }

    [Fact]
    public async Task Secret_OfAnotherKey_DoesNotMatch()
    {
        SkipWithoutBoth();
        var clientId = await CreateClientAsync("the secret");
        var item = (await _client!.GetItemAsync(_tableName, new() { ["client_id"] = new() { S = clientId } }, Ct)).Item;
        item["client_secret"] = new() { S = JavaCiphertext.Encrypt("the secret", "another key") };
        await _client.PutItemAsync(_tableName, item, Ct);

        await using var scope = Provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var application = JavaClientItem.FromItem(item);

        (await manager.ValidateClientSecretAsync(application, "the secret", Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task Lookup_GivesANewInstanceEachTime()
    {
        SkipWithoutBoth();
        var clientId = await CreateClientAsync("the secret");

        await using var scope = Provider.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationStore<OAuthApplication>>();
        var first = (await store.FindByClientIdAsync(clientId, Ct))!;
        first.DisplayName = "changed, not saved";
        var second = (await store.FindByClientIdAsync(clientId, Ct))!;

        second.Should().NotBeSameAs(first);
        second.DisplayName.Should().Be(nameof(DynamoApplicationStoreTests));
    }

    [Fact]
    public async Task DeletingTheClient_DeletesItsGrants_AndThenItsItem()
    {
        SkipWithoutBoth();
        var clientId = await CreateClientAsync("the secret");
        var user = Guid.NewGuid().ToString();
        var authorization = await CreateAuthorizationAsync(clientId, user);
        await CreateTokenAsync(clientId, authorization, user);

        await using (var scope = Provider.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            await manager.DeleteAsync((await manager.FindByClientIdAsync(clientId, Ct))!, Ct);
        }

        // The record of the removal is what is left of the item: nothing of the client.
        var left = (await _client!.GetItemAsync(_tableName, new() { ["client_id"] = new() { S = clientId } }, Ct)).Item;
        left.Keys.Should().BeEquivalentTo("client_id", DynamoClients.RemovedOn, "removal_id");
        await using (var scope = Provider.CreateAsyncScope())
        {
            (await scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>().FindByClientIdAsync(clientId, Ct)).Should().BeNull();
        }

        await using var context = await ContextAsync();
        (await context.Authorizations.AnyAsync(a => a.Subject == user, Ct)).Should().BeFalse();
        (await context.Tokens.AnyAsync(t => t.Subject == user, Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task Updating_AClientDeletedMeanwhile_IsAConcurrencyFailure()
    {
        SkipWithoutBoth();
        var clientId = await CreateClientAsync("the secret");

        await using var scope = Provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<OpenIddictApplicationManager<OAuthApplication>>();
        var application = (await manager.FindByClientIdAsync(clientId, Ct))!;
        await _client!.DeleteItemAsync(_tableName, new() { ["client_id"] = new() { S = clientId } }, Ct);
        application.Enabled = false;

        await FluentActions.Awaiting(async () => await manager.UpdateAsync(application, Ct))
            .Should().ThrowAsync<OpenIddictExceptions.ConcurrencyException>();
    }

    /// <summary>A write the table refuses because the item changed meanwhile drops the cached copy: the next read sees the change.</summary>
    [Fact]
    public async Task RefusedWrite_OfAClientChangedMeanwhile_DropsTheCachedCopy()
    {
        SkipWithoutBoth();
        var clientId = await CreateClientAsync("the secret");
        var clients = Provider.GetRequiredService<DynamoClients>();
        var cached = await clients.GetAsync(clientId, Ct);
        var key = new Dictionary<string, AttributeValue> { ["client_id"] = new() { S = clientId } };
        await _client!.UpdateItemAsync(new UpdateItemRequest
        {
            TableName = _tableName,
            Key = key,
            UpdateExpression = "SET modified_on = :changed",
            ExpressionAttributeValues = new() { [":changed"] = new() { S = "2026-12-16 10:00:00.000000" } }
        }, Ct);

        await FluentActions.Awaiting(() => clients.PutAsync(new Dictionary<string, AttributeValue>(cached), create: false, cached.GetValueOrDefault("modified_on")?.S, Ct))
            .Should().ThrowAsync<ConditionalCheckFailedException>();

        (await clients.GetAsync(clientId, Ct))["modified_on"].S.Should().Be("2026-12-16 10:00:00.000000");
    }

    [Fact]
    public async Task Updating_TheSameInstanceTwice_ComparesTheValueTheFirstUpdateWrote()
    {
        SkipWithoutBoth();
        var clientId = await CreateClientAsync("the secret");

        await using var scope = Provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<OpenIddictApplicationManager<OAuthApplication>>();
        var application = (await manager.FindByClientIdAsync(clientId, Ct))!;
        application.ModifiedOn = new DateTime(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);
        await manager.UpdateAsync(application, Ct);
        application.ModifiedOn = application.ModifiedOn.Value.AddMinutes(1);

        await FluentActions.Awaiting(async () => await manager.UpdateAsync(application, Ct)).Should().NotThrowAsync();
    }

    [Fact]
    public async Task Directory_FindsTheClientOfThePortalOnly()
    {
        SkipWithoutBoth();
        var clientId = await CreateClientAsync("the secret");

        await using var scope = Provider.CreateAsyncScope();
        var directory = scope.ServiceProvider.GetRequiredService<IClientDirectory>();

        (await directory.FindAsync(_tenantId, clientId))!.ClientId.Should().Be(clientId);
        (await directory.FindAsync(_tenantId + 1, clientId)).Should().BeNull();
    }

    /// <summary>
    /// The clients of SaaS are already in the table the Java service wrote: the migrator moves only the consents, which
    /// then refer to the client by its id.
    /// </summary>
    [Fact]
    public async Task Migrator_MovesTheConsentsOnly_WhenTheClientsAreInTheTable()
    {
        SkipWithoutBoth();
        var clientId = await CreateClientAsync("the secret");
        _javaRows.Add(clientId);
        await using (var context = await ContextAsync())
        {
            var user = await context.Database
                .SqlQuery<string>($"SELECT CONCAT(u.id) AS \"Value\" FROM core_user u JOIN tenants_tenants t ON t.id = u.tenant WHERE u.removed = FALSE ORDER BY u.tenant LIMIT 1")
                .SingleAsync(Ct);
            var now = DateTime.UtcNow;
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO identity_clients (client_id, tenant_id, client_secret, name, is_public, is_enabled, is_invalidated, created_on, created_by, version)
                VALUES ({clientId}, {_tenantId}, 'unused', 'Java row', TRUE, TRUE, FALSE, {now}, {user}, 0)
                """, Ct);
            await context.Database.ExecuteSqlAsync(
                $"INSERT INTO identity_consents (registered_client_id, principal_id, modified_at, is_invalidated) VALUES ({clientId}, {user}, {now}, FALSE)", Ct);
            await context.Database.ExecuteSqlAsync(
                $"INSERT INTO identity_consent_scopes (registered_client_id, principal_id, scopes) VALUES ({clientId}, {user}, 'files:read')", Ct);
        }

        JavaMigrationResult result;
        await using (var scope = Provider.CreateAsyncScope())
        {
            result = await scope.ServiceProvider.GetRequiredService<JavaDataMigrator>().MigrateAsync(JavaEncryption.WithAes(JavaSecret), Ct);
        }

        result.ClientsCreated.Should().Be(0);
        result.ClientsPresent.Should().Be(0);
        result.ClientsRefused.Should().Be(0);
        result.ConsentsCreated.Should().BeGreaterThanOrEqualTo(1);
        await using var check = await ContextAsync();
        (await check.Applications.AnyAsync(a => a.ClientId == clientId, Ct)).Should().BeFalse("the client stays in the table");
        (await check.Authorizations.AnyAsync(a => a.ApplicationId == clientId, Ct)).Should().BeTrue();
    }

    private static void SkipWithoutBoth()
    {
        IdentityDatabase.SkipWithoutDatabase();
        IdentityDynamoDb.SkipWithoutDynamoDb();
    }

    private async Task<string> CreateClientAsync(string secret)
    {
        await using var scope = Provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<OpenIddictApplicationManager<OAuthApplication>>();
        var clientId = Guid.NewGuid().ToString();
        var application = new OAuthApplication
        {
            TenantId = _tenantId,
            CreatedOn = DateTime.UtcNow,
            CreatedBy = Guid.NewGuid(),
            IsPublic = true,
            Enabled = true
        };
        var descriptor = ClientService.NewDescriptor(clientId, nameof(DynamoApplicationStoreTests));
        ClientService.SetAddressesAndScopes(descriptor, ["https://a.example/cb"], ["files:read"]);

        await manager.PopulateAsync(application, descriptor, Ct);
        await manager.CreateAsync(application, secret, Ct);
        _clientIds.Add(clientId);

        return clientId;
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

    private async Task CreateTokenAsync(string applicationId, string authorizationId, string subject)
    {
        await using var scope = Provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>().CreateAsync(new OpenIddictTokenDescriptor
        {
            ApplicationId = applicationId,
            AuthorizationId = authorizationId,
            Subject = subject,
            Type = TokenTypeIdentifiers.RefreshToken,
            Status = Statuses.Valid,
            CreationDate = DateTimeOffset.UtcNow,
            ExpirationDate = DateTimeOffset.UtcNow.AddMinutes(5)
        }, Ct);
    }

    private async Task<IdentityDbContext> ContextAsync()
    {
        return await Provider.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync(Ct);
    }
}
