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
/// POST /api/2.0/settings/webplugins?system=true while another portal of the installation holds a portal plugin with
/// the same <c>name</c> or <c>pluginName</c>: the upload compared the package with the plugins of the uploading portal
/// only, so it was accepted. With the same <c>name</c>, the installation-wide plugin hid the other portal's own plugin,
/// and a delete on that portal removed the installation-wide plugin from every portal. With the same
/// <c>pluginName</c>, both scripts claimed one JavaScript object on that portal. The upload now compares the package
/// with the portal plugins of every portal of the installation.
/// </summary>
/// <remarks>
/// An installation-wide plugin is listed by every portal of the run, so the class shares the non-parallel collection
/// of <see cref="WebPluginInstallationWideStateTests"/>.
/// </remarks>
[Trait("Category", "Settings")]
[Collection(nameof(InstallationWidePluginsCollection))]
public class WebPluginInstallationWideUploadTests(
    AspireAppFixture fixture)
    : WebPluginTestBase(fixture)
{
    [Trait("Bug", "86347")]
    [Theory]
    [InlineData("iw-taken-name", "iw-taken-name", "IwTakenNameSystem")]
    [InlineData("iw-taken-js", "iw-taken-js-system", "iwtakenjs")]
    public async Task Upload_SystemPluginClashingWithAnotherPortalsPlugin_ReturnsPluginAlreadyExist(string portalPluginName, string systemName, string systemPluginName)
    {
        // Arrange
        using var anotherPortal = await Fixture.CreatePortalAsync(TestContext.Current.CancellationToken);
        await anotherPortal.WebApiHttpClient.Authenticate(anotherPortal.Owner);
        await WebPluginsTestData.UploadOkAsync(anotherPortal.WebApiHttpClient, WebPluginsTestData.Manifest(portalPluginName), TestContext.Current.CancellationToken);
        var manifest = WebPluginsTestData.Manifest(systemName);
        manifest["pluginName"] = systemPluginName;
        await _webApiClient.Authenticate(Owner);

        try
        {
            // Act
            using var response = await WebPluginsTestData.UploadPluginAsync(_webApiClient, $"{WebPluginsTestData.UploadPath}?system=true", manifest, TestContext.Current.CancellationToken);
            var (status, body) = await WebPluginsTestData.ReadAsync(response, TestContext.Current.CancellationToken);

            // Assert
            status.Should().Be(400, body);
            body.Should().Contain("Plugin already exist").And.NotContain("Wrong plugin archive");
            (await ListPluginsAsync()).Select(p => p.Name).Should().NotContain(systemName);
            (await ListPluginsAsync(webApi: anotherPortal.WebApi)).Should().ContainSingle(p => p.Name == portalPluginName)
                .Which.System.Should().BeFalse();
        }
        finally
        {
            if ((await ListPluginsAsync()).Any(p => p.Name == systemName && p.System))
            {
                await _webpluginsApi.DeleteWebPluginWithHttpInfoAsync(systemName, cancellationToken: TestContext.Current.CancellationToken);
            }
        }
    }
}
