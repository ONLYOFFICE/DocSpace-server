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
/// POST /oauth2/token with <c>refresh_token</c> ("Refreshing an access token"). Raw requests: the typed
/// <c>ExchangeToken</c> cannot send a refresh token.
/// </summary>
[Trait("Category", "OAuth2")]
public class RefreshTokenTests(
    AspireAppFixture fixture)
    : OAuth2TestBase(fixture)
{
    [Fact]
    public async Task Refresh_ValidToken_ReturnsNewTokens_WithAnotherRefreshToken()
    {
        // Arrange
        var client = await CreateFlowClientAsync();
        var tokens = await TokensAsync(client);

        // Act
        using var response = await TokenAsync(RefreshGrant(client, tokens.RefreshToken));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var refreshed = await JsonOf(response);
        refreshed.GetProperty("access_token").GetString().Should().NotBeNullOrEmpty();
        refreshed.GetProperty("token_type").GetString().Should().Be("Bearer");
        refreshed.GetProperty("expires_in").GetInt32().Should().BePositive();
        refreshed.GetProperty("refresh_token").GetString().Should().NotBeNullOrEmpty().And.NotBe(tokens.RefreshToken);
    }

    [Fact]
    public async Task Refresh_UnknownToken_Answers400InvalidGrant()
    {
        // Arrange
        var client = await CreateFlowClientAsync();

        // Act
        using var response = await TokenAsync(RefreshGrant(client, "unknown-refresh-token"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(response)).GetProperty("error").GetString().Should().Be("invalid_grant");
    }
}
