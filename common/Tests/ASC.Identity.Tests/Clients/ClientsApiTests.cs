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

namespace ASC.Identity.Tests.Clients;

/// <summary>
/// The client operations of the application API over HTTP, with the service's own registration and controller,
/// on the database of a stand (<see cref="IdentityDatabase"/>; skipped without it). The service runs on Kestrel behind a copy
/// of the host's authorization set-up, not on BaseStartup. One test deletes every client of the stand's first
/// portal, so the stand must hold no clients worth keeping. The clients are in the database here and in the DynamoDB
/// table in <see cref="ClientsApiDynamoDbTests"/>, which runs every test of this class again.
/// </summary>
[Collection(IdentityDatabase.Collection)]
public partial class ClientsApiTests : IAsyncLifetime
{
    private protected const string Clients = "api/2.0/oauth2/clients";

    private readonly List<WebApplication> _apps = [];
    private readonly List<Guid> _users = [];

    // Clients a test put in the table by hand, whose creator is none of the users above.
    private protected readonly List<string> _foreignClientIds = [];
    private readonly List<int> _ownPortals = [];
    private protected readonly string _scope = $"t{Guid.NewGuid():N}"[..12] + ":read";
    private readonly string _secondScope = $"t{Guid.NewGuid():N}"[..12] + ":write";
    private HttpClient _client = null!;
    private int _tenantId;
    private List<string>? _keysBefore;

    /// <summary>The settings that choose where the clients are kept.</summary>
    protected virtual Dictionary<string, string?> StoreSettings => [];

    protected virtual bool StoresAvailable => !string.IsNullOrEmpty(IdentityDatabase.ConnectionString);

    public async ValueTask InitializeAsync()
    {
        if (!StoresAvailable)
        {
            return;
        }

        await PrepareStoreAsync();
        _client = await StartAsync([]);

        await using var scope = _apps[0].Services.CreateAsyncScope();
        await using var context = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync();
        _tenantId = await context.Set<DbTenant>().Where(t => t.Id > 0).OrderBy(t => t.Id).Select(t => t.Id).FirstAsync();

        var scopes = scope.ServiceProvider.GetRequiredService<IOpenIddictScopeManager>();
        foreach (var name in new[] { _scope, _secondScope })
        {
            var entity = new OAuthScope { Group = name.Split(':')[0], Type = name.Split(':')[1] };
            await scopes.PopulateAsync(entity, new OpenIddictScopeDescriptor { Name = name });
            await scopes.CreateAsync(entity);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_apps.Count > 0)
        {
            await using var scope = _apps[0].Services.CreateAsyncScope();
            await using var context = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync();
            var directory = scope.ServiceProvider.GetRequiredService<IClientDirectory>();
            foreach (var user in _users)
            {
                var ids = await directory.IdsAsync(_tenantId, user);
                await context.DeleteApplicationTokensAsync(ids);
                await context.DeleteApplicationAuthorizationsAsync(ids);
                await directory.DeleteAsync(_tenantId, ids);
            }

            foreach (var portal in _ownPortals)
            {
                var ids = await directory.IdsAsync(portal, null);
                await context.DeleteApplicationTokensAsync(ids);
                await context.DeleteApplicationAuthorizationsAsync(ids);
                await directory.DeleteAsync(portal, ids);
                await context.DeleteTenantAuthorizationsAsync(portal);
            }

            await context.Set<DbTenant>().Where(t => _ownPortals.Contains(t.Id)).ExecuteDeleteAsync();

            string[] foreign = [.. _foreignClientIds];
            await context.DeleteApplicationTokensAsync(foreign);
            await context.DeleteApplicationAuthorizationsAsync(foreign);

            var scopes = scope.ServiceProvider.GetRequiredService<IOpenIddictScopeManager>();
            foreach (var name in new[] { _scope, _secondScope })
            {
                var entity = await scopes.FindByNameAsync(name);
                if (entity is not null)
                {
                    await scopes.DeleteAsync(entity);
                }
            }

            if (_keysBefore is not null)
            {
                await context.Keys.Where(k => !_keysBefore.Contains(k.Id)).ExecuteDeleteAsync();
            }
        }

        _client?.Dispose();
        foreach (var app in _apps)
        {
            await app.DisposeAsync();
        }

        await DisposeStoreAsync();
        GC.SuppressFinalize(this);
    }

