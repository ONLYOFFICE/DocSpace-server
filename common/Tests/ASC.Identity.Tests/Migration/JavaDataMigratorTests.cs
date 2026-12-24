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

namespace ASC.Identity.Tests.Migration;

/// <summary>
/// The migrator on the stand database: the test fills the Java service's tables, whose rows it alone writes there,
/// with a secret the Java service's own AesEncryptionService encrypted (see JavaCiphertextTests).
/// </summary>
[Collection(IdentityDatabase.Collection)]
public sealed class JavaDataMigratorTests : IAsyncLifetime
{
    private const string JavaSecret = "test-encryption-secret-key";
    private const string ClientSecret = "7c8a3f0e-5b2d-4e91-9a6c-1f2e3d4c5b6a";
    private const string EncryptedClientSecret = "6zIv2SfqhuaHfzvHKQ4Ob6pO735yYKFYcTVmpK4snKFOClj8dqXFO0k2Geq0e7yYGEIU/sTJ1BVnsa9CVzp6kSUIaiTJdBn7tkM+fdseqAo=";
    private const string AnotherEncryptionOfTheSecret = "Zsil5hWqN2nmV0DylqYk5wFES1RjTylE1VmBaMB8UcFDp8jCWFLZ2RwS3zbkFMv63hyIOPY2gMzNU7FR6NG5OOMokRyVQKlz1NIg+wl+HoQ=";
    private const string EncryptedUnderAnotherSecret = "hjCv3M+XTQwB3iDpljQtrwaLs2ZclUQYB6t6EwvfcSv2wyGNweJAYcxq0weRs2HPZkukZY1AIyrhNhU/";

    private readonly List<string> _clientIds = [];
    private ServiceProvider? _provider;
    private int _tenantId;
    private Guid _userId;

    private ServiceProvider Provider => _provider!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        if (string.IsNullOrEmpty(IdentityDatabase.ConnectionString))
        {
            return;
        }

        _provider = BuildProvider([]);

