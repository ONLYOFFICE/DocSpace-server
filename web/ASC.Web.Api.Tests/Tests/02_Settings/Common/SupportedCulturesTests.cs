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

namespace ASC.Web.Api.Tests.Tests._02_Settings.Common;

/// <summary>
/// GET /api/2.0/settings/cultures — reading the portal's enabled cultures. Anonymous-allowed on
/// the product side; the TS suite exercises Owner and DocSpaceAdmin.
/// </summary>
[Trait("Category", "Settings")]
public class SupportedCulturesTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task GetSupportedCultures_Owner_ReturnsCultures()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);

        // Act
        var cultures = await _commonSettingsApi.GetSupportedCulturesAsync(TestContext.Current.CancellationToken);

        // Assert
        cultures.StatusCode.Should().Be(200);
        cultures.Response.Should().NotBeNullOrEmpty();
        cultures.Count.Should().BeGreaterThan(0);
        cultures.Response.Should().OnlyContain(culture => !string.IsNullOrEmpty(culture));
        cultures.Response.Should().Contain("en-US");
    }

    [Fact]
    public async Task GetSupportedCultures_DocSpaceAdmin_ReturnsCultures()
    {
        // Arrange
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _webApiClient.Authenticate(admin);

        // Act
        var cultures = await _commonSettingsApi.GetSupportedCulturesAsync(TestContext.Current.CancellationToken);

        // Assert
        cultures.StatusCode.Should().Be(200);
        cultures.Response.Should().NotBeNullOrEmpty();
        cultures.Count.Should().BeGreaterThan(0);
        cultures.Response.Should().Contain("en-US");
    }

    /// <summary>
    /// Bug 86009: the ETag of an answer must not be the MD5 of empty data; <c>CalculateEtagAsync</c> is reported to hash its stream without rewinding it, so the ETag of every answer is the
    /// MD5 of empty data (<c>D41D8CD98F00B204E9800998ECF8427E</c>).
    /// </summary>
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "86009")]
    public async Task GetSupportedCultures_ETag_IsNotTheMd5OfEmptyData()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);

        // Act
        using var response = await ConditionalGet.GetAsync(_webApiClient, "api/2.0/settings/cultures");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (ConditionalGet.Header(response, "ETag") ?? string.Empty).ToUpperInvariant().Should().NotContain("D41D8CD98F00B204E9800998ECF8427E");
    }
}
