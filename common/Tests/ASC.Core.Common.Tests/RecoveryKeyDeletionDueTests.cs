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

/// <summary>What the background pass owes a recovery key at a moment: nothing, the letter of the last 24 hours, or the deletion.</summary>
public class RecoveryKeyDeletionDueTests
{
    private static readonly DateTime _now = new(2030, 3, 5, 12, 0, 0, DateTimeKind.Utc);

    private static readonly RecoveryKeySettings _disabled = new() { Id = Guid.NewGuid(), State = RecoveryKeyState.Disabled };

    [Theory]
    [InlineData(24 * 60 + 1, false, false)]
    [InlineData(24 * 60, true, false)]
    [InlineData(1, true, false)]
    [InlineData(0, false, true)]
    [InlineData(-1, false, true)]
    public void TheMinutesLeft_Decide(int minutesLeft, bool notice, bool deletion)
    {
        var key = _disabled with { DeletesOn = _now.AddMinutes(minutesLeft) };

        key.IsDeletionNoticeDue(_now).Should().Be(notice);
        key.IsDeletionDue(_now).Should().Be(deletion);
    }

    [Fact]
    public void AnOwnerWhoWasTold_IsNotToldAgain_AndTheKeyIsDeletedAllTheSame()
    {
        var told = _disabled with { DeletesOn = _now.AddHours(1), DeletionNoticeOn = _now.AddHours(-1) };

        told.IsDeletionNoticeDue(_now).Should().BeFalse();
        told.IsDeletionDue(_now.AddHours(1)).Should().BeTrue();
    }

    [Fact]
    public void AnActiveKey_AndARecordWithoutAKey_AreOwedNothing()
    {
        RecoveryKeySettings[] keys = [_disabled with { State = RecoveryKeyState.Active }, _disabled with { Id = Guid.Empty }];

        foreach (var left in new[] { 1, -1 })
        {
            keys.Select(k => k with { DeletesOn = _now.AddMinutes(left) }).Should().AllSatisfy(key =>
            {
                key.IsDeletionNoticeDue(_now).Should().BeFalse();
                key.IsDeletionDue(_now).Should().BeFalse();
            });
        }
    }
}
