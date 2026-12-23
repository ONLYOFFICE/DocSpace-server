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
/// POST /oauth2/token with <c>authorization_code</c> ("Exchanging an authorization code"), with the token scenarios
/// of the Java service's <c>AuthorizationServiceIT</c> that exchange a code.
/// </summary>
[Trait("Category", "OAuth2")]
public class ExchangeCodeTests(
    AspireAppFixture fixture)
    : OAuth2TestBase(fixture)
{
    [Fact]
    public async Task ExchangeToken_ValidCode_ReturnsTheTokenFields_AndARefreshToken()
    {
        // Arrange
        var client = await CreateFlowClientAsync();
        var code = await CodeAsync(client.ClientId);

        // Act
        var tokens = await FlowApi.ExchangeTokenAsync("authorization_code", code, RedirectUri, client.ClientId, client.ClientSecret, TestContext.Current.CancellationToken);

        // Assert
        tokens.AccessToken.Should().NotBeNullOrEmpty();
        tokens.TokenType.Should().Be("Bearer");
        tokens.ExpiresIn.Should().BePositive();
        tokens.RefreshToken.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task ExchangeToken_WrongSecret_Throws401InvalidClient()
    {
        // Arrange
        var client = await CreateFlowClientAsync();
        var code = await CodeAsync(client.ClientId);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await FlowApi.ExchangeTokenAsync("authorization_code", code, RedirectUri, client.ClientId, "wrong-secret", TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(401);
        exception.ErrorContent!.ToString().Should().Contain("invalid_client");
    }

    [Fact]
    public async Task ExchangeToken_UnknownClient_Throws401InvalidClient()
    {
        // Arrange
        var client = await CreateFlowClientAsync();
        var code = await CodeAsync(client.ClientId);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await FlowApi.ExchangeTokenAsync("authorization_code", code, RedirectUri, Guid.NewGuid().ToString(), client.ClientSecret, TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(401);
        exception.ErrorContent!.ToString().Should().Contain("invalid_client");
    }

    [Fact]
    public async Task ExchangeToken_InvalidCode_Throws400InvalidGrant()
    {
        // Arrange
        var client = await CreateFlowClientAsync();

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await FlowApi.ExchangeTokenAsync("authorization_code", "invalid-code-value", RedirectUri, client.ClientId, client.ClientSecret, TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(400);
        exception.ErrorContent!.ToString().Should().Contain("invalid_grant");
    }

    [Fact]
    public async Task ExchangeToken_CodeUsedTwice_Throws400InvalidGrant()
    {
        // Arrange
        var client = await CreateFlowClientAsync();
        var code = await CodeAsync(client.ClientId);
        await FlowApi.ExchangeTokenAsync("authorization_code", code, RedirectUri, client.ClientId, client.ClientSecret, TestContext.Current.CancellationToken);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await FlowApi.ExchangeTokenAsync("authorization_code", code, RedirectUri, client.ClientId, client.ClientSecret, TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(400);
        exception.ErrorContent!.ToString().Should().Contain("invalid_grant");
    }

    [Fact]
    public async Task ExchangeToken_AnotherRedirectUri_Throws400InvalidGrant()
    {
        // Arrange
        var client = await CreateFlowClientAsync();
        var code = await CodeAsync(client.ClientId);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await FlowApi.ExchangeTokenAsync("authorization_code", code, "https://example.com/other", client.ClientId, client.ClientSecret, TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(400);
        exception.ErrorContent!.ToString().Should().Contain("invalid_grant");
    }
}
