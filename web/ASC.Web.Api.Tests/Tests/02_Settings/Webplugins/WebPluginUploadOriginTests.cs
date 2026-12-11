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

namespace ASC.Web.Api.Tests.Tests._02_Settings.Webplugins;

/// <summary>
/// Where an upload of a web plugin may come from. A request that carries ambient credentials (the session cookie or
/// Basic) is refused unless it comes from a portal page, by <c>Sec-Fetch-Site</c> or, without it, by <c>Origin</c>; a
/// request signed in with a bearer token is accepted from anywhere. The stand picks the portal by <c>Origin</c>, so a
/// request with another site's <c>Origin</c> reaches no portal at all, and the check of <c>Origin</c> in the API is not
/// reachable here.
/// </summary>
[Trait("Category", "Settings")]
public class WebPluginUploadOriginTests(
    AspireAppFixture fixture)
    : WebPluginTestBase(fixture)
{
    [Theory]
    [InlineData("Sec-Fetch-Site", "cross-site", true)]
    [InlineData("Sec-Fetch-Site", "same-site", true)]
    [InlineData("Sec-Fetch-Site", "cross-site", false)]
    public async Task UploadWebPlugin_RequestFromAnotherSite_Forbidden(string header, string value, bool personal)
    {
        // Arrange
        var user = personal ? await InviteMember(EmployeeType.User) : Owner;
        await _webApiClient.Authenticate(user);

        // Act
        using var response = await WebPluginsTestData.UploadPluginAsync(
            _webApiClient, "cross-site-autotest", personal, TestContext.Current.CancellationToken, AuthCookie(user), (header, value));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))
            .Should().Contain("Access denied");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UploadWebPlugin_CookieWithAnotherSiteOriginAndNoFetchSite_RefusedAndNotInstalled(bool personal)
    {
        // Arrange
        var pluginName = personal ? "other-origin-personal-autotest" : "other-origin-portal-autotest";
        var user = personal ? await InviteMember(EmployeeType.User) : Owner;
        await _webApiClient.Authenticate(user);

        // Act
        using var response = await WebPluginsTestData.UploadPluginAsync(
            _webApiClient, pluginName, personal, TestContext.Current.CancellationToken, AuthCookie(user), ("Origin", "https://another-site.example"));
        var plugins = await ListPluginsAsync(personal: personal);

        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden);
        plugins.Should().NotContain(x => x.Name == pluginName);
    }

    [Theory]
    [InlineData("same-origin")]
    [InlineData("none")]
    public async Task UploadPersonalWebPlugin_RequestFromPortalPage_Installed(string fetchSite)
    {
        // Arrange
        var pluginName = $"{fetchSite}-autotest";
        var user = await InviteMember(EmployeeType.User);
        await _webApiClient.Authenticate(user);

        // Act
        using var response = await WebPluginsTestData.UploadPluginAsync(
            _webApiClient, pluginName, true, TestContext.Current.CancellationToken, AuthCookie(user), ("Sec-Fetch-Site", fetchSite));
        var personalPlugins = await ListPluginsAsync(personal: true);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        personalPlugins.Should().ContainSingle(x => x.Name == pluginName && x.Personal);
    }

    [Fact]
    public async Task UploadPersonalWebPlugin_CookieWithPortalOrigin_Installed()
    {
        // Arrange
        const string pluginName = "portal-origin-autotest";
        var user = await InviteMember(EmployeeType.User);
        await _webApiClient.Authenticate(user);

        // Act
        using var response = await WebPluginsTestData.UploadPluginAsync(
            _webApiClient, pluginName, true, TestContext.Current.CancellationToken, AuthCookie(user));
        var personalPlugins = await ListPluginsAsync(personal: true);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        personalPlugins.Should().ContainSingle(x => x.Name == pluginName && x.Personal);
    }

    [Fact]
    public async Task UploadPersonalWebPlugin_BearerFromAnotherSite_Installed()
    {
        // Arrange
        const string pluginName = "bearer-autotest";
        await _webApiClient.Authenticate(await InviteMember(EmployeeType.User));

        // Act
        using var response = await WebPluginsTestData.UploadPluginAsync(
            _webApiClient, pluginName, true, TestContext.Current.CancellationToken, ("Sec-Fetch-Site", "cross-site"));
        var personalPlugins = await ListPluginsAsync(personal: true);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        personalPlugins.Should().ContainSingle(x => x.Name == pluginName && x.Personal);
    }

    private static (string Name, string Value) AuthCookie(User user)
    {
        return ("Cookie", $"asc_auth_key={user.Token}");
    }
}