        await using var context = await ContextAsync();
        await context.Database.ExecuteSqlAsync($"DELETE FROM identity_oauth_java_moves WHERE client_id = ''", Ct);
        // The owner of a portal: a user of it, and the one who takes a client whose creator is not.
        var user = await context.Database
            .SqlQuery<string>($"SELECT CONCAT(t.id, ' ', u.id) AS \"Value\" FROM tenants_tenants t JOIN core_user u ON u.id = t.owner_id AND u.tenant = t.id WHERE u.removed = FALSE ORDER BY t.id LIMIT 1")
            .SingleAsync(Ct);
        _tenantId = int.Parse(user.Split(' ')[0]);
        _userId = Guid.Parse(user.Split(' ')[1]);
    }

    public async ValueTask DisposeAsync()
    {
        if (_provider == null)
        {
            return;
        }

        await using (var context = await ContextAsync())
        {
            foreach (var clientId in _clientIds)
            {
                await context.Database.ExecuteSqlAsync($"DELETE FROM identity_consent_scopes WHERE registered_client_id = {clientId}", Ct);
                await context.Database.ExecuteSqlAsync($"DELETE FROM identity_consents WHERE registered_client_id = {clientId}", Ct);
                await context.Database.ExecuteSqlAsync($"DELETE FROM identity_client_scopes WHERE client_id = {clientId}", Ct);
                await context.Database.ExecuteSqlAsync($"DELETE FROM identity_client_redirect_uris WHERE client_id = {clientId}", Ct);
                await context.Database.ExecuteSqlAsync($"DELETE FROM identity_client_allowed_origins WHERE client_id = {clientId}", Ct);
                await context.Database.ExecuteSqlAsync($"DELETE FROM identity_client_authentication_methods WHERE client_id = {clientId}", Ct);
                await context.Database.ExecuteSqlAsync($"DELETE FROM identity_clients WHERE client_id = {clientId}", Ct);
                await context.Database.ExecuteSqlAsync($"DELETE FROM identity_oauth_java_moves WHERE client_id = {clientId}", Ct);
            }

            // The start of the first run, which every test begins without.
            await context.Database.ExecuteSqlAsync($"DELETE FROM identity_oauth_java_moves WHERE client_id = ''", Ct);

            var ids = await context.Applications.Where(a => _clientIds.Contains(a.ClientId!)).Select(a => a.Id!).ToArrayAsync(Ct);
            await context.DeleteApplicationTokensAsync(ids);
            await context.DeleteApplicationAuthorizationsAsync(ids);
            await context.Applications.Where(a => ids.Contains(a.Id!)).ExecuteDeleteAsync(Ct);
        }

        await _provider.DisposeAsync();
    }

    [Fact]
    public async Task Migrate_MovesTheClientsWithTheirSecretsAndTheConsents_AndASecondRunChangesNothing()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var createdOn = new DateTime(2025, 3, 4, 5, 6, 7, DateTimeKind.Utc);
        var consentedOn = DateTime.UtcNow.AddDays(-10);
        consentedOn = new DateTime(consentedOn.Ticks - consentedOn.Ticks % TimeSpan.TicksPerMillisecond, DateTimeKind.Utc);

        var client = await InsertClientAsync(_userId, EncryptedClientSecret, createdOn, isPublic: true, isEnabled: false);
        await InsertValuesAsync(client, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback", "https://app.example/second");
        await InsertValuesAsync(client, "identity_client_allowed_origins", "allowed_origin", "https://app.example");
        await InsertValuesAsync(client, "identity_client_scopes", "scope_name", "files:read", "rooms:write");
        await InsertValuesAsync(client, "identity_client_authentication_methods", "authentication_method", "client_secret_post", "none");
        var notAMember = await InsertClientAsync(Guid.NewGuid(), AnotherEncryptionOfTheSecret, createdOn);
        await InsertValuesAsync(notAMember, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback");
        var unreadable = await InsertClientAsync(_userId, EncryptedUnderAnotherSecret, createdOn);
        var deleted = await InsertClientAsync(_userId, "not-read-2", createdOn, invalidated: true);
        await InsertConsentAsync(client, _userId.ToString(), consentedOn, false, "files:read");
        await InsertConsentAsync(client, Guid.NewGuid().ToString(), consentedOn, false, "files:read");
        await InsertConsentAsync(client, Guid.NewGuid().ToString(), consentedOn, true, "files:read");
        await InsertConsentAsync(notAMember, _userId.ToString(), consentedOn, false, "files:read");

        var first = await MigrateAsync(JavaEncryption.WithAes(JavaSecret));
        var second = await MigrateAsync(JavaEncryption.WithAes(JavaSecret));

        // The client of a stranger and the unreadable one wait, with the consent to the first and the stranger's consent.
        first.Should().Be(new JavaMigrationResult(1, 0, 0, 1, 0, 0, 0, 4));
        second.Should().Be(new JavaMigrationResult(0, 0, 0, 0, 0, 0, 0, 4), "what was moved is recorded, what waits is read again");

        await using var scope = Provider.CreateAsyncScope();
        var applications = scope.ServiceProvider.GetRequiredService<OpenIddictApplicationManager<OAuthApplication>>();
        var authorizations = scope.ServiceProvider.GetRequiredService<OpenIddictAuthorizationManager<OAuthAuthorization>>();
        var crypto = scope.ServiceProvider.GetRequiredService<InstanceCrypto>();

        var application = (await applications.FindByClientIdAsync(client, Ct))!;
        (await applications.ValidateClientSecretAsync(application, ClientSecret, Ct)).Should().BeTrue();
        crypto.Decrypt(application.EncryptedSecret).Should().Be(ClientSecret);
        application.TenantId.Should().Be(_tenantId);
        application.CreatedBy.Should().Be(_userId);
        application.CreatedOn.Should().Be(createdOn);
        application.IsPublic.Should().BeTrue();
        application.Enabled.Should().BeFalse();
        application.AllowPkce.Should().BeTrue();
        application.AllowedOrigins.Should().Be("[\"https://app.example\"]");
        application.Description.Should().Be("Migrated description");
        (await applications.GetDisplayNameAsync(application, Ct)).Should().Be("Migrated client");
        (await applications.GetRedirectUrisAsync(application, Ct)).Should().BeEquivalentTo("https://app.example/callback", "https://app.example/second");
        (await applications.GetPostLogoutRedirectUrisAsync(application, Ct)).Should().Equal("https://app.example/logout");
        (await applications.GetPermissionsAsync(application, Ct)).Where(p => p.StartsWith(Permissions.Prefixes.Scope, StringComparison.Ordinal))
            .Should().BeEquivalentTo(Permissions.Prefixes.Scope + "files:read", Permissions.Prefixes.Scope + "rooms:write");
        (await applications.FindByClientIdAsync(notAMember, Ct)).Should().BeNull();
        (await applications.FindByClientIdAsync(unreadable, Ct)).Should().BeNull();
        (await applications.FindByClientIdAsync(deleted, Ct)).Should().BeNull();

        var consents = await ListAsync(authorizations.FindByApplicationIdAsync(application.Id!, Ct));
        consents.Should().ContainSingle();
        var consent = consents[0];
        consent.Subject.Should().Be(_userId.ToString());
        consent.TenantId.Should().Be(_tenantId);
        consent.Type.Should().Be(AuthorizationTypes.Permanent);
        consent.Status.Should().Be(Statuses.Valid);
        consent.CreationDate.Should().Be(consentedOn);
        consent.ModifiedOn.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1), "a moved consent counts as changed when it moved");
        (await authorizations.GetScopesAsync(consent, Ct)).Should().Equal("files:read");
    }

    /// <summary>
    /// A secret under which no Java client decrypts is not the installation's: an error, nothing recorded, no wait started,
    /// and the clients move with their consents once the secret is right.
    /// </summary>
    [Fact]
    public async Task Start_WhereNoSecretDecrypts_IsAConfigurationError_AndStartsNoWait()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var client = await InsertClientAsync(_userId, EncryptedClientSecret, DateTime.UtcNow);
        await InsertValuesAsync(client, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback");
        await InsertConsentAsync(client, _userId.ToString(), DateTime.UtcNow, false, "files:read");
        var second = await InsertClientAsync(_userId, AnotherEncryptionOfTheSecret, DateTime.UtcNow);
        await InsertValuesAsync(second, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback");
        var log = new RecordingLogger();
        await using var provider = BuildProvider([], services => services.AddSingleton<ILogger<JavaDataMigrator>>(log));

        // A secret no client of the stand was encrypted with, those moved before included.
        var withAWrongSecret = await MigrateAsync(provider, JavaEncryption.WithAes("not-the-java-secret-" + Guid.NewGuid().ToString("N")));

        withAWrongSecret.Should().Be(new JavaMigrationResult(0, 0, 0, 0, 0, 0, 0, 0));
        log.Entries.Should().ContainSingle().Which.Should().Be((LogLevel.Error, "2 Java clients are not migrated: no Java client decrypts with the configured " +
            "identity:javaMigration:encryptionSecret (or SPRING_APPLICATION_ENCRYPTION_SECRET), so it is not the secret the Java service used; " +
            "nothing is recorded, set the right secret and start the service again"));
        await using (var context = await ContextAsync())
        {
            var portalStart = OAuthJavaMove.PortalStart(_tenantId);
            (await context.JavaMoves.CountAsync(m => m.ClientId == client || m.ClientId == second || (m.ClientId == "" && m.PrincipalId == portalStart), Ct)).Should().Be(0, "no client is recorded and the wait of the portal does not start");
        }

        (await MigrateAsync(JavaEncryption.WithAes(JavaSecret))).Should().Be(new JavaMigrationResult(2, 0, 0, 1, 0, 0, 0, 0));
        await using var scope = Provider.CreateAsyncScope();
        var applications = scope.ServiceProvider.GetRequiredService<OpenIddictApplicationManager<OAuthApplication>>();
        var application = (await applications.FindByClientIdAsync(client, Ct))!;
        (await applications.ValidateClientSecretAsync(application, ClientSecret, Ct)).Should().BeTrue();
        (await ListAsync(scope.ServiceProvider.GetRequiredService<OpenIddictAuthorizationManager<OAuthAuthorization>>().FindByApplicationIdAsync(application.Id!, Ct))).Should().ContainSingle();
    }

    /// <summary>
    /// A run reads only the clients not decided yet: one that alone does not decrypt, after others moved under the same
    /// secret (a client of another installation's archive), waits instead of stopping the migration.
    /// </summary>
    [Fact]
    public async Task Client_WhoseSecretDoesNotDecrypt_AfterOthersWereMoved_StillWaits()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var moved = await InsertClientAsync(_userId, EncryptedClientSecret, DateTime.UtcNow);
        await InsertValuesAsync(moved, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback");
        (await MigrateAsync(JavaEncryption.WithAes(JavaSecret))).Should().Be(new JavaMigrationResult(1, 0, 0, 0, 0, 0, 0, 0));

        var foreign = await InsertClientAsync(_userId, EncryptedUnderAnotherSecret, DateTime.UtcNow);
        await InsertValuesAsync(foreign, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback");
        var log = new RecordingLogger();
        await using var provider = BuildProvider([], services => services.AddSingleton<ILogger<JavaDataMigrator>>(log));

        (await MigrateAsync(provider, JavaEncryption.WithAes(JavaSecret))).Should().Be(new JavaMigrationResult(0, 0, 0, 0, 0, 0, 0, 1));
        log.Entries.Should().NotContain(e => e.Level == LogLevel.Error);
    }

    /// <summary>
    /// A row waits 30 days from the first run that found Java rows of its portal: a second before the end it still waits, at
    /// the end it is refused. Here its portal has no owner to take a client whose creator never came.
    /// </summary>
    [Fact]
    public async Task WaitingRow_ThirtyDaysAfterTheFirstRunOfItsPortal_IsRefusedForGood()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var portal = await InsertPortalAsync();
        try
        {
            var notAMember = await InsertClientAsync(Guid.NewGuid(), EncryptedClientSecret, DateTime.UtcNow, tenantId: portal);
            await InsertValuesAsync(notAMember, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback");
            var (first, aSecondBefore, atTheEnd, after) = await MigrateAroundTheEndOfTheWaitAsync();

            first.Should().Be(new JavaMigrationResult(0, 0, 0, 0, 0, 0, 0, 1));
            aSecondBefore.Should().Be(new JavaMigrationResult(0, 0, 0, 0, 0, 0, 0, 1));
            atTheEnd.Should().Be(new JavaMigrationResult(0, 0, 1, 0, 0, 0, 0, 0));
            after.Should().Be(new JavaMigrationResult(0, 0, 0, 0, 0, 0, 0, 0));
        }
        finally
        {
            await DeletePortalAsync(portal);
        }
    }

    /// <summary>
    /// A creator who is not a user of the client's portal here may still come (a restore, a portal move): the client waits,
    /// and once the wait has ended it moves with the portal's owner as its creator.
    /// </summary>
    [Fact]
    public async Task Client_WhoseCreatorIsNotAUserOfItsPortal_Waits_ThenGetsThePortalOwner()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var client = await InsertClientAsync(Guid.NewGuid(), EncryptedClientSecret, DateTime.UtcNow);
        await InsertValuesAsync(client, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback");

        var (first, aSecondBefore, atTheEnd, after) = await MigrateAroundTheEndOfTheWaitAsync();

        first.Should().Be(new JavaMigrationResult(0, 0, 0, 0, 0, 0, 0, 1));
        aSecondBefore.Should().Be(new JavaMigrationResult(0, 0, 0, 0, 0, 0, 0, 1));
        atTheEnd.Should().Be(new JavaMigrationResult(1, 0, 0, 0, 0, 0, 0, 0));
        after.Should().Be(new JavaMigrationResult(0, 0, 0, 0, 0, 0, 0, 0));
        (await CreatorOfAsync(client)).Should().Be(_userId);
    }

    /// <summary>A client whose creator is no user id (NULL, an e-mail the upgrade did not turn into one) moves at once with the portal's owner as its creator.</summary>
    [Fact]
    public async Task Client_WithoutACreator_IsMoved_WithThePortalOwnerAsItsCreator()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var withoutOne = await InsertClientAsync((string?)null, EncryptedClientSecret, DateTime.UtcNow);
        await InsertValuesAsync(withoutOne, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback");
        await InsertConsentAsync(withoutOne, _userId.ToString(), DateTime.UtcNow, false, "files:read");
        var byAnEmail = await InsertClientAsync("former.creator@example.com", EncryptedClientSecret, DateTime.UtcNow);
        await InsertValuesAsync(byAnEmail, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback");
        var log = new RecordingLogger();
        await using var provider = BuildProvider([], services => services.AddSingleton<ILogger<JavaDataMigrator>>(log));

        (await MigrateAsync(provider, JavaEncryption.WithAes(JavaSecret))).Should().Be(new JavaMigrationResult(2, 0, 0, 1, 0, 0, 0, 0));

        (await CreatorOfAsync(withoutOne)).Should().Be(_userId);
        (await CreatorOfAsync(byAnEmail)).Should().Be(_userId);
        log.Entries.Where(e => e.Level == LogLevel.Warning && e.Message.Contains("with the portal's owner")).Should().HaveCount(2);
        await using var scope = Provider.CreateAsyncScope();
        var applications = scope.ServiceProvider.GetRequiredService<OpenIddictApplicationManager<OAuthApplication>>();
        var application = (await applications.FindByClientIdAsync(withoutOne, Ct))!;
        (await applications.ValidateClientSecretAsync(application, ClientSecret, Ct)).Should().BeTrue();
        (await ListAsync(scope.ServiceProvider.GetRequiredService<OpenIddictAuthorizationManager<OAuthAuthorization>>().FindByApplicationIdAsync(application.Id!, Ct))).Should().ContainSingle();
    }

    /// <summary>A client whose creator was removed from its portal moves at once with the portal's owner as its creator.</summary>
    [Fact]
    public async Task Client_WhoseCreatorIsRemoved_IsMoved_WithThePortalOwnerAsItsCreator()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var removed = Guid.NewGuid();
        await using (var context = await ContextAsync())
        {
            var name = "removed-" + removed.ToString("N");
            await context.Database.ExecuteSqlAsync(
                $"INSERT INTO core_user (id, tenant, username, firstname, lastname, removed, create_on, last_modified) VALUES ({removed}, {_tenantId}, {name}, 'Removed', 'Creator', TRUE, {DateTime.UtcNow}, {DateTime.UtcNow})", Ct);
        }

        try
        {
            var client = await InsertClientAsync(removed, EncryptedClientSecret, DateTime.UtcNow);
            await InsertValuesAsync(client, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback");

            (await MigrateAsync(JavaEncryption.WithAes(JavaSecret))).Should().Be(new JavaMigrationResult(1, 0, 0, 0, 0, 0, 0, 0));
            (await CreatorOfAsync(client)).Should().Be(_userId);
        }
        finally
        {
            await using var context = await ContextAsync();
            await context.Database.ExecuteSqlAsync($"DELETE FROM core_user WHERE id = {removed}", Ct);
        }
    }

    /// <summary>The first run, then runs with the portals' start moved a second before the end of the wait, to its end and a day past it.</summary>
    private async Task<(JavaMigrationResult First, JavaMigrationResult ASecondBefore, JavaMigrationResult AtTheEnd, JavaMigrationResult After)> MigrateAroundTheEndOfTheWaitAsync()
    {
        var now = DateTime.UtcNow;
        now = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second, DateTimeKind.Utc);
        await using var provider = BuildProvider([], services => services.AddSingleton<TimeProvider>(new FixedClock(now)));

        async Task<JavaMigrationResult> MigrateStartedAsync(DateTime started)
        {
            await using (var context = await ContextAsync())
            {
                await context.JavaMoves.Where(m => m.ClientId == "").ExecuteUpdateAsync(s => s.SetProperty(m => m.MovedOn, started), Ct);
            }

            return await MigrateAsync(provider, JavaEncryption.WithAes(JavaSecret));
        }

        var first = await MigrateAsync(JavaEncryption.WithAes(JavaSecret));
        var aSecondBefore = await MigrateStartedAsync(now.AddDays(-30).AddSeconds(1));
        var atTheEnd = await MigrateStartedAsync(now.AddDays(-30));
        var after = await MigrateStartedAsync(now.AddDays(-31));

        return (first, aSecondBefore, atTheEnd, after);
    }

    private async Task<Guid> CreatorOfAsync(string clientId)
    {
        await using var scope = Provider.CreateAsyncScope();
        var application = await scope.ServiceProvider.GetRequiredService<OpenIddictApplicationManager<OAuthApplication>>().FindByClientIdAsync(clientId, Ct);

        return application!.CreatedBy;
    }

    private async Task DeletePortalAsync(int portal)
    {
        await using var context = await ContextAsync();
        await context.Database.ExecuteSqlAsync($"DELETE FROM identity_oauth_java_moves WHERE client_id = '' AND principal_id = {OAuthJavaMove.PortalStart(portal)}", Ct);
        await context.Database.ExecuteSqlAsync($"DELETE FROM tenants_tenants WHERE id = {portal}", Ct);
    }

    /// <summary>
    /// A portal whose Java rows a run finds after the wait of another portal has ended (a portal restored from an old
    /// archive) waits from its own first run.
    /// </summary>
    [Fact]
    public async Task WaitingRow_OfAPortalFoundAfterTheWaitOfAnotherEnded_StillWaits()
    {
        IdentityDatabase.SkipWithoutDatabase();
        // Portals of their own, without users: no owner takes a client whose creator never came, so it is refused.
        var earlyPortal = await InsertPortalAsync();
        var portal = await InsertPortalAsync();
        try
        {
            var early = await InsertClientAsync(Guid.NewGuid(), EncryptedClientSecret, DateTime.UtcNow, tenantId: earlyPortal);
            await InsertValuesAsync(early, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback");
            (await MigrateAsync(JavaEncryption.WithAes(JavaSecret))).Should().Be(new JavaMigrationResult(0, 0, 0, 0, 0, 0, 0, 1));
            await using (var context = await ContextAsync())
            {
                var ended = DateTime.UtcNow.AddDays(-31);
                await context.JavaMoves.Where(m => m.ClientId == "").ExecuteUpdateAsync(s => s.SetProperty(m => m.MovedOn, ended), Ct);
            }

            // Its client waits for its creator, from this run.
            var late = await InsertClientAsync(Guid.NewGuid(), EncryptedClientSecret, DateTime.UtcNow, tenantId: portal);
            await InsertValuesAsync(late, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback");

            var result = await MigrateAsync(JavaEncryption.WithAes(JavaSecret));

            result.Should().Be(new JavaMigrationResult(0, 0, 1, 0, 0, 0, 0, 1));
            (await MigrateAsync(JavaEncryption.WithAes(JavaSecret))).Should().Be(new JavaMigrationResult(0, 0, 0, 0, 0, 0, 0, 1));
        }
        finally
        {
            await DeletePortalAsync(earlyPortal);
            await DeletePortalAsync(portal);
        }
    }

    /// <summary>An empty portal row; its Java rows go with it by the foreign keys.</summary>
    private async Task<int> InsertPortalAsync()
    {
        var alias = "t" + Guid.NewGuid().ToString("N")[..12];
        await using var context = await ContextAsync();
        await context.Database.ExecuteSqlAsync($"INSERT INTO tenants_tenants (name, alias, creationdatetime, last_modified) VALUES ({alias}, {alias}, {DateTime.UtcNow}, {DateTime.UtcNow})", Ct);

        return await context.Database.SqlQuery<int>($"SELECT id AS \"Value\" FROM tenants_tenants WHERE alias = {alias}").SingleAsync(Ct);
    }

    /// <summary>
    /// OpenIddict stores no redirect address with a fragment or an iss parameter, which the Java service took: the client
    /// is moved without such an address, and a client left with none is refused.
    /// </summary>
    [Fact]
    public async Task Client_WithARedirectAddressOpenIddictDoesNotStore_IsMovedWithoutIt_OrRefusedWhenNoneIsLeft()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var partly = await InsertClientAsync(_userId, EncryptedClientSecret, DateTime.UtcNow);
        await InsertValuesAsync(partly, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback", "https://app.example/back#part");
        var wholly = await InsertClientAsync(_userId, EncryptedClientSecret, DateTime.UtcNow);
        await InsertValuesAsync(wholly, "identity_client_redirect_uris", "redirect_uri", "https://app.example/back?iss=x");

        var result = await MigrateAsync(JavaEncryption.WithAes(JavaSecret));

        result.Should().Be(new JavaMigrationResult(1, 0, 1, 0, 0, 0, 0, 0));
        await using var scope = Provider.CreateAsyncScope();
        var applications = scope.ServiceProvider.GetRequiredService<OpenIddictApplicationManager<OAuthApplication>>();
        var moved = (await applications.FindByClientIdAsync(partly, Ct))!;
        (await applications.GetRedirectUrisAsync(moved, Ct)).Should().Equal("https://app.example/callback");
        (await applications.FindByClientIdAsync(wholly, Ct)).Should().BeNull();
    }

    /// <summary>
    /// A transient error after the client is created rolls the attempt back; the retry of the database's strategy creates
    /// it again in a scope of its own and records it.
    /// </summary>
    [Fact]
    public async Task Row_WhoseAttemptFailsAfterTheCreation_IsCreatedAndRecordedByTheRetry()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var client = await InsertClientAsync(_userId, EncryptedClientSecret, DateTime.UtcNow);
        await InsertValuesAsync(client, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback");
        // The third reading of the clock is the record's, after the creation: the run's start, the client's, the record's.
        var clock = new FailingClock(failAt: 3);
        await using var provider = BuildProvider([], services => services.AddSingleton<TimeProvider>(clock));

        JavaMigrationResult result;
        await using (var scope = provider.CreateAsyncScope())
        {
            result = await scope.ServiceProvider.GetRequiredService<JavaDataMigrator>().MigrateAsync(JavaEncryption.WithAes(JavaSecret), Ct);
        }

        clock.Failed.Should().BeTrue();
        result.Should().Be(new JavaMigrationResult(1, 0, 0, 0, 0, 0, 0, 0));
        (await MigrateAsync(JavaEncryption.WithAes(JavaSecret))).Should().Be(new JavaMigrationResult(0, 0, 0, 0, 0, 0, 0, 0));
        await using var check = Provider.CreateAsyncScope();
        var application = await check.ServiceProvider.GetRequiredService<OpenIddictApplicationManager<OAuthApplication>>().FindByClientIdAsync(client, Ct);
        application.Should().NotBeNull();
    }

    [Fact]
    public async Task Migrate_DropsAScopeOutOfTheCatalogue_AndWithTheNoopType_TakesTheSecretAsItIs()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var plainSecret = "plain-" + Guid.NewGuid().ToString("N");
        var client = await InsertClientAsync(_userId, plainSecret, DateTime.UtcNow);
        await InsertValuesAsync(client, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback");
        await InsertValuesAsync(client, "identity_client_scopes", "scope_name", "files:read");
        await InsertConsentAsync(client, _userId.ToString(), DateTime.UtcNow, false, "files:read");
        await using (var context = await ContextAsync())
        {
            // A scope the Java catalogue renamed away; the foreign keys to identity_scopes would refuse it.
            await context.Database.OpenConnectionAsync(Ct);
            await context.Database.ExecuteSqlRawAsync(IdentityDatabase.IsPostgreSql ? "SET session_replication_role = replica" : "SET FOREIGN_KEY_CHECKS = 0", Ct);
            await context.Database.ExecuteSqlAsync($"INSERT INTO identity_client_scopes (client_id, scope_name) VALUES ({client}, 'contacts:read')", Ct);
            await context.Database.ExecuteSqlAsync($"INSERT INTO identity_consent_scopes (registered_client_id, principal_id, scopes) VALUES ({client}, {_userId.ToString()}, 'contacts:read')", Ct);
            await context.Database.ExecuteSqlRawAsync(IdentityDatabase.IsPostgreSql ? "SET session_replication_role = DEFAULT" : "SET FOREIGN_KEY_CHECKS = 1", Ct);
        }

        var result = await MigrateAsync(JavaEncryption.None);

        result.Should().Be(new JavaMigrationResult(1, 0, 0, 1, 0, 0, 0, 0));
        await using var scope = Provider.CreateAsyncScope();
        var applications = scope.ServiceProvider.GetRequiredService<OpenIddictApplicationManager<OAuthApplication>>();
        var application = (await applications.FindByClientIdAsync(client, Ct))!;
        (await applications.ValidateClientSecretAsync(application, plainSecret, Ct)).Should().BeTrue();
        application.AllowPkce.Should().BeFalse();
        application.IsPublic.Should().BeFalse();
        application.Enabled.Should().BeTrue();
        (await applications.GetPermissionsAsync(application, Ct)).Where(p => p.StartsWith(Permissions.Prefixes.Scope, StringComparison.Ordinal))
            .Should().Equal(Permissions.Prefixes.Scope + "files:read");
        var authorizations = scope.ServiceProvider.GetRequiredService<OpenIddictAuthorizationManager<OAuthAuthorization>>();
        var consent = (await ListAsync(authorizations.FindByApplicationIdAsync(application.Id!, Ct))).Single();
        (await authorizations.GetScopesAsync(consent, Ct)).Should().Equal("files:read");
    }

    [Fact]
    public async Task Migrate_DoesNotMoveAgainWhatWasDeletedHere_AndMovesWhatTheJavaServiceAddedLater()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var deletedHere = await InsertClientAsync(_userId, EncryptedClientSecret, DateTime.UtcNow);
        await InsertValuesAsync(deletedHere, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback");
        var revokedHere = await InsertClientAsync(_userId, AnotherEncryptionOfTheSecret, DateTime.UtcNow);
        await InsertValuesAsync(revokedHere, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback");
        await InsertValuesAsync(revokedHere, "identity_client_scopes", "scope_name", "files:read");
        await InsertConsentAsync(revokedHere, _userId.ToString(), DateTime.UtcNow, false, "files:read");

        (await MigrateAsync(JavaEncryption.WithAes(JavaSecret))).Should().Be(new JavaMigrationResult(2, 0, 0, 1, 0, 0, 0, 0));

        await using (var scope = Provider.CreateAsyncScope())
        {
            var applications = scope.ServiceProvider.GetRequiredService<OpenIddictApplicationManager<OAuthApplication>>();
            var authorizations = scope.ServiceProvider.GetRequiredService<OpenIddictAuthorizationManager<OAuthAuthorization>>();
            await applications.DeleteAsync((await applications.FindByClientIdAsync(deletedHere, Ct))!, Ct);
            var revoked = (await applications.FindByClientIdAsync(revokedHere, Ct))!;
            foreach (var consent in await ListAsync(authorizations.FindByApplicationIdAsync(revoked.Id!, Ct)))
            {
                await authorizations.DeleteAsync(consent, Ct);
            }
        }

        var addedLater = await InsertClientAsync(_userId, EncryptedClientSecret, DateTime.UtcNow);
        await InsertValuesAsync(addedLater, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback");
        // A consent the Java service took for the client deleted here: refused once and recorded.
        await InsertConsentAsync(deletedHere, _userId.ToString(), DateTime.UtcNow, false, "files:read");

        (await MigrateAsync(JavaEncryption.WithAes(JavaSecret))).Should().Be(new JavaMigrationResult(1, 0, 0, 0, 0, 1, 0, 0));
        (await MigrateAsync(JavaEncryption.WithAes(JavaSecret))).Should().Be(new JavaMigrationResult(0, 0, 0, 0, 0, 0, 0, 0));

        await using var check = Provider.CreateAsyncScope();
        var manager = check.ServiceProvider.GetRequiredService<OpenIddictApplicationManager<OAuthApplication>>();
        (await manager.FindByClientIdAsync(deletedHere, Ct)).Should().BeNull();
        (await manager.FindByClientIdAsync(addedLater, Ct)).Should().NotBeNull();
        var stillRevoked = (await manager.FindByClientIdAsync(revokedHere, Ct))!;
        var grants = check.ServiceProvider.GetRequiredService<OpenIddictAuthorizationManager<OAuthAuthorization>>();
        (await ListAsync(grants.FindByApplicationIdAsync(stillRevoked.Id!, Ct))).Should().BeEmpty();
    }

    [Fact]
    public async Task MovedConsent_LastChangedLongAgoInTheJavaService_OutlivesTheNextPruning()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var client = await InsertClientAsync(_userId, EncryptedClientSecret, DateTime.UtcNow);
        await InsertValuesAsync(client, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback");
        var settings = Provider.GetRequiredService<IdentitySettings>();
        await InsertConsentAsync(client, _userId.ToString(), DateTime.UtcNow - settings.UnusedGrantLifetime - TimeSpan.FromDays(10), false, "files:read");

        (await MigrateAsync(JavaEncryption.WithAes(JavaSecret))).Should().Be(new JavaMigrationResult(1, 0, 0, 1, 0, 0, 0, 0));
        await using (var pruneScope = Provider.CreateAsyncScope())
        {
            await pruneScope.ServiceProvider.GetRequiredService<GrantPruner>().PruneAsync(DateTime.UtcNow, Ct);
        }

        await using var scope = Provider.CreateAsyncScope();
        var application = (await scope.ServiceProvider.GetRequiredService<OpenIddictApplicationManager<OAuthApplication>>().FindByClientIdAsync(client, Ct))!;
        var authorizations = scope.ServiceProvider.GetRequiredService<OpenIddictAuthorizationManager<OAuthAuthorization>>();
        (await ListAsync(authorizations.FindByApplicationIdAsync(application.Id!, Ct))).Should().ContainSingle();
    }

    [Fact]
    public void JavaEncryption_DoesNotPrintItsSecret()
    {
        var encryption = JavaEncryption.WithAes("the-java-secret");

        encryption.ToString().Should().NotContain("the-java-secret");
        $"{encryption}".Should().NotContain("the-java-secret");
    }

    [Fact]
    public void Aes_WithoutASecret_IsRefusedBeforeAnyWork()
    {
        FluentActions.Invoking(() => JavaEncryption.WithAes("")).Should().Throw<ArgumentException>();
        JavaEncryption.None.Decrypt("as-is").Should().Be("as-is");
        JavaEncryption.WithAes(JavaSecret).Decrypt(EncryptedClientSecret).Should().Be(ClientSecret);
    }

    [Fact]
    public async Task Start_MovesTheJavaData_WithTheSecretInstalledForTheJavaService()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var client = await InsertClientAsync(_userId, EncryptedClientSecret, DateTime.UtcNow);
        await InsertValuesAsync(client, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback");
        await using var provider = BuildProvider(new() { ["SPRING_APPLICATION_ENCRYPTION_SECRET"] = JavaSecret });

        await RunAtStartAsync(provider);

        provider.GetServices<IHostedService>().OfType<JavaDataMigrationService>().Should().ContainSingle();
        await using (var sourceScope = provider.CreateAsyncScope())
        {
            (await sourceScope.ServiceProvider.GetRequiredService<IJavaDataSource>().ExistsAsync(Ct)).Should().BeTrue();
        }

        await using var scope = provider.CreateAsyncScope();
        var application = await scope.ServiceProvider.GetRequiredService<OpenIddictApplicationManager<OAuthApplication>>().FindByClientIdAsync(client, Ct);
        application.Should().NotBeNull();
        (await scope.ServiceProvider.GetRequiredService<OpenIddictApplicationManager<OAuthApplication>>()
            .ValidateClientSecretAsync(application!, ClientSecret, Ct)).Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Start_MovesNothing_WithoutTheJavaSecret_OrWhenSwitchedOff(bool switchedOff)
    {
        IdentityDatabase.SkipWithoutDatabase();
        var client = await InsertClientAsync(_userId, EncryptedClientSecret, DateTime.UtcNow);
        await InsertValuesAsync(client, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback");
        var log = new RecordingLogger();
        await using var provider = BuildProvider(switchedOff
            ? new() { ["identity:javaMigration:enabled"] = "false", ["SPRING_APPLICATION_ENCRYPTION_SECRET"] = JavaSecret }
            : [], services => services.AddSingleton<ILogger<JavaDataMigrator>>(log));

        await RunAtStartAsync(provider, log);

        await using var scope = provider.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<OpenIddictApplicationManager<OAuthApplication>>().FindByClientIdAsync(client, Ct))
            .Should().BeNull();
        if (switchedOff)
        {
            log.Entries.Should().BeEmpty();
        }
        else
        {
            log.Entries.Should().ContainSingle().Which.Should().Be((LogLevel.Error, "1 Java clients are not migrated: neither " +
                "identity:javaMigration:encryptionSecret nor SPRING_APPLICATION_ENCRYPTION_SECRET is set, so their secrets cannot be read; " +
                "the next start tries again"));
        }
    }

    /// <summary>A new installation has the Java tables the migration created, empty: without the secret nothing is logged above Debug.</summary>
    [Fact]
    public async Task Start_WithEmptyJavaTables_AndNoSecret_LogsNothingAboveDebug()
    {
        var log = new RecordingLogger();
        await using var provider = BuildProvider([], services => services
            .AddScoped<IJavaDataSource>(_ => new EmptyJavaTables())
            .AddSingleton<ILogger<JavaDataMigrator>>(log));

        await RunAtStartAsync(provider, log);

        log.Entries.Should().NotBeEmpty().And.OnlyContain(e => e.Level == LogLevel.Debug);
    }

    [Fact]
    public async Task Start_WhileAnotherNodeHoldsTheLock_MovesNothing()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var client = await InsertClientAsync(_userId, EncryptedClientSecret, DateTime.UtcNow);
        await InsertValuesAsync(client, "identity_client_redirect_uris", "redirect_uri", "https://app.example/callback");
        await using var provider = BuildProvider(new() { ["SPRING_APPLICATION_ENCRYPTION_SECRET"] = JavaSecret }, services => services
            .AddSingleton<IDistributedLockProvider>(new BusyLock()));

        var log = await RunAtStartAsync(provider);

        await using var scope = provider.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<OpenIddictApplicationManager<OAuthApplication>>().FindByClientIdAsync(client, Ct))
            .Should().BeNull();
        log.Entries.Select(l => l.Level).Should().Equal(LogLevel.Debug);
    }

    [Fact]
    public async Task Start_WithoutTheJavaTables_ReadsNothing()
    {
        var source = new AbsentJavaTables();
        await using var provider = BuildProvider(new() { ["SPRING_APPLICATION_ENCRYPTION_SECRET"] = JavaSecret }, services => services.AddScoped<IJavaDataSource>(_ => source));

        await RunAtStartAsync(provider);

        source.Asked.Should().BeTrue();
        source.Read.Should().BeFalse();
    }

    private static async Task<RecordingLogger> RunAtStartAsync(ServiceProvider provider, RecordingLogger? logger = null)
    {
        // Built on its own: the other hosted services would open the database as they are built.
        logger ??= new RecordingLogger();
        var service = ActivatorUtilities.CreateInstance<JavaDataMigrationService>(provider, (ILogger<JavaDataMigrationService>)logger);
        await service.StartAsync(Ct);
        await service.ExecuteTask!;

        return logger;
    }

    private sealed class RecordingLogger : ILogger<JavaDataMigrationService>, ILogger<JavaDataMigrator>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, formatter(state, exception)));
        }
    }

    private sealed class BusyLock : IDistributedLockProvider
    {
        public Task<IDistributedLockHandle> TryAcquireLockAsync(string resource, TimeSpan timeout = default, bool throwIfNotAcquired = true, CancellationToken cancellationToken = default)
        {
            return Task.FromException<IDistributedLockHandle>(new DistributedLockException(LockStatus.NotAcquired, resource, 0));
        }

        public Task<IDistributedLockHandle> TryAcquireFairLockAsync(string resource, TimeSpan timeout = default, bool throwIfNotAcquired = true, CancellationToken cancellationToken = default)
        {
            return Task.FromException<IDistributedLockHandle>(new DistributedLockException(LockStatus.NotAcquired, resource, 0));
        }
    }

    private static ServiceProvider BuildProvider(Dictionary<string, string?> settings, Action<IServiceCollection>? replace = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:default:name"] = "default",
                // Without the stand a database that is never reached: the services are only built.
                ["ConnectionStrings:default:connectionString"] = string.IsNullOrEmpty(IdentityDatabase.ConnectionString)
                    ? "Server=127.0.0.1;Port=1;Database=none"
                    : IdentityDatabase.ConnectionString,
                ["ConnectionStrings:default:providerName"] = IdentityDatabase.ProviderName
            })
            .AddInMemoryCollection(settings)
            .Build();

        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddLogging()
            .AddSingleton<EFLoggerFactory>()
            .AddSingleton<IDistributedLockProvider, InMemoryLockProvider>()
            .AddIdentityServices(configuration);
        replace?.Invoke(services);

        return services.BuildServiceProvider();
    }

    private sealed class FixedClock(DateTime now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(now);
    }

    /// <summary>A clock that throws a transient error once, at the given reading.</summary>
    private sealed class FailingClock(int failAt) : TimeProvider
    {
        private int _readings;

        public bool Failed { get; private set; }

        public override DateTimeOffset GetUtcNow()
        {
            if (Interlocked.Increment(ref _readings) == failAt)
            {
                Failed = true;

                throw new TimeoutException("A transient error after the creation.");
            }

            return base.GetUtcNow();
        }
    }

    /// <summary>A new installation after the migration that creates the Java tables: they are there, empty.</summary>
    private sealed class EmptyJavaTables : IJavaDataSource
    {
        public Task<bool> ExistsAsync(CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<IReadOnlyList<JavaClient>> ReadClientsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<JavaClient>>([]);

        public Task<IReadOnlyList<JavaConsent>> ReadConsentsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<JavaConsent>>([]);
    }

    /// <summary>A new installation: the Java tables were never created.</summary>
    private sealed class AbsentJavaTables : IJavaDataSource
    {
        public bool Asked { get; private set; }

        public bool Read { get; private set; }

        public Task<bool> ExistsAsync(CancellationToken cancellationToken)
        {
            Asked = true;

            return Task.FromResult(false);
        }

        public Task<IReadOnlyList<JavaClient>> ReadClientsAsync(CancellationToken cancellationToken)
        {
            Read = true;

            return Task.FromResult<IReadOnlyList<JavaClient>>([]);
        }

        public Task<IReadOnlyList<JavaConsent>> ReadConsentsAsync(CancellationToken cancellationToken)
        {
            Read = true;

            return Task.FromResult<IReadOnlyList<JavaConsent>>([]);
        }
    }

    private async Task<JavaMigrationResult> MigrateAsync(JavaEncryption encryption)
    {
        await using var scope = Provider.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<JavaDataMigrator>().MigrateAsync(encryption, Ct);
    }

    private static async Task<JavaMigrationResult> MigrateAsync(ServiceProvider provider, JavaEncryption encryption)
    {
        await using var scope = provider.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<JavaDataMigrator>().MigrateAsync(encryption, Ct);
    }

    private Task<string> InsertClientAsync(Guid createdBy, string secret, DateTime createdOn, bool isPublic = false, bool isEnabled = true, bool invalidated = false, int? tenantId = null)
    {
        return InsertClientAsync(createdBy.ToString(), secret, createdOn, isPublic, isEnabled, invalidated, tenantId);
    }

    private async Task<string> InsertClientAsync(string? createdBy, string secret, DateTime createdOn, bool isPublic = false, bool isEnabled = true, bool invalidated = false, int? tenantId = null)
    {
        var tenant = tenantId ?? _tenantId;
        var clientId = Guid.NewGuid().ToString();
        _clientIds.Add(clientId);
        var owner = createdBy;

        await using var context = await ContextAsync();
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO identity_clients (client_id, tenant_id, client_secret, name, description, logo, website_url, terms_url,
                policy_url, logout_redirect_uri, is_public, is_enabled, is_invalidated, created_on, created_by, version)
            VALUES ({clientId}, {tenant}, {secret}, 'Migrated client', 'Migrated description', 'data:image/png;base64,AAAA',
                'https://app.example', 'https://app.example/terms', 'https://app.example/policy', 'https://app.example/logout',
                {isPublic}, {isEnabled}, {invalidated}, {createdOn}, {owner}, 0)
            """, Ct);

        return clientId;
    }

    private async Task InsertValuesAsync(string clientId, string table, string column, params string[] values)
    {
        await using var context = await ContextAsync();
        foreach (var value in values)
        {
            FormattableString sql = (table, column) switch
            {
                ("identity_client_redirect_uris", "redirect_uri") => $"INSERT INTO identity_client_redirect_uris (client_id, redirect_uri) VALUES ({clientId}, {value})",
                ("identity_client_allowed_origins", "allowed_origin") => $"INSERT INTO identity_client_allowed_origins (client_id, allowed_origin) VALUES ({clientId}, {value})",
                ("identity_client_scopes", "scope_name") => $"INSERT INTO identity_client_scopes (client_id, scope_name) VALUES ({clientId}, {value})",
                ("identity_client_authentication_methods", "authentication_method") => $"INSERT INTO identity_client_authentication_methods (client_id, authentication_method) VALUES ({clientId}, {value})",
                _ => throw new ArgumentOutOfRangeException(nameof(table))
            };
            await context.Database.ExecuteSqlAsync(sql, Ct);
        }
    }

    private async Task InsertConsentAsync(string clientId, string principalId, DateTime modifiedAt, bool invalidated, params string[] scopes)
    {
        await using var context = await ContextAsync();
        await context.Database.ExecuteSqlAsync(
            $"INSERT INTO identity_consents (registered_client_id, principal_id, modified_at, is_invalidated) VALUES ({clientId}, {principalId}, {modifiedAt}, {invalidated})", Ct);
        foreach (var scope in scopes)
        {
            await context.Database.ExecuteSqlAsync(
                $"INSERT INTO identity_consent_scopes (registered_client_id, principal_id, scopes) VALUES ({clientId}, {principalId}, {scope})", Ct);
        }
    }

    private async Task<IdentityDbContext> ContextAsync()
    {
        return await Provider.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync(Ct);
    }

    private static async Task<List<OAuthAuthorization>> ListAsync(IAsyncEnumerable<OAuthAuthorization> source)
    {
        var list = new List<OAuthAuthorization>();
        await foreach (var item in source)
        {
            list.Add(item);
        }

        return list;
    }
}
