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


namespace ASC.Core.Common.Tests;

/// <summary>
/// Which stored file extension each white-label logo slot reads (bug 85967). The extension is part of the
/// stored file name, so a slot that reads another slot's extension looks for a file that is not there and
/// falls back to the built-in logo.
/// </summary>
public class TenantWhiteLabelSettingsExtTests
{
    /// <summary>
    /// Every slot with a stored image, in both themes. <c>Notification</c> has no stored extension: it is
    /// always built as <c>png</c>.
    /// </summary>
    public static TheoryData<WhiteLabelLogoType, bool> StoredSlots
    {
        get
        {
            var data = new TheoryData<WhiteLabelLogoType, bool>();

            foreach (var (type, dark) in AllStoredSlots())
            {
                data.Add(type, dark);
            }

            return data;
        }
    }

    /// <summary>
    /// Every slot is given an extension of its own, so a slot that reads the extension of another slot or
    /// theme gets that slot's value. Before the fix the light <c>SpreadsheetEditorEmbed</c> and
    /// <c>PdfEditorEmbed</c> slots read the extension of the regular <c>SpreadsheetEditor</c> and
    /// <c>PdfEditor</c> slots.
    /// </summary>
    [Theory]
    [Trait("Bug", "85967")]
    [MemberData(nameof(StoredSlots))]
    public void GetExt_EverySlotStoredWithItsOwnExtension_ReturnsTheSlotsOwn(WhiteLabelLogoType type, bool dark)
    {
        // Arrange
        var settings = new TenantWhiteLabelSettings();

        foreach (var (slot, slotDark) in AllStoredSlots())
        {
            settings.SetExt(slot, ExtensionOf(slot, slotDark), slotDark);
        }

        // Act
        var ext = settings.GetExt(type, dark);

        // Assert
        ext.Should().Be(ExtensionOf(type, dark));
    }

    private static IEnumerable<(WhiteLabelLogoType Type, bool Dark)> AllStoredSlots()
    {
        foreach (var type in Enum.GetValues<WhiteLabelLogoType>())
        {
            if (type == WhiteLabelLogoType.Notification)
            {
                continue;
            }

            yield return (type, false);
            yield return (type, true);
        }
    }

    private static string ExtensionOf(WhiteLabelLogoType type, bool dark)
    {
        return $"{type}-{(dark ? "dark" : "light")}".ToLowerInvariant();
    }
}