    protected virtual void SkipWithoutStores()
    {
        IdentityDatabase.SkipWithoutDatabase();
    }

    protected virtual ValueTask PrepareStoreAsync()
    {
        return ValueTask.CompletedTask;
    }

    protected virtual ValueTask DisposeStoreAsync()
    {
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Removes the client from the store without the service, as another region's delete reaches this one, and answers its
    /// application id; the grants of that id are removed when the test ends.
    /// </summary>
    private protected virtual async Task<string> RemoveBehindTheServiceAsync(string clientId)
    {
        await using var scope = _apps[0].Services.CreateAsyncScope();
        var applicationId = (await scope.ServiceProvider.GetRequiredService<IClientDirectory>().FindAsync(_tenantId, clientId))!.Id!;
        await using var context = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync();
        await context.Applications.Where(a => a.Id == applicationId).ExecuteDeleteAsync();
        _foreignClientIds.Add(applicationId);

        return applicationId;
    }

    /// <summary>
    /// Asserts how the store keeps the secret: OpenIddict's PBKDF2 hash for the check, whose first byte names the format,
    /// and apart from it the copy the API shows, encrypted with the instance key.
    /// </summary>
    private protected virtual void StoredSecretShouldBe(OAuthApplication application, string secret)
    {
        Convert.FromBase64String(application.ClientSecret!)[0].Should().Be(0x01);
        application.ClientSecret.Should().NotBe(application.EncryptedSecret);
        application.EncryptedSecret.Should().NotContain(secret);
    }

    /// <summary>Replaces the stored copy of the secret the API shows without the service, as a restore leaves it; null removes it.</summary>
    private protected virtual async Task SetStoredSecretBehindTheServiceAsync(string clientId, string? value)
    {
        await using var scope = _apps[0].Services.CreateAsyncScope();
        await using var context = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken);
        (await context.Applications.Where(a => a.ClientId == clientId)
            .ExecuteUpdateAsync(a => a.SetProperty(x => x.EncryptedSecret, value), TestContext.Current.CancellationToken))
            .Should().Be(1);
    }

    /// <summary>Services the store needs that the host would give it; every node of a test shares them.</summary>
    protected virtual void AddStoreServices(IServiceCollection services)
    {
    }

