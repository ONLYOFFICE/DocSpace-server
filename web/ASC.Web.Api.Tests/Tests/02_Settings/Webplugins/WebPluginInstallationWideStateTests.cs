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

/// <summary>Not run in parallel: xUnit runs it after the parallel collections, so nothing else is running then.</summary>
[CollectionDefinition(nameof(InstallationWidePluginsCollection), DisableParallelization = true)]
public class InstallationWidePluginsCollection;

/// <summary>
/// PUT /api/2.0/settings/webplugins/{name} for an installation-wide plugin: an installation-wide plugin keeps its
/// manifest's <c>enabled</c> while the portal stores no state for it, and switching it off without settings removed
/// that state, so a manifest declaring <c>"enabled": true</c> switched the plugin back on. The portal now keeps an
/// off row for an installation-wide plugin.
/// </summary>
/// <remarks>
/// An installation-wide plugin is listed by every portal of the run and counts toward each portal's plugin limit, so
/// the class runs alone.
/// </remarks>
[Trait("Category", "Settings")]
[Collection(nameof(InstallationWidePluginsCollection))]
public class WebPluginInstallationWideStateTests(
    AspireAppFixture fixture)
    : WebPluginTestBase(fixture)
{
    [Trait("Bug", "85928")]
    [Fact]
    public async Task Update_SystemPluginWhoseManifestDeclaresEnabled_StaysOffWhenSwitchedOffWithoutSettings()
    {
        // Arrange
        const string pluginName = "state-system-manifest";
        var manifest = WebPluginsTestData.Manifest(pluginName);
        manifest["enabled"] = true;
        await _webApiClient.Authenticate(Owner);

        try
        {
            using (var upload = await WebPluginsTestData.UploadPluginAsync(_webApiClient, $"{WebPluginsTestData.UploadPath}?system=true", manifest, TestContext.Current.CancellationToken))
            {
                var (status, body) = await WebPluginsTestData.ReadAsync(upload, TestContext.Current.CancellationToken);
                status.Should().Be(200, body);
            }

            // Act
            await UpdatePluginAsync(pluginName, false, "");

            // Assert
            var plugin = await GetPluginAsync(pluginName);
            plugin.System.Should().BeTrue();
            plugin.Enabled.Should().BeFalse();
        }
        finally
        {
            if ((await ListPluginsAsync()).Any(p => p.Name == pluginName))
            {
                await _webpluginsApi.DeleteWebPluginWithHttpInfoAsync(pluginName, cancellationToken: TestContext.Current.CancellationToken);
            }
        }
    }
}
