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

using FluentAssertions;

namespace ASC.Identity.Tests.Characterization;

/// <summary>Two regions with their own keys: a token request that lands in the wrong region.</summary>
[Collection(IdentityDatabase.Collection)]
public class CrossRegionTests
{
    [Fact]
    public async Task CodeOfAnotherRegion_WithoutForwarding_IsRejected()
    {
        await using var eu = await TestIdentityNode.StartAsync("eu");
        await using var us = await TestIdentityNode.StartAsync("us");

        var code = await OAuthFlow.AuthorizeAsync(eu);
        var tokens = await OAuthFlow.ExchangeCodeAsync(us, code, OAuthFlow.SharedHost);

        tokens.Status.Should().Be(400, tokens.Body);
        tokens.Error.Should().Be("invalid_grant");
    }

    [Fact]
    public async Task CodeOfAnotherRegion_IsForwardedByItsPrefix_AndSignedByTheHomeRegion()
    {
        await using var eu = await TestIdentityNode.StartAsync("eu");
        await using var us = await TestIdentityNode.StartAsync("us");
        us.Peers["eu"] = eu.Address;

        var code = await OAuthFlow.AuthorizeAsync(eu);
        var tokens = await OAuthFlow.ExchangeCodeAsync(us, code, OAuthFlow.SharedHost);

        tokens.Status.Should().Be(200, tokens.Body);
        OAuthFlow.JwtHeader(tokens.AccessToken).GetProperty("kid").GetString().Should().Be("key-eu");

        var payload = OAuthFlow.JwtPayload(tokens.AccessToken);
        payload.GetProperty("region").GetString().Should().Be("eu");
        payload.GetProperty("iss").GetString().Should().Be("https://portal1.example/oauth2");
        tokens.RefreshToken.Should().StartWith("eu:");
    }

    [Fact]
    public async Task RefreshTokenOfAnotherRegion_IsForwardedByItsPrefix()
    {
        await using var eu = await TestIdentityNode.StartAsync("eu");
        await using var us = await TestIdentityNode.StartAsync("us");
        us.Peers["eu"] = eu.Address;

        var code = await OAuthFlow.AuthorizeAsync(eu);
        var tokens = await OAuthFlow.ExchangeCodeAsync(eu, code, OAuthFlow.PortalHost);
        var refreshed = await OAuthFlow.RefreshAsync(us, tokens.RefreshToken!, OAuthFlow.SharedHost);

        refreshed.Status.Should().Be(200, refreshed.Body);
        OAuthFlow.JwtHeader(refreshed.AccessToken).GetProperty("kid").GetString().Should().Be("key-eu");
        refreshed.RefreshToken.Should().StartWith("eu:");
    }

    [Fact]
    public async Task WrongClientSecret_IsRejectedByTheHomeRegion_ThroughForwarding()
    {
        await using var eu = await TestIdentityNode.StartAsync("eu");
        await using var us = await TestIdentityNode.StartAsync("us");
        us.Peers["eu"] = eu.Address;

        var code = await OAuthFlow.AuthorizeAsync(eu);

        using var client = us.CreateClient();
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
        request.Headers.Host = OAuthFlow.SharedHost;

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        ((int)response.StatusCode).Should().Be(401);
    }

    [Theory]
    [InlineData("eu:abc", true, "eu", "abc")]
    [InlineData("us:a:b", true, "us", "a:b")]
    [InlineData("abc", false, "", "abc")]
    [InlineData(":abc", false, "", ":abc")]
    [InlineData("a-b:abc", false, "", "a-b:abc")]
    [InlineData("", false, "", "")]
    [InlineData(null, false, "", "")]
    public void TokenRegion_TrySplit_ReadsOnlyAShortAlphanumericPrefix(string? value, bool expected, string region, string token)
    {
        TokenRegion.TrySplit(value, out var actualRegion, out var actualToken).Should().Be(expected);
        actualRegion.Should().Be(region);
        actualToken.Should().Be(token);
    }
}
