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

using System.Text.Json;

using FluentAssertions;

namespace ASC.Identity.Tests.Characterization;

/// <summary>
/// What OpenIddict does in the corners the ASC.Identity rewrite relies on. Each test runs the real
/// library on a real port; "ByDefault" tests pin the behaviour with none of our handlers.
/// </summary>
[Collection(IdentityDatabase.Collection)]
public class OpenIddictCharacterizationTests
{
    [Fact]
    public async Task AccessToken_IsSignedEs256Jwt_WithTheClaimsOfTheJavaService()
    {
        await using var eu = await TestIdentityNode.StartAsync("eu");

        var code = await OAuthFlow.AuthorizeAsync(eu);
        var tokens = await OAuthFlow.ExchangeCodeAsync(eu, code, OAuthFlow.PortalHost);

        tokens.Status.Should().Be(200, tokens.Body);

        var header = OAuthFlow.JwtHeader(tokens.AccessToken);
        header.GetProperty("alg").GetString().Should().Be("ES256");
        header.GetProperty("kid").GetString().Should().Be("key-eu");

        var payload = OAuthFlow.JwtPayload(tokens.AccessToken);
        payload.GetProperty("sub").GetString().Should().Be(OAuthFlow.User);
        payload.GetProperty("tid").GetInt64().Should().Be(OAuthFlow.Tenant);
        payload.GetProperty("cid").GetString().Should().Be(TestIdentityNode.ClientId);
        payload.GetProperty("region").GetString().Should().Be("eu");
        payload.GetProperty("aud").GetString().Should().Be(OAuthFlow.Portal);
        payload.TryGetProperty("tenant_url", out _).Should().BeFalse("a claim without a destination stays out of the access token");
    }

    [Fact]
    public async Task Scope_ByDefault_IsOneSpaceSeparatedString()
    {
        await using var eu = await TestIdentityNode.StartAsync("eu", new TestNodeOptions { ScopeAsArray = false });

        var code = await OAuthFlow.AuthorizeAsync(eu, "files:read rooms:write");
        var tokens = await OAuthFlow.ExchangeCodeAsync(eu, code, OAuthFlow.PortalHost);

        var scope = OAuthFlow.JwtPayload(tokens.AccessToken).GetProperty("scope");
        scope.ValueKind.Should().Be(JsonValueKind.String);
        scope.GetString().Should().Be("files:read rooms:write offline_access");
    }

    [Fact]
    public async Task Scope_WithOurHandler_IsJsonArray_WithoutOfflineAccess()
    {
        await using var eu = await TestIdentityNode.StartAsync("eu");

        var code = await OAuthFlow.AuthorizeAsync(eu, "files:read rooms:write");
        var tokens = await OAuthFlow.ExchangeCodeAsync(eu, code, OAuthFlow.PortalHost);

        var scope = OAuthFlow.JwtPayload(tokens.AccessToken).GetProperty("scope");
        scope.ValueKind.Should().Be(JsonValueKind.Array);
        scope.EnumerateArray().Select(s => s.GetString()).Should().Equal("files:read", "rooms:write");
    }

    [Fact]
    public async Task Issuer_ByDefault_IsTheHostOfTheTokenRequest()
    {
        await using var eu = await TestIdentityNode.StartAsync("eu", new TestNodeOptions { IssuerFromPortal = false, FixedInternalIssuer = false });

        var code = await OAuthFlow.AuthorizeAsync(eu);
        var tokens = await OAuthFlow.ExchangeCodeAsync(eu, code, OAuthFlow.PortalHost);

        OAuthFlow.JwtPayload(tokens.AccessToken).GetProperty("iss").GetString().Should().Be("http://portal1.example/");
    }

