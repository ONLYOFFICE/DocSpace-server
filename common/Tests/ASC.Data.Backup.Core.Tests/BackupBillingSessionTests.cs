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


namespace ASC.Data.Backup.Core.Tests;

/// <summary>
/// <c>BackupProgressItem.IsBillingSessionToExtend</c>: when a report of progress of a paid backup asks the billing
/// service to make its session last longer. The backup writer waits for the report, so after an attempt the next one
/// waits for the pause the item sets, whatever the outcome of the first.
/// </summary>
public class BackupBillingSessionTests
{
    private static readonly DateTime _now = new(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    // ends in more than an hour: not yet
    [InlineData(61, false)]
    [InlineData(60, false)]
    // ends in less than an hour, or has ended
    [InlineData(59, true)]
    [InlineData(0, true)]
    [InlineData(-5, true)]
    public void IsBillingSessionToExtend_NoAttemptBefore_DependsOnTheEndOfTheSession(int minutesToTheEnd, bool expected)
    {
        // Act
        var result = BackupProgressItem.IsBillingSessionToExtend(_now.AddMinutes(minutesToTheEnd), default, _now);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    // the pause after the last attempt is not over
    [InlineData(1, false)]
    // it ends now, or is over
    [InlineData(0, true)]
    [InlineData(-1, true)]
    public void IsBillingSessionToExtend_SessionAboutToEnd_WaitsForThePauseAfterTheLastAttempt(int secondsToTheEndOfThePause, bool expected)
    {
        // Act
        var result = BackupProgressItem.IsBillingSessionToExtend(_now.AddMinutes(10), _now.AddSeconds(secondsToTheEndOfThePause), _now);

        // Assert
        result.Should().Be(expected);
    }

    [Fact]
    public void IsBillingSessionToExtend_SessionExtendedByTheLastAttempt_IsNotAskedAgain()
    {
        // Act: the attempt set the pause and moved the end a day ahead
        var result = BackupProgressItem.IsBillingSessionToExtend(_now.AddHours(24), _now.AddMinutes(-1), _now);

        // Assert
        result.Should().BeFalse();
    }
}
