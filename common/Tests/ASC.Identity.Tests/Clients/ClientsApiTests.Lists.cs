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

/// <summary>Lists, consents, the scope catalogue and the public client information.</summary>
public partial class ClientsApiTests
{
    private const string Scopes = "api/2.0/oauth2/scopes";

    /// <summary>A secret this instance cannot decrypt hides that secret only: the list still shows every client.</summary>
    [Fact]
    public async Task List_WithAClientWhoseSecretCannotBeRead_ShowsItWithoutTheSecret_AndTheOthersAsUsual()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (unreadable, _) = await CreateAsync(user);
        var (readable, secret) = await CreateAsync(user);
        await SetStoredSecretBehindTheServiceAsync(unreadable, "not a secret of this instance");

        using var response = await Send(HttpMethod.Get, $"{Clients}?limit=10", user);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var secrets = (await Json(response)).GetProperty("data").EnumerateArray()
            .ToDictionary(c => c.GetProperty("client_id").GetString()!, c => c.TryGetProperty("client_secret", out var value) ? value.GetString() : null);
        secrets.Should().Equal(new Dictionary<string, string?> { [readable] = secret, [unreadable] = null });
    }

    [Theory]
    [InlineData("")]
    [InlineData("/info")]
    public async Task List_PagesByKeyset_NewestFirst_InTheOrderTheyWereMade(string list)
    {
        SkipWithoutStores();
        var user = NewUser();
        var created = new List<string>();
        for (var i = 0; i < 5; i++)
        {
            created.Add((await CreateAsync(user)).Id);
        }

        var seen = new List<(string Id, string CreatedOn)>();
        var query = "limit=2";
        var pages = 0;
        while (true)
        {
            using var response = await Send(HttpMethod.Get, $"{Clients}{list}?{query}", user);
            var page = await Json(response);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            page.GetProperty("limit").GetInt32().Should().Be(2);
            seen.AddRange(page.GetProperty("data").EnumerateArray().Select(c => (c.GetProperty("client_id").GetString()!, c.GetProperty("created_on").GetString()!)));
            pages++;

            if (page.GetProperty("last_client_id").ValueKind == JsonValueKind.Null)
            {
                page.GetProperty("last_created_on").ValueKind.Should().Be(JsonValueKind.Null);
                break;
            }

            page.GetProperty("data").GetArrayLength().Should().Be(2);
            page.GetProperty("last_client_id").GetString().Should().Be(seen[^1].Id);
            page.GetProperty("last_created_on").GetString().Should().Be(seen[^1].CreatedOn);
            query = $"limit=2&last_client_id={seen[^1].Id}&last_created_on={Uri.EscapeDataString(seen[^1].CreatedOn)}";
        }

        pages.Should().Be(3);
        // made within a second or so: the Java service orders them by microseconds, not by their ids
        seen.Select(c => c.Id).Should().Equal(Enumerable.Reverse(created));
        seen.Should().Contain(c => DateTimeOffset.Parse(c.CreatedOn, CultureInfo.InvariantCulture).Ticks % TimeSpan.TicksPerSecond != 0);
    }

    [Fact]
    public async Task Lists_ShowAUserTheirOwn_AnAdminThePortal_AndOnlyTheFullOneCarriesSecrets()
    {
        SkipWithoutStores();
        var owner = NewUser();
        var other = NewUser();
        var (id, secret) = await CreateAsync(owner);

        using var fullResponse = await Send(HttpMethod.Get, Clients, owner);
        var full = await Json(fullResponse);
        using var infoResponse = await Send(HttpMethod.Get, $"{Clients}/info?limit=50", owner);
        var info = await Json(infoResponse);
        using var asOther = await Send(HttpMethod.Get, $"{Clients}?limit=50", other);
        using var asAdmin = await Send(HttpMethod.Get, $"{Clients}?limit=50", other, isAdmin: true);
        using var asGuest = await Send(HttpMethod.Get, Clients, owner, isGuest: true);
        using var infoAsGuest = await Send(HttpMethod.Get, $"{Clients}/info?limit=50", owner, isGuest: true);
        using var unsigned = await Send(HttpMethod.Get, Clients, null);

        full.GetProperty("limit").GetInt32().Should().Be(30);
        var entry = full.GetProperty("data").EnumerateArray().Should().ContainSingle().Subject;
        entry.GetProperty("client_id").GetString().Should().Be(id);
        entry.GetProperty("client_secret").GetString().Should().Be(secret);
        Strings(entry, "scopes").Should().Equal(_scope);
        var infoEntry = info.GetProperty("data").EnumerateArray().Should().ContainSingle().Subject;
        infoEntry.GetProperty("client_id").GetString().Should().Be(id);
        infoEntry.GetProperty("name").GetString().Should().Be("Test client");
        infoEntry.TryGetProperty("client_secret", out _).Should().BeFalse();
        infoEntry.TryGetProperty("redirect_uris", out _).Should().BeFalse();
        (await Json(asOther)).GetProperty("data").GetArrayLength().Should().Be(0);
        (await Json(asAdmin)).GetProperty("data").EnumerateArray().Select(c => c.GetProperty("client_id").GetString()).Should().Contain(id);
        asGuest.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        infoAsGuest.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        unsigned.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("", HttpStatusCode.OK, null, null)]
    [InlineData("/info", HttpStatusCode.BadRequest, "Required request parameter 'limit' for method parameter type int is not present", null)]
    [InlineData("/consents", HttpStatusCode.BadRequest, "Required request parameter 'limit' for method parameter type int is not present", null)]
    [InlineData("?limit=0", HttpStatusCode.BadRequest, "Validation failed", "limit must be at least 1")]
    [InlineData("/info?limit=51", HttpStatusCode.BadRequest, "Validation failed", "limit must be at most 50")]
    [InlineData("/consents?limit=51", HttpStatusCode.BadRequest, "Validation failed", "limit must be at most 50")]
    [InlineData("?limit=many", HttpStatusCode.BadRequest, "Invalid value for parameter 'limit'", null)]
    [InlineData("?last_created_on=yesterday", HttpStatusCode.BadRequest, "Invalid value for parameter 'last_created_on'", null)]
    [InlineData("/consents?limit=1&last_modified_on=yesterday", HttpStatusCode.BadRequest, "Invalid value for parameter 'last_modified_on'", null)]
    [InlineData("/info?limit=50", HttpStatusCode.OK, null, null)]
    [InlineData("/consents?limit=1", HttpStatusCode.OK, null, null)]
    public async Task PagingParameters_AreChecked(string pathAndQuery, HttpStatusCode status, string? detail, string? limitError)
    {
        SkipWithoutStores();

        using var response = await Send(HttpMethod.Get, Clients + pathAndQuery, NewUser());

        response.StatusCode.Should().Be(status);
        if (detail is null)
        {
            return;
        }

        var problem = await Json(response);
        problem.GetProperty("detail").GetString().Should().Be(detail);
        problem.GetProperty("instance").GetString().Should().Be("/" + (Clients + pathAndQuery).Split('?')[0]);
        if (limitError is null)
        {
            problem.TryGetProperty("errors", out _).Should().BeFalse();
        }
        else
        {
            var error = problem.GetProperty("errors").EnumerateArray().Should().ContainSingle().Subject;
            error.GetProperty("field").GetString().Should().Be("limit");
            error.GetProperty("code").GetString().Should().Be("ErrorName");
            error.GetProperty("message").GetString().Should().Be(limitError);
        }
    }

    [Fact]
    public async Task RoleThatIsNotAllowed_Gets403AccessDenied_AndAMissingSignature403WithoutABody()
    {
        SkipWithoutStores();

        using var asGuest = await Send(HttpMethod.Get, Clients, NewUser(), isGuest: true);
        var problem = await Json(asGuest);
        using var asUser = await Send(HttpMethod.Delete, $"{Clients}/tenant", NewUser());
        using var unsigned = await Send(HttpMethod.Get, Clients, null);

        asGuest.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        asGuest.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        problem.GetProperty("detail").GetString().Should().Be("Access denied");
        problem.GetProperty("title").GetString().Should().Be("Forbidden");
        problem.GetProperty("status").GetInt32().Should().Be(403);
        problem.GetProperty("instance").GetString().Should().Be("/" + Clients);
        (await Json(asUser)).GetProperty("detail").GetString().Should().Be("Access denied");
        unsigned.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await unsigned.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().BeEmpty();
    }

    [Fact]
    public async Task Consents_AreTheCallersOwn_LastChangedFirst_InPages_ForAGuestToo()
    {
        SkipWithoutStores();
        var owner = NewUser();
        var member = NewUser();
        var other = NewUser();
        var moment = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        var clients = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            clients.Add((await CreateAsync(owner)).Id);
            await ConsentAsync(member, clients[i], moment.AddMinutes(i), _scope, _secondScope);
        }

        await ConsentAsync(other, clients[0], moment, _scope);
        var withinASecond = (await CreateAsync(owner)).Id;
        await ConsentAsync(member, withinASecond, moment.AddMilliseconds(250), _scope);

        using var firstResponse = await Send(HttpMethod.Get, $"{Clients}/consents?limit=2", member, isGuest: true);
        var first = await Json(firstResponse);
        var cursor = first.GetProperty("last_modified_on").GetString()!;
        using var secondResponse = await Send(HttpMethod.Get, $"{Clients}/consents?limit=2&last_modified_on={Uri.EscapeDataString(cursor)}", member);
        var second = await Json(secondResponse);
        using var noneResponse = await Send(HttpMethod.Get, $"{Clients}/consents?limit=50", owner);
        using var unsigned = await Send(HttpMethod.Get, $"{Clients}/consents?limit=50", null);

        firstResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        first.GetProperty("limit").GetInt32().Should().Be(2);
        first.GetProperty("data").EnumerateArray().Select(c => c.GetProperty("registered_client_id").GetString()).Should().Equal(clients[2], clients[1]);
        cursor.Should().Be("2026-12-01T10:01:00Z");
        var consent = first.GetProperty("data")[0];
        consent.GetProperty("scopes").GetString()!.Split(' ').Should().BeEquivalentTo(_scope, _secondScope);
        consent.GetProperty("modified_at").GetString().Should().Be("2026-12-01T10:02:00Z");
        consent.GetProperty("client").GetProperty("client_id").GetString().Should().Be(clients[2]);
        consent.GetProperty("client").GetProperty("name").GetString().Should().Be("Test client");
        consent.GetProperty("client").TryGetProperty("client_secret", out _).Should().BeFalse();
        second.GetProperty("data").EnumerateArray().Select(c => c.GetProperty("registered_client_id").GetString()).Should().Equal(withinASecond, clients[0]);
        second.GetProperty("data")[0].GetProperty("modified_at").GetString().Should().Be("2026-12-01T10:00:00.25Z");
        second.GetProperty("last_modified_on").ValueKind.Should().Be(JsonValueKind.Null);
        noneResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(noneResponse)).GetProperty("data").GetArrayLength().Should().Be(0);
        unsigned.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Revoke_DeletesTheCallersConsentForTheClient_AndNothingElse()
    {
        SkipWithoutStores();
        var owner = NewUser();
        var member = NewUser();
        var other = NewUser();
        var moment = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        var (revoked, _) = await CreateAsync(owner);
        var (kept, _) = await CreateAsync(owner);
        await ConsentAsync(member, revoked, moment, _scope);
        await ConsentAsync(member, kept, moment, _scope);
        await ConsentAsync(other, revoked, moment, _scope);

        // In capitals: the client_id column compares without case (utf8_general_ci).
        using var response = await Send(HttpMethod.Delete, $"{Clients}/{revoked.ToUpperInvariant()}/revoke", member, isGuest: true);
        using var again = await Send(HttpMethod.Delete, $"{Clients}/{revoked}/revoke", member);
        using var unknown = await Send(HttpMethod.Delete, $"{Clients}/{Guid.NewGuid()}/revoke", member);
        using var unsigned = await Send(HttpMethod.Delete, $"{Clients}/{kept}/revoke", null);
        using var mine = await Send(HttpMethod.Get, $"{Clients}/consents?limit=50", member);
        using var theirs = await Send(HttpMethod.Get, $"{Clients}/consents?limit=50", other);
        using var client = await Send(HttpMethod.Get, $"{Clients}/{revoked}", owner);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().BeEmpty();
        again.StatusCode.Should().Be(HttpStatusCode.OK);
        unknown.StatusCode.Should().Be(HttpStatusCode.OK);
        unsigned.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Json(mine)).GetProperty("data").EnumerateArray().Select(c => c.GetProperty("registered_client_id").GetString()).Should().Equal(kept);
        (await Json(theirs)).GetProperty("data").EnumerateArray().Select(c => c.GetProperty("registered_client_id").GetString()).Should().Equal(revoked);
        client.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>What a portal removal through the database leaves: a consent whose client is gone.</summary>
    [Fact]
    public async Task Consents_LeaveOutAConsentWhoseClientIsGone()
    {
        SkipWithoutStores();
        var owner = NewUser();
        var member = NewUser();
        var moment = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        var (gone, _) = await CreateAsync(owner);
        var (kept, _) = await CreateAsync(owner);
        await ConsentAsync(member, gone, moment, _scope);
        await ConsentAsync(member, kept, moment.AddMinutes(1), _scope);
        await using var scope = _apps[0].Services.CreateAsyncScope();
        await using var context = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken);
        var directory = scope.ServiceProvider.GetRequiredService<IClientDirectory>();
        var goneId = (await directory.FindAsync(_tenantId, gone))!.Id!;
        await directory.DeleteAsync(_tenantId, [goneId]);

        try
        {
            using var mine = await Send(HttpMethod.Get, $"{Clients}/consents?limit=50", member);

            mine.StatusCode.Should().Be(HttpStatusCode.OK);
            (await Json(mine)).GetProperty("data").EnumerateArray().Select(c => c.GetProperty("registered_client_id").GetString()).Should().Equal(kept);
        }
        finally
        {
            await context.DeleteApplicationAuthorizationsAsync([goneId]);
        }
    }

    [Fact]
    public async Task ScopeCatalogue_IsOpenToEveryRole_WithGroupAndType()
    {
        SkipWithoutStores();

        using var response = await Send(HttpMethod.Get, Scopes, NewUser(), isGuest: true);
        var scopes = await Json(response);
        using var unsigned = await Send(HttpMethod.Get, Scopes, null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var names = scopes.EnumerateArray().Select(s => s.GetProperty("name").GetString()!).ToList();
        names.Where(n => !string.Equals(n, "openid", StringComparison.OrdinalIgnoreCase)).Should().BeInAscendingOrder(StringComparer.OrdinalIgnoreCase);
        var scope = scopes.EnumerateArray().Single(s => s.GetProperty("name").GetString() == _scope);
        scope.GetProperty("group").GetString().Should().Be(_scope.Split(':')[0]);
        scope.GetProperty("type").GetString().Should().Be("read");
        names.Should().Contain(_secondScope);
        unsigned.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task PublicInfo_NeedsNoSignature_AndShowsNoSecret()
    {
        SkipWithoutStores();
        var owner = NewUser();
        var (id, _) = await CreateAsync(owner);
        using var disabled = await Send(HttpMethod.Patch, $"{Clients}/{id}/activation", owner, body: new ASC.Identity.ApiModels.RequestDto.ChangeClientActivationRequestDto { Status = false });

        using var unsigned = await Send(HttpMethod.Get, $"{Clients}/{id}/public/info", null);
        var info = await Json(unsigned);
        using var asGuest = await Send(HttpMethod.Get, $"{Clients}/{id}/public/info", NewUser(), isGuest: true);
        using var unknown = await Send(HttpMethod.Get, $"{Clients}/{Guid.NewGuid()}/public/info", null);
        using var malformed = await Send(HttpMethod.Get, $"{Clients}/nope/public/info", null);

        unsigned.StatusCode.Should().Be(HttpStatusCode.OK);
        info.GetProperty("client_id").GetString().Should().Be(id);
        info.GetProperty("name").GetString().Should().Be("Test client");
        Strings(info, "scopes").Should().Equal(_scope);
        info.TryGetProperty("client_secret", out _).Should().BeFalse();
        info.TryGetProperty("redirect_uris", out _).Should().BeFalse();
        info.TryGetProperty("allowed_origins", out _).Should().BeFalse();
        asGuest.StatusCode.Should().Be(HttpStatusCode.OK);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Json(malformed)).GetProperty("detail").GetString().Should().Be("Client with id nope was not found. Invalid client id format");
    }

    /// <summary>nginx strips the segment before it proxies, so requests arrive on the short routes.</summary>
    [Fact]
    public async Task EveryOperation_AnswersTheSameWithoutTheOAuth2Segment()
    {
        SkipWithoutStores();
        const string shortRoute = "api/2.0/clients";
        var user = NewUser();
        var admin = NewUser();

        using var createResponse = await Send(HttpMethod.Post, shortRoute, user, body: Body());
        var id = (await Json(createResponse)).GetProperty("client_id").GetString()!;
        await ConsentAsync(user, id, new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc), _scope);

        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var calls = new (HttpMethod Method, string Path, Guid? Caller, bool Admin, object? Body)[]
        {
            (HttpMethod.Get, shortRoute, user, false, null),
            (HttpMethod.Get, $"{shortRoute}/info?limit=50", user, false, null),
            (HttpMethod.Get, $"{shortRoute}/{id}", user, false, null),
            (HttpMethod.Get, $"{shortRoute}/{id}/info", user, false, null),
            (HttpMethod.Get, $"{shortRoute}/{id}/public/info", null, false, null),
            (HttpMethod.Get, $"{shortRoute}/consents?limit=50", user, false, null),
            (HttpMethod.Get, "api/2.0/scopes", user, false, null),
            (HttpMethod.Put, $"{shortRoute}/{id}", user, false, Update()),
            (HttpMethod.Patch, $"{shortRoute}/{id}/activation", user, false, new ASC.Identity.ApiModels.RequestDto.ChangeClientActivationRequestDto { Status = true }),
            (HttpMethod.Patch, $"{shortRoute}/{id}/regenerate", user, false, null),
            (HttpMethod.Delete, $"{shortRoute}/{id}/revoke", user, false, null),
            (HttpMethod.Delete, $"{shortRoute}/{id}", user, false, null),
            (HttpMethod.Delete, shortRoute, user, false, null),
            (HttpMethod.Delete, $"{shortRoute}/tenant", admin, true, null)
        };

        foreach (var (method, path, caller, isAdmin, body) in calls)
        {
            using var response = await Send(method, path, caller, isAdmin: isAdmin, body: body);
            response.StatusCode.Should().Be(HttpStatusCode.OK, $"{method} {path}");
        }

        using var missing = await Send(HttpMethod.Get, $"{shortRoute}/{id}", user);
        (await Json(missing)).GetProperty("instance").GetString().Should().Be($"/{shortRoute}/{id}");
    }

    private protected async Task ConsentAsync(Guid user, string clientId, DateTime modifiedOn, params string[] scopes)
    {
        await using var scope = _apps[0].Services.CreateAsyncScope();
        var application = (OAuthApplication)(await scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>().FindByClientIdAsync(clientId))!;
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>();

        var descriptor = new OpenIddictAuthorizationDescriptor
        {
            ApplicationId = application.Id,
            Subject = user.ToString(),
            Type = OpenIddictConstants.AuthorizationTypes.Permanent,
            Status = OpenIddictConstants.Statuses.Valid,
            CreationDate = modifiedOn
        };
        descriptor.Scopes.UnionWith(scopes);

        var authorization = new OAuthAuthorization { TenantId = _tenantId, ModifiedOn = modifiedOn };
        await manager.PopulateAsync(authorization, descriptor);
        await manager.CreateAsync(authorization);
    }
}
