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

/// <summary>The authorization request, <c>GET /oauth2/authorize</c>, on the same host as the client operations.</summary>
public partial class ClientsApiTests
{
    private protected const string RedirectUri = "https://app.example.com/callback";

    private string Login => new Uri(_client.BaseAddress!, "login").ToString();

    [Fact]
    public async Task Authorize_WithoutAClientId_GoesToTheLoginPageWithItsErrorKey_AndSetsNoCookie()
    {
        SkipWithoutStores();

        using var response = await Authorize($"response_type=code&redirect_uri={RedirectUri}", NewUser());

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        Location(response).Should().Be($"{Login}?type=oauth2&error=missing_client_id_error");
        response.Headers.Contains("Set-Cookie").Should().BeFalse();
    }

    [Fact]
    public async Task Authorize_WithoutASignature_GoesToTheLoginPageWithTheClientId_AndLeavesTheUrlInACookie()
    {
        SkipWithoutStores();
        var (id, _) = await CreateAsync(NewUser());
        var query = $"response_type=code&client_id={id}&redirect_uri={RedirectUri}&state=abc";

        using var response = await Authorize(query, user: null);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        Location(response).Should().Be($"{Login}?type=oauth2&client_id={id}&error=missing_asc_signature_error");
        response.Headers.GetValues("X-Redirect-URI").Should().Equal(Location(response));
        var cookie = Cookie(response, "x-redirect-authorization-uri");
        cookie.Should().Contain("path=/").And.Contain("max-age=315360000");
        var url = Encoding.UTF8.GetString(Convert.FromBase64String(cookie.Split(';')[0].Split('=', 2)[1].Replace('-', '+').Replace('_', '/')));
        url.Should().Be($"{new Uri(_client.BaseAddress!, "oauth2/authorize")}?{query}");
    }

    [Fact]
    public async Task Authorize_WithAClientIdThatIsNotAUuid_LeavesItOutOfTheLoginRedirect()
    {
        SkipWithoutStores();

        using var response = await Authorize($"response_type=code&client_id=not-a-uuid&redirect_uri={RedirectUri}", user: null);

        Location(response).Should().Be($"{Login}?type=oauth2&error=missing_asc_signature_error");
    }

    [Fact]
    public async Task Authorize_WithASignatureThatIsNotValid_GoesToTheLoginPageWithSomethingWentWrong()
    {
        SkipWithoutStores();
        var (id, _) = await CreateAsync(NewUser());

        using var response = await Authorize($"response_type=code&client_id={id}&redirect_uri={RedirectUri}", user: null, signature: "not.a.signature");

        Location(response).Should().Be($"{Login}?type=oauth2&client_id={id}&error=something_went_wrong_error");
    }

    [Fact]
    public async Task Authorize_ForAnUnknownOrDisabledClient_GoesToTheLoginPageWithClientNotFound()
    {
        SkipWithoutStores();
        var user = NewUser();
        var unknown = Guid.NewGuid().ToString();
        var (disabled, _) = await CreateAsync(user);
        using var off = await Send(HttpMethod.Patch, $"{Clients}/{disabled}/activation", user, body: new ChangeClientActivationRequestDto { Status = false });

        using var forUnknown = await Authorize($"response_type=code&client_id={unknown}&redirect_uri={RedirectUri}", user);
        using var forDisabled = await Authorize($"response_type=code&client_id={disabled}&redirect_uri={RedirectUri}", user);

        off.StatusCode.Should().Be(HttpStatusCode.OK);
        Location(forUnknown).Should().Be($"{Login}?type=oauth2&client_id={unknown}&error=client_not_found_error");
        Location(forDisabled).Should().Be($"{Login}?type=oauth2&client_id={disabled}&error=client_not_found_error");
    }

