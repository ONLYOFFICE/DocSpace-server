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
/// What the restore of the white-label logos leaves in the settings (bug 86358). It used to reset the seven original
/// slots by name, so the eight editor slots added later kept their extension and <c>default: false</c>.
/// </summary>
public class TenantWhiteLabelSettingsResetTests
{
    /// <summary>Every slot of the enum, in both themes.</summary>
    public static TheoryData<WhiteLabelLogoType, bool> AllSlots
    {
        get
        {
            var data = new TheoryData<WhiteLabelLogoType, bool>();

            foreach (var type in Enum.GetValues<WhiteLabelLogoType>())
            {
                data.Add(type, false);
                data.Add(type, true);
            }

            return data;
        }
    }

    [Theory]
    [Trait("Bug", "86358")]
    [MemberData(nameof(AllSlots))]
    public void ResetLogos_EverySlotCustomised_EverySlotIsDefaultWithoutExtension(WhiteLabelLogoType type, bool dark)
    {
        // Arrange
        var settings = new TenantWhiteLabelSettings();

        foreach (var slot in Enum.GetValues<WhiteLabelLogoType>())
        {
            settings.SetExt(slot, "png", false);
            settings.SetExt(slot, "png", true);
            settings.SetIsDefault(slot, false);
        }

        // Act
        settings.ResetLogos();

        // Assert
        settings.GetIsDefault(type).Should().BeTrue();

        if (type != WhiteLabelLogoType.Notification)
        {
            settings.GetExt(type, dark).Should().BeNull("no stored file is left for the slot");
        }
    }
}