    [Fact]
    public async Task CodeIssuedOnPortalHost_ExchangedOnSharedHost_ByDefault_IsRejected_BecauseTheCodeIsBoundToItsHost()
    {
        await using var eu = await TestIdentityNode.StartAsync("eu", new TestNodeOptions { IssuerFromPortal = false, FixedInternalIssuer = false });

        var code = await OAuthFlow.AuthorizeAsync(eu);
        var tokens = await OAuthFlow.ExchangeCodeAsync(eu, code, OAuthFlow.SharedHost);

        tokens.Status.Should().Be(400, tokens.Body);
        tokens.Error.Should().Be("invalid_grant");
        tokens.Json.GetProperty("error_uri").GetString().Should().EndWith("ID2088");
    }

    [Fact]
    public async Task CodeIssuedOnPortalHost_ExchangedOnSharedHost_WithOneInternalIssuer_IsAccepted()
    {
        await using var eu = await TestIdentityNode.StartAsync("eu", new TestNodeOptions { IssuerFromPortal = false });

        var code = await OAuthFlow.AuthorizeAsync(eu);
        var tokens = await OAuthFlow.ExchangeCodeAsync(eu, code, OAuthFlow.SharedHost);

        tokens.Status.Should().Be(200, tokens.Body);
        OAuthFlow.JwtPayload(tokens.AccessToken).GetProperty("iss").GetString().Should().Be(TestIdentityNode.InternalIssuer);
    }

    [Fact]
    public async Task Issuer_WithOurHandler_IsThePortal_WhenTheCodeIsExchangedOnTheSharedHost()
    {
        await using var eu = await TestIdentityNode.StartAsync("eu");

        var code = await OAuthFlow.AuthorizeAsync(eu);
        var tokens = await OAuthFlow.ExchangeCodeAsync(eu, code, OAuthFlow.SharedHost);

        tokens.Status.Should().Be(200, tokens.Body);
        OAuthFlow.JwtPayload(tokens.AccessToken).GetProperty("iss").GetString().Should().Be("https://portal1.example/oauth2");
    }

    [Fact]
    public async Task Issuer_WithOurHandler_StaysThePortal_AfterRefreshOnTheSharedHost()
    {
        await using var eu = await TestIdentityNode.StartAsync("eu");

        var code = await OAuthFlow.AuthorizeAsync(eu);
        var tokens = await OAuthFlow.ExchangeCodeAsync(eu, code, OAuthFlow.SharedHost);
        var refreshed = await OAuthFlow.RefreshAsync(eu, tokens.RefreshToken!, OAuthFlow.SharedHost);

        refreshed.Status.Should().Be(200, refreshed.Body);

        var payload = OAuthFlow.JwtPayload(refreshed.AccessToken);
        payload.GetProperty("iss").GetString().Should().Be("https://portal1.example/oauth2");
        payload.GetProperty("tid").GetInt64().Should().Be(OAuthFlow.Tenant);
        refreshed.RefreshToken.Should().NotBeNull().And.NotBe(tokens.RefreshToken);
    }

    [Theory]
    [InlineData("/.well-known/openid-configuration")]
    [InlineData("/oauth2/.well-known/openid-configuration")]
    [InlineData("/.well-known/oauth-authorization-server")]
    public async Task Discovery_AnswersOnEveryConfiguredPath_WithTheRequestHost(string path)
    {
        await using var eu = await TestIdentityNode.StartAsync("eu");

        var document = await OAuthFlow.GetJsonAsync(eu, path, OAuthFlow.PortalHost);

        document.GetProperty("issuer").GetString().Should().Be("http://portal1.example/");
        document.GetProperty("token_endpoint").GetString().Should().Be("http://portal1.example/oauth2/token");
        document.GetProperty("jwks_uri").GetString().Should().Be("http://portal1.example/oauth2/jwks");
        document.GetProperty("grant_types_supported").EnumerateArray().Select(g => g.GetString())
            .Should().Contain(["authorization_code", "refresh_token", TestIdentityNode.PersonalAccessTokenGrant]);
    }

