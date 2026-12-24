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
/// The sign-in settings with each value not weaker than its default, 5 attempts, 60 seconds of period and 60 of block:
/// a stricter value stays, a weaker one becomes the default, each on its own.
/// </summary>
public class LoginSettingsNotWeakerThanDefaultTests
{
    [Theory]
    [InlineData(4, 4)]
    [InlineData(5, 5)]
    [InlineData(6, 5)]
    public void TheAttempts_AreAtMostTheDefault(int set, int applied)
    {
        Applied(attempts: set).Should().Be((applied, 60, 60));
    }

    [Theory]
    [InlineData(59, 60)]
    [InlineData(60, 60)]
    [InlineData(61, 61)]
    public void ThePeriod_IsAtLeastTheDefault(int set, int applied)
    {
        Applied(period: set).Should().Be((5, applied, 60));
    }

    [Theory]
    [InlineData(59, 60)]
    [InlineData(60, 60)]
    [InlineData(61, 61)]
    public void TheBlock_IsAtLeastTheDefault(int set, int applied)
    {
        Applied(block: set).Should().Be((5, 60, applied));
    }

    private static (int Attempts, int Period, int Block) Applied(int attempts = 5, int period = 60, int block = 60)
    {
        var settings = new LoginSettings { AttemptCount = attempts, CheckPeriod = period, BlockTime = block }.NotWeakerThanDefault();

        return (settings.AttemptCount, settings.CheckPeriod, settings.BlockTime);
    }
}
