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

namespace ASC.Web.Api.Billing.Tests.Tests.Rebranding;

/// <summary>
/// <c>POST api/2.0/settings/whitelabel/logos/savefromfiles</c> on a portal whose plan has the customization option.
/// </summary>
/// <remarks>
/// Over raw HTTP: the generated <c>SaveWhiteLabelSettingsFromFilesAsync</c> takes no files, since the operation reads
/// them from the form, so the SDK cannot send a request that reaches the save.
/// </remarks>
public class WhiteLabelLogosSaveFromFilesTests(AspireAppFixture fixture) : WhiteLabelLogosTestBase(fixture)
{
    [Fact]
    public async Task SaveWhiteLabelSettingsFromFiles_DarkFileForSlotWithoutDarkVariant_KeepsTheBuiltInLogo()
    {
        // Arrange
        await PayForCustomizationAsync();

        // Act
        await SaveFromFileAsync("3.dark.png");

        // Assert
        (await GetIsDefaultBySlotAsync())["Favicon"].Should().BeTrue("the favicon has no dark variant, so nothing was stored for it");
    }

    [Fact]
    public async Task SaveWhiteLabelSettingsFromFiles_LightFile_StoresTheLogo()
    {
        // Arrange
        await PayForCustomizationAsync();

        // Act
        await SaveFromFileAsync("3.png");

        // Assert
        (await GetIsDefaultBySlotAsync())["Favicon"].Should().BeFalse("the file is the light favicon");
    }

    /// <summary>
    /// Bug 84674: a file name that does not start with the numeric logo slot makes the server's own
    /// <c>Convert.ToInt32</c> on the name throw, which surfaces as an unhandled 500 instead of a validation error.
    /// </summary>
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "84674")]
    public async Task SaveWhiteLabelSettingsFromFiles_FileNameWithoutLeadingSlot_ReturnsBadRequest()
    {
        // Arrange
        await PayForCustomizationAsync();
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Convert.FromBase64String(PngBase64));
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(file, "file", "weird-name.png");

        // Act
        using var response = await _webApiClient.PostAsync(
            "api/2.0/settings/whitelabel/logos/savefromfiles", content, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private async Task SaveFromFileAsync(string fileName)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Convert.FromBase64String(PngBase64));
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(file, "file", fileName);

        using var response = await _webApiClient.PostAsync(
            "api/2.0/settings/whitelabel/logos/savefromfiles", content, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
    }
}
