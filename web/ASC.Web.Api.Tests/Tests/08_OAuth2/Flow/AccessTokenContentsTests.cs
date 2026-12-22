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

namespace ASC.Web.Api.Tests.Tests._08_OAuth2.Flow;

/// <summary>
/// What an access token says ("Contents of an access token"): a signed JWT whose key the service publishes, issued
/// in the name of the user's portal, read here as the portal API reads it.
/// </summary>
[Trait("Category", "OAuth2")]
public class AccessTokenContentsTests(
    AspireAppFixture fixture)
    : OAuth2TestBase(fixture)
{
    [Fact]
    public async Task AccessToken_FromACodeExchange_NamesThePortalUserClientAndScopes()
    {
        // Arrange
        var client = await CreateFlowClientAsync("files:read", "rooms:write");
        var portal = await SignInAsync();

        // Act
        var tokens = await TokensAsync(client, "files:read", "rooms:write");

        // Assert
        var claims = PayloadOf(tokens.AccessToken);
        claims.GetProperty("iss").GetString().Should().Be(portal.TrimEnd('/') + "/oauth2");
        AudienceOf(claims).Should().Be(portal);
        claims.GetProperty("sub").GetString().Should().Be(Owner.Id.ToString());
        claims.GetProperty("tid").GetInt32().Should().Be(TenantId);
        claims.GetProperty("cid").GetString().Should().Be(client.ClientId);
        claims.GetProperty("scope").EnumerateArray().Select(s => s.GetString()).Should().BeEquivalentTo("files:read", "rooms:write");
    }

    // Raw: the SDK has no call for the key set.
    [Fact]
    public async Task AccessToken_IsASignedJwt_WhoseKeyIsPublishedAtJwks()
    {
        // Arrange
        var client = await CreateFlowClientAsync();
        var tokens = await TokensAsync(client);

        // Act
        using var jwks = await FlowClient.GetAsync("oauth2/jwks", TestContext.Current.CancellationToken);

        // Assert
        tokens.AccessToken.Split('.').Should().HaveCount(3, "a JWS, not an encrypted JWE of five parts");
        var header = HeaderOf(tokens.AccessToken);
        header.GetProperty("alg").GetString().Should().NotBeNullOrEmpty().And.NotBe("none");
        jwks.StatusCode.Should().Be(HttpStatusCode.OK);
        (await JsonOf(jwks)).GetProperty("keys").EnumerateArray().Select(k => k.GetProperty("kid").GetString())
            .Should().Contain(header.GetProperty("kid").GetString());
    }

    [Fact]
    public async Task AccessToken_AfterARefresh_KeepsThePortalUserAndClient()
    {
        // Arrange
        var client = await CreateFlowClientAsync();
        var tokens = await TokensAsync(client);

        // Act
        using var response = await TokenAsync(RefreshGrant(client, tokens.RefreshToken));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var before = PayloadOf(tokens.AccessToken);
        var after = PayloadOf((await JsonOf(response)).GetProperty("access_token").GetString()!);
        foreach (var claim in new[] { "iss", "sub", "cid" })
        {
            after.GetProperty(claim).GetString().Should().Be(before.GetProperty(claim).GetString(), claim);
        }

        AudienceOf(after).Should().Be(AudienceOf(before));
        after.GetProperty("tid").GetInt32().Should().Be(before.GetProperty("tid").GetInt32());
    }
}