    [Fact]
    public async Task Create_AnswersTheStoredClient_AndGetAndInfoReadItBack()
    {
        SkipWithoutStores();
        var user = NewUser();

        using var response = await Send(HttpMethod.Post, Clients, user, body: Body());
        var created = await Json(response);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        Guid.TryParse(created.GetProperty("client_id").GetString(), out _).Should().BeTrue();
        created.GetProperty("client_secret").GetString().Should().MatchRegex("^[A-Za-z0-9]{36}$");
        created.GetProperty("name").GetString().Should().Be("Test client");
        created.GetProperty("description").GetString().Should().Be("A client of the tests");
        created.GetProperty("website_url").GetString().Should().Be("https://app.example.com");
        created.GetProperty("terms_url").GetString().Should().Be("https://app.example.com/terms");
        created.GetProperty("policy_url").GetString().Should().Be("https://app.example.com/privacy");
        created.GetProperty("tenant").GetInt32().Should().Be(_tenantId);
        created.GetProperty("enabled").GetBoolean().Should().BeTrue();
        created.GetProperty("is_public").GetBoolean().Should().BeTrue();
        created.GetProperty("created_by").GetString().Should().Be(user.ToString());
        created.GetProperty("modified_by").GetString().Should().Be(user.ToString());
        created.GetProperty("created_on").GetString().Should().EndWith("Z");
        Strings(created, "redirect_uris").Should().Equal("https://app.example.com/callback");
        Strings(created, "allowed_origins").Should().Equal("https://app.example.com");
        Strings(created, "logout_redirect_uris").Should().Equal("https://app.example.com/logout");
        Strings(created, "scopes").Should().Equal(_scope);
        Strings(created, "authentication_methods").Should().Equal("client_secret_post", "none");

        var id = created.GetProperty("client_id").GetString()!;
        using var getResponse = await Send(HttpMethod.Get, $"{Clients}/{id}", user);
        var read = await Json(getResponse);
        using var infoResponse = await Send(HttpMethod.Get, $"{Clients}/{id}/info", user);
        var info = await Json(infoResponse);

        getResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        read.GetProperty("client_secret").GetString().Should().Be(created.GetProperty("client_secret").GetString());
        Strings(read, "redirect_uris").Should().Equal("https://app.example.com/callback");
        infoResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        info.GetProperty("client_id").GetString().Should().Be(id);
        Strings(info, "scopes").Should().Equal(_scope);
        info.TryGetProperty("client_secret", out _).Should().BeFalse();
        info.TryGetProperty("redirect_uris", out _).Should().BeFalse();
        info.TryGetProperty("allowed_origins", out _).Should().BeFalse();
    }

