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
/// GET /oauth2/authorize — the start of the authorization code flow ("Authorization request"), with the two
/// scenarios of the Java service's <c>AuthorizationServiceIT</c> that start it.
/// </summary>
[Trait("Category", "OAuth2")]
public class AuthorizeOAuthTests(
    AspireAppFixture fixture)
    : OAuth2TestBase(fixture)
{
    [Fact]
    public async Task AuthorizeOAuth_WithoutConsent_SetsTheClientStateCookie_AndDoesNotReachTheClient()
    {
        // Arrange
        var client = await CreateFlowClientAsync();

        // Act
        var response = await AuthorizeAsync(client.ClientId);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        ClientStateOf(response).Should().NotBeEmpty();
        LocationOf(response).Should().NotStartWith(RedirectUri);
    }

    [Fact]
    public async Task AuthorizeOAuth_UnknownClient_RedirectsWithClientNotFoundError()
    {
        // Arrange
        await ApplySignatureAsync(Owner);

        // Act
        var response = await AuthorizeAsync(Guid.NewGuid().ToString());

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        new Uri(LocationOf(response)).Query.Should().EndWith("error=client_not_found_error");
    }

    // Raw: the typed AuthorizeOAuth has no state parameter, an SDK defect.
    [Fact]
    public async Task AuthorizeOAuth_WithConsent_RedirectsToTheClient_WithACodeAndTheState()
    {
        // Arrange
        var client = await CreateFlowClientAsync();
        await CodeAsync(client.ClientId);

        // Act
        using var response = await FlowClient.GetAsync(AuthorizePath(client.ClientId) + "&state=abc", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        var location = response.Headers.Location!.OriginalString;
        location.Should().StartWith(RedirectUri + "?");
        QueryOf(location)["code"].Should().NotBeNullOrEmpty();
        QueryOf(location)["state"].Should().Be("abc");
    }

    [Fact]
    public async Task AuthorizeOAuth_WithoutSignature_RedirectsToTheLoginPage_WithTheClientId()
    {
        // Arrange
        var client = await CreateFlowClientAsync();
        ApplySignature(null);

        // Act
        var response = await AuthorizeAsync(client.ClientId);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        var location = new Uri(LocationOf(response));
        location.AbsolutePath.Should().Be("/login");
        HttpUtility.ParseQueryString(location.Query)["client_id"].Should().Be(client.ClientId);
    }

    // Raw: the typed call sends no X-Disable-Redirect header and reads no empty 200 body.
    [Fact]
    public async Task AuthorizeOAuth_WithTheDisableRedirectHeader_Answers200_WithTheTargetInAHeader()
    {
        // Arrange
        var client = await CreateFlowClientAsync();
        await CodeAsync(client.ClientId);
        using var request = new HttpRequestMessage(HttpMethod.Get, AuthorizePath(client.ClientId));
        request.Headers.Add("X-Disable-Redirect", "true");

        // Act
        using var response = await FlowClient.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.GetValues("X-Redirect-URI").Single().Should().StartWith(RedirectUri + "?code=");
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().BeEmpty();
    }

    private static string AuthorizePath(string clientId)
    {
        return $"oauth2/authorize?response_type=code&client_id={clientId}&redirect_uri={Uri.EscapeDataString(RedirectUri)}&scope={Uri.EscapeDataString(DefaultScope)}";
    }
}
