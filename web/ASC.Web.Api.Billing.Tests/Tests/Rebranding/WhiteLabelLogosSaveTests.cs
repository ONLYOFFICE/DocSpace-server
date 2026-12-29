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
/// <c>POST api/2.0/settings/whitelabel/logos/save</c> on a portal whose plan has the customization option.
/// </summary>
public class WhiteLabelLogosSaveTests(AspireAppFixture fixture) : WhiteLabelLogosTestBase(fixture)
{
    /// <summary>
    /// Bug 86345: an entry without images ended the loop over the entries, so the entries after it were not stored,
    /// while the call still answered <c>true</c>. Such an entry is now skipped and the loop goes on with the next one.
    /// </summary>
    [Fact]
    [Trait("Bug", "86345")]
    public async Task SaveWhiteLabelSettings_EntryWithoutImagesBeforeAnImage_StoresTheImage()
    {
        // Arrange
        await PayForCustomizationAsync();

        var request = new WhiteLabelRequestDto(logo:
        [
            new ItemKeyValuePairStringLogoRequestDto("1", new LogoRequestDto(light: "", dark: "")),
            new ItemKeyValuePairStringLogoRequestDto("3", new LogoRequestDto(light: PngImage, dark: ""))
        ]);

        // Act
        var saved = (await Rebranding.SaveWhiteLabelSettingsAsync(
            whiteLabelRequestDto: request,
            cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        saved.Should().BeTrue();

        var isDefault = await GetIsDefaultBySlotAsync();
        isDefault["Favicon"].Should().BeFalse("the entry of slot 3 carries an image");
        isDefault["LightSmall"].Should().BeTrue("the entry of slot 1 carries no image");
    }

    [Fact]
    public async Task SaveWhiteLabelSettings_OnlyDarkImageForSlotWithoutDarkVariant_KeepsTheBuiltInLogo()
    {
        // Arrange
        await PayForCustomizationAsync();

        var request = new WhiteLabelRequestDto(logo:
        [
            new ItemKeyValuePairStringLogoRequestDto("3", new LogoRequestDto(light: "", dark: PngImage))
        ]);

        // Act
        var saved = (await Rebranding.SaveWhiteLabelSettingsAsync(
            whiteLabelRequestDto: request,
            cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        saved.Should().BeTrue();

        (await GetIsDefaultBySlotAsync())["Favicon"].Should().BeTrue("the favicon has no dark variant, so nothing was stored for it");
    }

    [Fact]
    public async Task SaveWhiteLabelSettings_OnlyDarkImageForSlotWithDarkVariant_StoresTheDarkImage()
    {
        // Arrange
        await PayForCustomizationAsync();

        var request = new WhiteLabelRequestDto(logo:
        [
            new ItemKeyValuePairStringLogoRequestDto("1", new LogoRequestDto(light: "", dark: PngImage))
        ]);

        // Act
        await Rebranding.SaveWhiteLabelSettingsAsync(
            whiteLabelRequestDto: request,
            cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        (await GetIsDefaultBySlotAsync())["LightSmall"].Should().BeFalse("the header slot has a dark variant");

        var header = (await Rebranding.GetWhiteLabelLogosAsync(isDark: true, cancellationToken: TestContext.Current.CancellationToken))
            .Response.Single(logo => logo.Name == "LightSmall");
        header.Path.Dark.Should().Contain("dark_lightsmall.png");
    }

    /// <summary>
    /// A <c>data:</c> URI of a format other than PNG, JPEG and SVG is taken for the name of a staged file, which does not exist.
    /// </summary>
    [Fact]
    public async Task SaveWhiteLabelSettings_DataUriOfAnUnsupportedFormat_AnswersNotFoundAndStoresNothing()
    {
        // Arrange
        await PayForCustomizationAsync();

        var request = new WhiteLabelRequestDto(logo:
        [
            new ItemKeyValuePairStringLogoRequestDto("3", new LogoRequestDto(light: "data:image/gif;base64," + PngBase64, dark: ""))
        ]);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await Rebranding.SaveWhiteLabelSettingsAsync(
                whiteLabelRequestDto: request,
                cancellationToken: TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(404);
        (await GetIsDefaultBySlotAsync())["Favicon"].Should().BeTrue("nothing was stored");
    }
}
