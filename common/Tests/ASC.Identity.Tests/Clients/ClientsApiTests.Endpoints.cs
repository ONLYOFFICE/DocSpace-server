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

/// <summary>Introspection, revocation, userinfo, the key set and the discovery document.</summary>
public partial class ClientsApiTests
{
    [Fact]
    public async Task Introspection_OfAnAccessToken_WithTheTokenAlone_SaysActive_AndNamesThePortalAsTheIssuer()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, secret) = await CreateAsync(NewUser());
        var (accessToken, _) = await TokensAsync(id, secret, user);

        using var response = await Form("oauth2/introspect", new() { ["token"] = accessToken });
        using var ofNothing = await Form("oauth2/introspect", new() { ["token"] = "not-a-token" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var answer = await Json(response);
        answer.GetProperty("active").GetBoolean().Should().BeTrue();
        answer.GetProperty("iss").GetString().Should().Be(SignatureTokens.TenantUrl + "/oauth2");
        answer.GetProperty("sub").GetString().Should().Be(user.ToString());
        answer.GetProperty("tid").GetInt32().Should().Be(_tenantId);
        answer.GetProperty("cid").GetString().Should().Be(id);
        answer.GetProperty("client_id").GetString().Should().Be(id);
        answer.GetProperty("token_type").GetString().Should().Be("Bearer");
        ofNothing.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(ofNothing)).EnumerateObject().Select(p => (p.Name, p.Value.GetRawText())).Should().Equal(("active", "false"));
    }

    [Fact]
    public async Task Introspection_ByAClient_NeedsItsSecret()
    {
        SkipWithoutStores();
        var (id, secret) = await CreateAsync(NewUser());
        var (accessToken, _) = await TokensAsync(id, secret, NewUser());

        using var withSecret = await Form("oauth2/introspect", new() { ["token"] = accessToken, ["client_id"] = id, ["client_secret"] = secret });
        using var wrongSecret = await Form("oauth2/introspect", new() { ["token"] = accessToken, ["client_id"] = id, ["client_secret"] = "wrong" });
        using var noSecret = await Form("oauth2/introspect", new() { ["token"] = accessToken, ["client_id"] = id });

        (await Json(withSecret)).GetProperty("active").GetBoolean().Should().BeTrue();
        await ShouldBeError(wrongSecret, HttpStatusCode.Unauthorized, "invalid_client");
        await ShouldBeError(noSecret, HttpStatusCode.Unauthorized, "invalid_client");
    }

    [Fact]
    public async Task Revocation_ByTheTokensClient_MakesTheTokenInactive_AndNobodyElseRevokesIt()
    {
        SkipWithoutStores();
        var (id, secret) = await CreatePkceAsync(allowPkce: false);
        var (otherId, otherSecret) = await CreateAsync(NewUser());
        var (accessToken, _) = await TokensAsync(id, secret, NewUser());

        using var byAnother = await Form("oauth2/revoke", new() { ["token"] = accessToken, ["client_id"] = otherId, ["client_secret"] = otherSecret });
        using var withoutAClient = await Form("oauth2/revoke", new() { ["token"] = accessToken });
        using var wrongSecret = await Form("oauth2/revoke", new() { ["token"] = accessToken, ["client_id"] = id, ["client_secret"] = "wrong" });
        using var noSecret = await Form("oauth2/revoke", new() { ["token"] = accessToken, ["client_id"] = id });
        using var before = await Form("oauth2/introspect", new() { ["token"] = accessToken });
        var activeBefore = (await Json(before)).GetProperty("active").GetBoolean();

        using var response = await Form("oauth2/revoke", new() { ["token"] = accessToken, ["client_id"] = id, ["client_secret"] = secret });
        using var after = await Form("oauth2/introspect", new() { ["token"] = accessToken });
        using var userInfo = await UserInfo(accessToken);

        byAnother.StatusCode.Should().Be(HttpStatusCode.OK, "a revocation answers 200 whether or not it revoked");
        await ShouldBeError(withoutAClient, HttpStatusCode.Unauthorized, "invalid_client");
        await ShouldBeError(wrongSecret, HttpStatusCode.Unauthorized, "invalid_client");
        await ShouldBeError(noSecret, HttpStatusCode.Unauthorized, "invalid_client");
        activeBefore.Should().BeTrue("another client's request revoked nothing");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(after)).GetProperty("active").GetBoolean().Should().BeFalse();
        userInfo.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Revocation_OfTheRefreshToken_ByAPkceClientWithoutItsSecret_EndsTheRefreshToken()
    {
        SkipWithoutStores();
        var (id, secret) = await CreatePkceAsync();
        var (_, refreshToken) = await TokensAsync(id, secret, NewUser());

        using var response = await Form("oauth2/revoke", new() { ["token"] = refreshToken, ["client_id"] = id });
        using var renewed = await Token(RefreshGrant(id, secret, refreshToken));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        await ShouldBeError(renewed, HttpStatusCode.BadRequest, "invalid_grant");
    }

    [Fact]
    public async Task RevokedConsent_MakesItsAccessTokenInactive()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, secret) = await CreateAsync(NewUser());
        var (accessToken, _) = await TokensAsync(id, secret, user);

        using var revoke = await Send(HttpMethod.Delete, $"{Clients}/{id}/revoke", user);
        using var after = await Form("oauth2/introspect", new() { ["token"] = accessToken });

        revoke.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(after)).GetProperty("active").GetBoolean().Should().BeFalse();
    }

    /// <summary>As the Java service: the claims of an access token granted <c>openid</c>, and 403 for one without it.</summary>
    [Fact]
    public async Task UserInfo_GivesEveryClaimOfAnOpenIdToken_AndRefusesAnythingElse()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, secret) = await CreateOpenIdAsync();
        var (accessToken, refreshToken, _) = await OpenIdTokensAsync(id, secret, user);
        var (withoutOpenId, _) = await TokensAsync(id, secret, NewUser());

        using var response = await UserInfo(accessToken);
        using var posted = await UserInfo(accessToken, HttpMethod.Post);
        using var notOpenId = await UserInfo(withoutOpenId);
        using var withoutAToken = await UserInfo(null);
        using var withARefreshToken = await UserInfo(refreshToken);
        using var withGarbage = await UserInfo("not-a-token");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var claims = await Json(response);
        var issued = Part(accessToken, 1);
        claims.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(issued.EnumerateObject().Select(p => p.Name).Where(n => !n.StartsWith("oi_", StringComparison.Ordinal)));
        claims.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo("sub", "iss", "aud", "tid", "cid", "client_id", "region", "scope", "exp", "iat", "jti");
        claims.GetProperty("sub").GetString().Should().Be(user.ToString());
        claims.GetProperty("iss").GetString().Should().Be(SignatureTokens.TenantUrl + "/oauth2");
        claims.GetProperty("aud").EnumerateArray().Select(a => a.GetString()).Should().Equal(SignatureTokens.TenantUrl);
        claims.GetProperty("tid").GetInt32().Should().Be(_tenantId);
        claims.GetProperty("cid").GetString().Should().Be(id);
        claims.GetProperty("scope").EnumerateArray().Select(s => s.GetString()).Should().BeEquivalentTo(_scope, OpenIddictConstants.Scopes.OpenId);
        claims.GetProperty("client_id").GetString().Should().Be(id);
        foreach (var name in new[] { "exp", "iat" })
        {
            claims.GetProperty(name).GetInt64().Should().Be(issued.GetProperty(name).GetInt64(), name);
        }

        claims.GetProperty("jti").GetString().Should().Be(issued.GetProperty("jti").GetString());
        claims.GetProperty("region").GetString().Should().Be(issued.GetProperty("region").GetString());
        posted.StatusCode.Should().Be(HttpStatusCode.OK);
        notOpenId.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        notOpenId.Headers.WwwAuthenticate.ToString().Should().Contain("insufficient_scope");
        withoutAToken.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        withARefreshToken.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        withGarbage.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>As the Java service: the identity token is issued in the portal's name and for the portal.</summary>
    [Fact]
    public async Task IdentityToken_NamesThePortalAsItsIssuerAndAudience()
    {
        SkipWithoutStores();
        var (id, secret) = await CreateOpenIdAsync();

        var (_, _, identityToken) = await OpenIdTokensAsync(id, secret, NewUser());

        var claims = Part(identityToken, 1);
        claims.GetProperty("iss").GetString().Should().Be(SignatureTokens.TenantUrl + "/oauth2");
        var audience = claims.GetProperty("aud");
        (audience.ValueKind == JsonValueKind.Array ? audience.EnumerateArray().Select(a => a.GetString()).ToList() : [audience.GetString()])
            .Should().Equal(SignatureTokens.TenantUrl);
        claims.EnumerateObject().Select(c => c.Name).Should().NotContain(
            [AuthorizeFlow.TenantClaim, AuthorizeFlow.ClientClaim, AuthorizeFlow.RegionClaim, AuthorizeFlow.PortalClaim],
            "the portal, the client and the region are claims of the access token only");
    }

    /// <summary>As the Java service: a consent form that leaves out <c>openid</c> grants it along with the other scopes.</summary>
    [Fact]
    public async Task ConsentForm_WithoutOpenId_GrantsItAlong_WhenTheRequestAskedForIt()
    {
        SkipWithoutStores();
        var (id, secret) = await CreateOpenIdAsync();
        var user = NewUser();
        var state = await StateAsync($"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={OpenIddictConstants.Scopes.OpenId}%20{_scope}", user);

        using var consented = await Consent(id, state, user, _scope);
        var code = QueryHelpers.ParseQuery(new Uri(Location(consented)).Query)["code"].ToString();
        using var response = await Token(CodeGrant(id, secret, code));

        var tokens = await Json(response);
        tokens.TryGetProperty("id_token", out _).Should().BeTrue();
        Part(tokens.GetProperty("access_token").GetString()!, 1).GetProperty("scope").EnumerateArray().Select(s => s.GetString())
            .Should().BeEquivalentTo(OpenIddictConstants.Scopes.OpenId, _scope);
    }

    /// <summary>The identity token the service issued is taken back as the hint of a later authorization.</summary>
    [Fact]
    public async Task Authorize_WithTheIdentityTokenAsAHint_GivesACode()
    {
        SkipWithoutStores();
        var (id, secret) = await CreateOpenIdAsync();
        var user = NewUser();
        var (_, _, identityToken) = await OpenIdTokensAsync(id, secret, user);

        using var response = await Authorize($"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={OpenIddictConstants.Scopes.OpenId}%20{_scope}&id_token_hint={identityToken}", user);

        Location(response).Should().StartWith($"{RedirectUri}?code=");
    }

    /// <summary>The check the portal API makes: the keys of the key set, the issuer and the audience of the portal.</summary>
    [Fact]
    public async Task KeySet_PublishesThePublicKeyTheAccessTokenIsSignedWith()
    {
        SkipWithoutStores();
        var (id, secret) = await CreateAsync(NewUser());
        var (accessToken, _) = await TokensAsync(id, secret, NewUser());

        using var response = await _client.GetAsync("oauth2/jwks", TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var key = JsonDocument.Parse(text).RootElement.GetProperty("keys").EnumerateArray().Should().ContainSingle().Subject;
        key.GetProperty("kty").GetString().Should().Be("EC");
        key.GetProperty("crv").GetString().Should().Be("P-256");
        key.GetProperty("kid").GetString().Should().Be(Part(accessToken, 0).GetProperty("kid").GetString());
        key.TryGetProperty("d", out _).Should().BeFalse("the private part is not published");

        var parameters = new TokenValidationParameters
        {
            IssuerSigningKeys = new JsonWebKeySet(text).GetSigningKeys(),
            ValidIssuer = SignatureTokens.TenantUrl + "/oauth2",
            ValidAudience = SignatureTokens.TenantUrl,
            ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256, SecurityAlgorithms.RsaSha256]
        };
        new JwtSecurityTokenHandler().ValidateToken(accessToken, parameters, out _).Should().NotBeNull();
        parameters.ValidIssuer = "https://other.example/oauth2";
        var otherIssuer = () => new JwtSecurityTokenHandler().ValidateToken(accessToken, parameters, out _);
        otherIssuer.Should().Throw<SecurityTokenInvalidIssuerException>();
    }

    [Theory]
    [InlineData("oauth2/.well-known/openid-configuration")]
    [InlineData(".well-known/openid-configuration")]
    [InlineData(".well-known/oauth-authorization-server")]
    public async Task Discovery_AnswersForTheHostItWasAskedOn(string path)
    {
        SkipWithoutStores();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Host = "portal1.example";

        using var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var document = await Json(response);
        document.GetProperty("issuer").GetString().Should().Be("http://portal1.example/oauth2");
        document.GetProperty("authorization_endpoint").GetString().Should().Be("http://portal1.example/oauth2/authorize");
        document.GetProperty("token_endpoint").GetString().Should().Be("http://portal1.example/oauth2/token");
        document.GetProperty("introspection_endpoint").GetString().Should().Be("http://portal1.example/oauth2/introspect");
        document.GetProperty("revocation_endpoint").GetString().Should().Be("http://portal1.example/oauth2/revoke");
        document.GetProperty("userinfo_endpoint").GetString().Should().Be("http://portal1.example/oauth2/userinfo");
        document.GetProperty("jwks_uri").GetString().Should().Be("http://portal1.example/oauth2/jwks");
        Names(document, "grant_types_supported").Should().BeEquivalentTo("authorization_code", "refresh_token", "personal_access_token");
        Names(document, "token_endpoint_auth_methods_supported").Should().BeEquivalentTo("client_secret_post", "none");
        Names(document, "introspection_endpoint_auth_methods_supported").Should().BeEquivalentTo("client_secret_post");
        Names(document, "revocation_endpoint_auth_methods_supported").Should().BeEquivalentTo("client_secret_post", "none");
        Names(document, "scopes_supported").Should().Contain([_scope, _secondScope]).And.NotContain("offline_access");
        Names(document, "id_token_signing_alg_values_supported").Should().Equal("ES256");
    }

    /// <summary>As the Java service: a bare OPTIONS of the metadata document answers 200.</summary>
    [Fact]
    public async Task Options_OfTheAuthorizationServerMetadata_Is200()
    {
        SkipWithoutStores();
        using var request = new HttpRequestMessage(HttpMethod.Options, ".well-known/oauth-authorization-server");

        using var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>The keys are the database's, not the process's: what one node issues another reads.</summary>
    [Fact]
    public async Task SecondNode_PublishesTheSameKey_ExchangesTheCodeOfTheFirst_AndKnowsItsTokens()
    {
        SkipWithoutStores();
        using var second = await StartAsync([]);
        var user = NewUser();
        var (id, secret) = await CreateAsync(NewUser());
        var code = await CodeAsync(id, user);

        using var exchange = await Post(second, "oauth2/token", CodeGrant(id, secret, code));
        var tokens = await Json(exchange);
        var accessToken = tokens.GetProperty("access_token").GetString()!;
        using var introspection = await Form("oauth2/introspect", new() { ["token"] = accessToken });
        using var refresh = await Token(RefreshGrant(id, secret, tokens.GetProperty("refresh_token").GetString()!));
        var ofTheFirst = await _client.GetStringAsync("oauth2/jwks", TestContext.Current.CancellationToken);
        var ofTheSecond = await second.GetStringAsync("oauth2/jwks", TestContext.Current.CancellationToken);

        exchange.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(introspection)).GetProperty("active").GetBoolean().Should().BeTrue();
        refresh.StatusCode.Should().Be(HttpStatusCode.OK);
        ofTheSecond.Should().Be(ofTheFirst);
        JsonDocument.Parse(ofTheFirst).RootElement.GetProperty("keys")[0].GetProperty("kid").GetString()
            .Should().Be(Part(accessToken, 0).GetProperty("kid").GetString());
    }

    private static async Task<HttpResponseMessage> Post(HttpClient client, string path, Dictionary<string, string> fields)
    {
        using var content = new FormUrlEncodedContent(fields);

        return await client.PostAsync(path, content, TestContext.Current.CancellationToken);
    }

    private static List<string?> Names(JsonElement document, string name)
    {
        return [.. document.GetProperty(name).EnumerateArray().Select(v => v.GetString())];
    }

    private async Task<(string AccessToken, string RefreshToken)> TokensAsync(string clientId, string secret, Guid user)
    {
        using var response = await Token(CodeGrant(clientId, secret, await CodeAsync(clientId, user)));
        var tokens = await Json(response);

        return (tokens.GetProperty("access_token").GetString()!, tokens.GetProperty("refresh_token").GetString()!);
    }

    private async Task<(string Id, string Secret)> CreateOpenIdAsync()
    {
        var body = Body();
        body.Scopes = [_scope, OpenIddictConstants.Scopes.OpenId];
        using var created = await Send(HttpMethod.Post, Clients, NewUser(), body: body);
        var json = await Json(created);

        return (json.GetProperty("client_id").GetString()!, json.GetProperty("client_secret").GetString()!);
    }

    /// <summary>The tokens of a code for <c>openid</c> and the scope the user has consented to.</summary>
    private async Task<(string AccessToken, string RefreshToken, string IdentityToken)> OpenIdTokensAsync(string clientId, string secret, Guid user)
    {
        await ConsentAsync(user, clientId, _consentedOn, _scope);
        using var authorized = await Authorize($"response_type=code&client_id={clientId}&redirect_uri={RedirectUri}&scope={OpenIddictConstants.Scopes.OpenId}%20{_scope}", user);
        var code = QueryHelpers.ParseQuery(new Uri(Location(authorized)).Query)["code"].ToString();
        using var response = await Token(CodeGrant(clientId, secret, code));
        var tokens = await Json(response);

        return (tokens.GetProperty("access_token").GetString()!, tokens.GetProperty("refresh_token").GetString()!, tokens.GetProperty("id_token").GetString()!);
    }

    private async Task<HttpResponseMessage> Form(string path, Dictionary<string, string> fields)
    {
        using var content = new FormUrlEncodedContent(fields);

        return await _client.PostAsync(path, content, TestContext.Current.CancellationToken);
    }

    private async Task<HttpResponseMessage> UserInfo(string? accessToken, HttpMethod? method = null)
    {
        using var request = new HttpRequestMessage(method ?? HttpMethod.Get, "oauth2/userinfo");

        if (method == HttpMethod.Post)
        {
            request.Content = new FormUrlEncodedContent([]);
        }

        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
