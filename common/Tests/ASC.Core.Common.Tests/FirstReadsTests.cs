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

/// <summary>Who waits for whom in <see cref="FirstReads{TKey}"/>.</summary>
public class FirstReadsTests
{
    private readonly FirstReads<string> _reads = new();

    [Fact]
    public async Task EnterAsync_WhileTheFirstTurnIsHeld_Waits()
    {
        var first = await _reads.EnterAsync("a");
        var second = _reads.EnterAsync("a").AsTask();

        first.Waited.Should().BeFalse();
        second.IsCompleted.Should().BeFalse();

        first.Dispose();

        (await second).Waited.Should().BeTrue();
    }

    [Fact]
    public async Task EnterAsync_AfterTheFirstTurn_DoesNotWaitForTheSecond()
    {
        (await _reads.EnterAsync("a")).Dispose();

        using var second = await _reads.EnterAsync("a");
        var third = _reads.EnterAsync("a").AsTask();

        (await third.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).Waited.Should().BeTrue();
    }

    [Fact]
    public async Task EnterAsync_AnotherKey_IsAFirstTurn()
    {
        using var first = await _reads.EnterAsync("a");
        using var other = await _reads.EnterAsync("b");

        other.Waited.Should().BeFalse();
    }

    [Fact]
    public void Turn_NeverEntered_DidNotWait()
    {
        default(FirstReads<string>.Turn).Waited.Should().BeFalse();
    }
}
