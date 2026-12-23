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
/// The number of personal plugins a member may hold, 10 by default: an upload of a new name past it is refused, an
/// upload of an installed name replaces that plugin.
/// </summary>
[Trait("Category", "Settings")]
public class PersonalWebPluginLimitTests(
    AspireAppFixture fixture)
    : WebPluginTestBase(fixture)
{
    private const int PersonalMaxCount = 10;

    [Fact]
    public async Task UploadPersonalWebPlugin_AtTheLimit_RefusesANewNameButAcceptsAnInstalledOne()
    {
        // Arrange
        var user = await InviteMember(EmployeeType.User);

        for (var i = 0; i < PersonalMaxCount; i++)
        {
            await UploadPersonalAsync(user, $"personal-limit-{i:00}");
        }

        // Act
        using var overResponse = await WebPluginsTestData.UploadPluginAsync(
            _webApiClient, "personal-limit-over", true, TestContext.Current.CancellationToken);
        var (overStatus, overBody) = await WebPluginsTestData.ReadAsync(overResponse, TestContext.Current.CancellationToken);

        using var reuploadResponse = await WebPluginsTestData.UploadPluginAsync(
            _webApiClient, WebPluginsTestData.Manifest($"personal-limit-{PersonalMaxCount - 1:00}", "2.0.0"), true, TestContext.Current.CancellationToken);
        var (reuploadStatus, reuploadBody) = await WebPluginsTestData.ReadAsync(reuploadResponse, TestContext.Current.CancellationToken);

        var plugins = await ListPluginsAsync(personal: true);

        // Assert
        overStatus.Should().Be(400, overBody);
        overBody.Should().Contain("The number of plugins exceeds the limit").And.NotContain("Wrong plugin archive");
        reuploadStatus.Should().Be(200, reuploadBody);
        plugins.Should().HaveCount(PersonalMaxCount);
        plugins.Select(p => p.Name).Should().NotContain("personal-limit-over");
        plugins.Single(p => p.Name == $"personal-limit-{PersonalMaxCount - 1:00}").Version.Should().Be("2.0.0");
    }

    [Fact]
    public async Task UploadPersonalWebPlugin_TwoAtOnceOneBelowTheLimit_InstallsOnlyOne()
    {
        // Arrange
        var user = await InviteMember(EmployeeType.User);

        for (var i = 0; i < PersonalMaxCount - 1; i++)
        {
            await UploadPersonalAsync(user, $"personal-race-{i:00}");
        }

        // Act
        var responses = await Task.WhenAll(
            WebPluginsTestData.UploadPluginAsync(_webApiClient, "personal-race-a", true, TestContext.Current.CancellationToken),
            WebPluginsTestData.UploadPluginAsync(_webApiClient, "personal-race-b", true, TestContext.Current.CancellationToken));

        var statuses = responses.Select(r => (int)r.StatusCode).Order().ToList();
        foreach (var response in responses)
        {
            response.Dispose();
        }

        var plugins = await ListPluginsAsync(personal: true);

        // Assert
        statuses.Should().Equal(200, 400);
        plugins.Should().HaveCount(PersonalMaxCount);
    }
}
