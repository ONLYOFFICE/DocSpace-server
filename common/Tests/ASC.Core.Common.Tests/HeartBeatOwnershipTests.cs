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
/// <see cref="IHeartBeat.IsHeldAsync"/> of the heartbeat of one process: whose the key is, not only whether it is alive.
/// The indexing of a website asks it before it writes that the website is indexed.
/// </summary>
public sealed class HeartBeatOwnershipTests
{
    private static readonly TimeSpan _hour = TimeSpan.FromHours(1);

    [Fact]
    public async Task InMemoryHeartBeat_IsHeldUntilItIsStopped()
    {
        var key = $"ownership-{Guid.NewGuid():n}";
        var heartBeat = await new InMemoryHeartBeatFactory().CreateAsync(key, _hour, _hour, TestContext.Current.CancellationToken);

        (await heartBeat.IsHeldAsync()).Should().BeTrue();

        await heartBeat.StopAsync();

        (await heartBeat.IsHeldAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task InMemoryHeartBeat_ItsKeyRanOutAndAnotherTookIt_IsNotHeldAndItsStopLeavesTheOther()
    {
        var key = $"ownership-{Guid.NewGuid():n}";
        var factory = new InMemoryHeartBeatFactory();
        var monitor = new InMemoryHeartBeatMonitor();
        var timeout = TimeSpan.FromMilliseconds(30);

        // no pulse within the test, so the key runs out
        var lost = await factory.CreateAsync(key, timeout, _hour, TestContext.Current.CancellationToken);
        await Task.Delay(timeout * 3, TestContext.Current.CancellationToken);

        (await lost.IsHeldAsync()).Should().BeFalse();
        (await monitor.IsAliveAsync(key, TestContext.Current.CancellationToken)).Should().BeFalse();

        var taken = await factory.CreateAsync(key, _hour, _hour, TestContext.Current.CancellationToken);

        (await lost.IsHeldAsync()).Should().BeFalse();
        (await taken.IsHeldAsync()).Should().BeTrue();

        await lost.StopAsync();

        (await taken.IsHeldAsync()).Should().BeTrue();
        (await monitor.IsAliveAsync(key, TestContext.Current.CancellationToken)).Should().BeTrue();

        await taken.StopAsync();
    }
}
