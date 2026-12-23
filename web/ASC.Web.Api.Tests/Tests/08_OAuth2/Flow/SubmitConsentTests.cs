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
/// POST /oauth2/authorize — the consent form ("Submitting a consent"), with the two consent scenarios of the Java
/// service's <c>AuthorizationServiceIT</c>.
/// </summary>
[Trait("Category", "OAuth2")]
public class SubmitConsentTests(
    AspireAppFixture fixture)
    : OAuth2TestBase(fixture)
{
    [Fact]
    public async Task SubmitConsent_ToTheRequestedScope_RedirectsToTheClientWithACode()
    {
        // Arrange
        var client = await CreateFlowClientAsync();
        var started = await AuthorizeAsync(client.ClientId);

        // Act
        var (status, location) = await ConsentAsync(client.ClientId, ClientStateOf(started));

        // Assert
        status.Should().Be(HttpStatusCode.Redirect);
        location.Should().StartWith(RedirectUri + "?");
        QueryOf(location)["code"].Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task SubmitConsent_IsStored_TheNextAuthorizationGoesStraightToTheClient()
    {
        // Arrange
        var client = await CreateFlowClientAsync();
        await CodeAsync(client.ClientId);

        // Act
        var again = await AuthorizeAsync(client.ClientId);

        // Assert
        again.StatusCode.Should().Be(HttpStatusCode.Redirect);
        LocationOf(again).Should().StartWith(RedirectUri + "?code=");
    }

    [Fact]
    public async Task SubmitConsent_WithAnInvalidState_RedirectsWithAnError()
    {
        // Arrange
        var client = await CreateFlowClientAsync();
        await AuthorizeAsync(client.ClientId);

        // Act
        var (status, location) = await ConsentAsync(client.ClientId, "invalid-state-value");

        // Assert
        status.Should().Be(HttpStatusCode.Redirect);
        location.Should().Contain("error=");
        QueryOf(location)["code"].Should().BeNull();
    }
}
