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
/// Personal web plugins while the portal limits developer tools to administrators
/// (<c>POST api/2.0/settings/devtoolsaccess</c> with <c>limitedAccessForUsers</c>): as with API keys, only a DocSpace
/// admin may upload a personal plugin or switch one on or change its settings, and a member keeps listing, switching
/// off and deleting the personal plugins installed before. The personal calls are raw HTTP: the generated client has no <c>personal</c> parameter yet.
/// </summary>
[Trait("Category", "Settings")]
public class PersonalWebPluginDevToolsTests(
    AspireAppFixture fixture)
    : WebPluginTestBase(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(EmployeeType.User)]
    [InlineData(EmployeeType.RoomAdmin)]
    public async Task UploadPersonalWebPlugin_NotAdminWhileDevToolsLimited_ForbiddenAndNotInstalled(EmployeeType employeeType)
    {
        // Arrange
        const string pluginName = "personal-devtools-refused";
        var member = await InviteMember(employeeType);
        await SetDevToolsLimitedAsync(true);

        try
        {
            // Act
            await _webApiClient.Authenticate(member);
            using var response = await WebPluginsTestData.UploadPluginAsync(_webApiClient, pluginName, true, Ct);
            var (status, body) = await WebPluginsTestData.ReadAsync(response, Ct);
            var personalPlugins = await ListPluginsAsync(personal: true);

            // Assert
            status.Should().Be(403, body);
            body.Should().Contain("Access denied");
            personalPlugins.Should().NotContain(x => x.Name == pluginName);
        }
        finally
        {
            await SetDevToolsLimitedAsync(false);
        }
    }

    [Fact]
    public async Task UploadPersonalWebPlugin_DocSpaceAdminWhileDevToolsLimited_Installed()
    {
        // Arrange
        const string pluginName = "personal-devtools-admin";
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await SetDevToolsLimitedAsync(true);

        try
        {
            // Act
            await UploadPersonalAsync(admin, pluginName);
            var personalPlugins = await ListPluginsAsync(personal: true);

            // Assert
            personalPlugins.Should().ContainSingle(x => x.Name == pluginName && x.Personal && x.Enabled);
        }
        finally
        {
            await SetDevToolsLimitedAsync(false);
        }
    }

    [Fact]
    public async Task PersonalWebPlugin_UploadedBeforeDevToolsLimited_ReuploadForbiddenPluginListedSwitchedOffAndDeleted()
    {
        // Arrange
        const string pluginName = "personal-devtools-kept";
        var user = await InviteMember(EmployeeType.User);
        await UploadPersonalAsync(user, pluginName);
        await SetDevToolsLimitedAsync(true);

        try
        {
            // Act
            await _webApiClient.Authenticate(user);
            using var reuploadResponse = await WebPluginsTestData.UploadPluginAsync(
                _webApiClient, WebPluginsTestData.Manifest(pluginName, "2.0.0"), true, Ct);
            var (reuploadStatus, reuploadBody) = await WebPluginsTestData.ReadAsync(reuploadResponse, Ct);
            var available = await ListPluginsAsync();
            var kept = await GetPluginAsync(pluginName, personal: true);

            using var updateResponse = await _webApiClient.PutAsJsonAsync(
                $"api/2.0/settings/webplugins/{pluginName}?personal=true", new { enabled = false, settings = "" }, Ct);
            var (updateStatus, updateBody) = await WebPluginsTestData.ReadAsync(updateResponse, Ct);
            var switchedOff = await GetPluginAsync(pluginName, personal: true);

            using var deleteResponse = await _webApiClient.DeleteAsync($"api/2.0/settings/webplugins/{pluginName}?personal=true", Ct);
            var (deleteStatus, deleteBody) = await WebPluginsTestData.ReadAsync(deleteResponse, Ct);
            var personalPlugins = await ListPluginsAsync(personal: true);

            // Assert
            reuploadStatus.Should().Be(403, reuploadBody);
            reuploadBody.Should().Contain("Access denied");
            available.Should().ContainSingle(x => x.Name == pluginName && x.Personal && x.Enabled);
            kept.Version.Should().Be("1.0.0");
            updateStatus.Should().Be(200, updateBody);
            switchedOff.Enabled.Should().BeFalse();
            deleteStatus.Should().Be(200, deleteBody);
            personalPlugins.Should().NotContain(x => x.Name == pluginName);
        }
        finally
        {
            await SetDevToolsLimitedAsync(false);
        }
    }

    [Theory]
    [InlineData(EmployeeType.User)]
    [InlineData(EmployeeType.RoomAdmin)]
    public async Task UpdatePersonalWebPlugin_SwitchOnOrNewSettingsWhileDevToolsLimited_ForbiddenAndStateKept(EmployeeType employeeType)
    {
        // Arrange
        var pluginName = $"personal-devtools-state-{employeeType}".ToLowerInvariant();
        const string settings = "{\"apiKey\":\"before\"}";
        var member = await InviteMember(employeeType);
        await UploadPersonalAsync(member, pluginName);
        await _webApiClient.Authenticate(member);
        var saved = await PutPersonalAsync(pluginName, true, settings);
        saved.Status.Should().Be(200, saved.Body);
        await SetDevToolsLimitedAsync(true);

        try
        {
            // Act
            await _webApiClient.Authenticate(member);
            var switchOff = await PutPersonalAsync(pluginName, false, settings);
            var switchOn = await PutPersonalAsync(pluginName, true, settings);
            var newSettings = await PutPersonalAsync(pluginName, false, "{\"apiKey\":\"after\"}");
            var plugin = await GetPluginAsync(pluginName, personal: true);

            // Assert
            switchOff.Status.Should().Be(200, switchOff.Body);
            switchOn.Status.Should().Be(403, switchOn.Body);
            switchOn.Body.Should().Contain("Access denied");
            newSettings.Status.Should().Be(403, newSettings.Body);
            newSettings.Body.Should().Contain("Access denied");
            plugin.Enabled.Should().BeFalse();
            plugin.Settings.Should().Be(settings);
        }
        finally
        {
            await SetDevToolsLimitedAsync(false);
        }
    }

    private async Task<(int Status, string Body)> PutPersonalAsync(string pluginName, bool enabled, string settings)
    {
        using var response = await _webApiClient.PutAsJsonAsync(
            $"api/2.0/settings/webplugins/{pluginName}?personal=true", new { enabled, settings }, Ct);

        return await WebPluginsTestData.ReadAsync(response, Ct);
    }

    /// <summary>Limits developer tools to administrators, or lifts the limit, as the owner and leaves the client on the owner.</summary>
    private async Task SetDevToolsLimitedAsync(bool limited)
    {
        await _webApiClient.Authenticate(Owner);
        await _securityAccessToDevToolsApi.SetTenantDevToolsAccessSettingsAsync(new TenantDevToolsAccessSettingsRequestDto(limited), Ct);
    }
}
