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

namespace ASC.AI.Tests.Tests.ScopeTests;

/// <summary>
/// The scopes of the one route the AI service itself publishes under <c>/api/2.0/ai/</c>, the gateway proxy. The
/// path asked for is not one the proxy forwards, so a request that passes the scope check answers 404 before any
/// gateway is contacted, and a refused one 403.
/// </summary>
/// <remarks>Raw on purpose: the route is hidden from the OpenAPI document, so the SDK does not describe it.</remarks>
[Trait("Category", "Permissions")]
[Trait("Feature", "AI/Scopes")]
public class AiScopeGatewayRouteTests(AspireAppFixture fixture) : ScopeTestBase(fixture)
{
    private const string UnknownGatewayPath = "/api/2.0/ai/gateway/autotest-unknown";

    [Theory]
    [InlineData("ai:read", 404)]
    [InlineData("ai:write", 404)]
    [InlineData("files:read", 403)]
    public async Task Get_PassesTheScopeCheckOnlyWithAnAiScope(string scope, int expectedStatus)
    {
        // Arrange
        var user = await InviteKeyOwnerAsync();
        SignInWithBearer(_aiClient, await CreateKeyAsync(user, scope));

        // Act
        using var response = await _ai.GetAsync(UnknownGatewayPath, TestContext.Current.CancellationToken);

        // Assert
        ((int)response.StatusCode).Should().Be(expectedStatus);
    }

    [Theory]
    [InlineData("ai:read", 403)]
    [InlineData("ai:write", 404)]
    public async Task Post_PassesTheScopeCheckOnlyWithTheWriteScope(string scope, int expectedStatus)
    {
        // Arrange
        var user = await InviteKeyOwnerAsync();
        SignInWithBearer(_aiClient, await CreateKeyAsync(user, scope));

        // Act
        using var response = await _ai.PostAsync(UnknownGatewayPath, new { }, TestContext.Current.CancellationToken);

        // Assert
        ((int)response.StatusCode).Should().Be(expectedStatus);
    }
}