    [Fact]
    public async Task Authorize_WithoutAConsent_GoesToTheConsentPage_WithTheRequestInTheClientStateCookie()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, _) = await CreateAsync(NewUser());
        var query = $"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_scope}&state=abc";

        using var response = await Authorize(query, user);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        Location(response).Should().Be($"{Login}?type=oauth2&client_id={id}");
        var cookie = Cookie(response, "client_state");
        cookie.Should().Contain("path=/").And.Contain("max-age=3600").And.NotContainEquivalentOf("httponly");
        var value = cookie.Split(';')[0].Split('=', 2)[1];
        value.Should().MatchRegex($"^{_tenantId}\\.[A-Za-z0-9_-]{{43}}$");
        var pending = (await _apps[0].Services.GetRequiredService<ConsentState>().TakeAsync(value, TestContext.Current.CancellationToken))!;
        pending.Query.Should().Be("?" + query);
        pending.UserId.Should().Be(user);
        pending.TenantId.Should().Be(_tenantId);
    }

    [Fact]
    public async Task Authorize_WithAConsent_GoesToTheClient_WithACodeAndTheState_AndNoIssuer()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, _) = await CreateAsync(NewUser());
        await ConsentAsync(user, id, new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc), _scope);

        using var response = await Authorize($"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_scope}&state=abc", user);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        var location = new Uri(Location(response));
        location.GetLeftPart(UriPartial.Path).Should().Be(RedirectUri);
        var parameters = QueryHelpers.ParseQuery(location.Query);
        parameters.Keys.Should().BeEquivalentTo("code", "state");
        parameters["code"].ToString().Should().NotBeEmpty();
        parameters["state"].ToString().Should().Be("abc");
    }

    [Fact]
    public async Task Authorize_WithTheSignatureInTheCookieOnly_IsAnsweredAsWithTheHeader()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, _) = await CreateAsync(NewUser());
        await ConsentAsync(user, id, new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc), _scope);

        using var response = await Authorize($"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_scope}", user, inCookie: true);

        Location(response).Should().StartWith($"{RedirectUri}?code=");
    }

    [Fact]
    public async Task Authorize_ForMoreScopesThanConsentedTo_GoesToTheConsentPage()
    {
        SkipWithoutStores();
        var user = NewUser();
        var owner = NewUser();
        var body = Body();
        body.Scopes = [_scope, _secondScope];
        using var created = await Send(HttpMethod.Post, Clients, owner, body: body);
        var id = (await Json(created)).GetProperty("client_id").GetString()!;
        await ConsentAsync(user, id, new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc), _scope);

        using var one = await Authorize($"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_scope}", user);
        using var both = await Authorize($"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_scope}%20{_secondScope}", user);
        using var none = await Authorize($"response_type=code&client_id={id}&redirect_uri={RedirectUri}", user);

        Location(one).Should().StartWith($"{RedirectUri}?code=");
        Location(both).Should().Be($"{Login}?type=oauth2&client_id={id}");
        Location(none).Should().Be($"{Login}?type=oauth2&client_id={id}", "a request without a scope asks for every scope of the client");
    }

    [Fact]
    public async Task Authorize_WithAConsentOfAnotherUser_GoesToTheConsentPage()
    {
        SkipWithoutStores();
        var (id, _) = await CreateAsync(NewUser());
        await ConsentAsync(NewUser(), id, new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc), _scope);

        using var response = await Authorize($"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_scope}", NewUser());

        Location(response).Should().Be($"{Login}?type=oauth2&client_id={id}");
    }

    [Fact]
    public async Task Authorize_WithTheDisableRedirectHeader_Answers200_WithTheTargetInAHeader()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, _) = await CreateAsync(NewUser());
        await ConsentAsync(user, id, new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc), _scope);

        using var granted = await Authorize($"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_scope}&state=abc", user, disableRedirect: true);
        using var refused = await Authorize($"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope=nope:read&state=abc", user, disableRedirect: true);

        granted.StatusCode.Should().Be(HttpStatusCode.OK);
        (await granted.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().BeEmpty();
        granted.Headers.Location.Should().BeNull();
        var target = new Uri(granted.Headers.GetValues("X-Redirect-URI").Single());
        target.GetLeftPart(UriPartial.Path).Should().Be(RedirectUri);
        QueryHelpers.ParseQuery(target.Query).Keys.Should().BeEquivalentTo("code", "state");

        refused.StatusCode.Should().Be(HttpStatusCode.OK);
        refused.Headers.Location.Should().BeNull();
        refused.Headers.GetValues("X-Redirect-URI").Should().Equal($"{RedirectUri}?error=invalid_scope&state=abc");
    }

    /// <summary>The header turns only a redirect to the client into 200: the login page is still reached by a redirect.</summary>
    [Fact]
    public async Task Authorize_WithTheDisableRedirectHeader_StillRedirectsToTheLoginPage()
    {
        SkipWithoutStores();
        var (id, _) = await CreateAsync(NewUser());

        using var withoutConsent = await Authorize($"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_scope}", NewUser(), disableRedirect: true);
        using var withoutSignature = await Authorize($"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_scope}", null, disableRedirect: true);

        withoutConsent.StatusCode.Should().Be(HttpStatusCode.Redirect);
        Location(withoutConsent).Should().Be($"{Login}?type=oauth2&client_id={id}");
        withoutSignature.StatusCode.Should().Be(HttpStatusCode.Redirect);
        Location(withoutSignature).Should().Be($"{Login}?type=oauth2&client_id={id}&error=missing_asc_signature_error");
    }

    /// <summary>OpenIddict names a scope outside the client's own invalid_request and an unknown one invalid_scope.</summary>
    [Fact]
    public async Task Authorize_ForAScopeTheClientMayNotAsk_OrAnUnknownOne_GoesToTheClientWithTheErrorAndTheState()
    {
        SkipWithoutStores();
        var (id, _) = await CreateAsync(NewUser());

        using var notTheClients = await Authorize($"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_secondScope}&state=abc", NewUser());
        using var unknown = await Authorize($"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope=nope:read&state=abc", NewUser());

        notTheClients.StatusCode.Should().Be(HttpStatusCode.Redirect);
        Location(notTheClients).Should().Be($"{RedirectUri}?error=invalid_request&state=abc");
        Location(unknown).Should().Be($"{RedirectUri}?error=invalid_scope&state=abc");
    }

    [Fact]
    public async Task Authorize_WithARedirectAddressTheClientDidNotRegister_GoesToTheLoginPage_NotToThatAddress()
    {
        SkipWithoutStores();
        var (id, _) = await CreateAsync(NewUser());

        using var wrong = await Authorize($"response_type=code&client_id={id}&redirect_uri=https://evil.example/callback&scope={_scope}", NewUser());
        using var wrongAndRefused = await Authorize($"response_type=code&client_id={id}&redirect_uri=https://evil.example/callback&scope=nope:read", NewUser());
        using var wrongNoRedirect = await Authorize($"response_type=code&client_id={id}&redirect_uri=https://evil.example/callback&scope=nope:read", NewUser(), disableRedirect: true);

        Location(wrong).Should().Be($"{Login}?type=oauth2&client_id={id}&error=invalid_request");
        Location(wrongAndRefused).Should().Be($"{Login}?type=oauth2&client_id={id}&error=invalid_request");
        Location(wrongNoRedirect).Should().Be($"{Login}?type=oauth2&client_id={id}&error=invalid_request", "the login page is a redirect whatever the header says");
    }

    [Fact]
    public async Task Authorize_WithoutARedirectAddress_UsesTheOneTheClientRegistered()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, _) = await CreateAsync(NewUser());
        await ConsentAsync(user, id, new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc), _scope);

        using var response = await Authorize($"response_type=code&client_id={id}&scope={_scope}&state=abc", user);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        Location(response).Should().StartWith($"{RedirectUri}?code=").And.EndWith("&state=abc");
    }

    /// <summary>As the Java service: without <c>redirect_uri</c>, an OpenID request and a client with several addresses go to the login page.</summary>
    [Fact]
    public async Task Authorize_WithoutARedirectAddress_IsRefused_ForAnOpenIdRequest_AndForAClientWithSeveralAddresses()
    {
        SkipWithoutStores();
        var user = NewUser();
        var openId = Body();
        openId.Scopes = [_scope, OpenIddictConstants.Scopes.OpenId];
        using var openIdCreated = await Send(HttpMethod.Post, Clients, NewUser(), body: openId);
        var openIdClient = (await Json(openIdCreated)).GetProperty("client_id").GetString()!;
        var several = Body();
        several.RedirectUris = [RedirectUri, "https://app.example.com/callback2"];
        using var severalCreated = await Send(HttpMethod.Post, Clients, NewUser(), body: several);
        var severalClient = (await Json(severalCreated)).GetProperty("client_id").GetString()!;
        await ConsentAsync(user, severalClient, new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc), _scope);

        using var forOpenId = await Authorize($"response_type=code&client_id={openIdClient}&scope={OpenIddictConstants.Scopes.OpenId}&state=abc", user);
        using var forSeveral = await Authorize($"response_type=code&client_id={severalClient}&scope={_scope}&state=abc", user);

        Location(forOpenId).Should().Be($"{Login}?type=oauth2&client_id={openIdClient}&error=invalid_request");
        Location(forSeveral).Should().Be($"{Login}?type=oauth2&client_id={severalClient}&error=invalid_request");
    }

    [Fact]
    public async Task Consent_ToTheScopes_IsStored_AnswersWithACode_AndTheNextRequestSkipsTheConsentPage()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, _) = await CreateAsync(NewUser());
        var query = $"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_scope}&state=abc";
        var state = await StateAsync(query, user);

        using var response = await Consent(id, state, user, _scope);
        using var again = await Authorize(query, user);
        using var listed = await Send(HttpMethod.Get, "api/2.0/clients/consents?limit=10", user);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        Location(response).Should().StartWith($"{RedirectUri}?code=").And.EndWith("&state=abc");
        response.Headers.Contains("Set-Cookie").Should().BeFalse();
        Location(again).Should().StartWith($"{RedirectUri}?code=");
        (await Json(listed)).GetProperty("data").EnumerateArray().Select(c => c.GetProperty("client").GetProperty("client_id").GetString()).Should().Equal(id);
    }

    [Fact]
    public async Task Consent_AsTheLoginPageSendsIt_MultipartWithTheDisableRedirectHeader_Answers200WithTheTarget()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, _) = await CreateAsync(NewUser());
        var state = await StateAsync($"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_scope}&state=abc", user);

        using var response = await Consent(id, state, user, [_scope], multipart: true, disableRedirect: true);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.GetValues("X-Redirect-URI").Single().Should().StartWith($"{RedirectUri}?code=").And.EndWith("&state=abc");
    }

    [Fact]
    public async Task Consent_WithoutAScope_RefusesTheRequest_AndStoresNothing()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, _) = await CreateAsync(NewUser());
        var query = $"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_scope}&state=abc";
        var state = await StateAsync(query, user);

        using var response = await Consent(id, state, user);
        using var again = await Authorize(query, user);

        Location(response).Should().Be($"{RedirectUri}?error=access_denied&state=abc");
        Location(again).Should().Be($"{Login}?type=oauth2&client_id={id}");
    }

    [Fact]
    public async Task Consent_ToAPartOfTheScopes_StoresThatPart_AndASecondConsentWidensTheFirst()
    {
        SkipWithoutStores();
        var user = NewUser();
        var body = Body();
        body.Scopes = [_scope, _secondScope];
        using var created = await Send(HttpMethod.Post, Clients, NewUser(), body: body);
        var id = (await Json(created)).GetProperty("client_id").GetString()!;
        var both = $"response_type=code&client_id={id}&redirect_uri={RedirectUri}&state=abc";
        var state = await StateAsync(both, user);

        using var first = await Consent(id, state, user, _scope);
        using var stillAsks = await Authorize(both, user);
        using var second = await Consent(id, Cookie(stillAsks, "client_state").Split(';')[0].Split('=', 2)[1], user, _secondScope);
        using var noLonger = await Authorize(both, user);
        using var listed = await Send(HttpMethod.Get, "api/2.0/clients/consents?limit=10", user);

        Location(first).Should().StartWith($"{RedirectUri}?code=");
        Location(stillAsks).Should().Be($"{Login}?type=oauth2&client_id={id}");
        Location(second).Should().StartWith($"{RedirectUri}?code=");
        Location(noLonger).Should().StartWith($"{RedirectUri}?code=");
        var consents = (await Json(listed)).GetProperty("data").EnumerateArray().ToList();
        consents.Should().HaveCount(1);
        consents[0].GetProperty("scopes").GetString()!.Split(' ').Should().BeEquivalentTo(_scope, _secondScope);
        // kept in microseconds, as the Java column; a whole second is one chance in a million
        var modifiedAt = DateTimeOffset.Parse(consents[0].GetProperty("modified_at").GetString()!, CultureInfo.InvariantCulture);
        (modifiedAt.Ticks % TimeSpan.TicksPerSecond).Should().NotBe(0);
    }

    [Fact]
    public async Task Consent_ToAScopeTheRequestDidNotAsk_GoesToTheClientWithInvalidScope_AndStoresNothing()
    {
        SkipWithoutStores();
        var user = NewUser();
        var body = Body();
        body.Scopes = [_scope, _secondScope];
        using var created = await Send(HttpMethod.Post, Clients, NewUser(), body: body);
        var id = (await Json(created)).GetProperty("client_id").GetString()!;
        var query = $"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_scope}&state=abc";
        var state = await StateAsync(query, user);

        using var response = await Consent(id, state, user, _scope, _secondScope);
        using var again = await Authorize(query, user);

        Location(response).Should().Be($"{RedirectUri}?error=invalid_scope&state=abc");
        Location(again).Should().Be($"{Login}?type=oauth2&client_id={id}");
    }

    [Fact]
    public async Task Consent_ToAScopeTheClientDoesNotHave_AfterARequestWithoutAScope_IsRefused_AndStoresNothing()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, _) = await CreateAsync(NewUser());
        var query = $"response_type=code&client_id={id}&redirect_uri={RedirectUri}&state=abc";
        var state = await StateAsync(query, user);

        using var response = await Consent(id, state, user, _secondScope);
        using var listed = await Send(HttpMethod.Get, "api/2.0/clients/consents?limit=10", user);

        Location(response).Should().Be($"{RedirectUri}?error=invalid_request&state=abc");
        (await Json(listed)).GetProperty("data").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Consent_WithAStateOfAnotherUser_OfAnotherClient_OrNotAState_GoesToTheLoginPage_AndStoresNothing()
    {
        SkipWithoutStores();
        var user = NewUser();
        var other = NewUser();
        var (id, _) = await CreateAsync(NewUser());
        var (otherId, _) = await CreateAsync(NewUser());
        var query = $"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_scope}";

        // Each case with a state of its own: the first decision sent for a state takes it.
        using var byAnother = await Consent(id, await StateAsync(query, user), other, _scope);
        using var forAnotherClient = await Consent(otherId, await StateAsync(query, user), user, _scope);
        using var notAState = await Consent(id, "not-a-state", user, _scope);
        using var noSignature = await Consent(id, await StateAsync(query, user), null, _scope);
        using var notAForm = await Authorize("", user, method: HttpMethod.Post);
        using var afterAll = await Authorize(query, user);
        using var afterAllOther = await Authorize(query, other);

        Location(byAnother).Should().Be($"{Login}?type=oauth2&client_id={id}&error=something_went_wrong_error");
        Location(forAnotherClient).Should().Be($"{Login}?type=oauth2&client_id={otherId}&error=invalid_request");
        Location(notAState).Should().Be($"{Login}?type=oauth2&client_id={id}&error=invalid_request");
        Location(noSignature).Should().Be($"{Login}?type=oauth2&client_id={id}&error=missing_asc_signature_error");
        Location(notAForm).Should().Be($"{Login}?type=oauth2&error=invalid_request");
        Location(afterAll).Should().Be($"{Login}?type=oauth2&client_id={id}");
        Location(afterAllOther).Should().Be($"{Login}?type=oauth2&client_id={id}");
    }

    [Fact]
    public async Task Consent_AfterTheTimeTheSettingGives_IsRefused()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, _) = await CreateAsync(NewUser());
        var states = _apps[0].Services.GetRequiredService<ConsentState>();
        var lifetime = _apps[0].Services.GetRequiredService<ASC.Identity.Settings.IdentitySettings>().ConsentRequestLifetime;
        var query = $"?response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_scope}";
        var late = await states.SaveAsync(new ConsentRequest(query, user, _tenantId, DateTime.UtcNow - lifetime - TimeSpan.FromSeconds(5)), TestContext.Current.CancellationToken);
        var inTime = await states.SaveAsync(new ConsentRequest(query, user, _tenantId, DateTime.UtcNow - lifetime + TimeSpan.FromMinutes(1)), TestContext.Current.CancellationToken);

        using var refused = await Consent(id, late, user, _scope);
        using var accepted = await Consent(id, inTime, user, _scope);

        lifetime.Should().Be(TimeSpan.FromHours(1));
        Location(refused).Should().Be($"{Login}?type=oauth2&client_id={id}&error=invalid_request", "the login page still names the client of the form");
        Location(accepted).Should().StartWith($"{RedirectUri}?code=");
    }

    /// <summary>A consent request is answered once: a denial ends it, and so does the first of several decisions sent at once.</summary>
    [Fact]
    public async Task ConsentState_AnsweredOnce_RefusesTheNextDecision_AlsoOneSentAtTheSameMoment()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, _) = await CreateAsync(NewUser());
        var query = $"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_scope}&state=abc";
        var denied = await StateAsync(query, user);
        var raced = await StateAsync(query, user);

        using var deny = await Consent(id, denied, user);
        using var allowAfterTheDenial = await Consent(id, denied, user, _scope);
        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Consent(id, raced, user, _scope)));

        try
        {
            Location(deny).Should().Be($"{RedirectUri}?error=access_denied&state=abc");
            Location(allowAfterTheDenial).Should().Be($"{Login}?type=oauth2&client_id={id}&error=invalid_request");
            responses.Select(Location).Count(l => l.StartsWith(RedirectUri + "?code=", StringComparison.Ordinal)).Should().Be(1);
            responses.Select(Location).Where(l => !l.StartsWith(RedirectUri, StringComparison.Ordinal))
                .Should().HaveCount(3).And.OnlyContain(l => l == $"{Login}?type=oauth2&client_id={id}&error=invalid_request");
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    /// <summary>A decision refused for another client or another user leaves the state to the user's own decision.</summary>
    [Fact]
    public async Task ConsentState_RefusedForAnotherClientOrUser_IsNotSpent()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, _) = await CreateAsync(NewUser());
        var (other, _) = await CreateAsync(NewUser());
        var state = await StateAsync($"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_scope}&state=abc", user);

        using var forAnotherClient = await Consent(other, state, user, _scope);
        using var ofAnotherUser = await Consent(id, state, NewUser(), _scope);
        using var own = await Consent(id, state, user, _scope);

        Location(forAnotherClient).Should().Be($"{Login}?type=oauth2&client_id={other}&error=invalid_request");
        Location(ofAnotherUser).Should().StartWith($"{Login}?type=oauth2&client_id={id}&error=");
        Location(own).Should().StartWith($"{RedirectUri}?code=");
    }

    /// <summary>
    /// As the Java service, <c>openid</c> needs no consent and the code always comes back in the query of the redirect,
    /// whatever <c>response_mode</c> the request names.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("&response_mode=form_post")]
    [InlineData("&response_mode=fragment")]
    public async Task Authorize_ForOpenIdAlone_GoesToTheClientWithoutAConsent_WithTheCodeInTheQuery(string responseMode)
    {
        SkipWithoutStores();
        var user = NewUser();
        var body = Body();
        body.Scopes = [_scope, OpenIddictConstants.Scopes.OpenId];
        using var created = await Send(HttpMethod.Post, Clients, NewUser(), body: body);
        var id = (await Json(created)).GetProperty("client_id").GetString()!;

        using var response = await Authorize($"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={OpenIddictConstants.Scopes.OpenId}&state=abc{responseMode}", user);
        using var withAnotherScope = await Authorize($"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={OpenIddictConstants.Scopes.OpenId}%20{_scope}", user);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        Location(response).Should().StartWith($"{RedirectUri}?code=").And.EndWith("&state=abc");
        Location(withAnotherScope).Should().Be($"{Login}?type=oauth2&client_id={id}", "the other scope still needs the user's consent");
    }

    private protected async Task<string> StateAsync(string query, Guid user)
    {
        using var response = await Authorize(query, user);

        return Cookie(response, "client_state").Split(';')[0].Split('=', 2)[1];
    }

    private protected Task<HttpResponseMessage> Consent(string clientId, string state, Guid? user, params string[] scopes)
    {
        return Consent(clientId, state, user, scopes, multipart: false, disableRedirect: false);
    }

    private async Task<HttpResponseMessage> Consent(string clientId, string state, Guid? user, string[] scopes, bool multipart, bool disableRedirect)
    {
        var fields = new List<KeyValuePair<string, string>> { new("client_id", clientId), new("state", state) };
        fields.AddRange(scopes.Select(s => new KeyValuePair<string, string>("scope", s)));
        HttpContent content;

        if (multipart)
        {
            var form = new MultipartFormDataContent();
            fields.ForEach(f => form.Add(new StringContent(f.Value), f.Key));
            content = form;
        }
        else
        {
            content = new FormUrlEncodedContent(fields);
        }

        return await Authorize("", user, disableRedirect: disableRedirect, method: HttpMethod.Post, content: content);
    }

    private protected static string Location(HttpResponseMessage response)
    {
        return response.Headers.Location!.OriginalString;
    }

    private static string Cookie(HttpResponseMessage response, string name)
    {
        return response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(name + "=", StringComparison.Ordinal));
    }

    private protected async Task<HttpResponseMessage> Authorize(string query, Guid? user, string? signature = null, bool inCookie = false, bool disableRedirect = false, HttpMethod? method = null, HttpContent? content = null)
    {
        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        using var client = new HttpClient(handler) { BaseAddress = _client.BaseAddress };
        using var request = new HttpRequestMessage(method ?? HttpMethod.Get, query.Length == 0 ? "oauth2/authorize" : "oauth2/authorize?" + query) { Content = content };

        signature ??= user is null ? null : Security.SignatureTokens.Create(Security.SignatureTokens.Claims(userId: user, tenantId: _tenantId));
        if (signature is not null)
        {
            if (inCookie)
            {
                request.Headers.Add("Cookie", "x-signature=" + signature);
            }
            else
            {
                request.Headers.Add("x-signature", signature);
            }
        }

        if (disableRedirect)
        {
            request.Headers.Add("X-Disable-Redirect", "true");
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
