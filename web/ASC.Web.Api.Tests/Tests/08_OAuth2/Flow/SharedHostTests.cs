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
/// A token request on a host other than the portal's ("Token request on a host other than the portal's"): the code
/// and the refresh token are taken on the installation's shared host, and the token still names the portal. Raw
/// token requests: the typed client is bound to the portal's host.
/// </summary>
[Trait("Category", "OAuth2")]
public class SharedHostTests(
    AspireAppFixture fixture)
    : OAuth2TestBase(fixture)
{
    private const string SharedHost = "docspace.localhost";

    [Fact]
    public async Task Code_IssuedOnThePortalHost_IsExchangedOnTheSharedHost_AndNamesThePortal()
    {
        // Arrange
        var client = await CreateFlowClientAsync();
        var portal = await SignInAsync();
        var code = await CodeAsync(client.ClientId);
        using var shared = SharedHostClient();

        // Act
        using var response = await TokenAsync(CodeGrant(client, code), shared);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        PayloadOf((await JsonOf(response)).GetProperty("access_token").GetString()!).GetProperty("iss").GetString()
            .Should().Be(portal.TrimEnd('/') + "/oauth2");
    }

    [Fact]
    public async Task Refresh_OnTheSharedHost_KeepsTheIssuer()
    {
        // Arrange
        var client = await CreateFlowClientAsync();
        var tokens = await TokensAsync(client);
        using var shared = SharedHostClient();

        // Act
        using var response = await TokenAsync(RefreshGrant(client, tokens.RefreshToken), shared);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        PayloadOf((await JsonOf(response)).GetProperty("access_token").GetString()!).GetProperty("iss").GetString()
            .Should().Be(PayloadOf(tokens.AccessToken).GetProperty("iss").GetString());
    }

    /// <summary>The identity service on another host name, without the portal's <c>Origin</c>.</summary>
    private HttpClient SharedHostClient()
    {
        var client = Fixture.CreateExternalClient(FlowClient.BaseAddress!);
        client.DefaultRequestHeaders.Host = SharedHost;
        client.DefaultRequestHeaders.ConnectionClose = true;
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "ASC.Web.Api.Tests/1.0");

        return client;
    }

    private static Dictionary<string, string> CodeGrant(ClientResponse client, string code)
    {
        return new() { ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = RedirectUri, ["client_id"] = client.ClientId, ["client_secret"] = client.ClientSecret };
    }
}
