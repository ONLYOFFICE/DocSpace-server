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

namespace ASC.Web.Api.Tests.Tests._08_OAuth2.ClientManagement;

/// <summary>
/// DELETE /api/2.0/clients/{clientId}/revoke — revoking a client with no prior consent still
/// succeeds, there is simply nothing to invalidate; a consent given through the authorization flow
/// is removed (the revoke scenario of the Java <c>AbstractRegistrationServiceIT</c>).
/// </summary>
[Trait("Category", "OAuth2")]
public class RevokeUserClientTests(
    AspireAppFixture fixture)
    : ClientManagementTestBase(fixture)
{
    [Fact]
    public async Task RevokeUserClient_WithoutPriorConsent_ReturnsOk()
    {
        // Arrange
        var created = await CreateClientAsAsync();

        // Act
        var result = await _clientManagementApi.RevokeUserClientWithHttpInfoAsync(
            created.ClientId, TestContext.Current.CancellationToken);

        // Assert
        result.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RevokeUserClient_AfterAConsent_RemovesIt_AndTheNextAuthorizationAsksAgain()
    {
        // Arrange
        var client = await CreateFlowClientAsync();
        await CodeAsync(client.ClientId);
        var before = await AuthorizeAsync(client.ClientId);

        // Act
        var result = await _clientManagementApi.RevokeUserClientWithHttpInfoAsync(client.ClientId, TestContext.Current.CancellationToken);

        // Assert
        result.StatusCode.Should().Be(HttpStatusCode.OK);
        LocationOf(before).Should().StartWith(RedirectUri + "?code=", "the consent stood before the revoke");
        var after = await AuthorizeAsync(client.ClientId);
        LocationOf(after).Should().NotStartWith(RedirectUri);
        ClientStateOf(after).Should().NotBeEmpty();
        // Raw, as ClientQueryingTestBase explains: the typed page cannot read the null cursor of an empty list.
        using var listed = await _identityClient.GetAsync("api/2.0/clients/consents?limit=50", TestContext.Current.CancellationToken);
        (await JsonOf(listed)).GetProperty("data").EnumerateArray().Should().BeEmpty();
    }
}