    [Fact]
    public async Task Secret_IsStoredAsAHashOpenIddictChecks_AndRegenerationReplacesIt()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, secret) = await CreateAsync(user);

        using var response = await Send(HttpMethod.Patch, $"{Clients}/{id}/regenerate", user);
        var regenerated = await Json(response);
        var newSecret = regenerated.GetProperty("client_secret").GetString()!;

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        regenerated.EnumerateObject().Select(p => p.Name).Should().Equal("client_secret");
        newSecret.Should().MatchRegex("^[A-Za-z0-9]{36}$").And.NotBe(secret);

        await using var scope = _apps[0].Services.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var application = (OAuthApplication)(await manager.FindByClientIdAsync(id, TestContext.Current.CancellationToken))!;

        application.ClientSecret.Should().NotBe(newSecret);
        StoredSecretShouldBe(application, newSecret);
        (await manager.ValidateClientSecretAsync(application, newSecret, TestContext.Current.CancellationToken)).Should().BeTrue();
        (await manager.ValidateClientSecretAsync(application, secret, TestContext.Current.CancellationToken)).Should().BeFalse();

        using var getResponse = await Send(HttpMethod.Get, $"{Clients}/{id}", user);
        (await Json(getResponse)).GetProperty("client_secret").GetString().Should().Be(newSecret);
    }

    /// <summary>A restore that could not convert the API copy of the secret leaves it empty; the client is still listed.</summary>
    [Fact]
    public async Task Client_WithoutTheApiCopyOfItsSecret_IsShownWithoutASecret()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, _) = await CreateAsync(user);
        await SetStoredSecretBehindTheServiceAsync(id, null);

        using var response = await Send(HttpMethod.Get, $"{Clients}/{id}", user);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(response)).TryGetProperty("client_secret", out _).Should().BeFalse();
    }

    [Fact]
    public async Task Update_ChangesTheMutableSettings_AndLeavesTheRest()
    {
        SkipWithoutStores();
        var user = NewUser();
        var admin = NewUser();
        var (id, secret) = await CreateAsync(user);

        var update = ClientValidatorTests.Update();
        update.Scopes = [_scope, _secondScope];
        using var response = await Send(HttpMethod.Put, $"{Clients}/{id}", admin, isAdmin: true, body: update);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().BeEmpty();

        using var getResponse = await Send(HttpMethod.Get, $"{Clients}/{id}", user);
        var read = await Json(getResponse);

        read.GetProperty("name").GetString().Should().Be("Renamed client");
        read.GetProperty("description").GetString().Should().Be("Changed");
        Strings(read, "redirect_uris").Should().Equal("https://app.example.com/callback2");
        Strings(read, "allowed_origins").Should().Equal("https://app2.example.com");
        Strings(read, "scopes").Should().BeEquivalentTo(_scope, _secondScope);
        Strings(read, "authentication_methods").Should().Equal("client_secret_post");
        read.GetProperty("modified_by").GetString().Should().Be(admin.ToString());
        read.GetProperty("created_by").GetString().Should().Be(user.ToString());
        read.GetProperty("client_secret").GetString().Should().Be(secret);
        read.GetProperty("website_url").GetString().Should().Be("https://app.example.com");
        Strings(read, "logout_redirect_uris").Should().Equal("https://app.example.com/logout");
    }

    [Fact]
    public async Task Activation_DisablesAndEnables_AndNeedsAStatus()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, _) = await CreateAsync(user);

        using var disabled = await Send(HttpMethod.Patch, $"{Clients}/{id}/activation", user, body: new ChangeClientActivationRequestDto { Status = false });
        using var afterDisable = await Send(HttpMethod.Get, $"{Clients}/{id}", user);
        var enabledAfterDisable = (await Json(afterDisable)).GetProperty("enabled").GetBoolean();
        using var enabled = await Send(HttpMethod.Patch, $"{Clients}/{id}/activation", user, body: new ChangeClientActivationRequestDto { Status = true });
        using var afterEnable = await Send(HttpMethod.Get, $"{Clients}/{id}", user);
        using var missing = await Send(HttpMethod.Patch, $"{Clients}/{id}/activation", user, body: new ChangeClientActivationRequestDto());
        var problem = await Json(missing);

        disabled.StatusCode.Should().Be(HttpStatusCode.OK);
        enabledAfterDisable.Should().BeFalse();
        enabled.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(afterEnable)).GetProperty("enabled").GetBoolean().Should().BeTrue();
        missing.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        problem.GetProperty("errors")[0].GetProperty("field").GetString().Should().Be("status");
        problem.GetProperty("errors")[0].GetProperty("message").GetString().Should().Be("activation status must not be null");
    }

    [Fact]
    public async Task Delete_RemovesTheClient_AndASecondDeleteIs404()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, _) = await CreateAsync(user);

        using var deleted = await Send(HttpMethod.Delete, $"{Clients}/{id}", user);
        using var read = await Send(HttpMethod.Get, $"{Clients}/{id}", user);
        using var again = await Send(HttpMethod.Delete, $"{Clients}/{id}", user);

        deleted.StatusCode.Should().Be(HttpStatusCode.OK);
        read.StatusCode.Should().Be(HttpStatusCode.NotFound);
        again.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AnotherUsersClient_Is404ForAUser_ReachedByAnAdmin_AndClosedToAGuest()
    {
        SkipWithoutStores();
        var owner = NewUser();
        var other = NewUser();
        var (id, _) = await CreateAsync(owner);

        var calls = new (HttpMethod Method, string Path, object? Body)[]
        {
            (HttpMethod.Get, $"{Clients}/{id}", null),
            (HttpMethod.Get, $"{Clients}/{id}/info", null),
            (HttpMethod.Put, $"{Clients}/{id}", Update()),
            (HttpMethod.Patch, $"{Clients}/{id}/regenerate", null),
            (HttpMethod.Patch, $"{Clients}/{id}/activation", new ChangeClientActivationRequestDto { Status = false }),
            (HttpMethod.Delete, $"{Clients}/{id}", null)
        };

        foreach (var (method, path, body) in calls)
        {
            using var asOther = await Send(method, path, other, body: body);
            using var asGuest = await Send(method, path, owner, isGuest: true, body: body);
            using var unsigned = await Send(method, path, null, body: body);

            asOther.StatusCode.Should().Be(HttpStatusCode.NotFound, $"{method} {path} as another user");
            asGuest.StatusCode.Should().Be(HttpStatusCode.Forbidden, $"{method} {path} as a guest");
            unsigned.StatusCode.Should().Be(HttpStatusCode.Forbidden, $"{method} {path} without a signature");
        }

        using var problemResponse = await Send(HttpMethod.Get, $"{Clients}/{id}", other);
        var problem = await Json(problemResponse);
        using var asAdmin = await Send(HttpMethod.Get, $"{Clients}/{id}", other, isAdmin: true);
        using var unknown = await Send(HttpMethod.Get, $"{Clients}/{Guid.NewGuid()}", other, isAdmin: true);
        using var guestCreate = await Send(HttpMethod.Post, Clients, owner, isGuest: true, body: Body());

        problemResponse.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        problem.GetProperty("status").GetInt32().Should().Be(404);
        problem.GetProperty("title").GetString().Should().Be("Not Found");
        problem.GetProperty("instance").GetString().Should().Be($"/{Clients}/{id}");
        problem.GetProperty("detail").GetString().Should().Be($"Client with id {id} for tenant {_tenantId} and user user@example.com was not found");
        asAdmin.StatusCode.Should().Be(HttpStatusCode.OK);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        guestCreate.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task InvalidBody_UnknownScope_AndUrlWithoutScheme_Answer400()
    {
        SkipWithoutStores();
        var user = NewUser();

        var shortName = Body();
        shortName.Name = "ab";
        var unknownScope = Body();
        unknownScope.Scopes = [_scope, "nope:read"];
        var noScheme = Body();
        noScheme.WebsiteUrl = "app.example.com";

        using var invalid = await Send(HttpMethod.Post, Clients, user, body: shortName);
        var invalidProblem = await Json(invalid);
        using var scope = await Send(HttpMethod.Post, Clients, user, body: unknownScope);
        var scopeProblem = await Json(scope);
        using var scheme = await Send(HttpMethod.Post, Clients, user, body: noScheme);
        var schemeProblem = await Json(scheme);
        using var empty = await Send(HttpMethod.Post, Clients, user);

        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        invalidProblem.GetProperty("detail").GetString().Should().Be("Validation failed");
        invalidProblem.GetProperty("errors").GetArrayLength().Should().Be(1);
        invalidProblem.GetProperty("errors")[0].GetProperty("field").GetString().Should().Be("name");
        invalidProblem.GetProperty("errors")[0].GetProperty("code").GetString().Should().Be("ErrorName");
        scope.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        scopeProblem.GetProperty("errors")[0].GetProperty("code").GetString().Should().Be("ErrorInvalidScope");
        scopeProblem.GetProperty("errors")[0].GetProperty("message").GetString().Should().Be("Invalid scopes: nope:read");
        scheme.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        schemeProblem.GetProperty("detail").GetString().Should().Be("Validation failed");
        schemeProblem.GetProperty("errors").GetArrayLength().Should().Be(1);
        schemeProblem.GetProperty("errors")[0].GetProperty("field").GetString().Should().Be("website_url");
        schemeProblem.GetProperty("errors")[0].GetProperty("code").GetString().Should().Be("ErrorWrongURL");
        schemeProblem.GetProperty("errors")[0].GetProperty("message").GetString().Should().Be("website url is expected to be passed as a valid url");
        empty.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task UserLimit_RefusesTheClientAfterTheLast_WithTodaysText()
    {
        SkipWithoutStores();
        using var limited = await StartAsync(new() { ["identity:limits:clientsPerUser"] = "2" });
        var user = NewUser();

        await CreateAsync(user, limited);
        await CreateAsync(user, limited);
        using var third = await Send(HttpMethod.Post, Clients, user, body: Body(), client: limited);
        using var otherUser = await Send(HttpMethod.Post, Clients, NewUser(), body: Body(), client: limited);

        third.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(third)).GetProperty("detail").GetString().Should().Be("User has reached the maximum allowed number of clients");
        otherUser.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task TenantLimit_RefusesAnyMember_WithTodaysText()
    {
        SkipWithoutStores();
        await CreateAsync(NewUser());
        using var limited = await StartAsync(new() { ["identity:limits:clientsPerTenant"] = "1" });

        using var response = await Send(HttpMethod.Post, Clients, NewUser(), body: Body(), client: limited);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(response)).GetProperty("detail").GetString().Should().Be("Tenant has reached the maximum allowed number of clients");
    }

    [Fact]
    public async Task DeleteUserClients_DeletesTheCallersOwn_AlsoForAnAdmin()
    {
        SkipWithoutStores();
        var admin = NewUser();
        var user = NewUser();
        var (adminClient, _) = await CreateAsync(admin, isAdmin: true);
        var (userClient, _) = await CreateAsync(user);

        using var deleted = await Send(HttpMethod.Delete, Clients, admin, isAdmin: true);
        using var again = await Send(HttpMethod.Delete, Clients, admin, isAdmin: true);
        using var own = await Send(HttpMethod.Get, $"{Clients}/{adminClient}", admin, isAdmin: true);
        using var others = await Send(HttpMethod.Get, $"{Clients}/{userClient}", user);

        deleted.StatusCode.Should().Be(HttpStatusCode.OK);
        again.StatusCode.Should().Be(HttpStatusCode.OK);
        own.StatusCode.Should().Be(HttpStatusCode.NotFound);
        others.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task DeleteUserClients_AlsoDeletesTheConsentsTheCallerGave_AndNoOtherMembers()
    {
        SkipWithoutStores();
        var owner = NewUser();
        var member = NewUser();
        var other = NewUser();
        var moment = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        var (ownersClient, _) = await CreateAsync(owner);
        await ConsentAsync(member, ownersClient, moment, _scope);
        await ConsentAsync(other, ownersClient, moment, _scope);

        using var deleted = await Send(HttpMethod.Delete, Clients, member);
        using var mine = await Send(HttpMethod.Get, $"{Clients}/consents?limit=50", member);
        using var theirs = await Send(HttpMethod.Get, $"{Clients}/consents?limit=50", other);
        using var client = await Send(HttpMethod.Get, $"{Clients}/{ownersClient}", owner);

        deleted.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(mine)).GetProperty("data").EnumerateArray().Should().BeEmpty();
        (await Json(theirs)).GetProperty("data").EnumerateArray().Select(c => c.GetProperty("registered_client_id").GetString()).Should().Equal(ownersClient);
        client.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>The consents hold their client by id with no foreign key, so the bulk delete removes them itself.</summary>
    [Fact]
    public async Task DeleteUserClients_DeletesTheConsentsOthersGaveThoseClients()
    {
        SkipWithoutStores();
        var owner = NewUser();
        var member = NewUser();
        var moment = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        var (ownersClient, _) = await CreateAsync(owner);
        await ConsentAsync(member, ownersClient, moment, _scope);
        await using var scope = _apps[0].Services.CreateAsyncScope();
        await using var context = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken);
        var directory = scope.ServiceProvider.GetRequiredService<IClientDirectory>();
        var applicationId = (await directory.FindAsync(_tenantId, ownersClient))!.Id;

        using var deleted = await Send(HttpMethod.Delete, Clients, owner);

        deleted.StatusCode.Should().Be(HttpStatusCode.OK);
        (await directory.FindAsync(_tenantId, ownersClient)).Should().BeNull();
        (await context.Authorizations.AnyAsync(a => a.ApplicationId == applicationId, TestContext.Current.CancellationToken)).Should().BeFalse();
    }

    [Fact]
    public async Task DeleteTenantClients_IsForAdmins_AndDeletesEveryClientOfThePortal()
    {
        SkipWithoutStores();
        await UseOwnPortalAsync();
        var user = NewUser();
        var (id, _) = await CreateAsync(user);

        using var asUser = await Send(HttpMethod.Delete, $"{Clients}/tenant", user);
        using var stillThere = await Send(HttpMethod.Get, $"{Clients}/{id}", user);
        using var asAdmin = await Send(HttpMethod.Delete, $"{Clients}/tenant", NewUser(), isAdmin: true);
        using var gone = await Send(HttpMethod.Get, $"{Clients}/{id}", user);
        using var again = await Send(HttpMethod.Delete, $"{Clients}/tenant", NewUser(), isAdmin: true);

        asUser.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        stillThere.StatusCode.Should().Be(HttpStatusCode.OK);
        asAdmin.StatusCode.Should().Be(HttpStatusCode.OK);
        gone.StatusCode.Should().Be(HttpStatusCode.NotFound);
        again.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>As the Java service: the grants of the portal's users go too, also those to another portal's client.</summary>
    [Fact]
    public async Task DeleteTenantClients_AlsoDeletesWhatThePortalsUsersGrantedOtherPortals_AndNothingOfOtherPortals()
    {
        SkipWithoutStores();
        var otherTenant = await UseOwnPortalAsync();
        await using var scope = _apps[0].Services.CreateAsyncScope();
        await using var context = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken);

        var otherPortalsClient = Guid.NewGuid().ToString();
        var user = NewUser();
        var mine = Grant(_tenantId, user, otherPortalsClient);
        var theirs = Grant(otherTenant, Guid.NewGuid(), otherPortalsClient);
        context.Authorizations.AddRange(mine, theirs);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        try
        {
            using var deleted = await Send(HttpMethod.Delete, $"{Clients}/tenant", NewUser(), isAdmin: true);

            deleted.StatusCode.Should().Be(HttpStatusCode.OK);
            var left = await context.Authorizations.Where(a => a.Id == mine.Id || a.Id == theirs.Id).Select(a => a.Id).ToListAsync(TestContext.Current.CancellationToken);
            left.Should().Equal(theirs.Id);
        }
        finally
        {
            // The other portal is a real one of the database: its row goes whatever the assertions did.
            await context.Authorizations.Where(a => a.Id == mine.Id || a.Id == theirs.Id).ExecuteDeleteAsync(TestContext.Current.CancellationToken);
        }
    }

    /// <summary>
    /// Moves the test to a portal of its own, removed after it: a delete of the whole portal then meets only what the test
    /// made. Returns the database's first portal, which is another portal from then on.
    /// </summary>
    private async Task<int> UseOwnPortalAsync()
    {
        await using var scope = _apps[0].Services.CreateAsyncScope();
        await using var context = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken);
        var portal = new DbTenant
        {
            Name = "identity tests",
            Alias = "idtests" + Guid.NewGuid().ToString("N")[..16],
            CreationDateTime = DateTime.UtcNow,
            LastModified = DateTime.UtcNow
        };
        context.Add(portal);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        _ownPortals.Add(portal.Id);

        var first = _tenantId;
        _tenantId = portal.Id;

        return first;
    }

    private async Task<int> PermanentConsentsAsync(string clientId, Guid user)
    {
        await using var scope = _apps[0].Services.CreateAsyncScope();
        var application = (OAuthApplication)(await scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>().FindByClientIdAsync(clientId))!;
        await using var context = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken);

        return await context.Authorizations.CountAsync(a => a.ApplicationId == application.Id && a.Subject == user.ToString()
            && a.Type == OpenIddictConstants.AuthorizationTypes.Permanent, TestContext.Current.CancellationToken);
    }

    private static OAuthAuthorization Grant(int tenantId, Guid user, string applicationId)
    {
        var moment = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

        return new OAuthAuthorization
        {
            Id = Guid.NewGuid().ToString(),
            ApplicationId = applicationId,
            Subject = user.ToString(),
            Type = OpenIddictConstants.AuthorizationTypes.Permanent,
            Status = OpenIddictConstants.Statuses.Valid,
            CreationDate = moment,
            ModifiedOn = moment,
            TenantId = tenantId,
            Scopes = "[\"files:read\"]"
        };
    }

    private CreateClientRequestDto Body()
    {
        var body = ClientValidatorTests.Create();
        body.Scopes = [_scope];

        return body;
    }

    private UpdateClientRequestDto Update()
    {
        var body = ClientValidatorTests.Update();
        body.Scopes = [_scope];

        return body;
    }

    private protected Guid NewUser()
    {
        var user = Guid.NewGuid();
        _users.Add(user);

        return user;
    }

    private protected async Task<(string Id, string Secret)> CreateAsync(Guid user, HttpClient? client = null, bool isAdmin = false)
    {
        using var response = await Send(HttpMethod.Post, Clients, user, isAdmin: isAdmin, body: Body(), client: client);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await Json(response);

        return (created.GetProperty("client_id").GetString()!, created.GetProperty("client_secret").GetString()!);
    }

    private protected async Task<HttpResponseMessage> Send(HttpMethod method, string path, Guid? user, bool isAdmin = false, bool isGuest = false, object? body = null, HttpClient? client = null)
    {
        using var request = new HttpRequestMessage(method, path);

        if (user is not null)
        {
            request.Headers.Add("x-signature", SignatureTokens.Create(SignatureTokens.Claims(isAdmin, isGuest, userId: user, tenantId: _tenantId)));
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType());
        }
        else if (method == HttpMethod.Post)
        {
            request.Content = new StringContent("", System.Text.Encoding.UTF8, "application/json");
        }

        return await (client ?? _client).SendAsync(request, TestContext.Current.CancellationToken);
    }

    private protected static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        return json.RootElement.Clone();
    }

    private static List<string?> Strings(JsonElement element, string property)
    {
        return [.. element.GetProperty(property).EnumerateArray().Select(e => e.GetString())];
    }

    private async Task<HttpClient> StartAsync(Dictionary<string, string?> settings)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:default:name"] = "default",
            ["ConnectionStrings:default:connectionString"] = IdentityDatabase.ConnectionString,
            ["ConnectionStrings:default:providerName"] = IdentityDatabase.ProviderName,
            ["core:machinekey"] = SignatureTokens.MachineKey,
            ["identity:limits:clientsPerTenant"] = "10000"
        });
        builder.Configuration.AddInMemoryCollection(StoreSettings);
        builder.Configuration.AddInMemoryCollection(settings);

        builder.Services.AddSingleton<EFLoggerFactory>();
        builder.Services.AddAuthentication();
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton<IClientAudit>(_audit);
        builder.Services.AddSingleton<IDistributedLockProvider, InMemoryLockProvider>();
        // The service's BaseStartup registers both: RemovedClientCleaner keeps its marks in the memory one, ConsentState its
        // requests in the distributed level of the default one, here as without Redis.
        builder.Services.AddFusionCache("memory");
        builder.Services.AddHybridCache(null);
        AddStoreServices(builder.Services);
        builder.Services.AddIdentityServices(builder.Configuration);
        // A pass would remove the dated rows other tests of the collection keep.
        builder.Services.Remove(builder.Services.Single(s => s.ImplementationType == typeof(GrantPruningService)));
        // A start would move the Java rows JavaDataMigratorTests writes into the stand's tables.
        builder.Services.Remove(builder.Services.Single(s => s.ImplementationType == typeof(JavaDataMigrationService)));
        builder.Services
            .AddMvcCore(options => options.Filters.Add(new AuthorizeFilter(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())))
            .AddApplicationPart(typeof(ClientsController).Assembly);

        var app = builder.Build();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        _apps.Add(app);

        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();

        return new HttpClient { BaseAddress = new Uri(address) };
    }
}
