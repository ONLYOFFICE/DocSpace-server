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
/// <c>PUT api/2.0/settings/whitelabel/logos/restore</c> after logos were saved on a portal whose plan has the
/// customization option.
/// </summary>
public class WhiteLabelLogosRestoreTests(AspireAppFixture fixture) : WhiteLabelLogosTestBase(fixture)
{
    // The slots with a dark variant; the others ignore a dark image.
    private static readonly int[] _slotsWithDarkVariant = [1, 2, 6, 7];

    /// <summary>
    /// Bug 86358: the restore marked only the seven original slots as default, so after it the eight editor slots
    /// (spreadsheet, presentation, PDF and diagram, normal and embedded) still reported <c>default: false</c>. The
    /// restore now resets every slot of <c>WhiteLabelLogoType</c>.
    /// </summary>
    [Fact]
    [Trait("Bug", "86358")]
    public async Task RestoreWhiteLabelLogos_EverySlotSaved_MarksEverySlotDefault()
    {
        // Arrange: every slot but the letter one, which is built from the login-page logo, gets an image of its own
        await PayForCustomizationAsync();

        var entries = Enum.GetValues<WhiteLabelLogoType>()
            .Where(type => type != WhiteLabelLogoType.Notification)
            .Select(type => (int)type)
            .Select(slot => new ItemKeyValuePairStringLogoRequestDto(
                slot.ToString(CultureInfo.InvariantCulture),
                new LogoRequestDto(light: PngImage, dark: _slotsWithDarkVariant.Contains(slot) ? PngImage : "")))
            .ToList();

        await Rebranding.SaveWhiteLabelSettingsAsync(
            whiteLabelRequestDto: new WhiteLabelRequestDto(logo: entries),
            cancellationToken: TestContext.Current.CancellationToken);

        (await GetIsDefaultBySlotAsync()).Should().OnlyContain(slot => !slot.Value, "every slot holds a saved image before the restore");

        // Act
        var restored = (await Rebranding.RestoreWhiteLabelLogosAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        restored.Should().BeTrue();

        var isDefault = await GetIsDefaultBySlotAsync();
        isDefault.Should().HaveCount(16);
        isDefault.Should().OnlyContain(slot => slot.Value, "the restore brings back the built-in image of every slot");
    }
}