    [Fact]
    public async Task Jwks_PublishesTheSigningKeyOfTheRegion()
    {
        await using var eu = await TestIdentityNode.StartAsync("eu");

        var jwks = await OAuthFlow.GetJsonAsync(eu, "/oauth2/jwks", OAuthFlow.PortalHost);

        var key = jwks.GetProperty("keys").EnumerateArray().Should().ContainSingle().Subject;
        key.GetProperty("kid").GetString().Should().Be("key-eu");
        key.GetProperty("kty").GetString().Should().Be("EC");
        key.TryGetProperty("d", out _).Should().BeFalse("the private part is not published");
    }

    [Fact]
    public async Task CodeAndRefreshToken_CarryTheRegionPrefix_AndAreAcceptedWithIt()
    {
        await using var eu = await TestIdentityNode.StartAsync("eu");

        var code = await OAuthFlow.AuthorizeAsync(eu);
        code.Should().StartWith("eu:");

        var tokens = await OAuthFlow.ExchangeCodeAsync(eu, code, OAuthFlow.PortalHost);
        tokens.Status.Should().Be(200, tokens.Body);
        tokens.RefreshToken.Should().StartWith("eu:");

        var refreshed = await OAuthFlow.RefreshAsync(eu, tokens.RefreshToken!, OAuthFlow.PortalHost);
        refreshed.Status.Should().Be(200, refreshed.Body);
        refreshed.RefreshToken.Should().StartWith("eu:");
    }

    [Fact]
    public async Task RefreshToken_ByDefault_IsNotReturned_WithoutOfflineAccess()
    {
        await using var eu = await TestIdentityNode.StartAsync("eu");

        var tokens = await OAuthFlow.TokenAsync(eu, OAuthFlow.PortalHost, new Dictionary<string, string>
        {
            ["grant_type"] = TestIdentityNode.PersonalAccessTokenGrant,
            ["scope"] = "files:read"
        }, withPortalHeaders: true);

        tokens.Status.Should().Be(200, tokens.Body);
        tokens.RefreshToken.Should().BeNull();
    }

    [Fact]
    public async Task PersonalAccessTokenGrant_ReturnsAnAccessTokenWithOurClaims()
    {
        await using var eu = await TestIdentityNode.StartAsync("eu");

        var tokens = await OAuthFlow.TokenAsync(eu, OAuthFlow.PortalHost, new Dictionary<string, string>
        {
            ["grant_type"] = TestIdentityNode.PersonalAccessTokenGrant,
            ["scope"] = "files:read files:write"
        }, withPortalHeaders: true);

        tokens.Status.Should().Be(200, tokens.Body);
        tokens.Json.GetProperty("token_type").GetString().Should().Be("Bearer");
        tokens.Json.GetProperty("expires_in").GetInt32().Should().BeInRange(3590, 3600);

        var payload = OAuthFlow.JwtPayload(tokens.AccessToken);
        payload.GetProperty("sub").GetString().Should().Be(OAuthFlow.User);
        payload.GetProperty("iss").GetString().Should().Be("https://portal1.example/oauth2");
        payload.GetProperty("scope").EnumerateArray().Select(s => s.GetString()).Should().Equal("files:read", "files:write");
    }

    [Fact]
    public async Task TokenRequest_WithWrongClientSecret_IsRejected()
    {
        await using var eu = await TestIdentityNode.StartAsync("eu");
        using var client = eu.CreateClient();

        var code = await OAuthFlow.AuthorizeAsync(eu);

        using var request = new HttpRequestMessage(HttpMethod.Post, "/oauth2/token")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["redirect_uri"] = TestIdentityNode.RedirectUri,
                ["client_id"] = TestIdentityNode.ClientId,
                ["client_secret"] = "wrong"
            })
        };
        request.Headers.Host = OAuthFlow.PortalHost;

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement;

        ((int)response.StatusCode).Should().Be(401);
        body.GetProperty("error").GetString().Should().Be("invalid_client");
    }
}
