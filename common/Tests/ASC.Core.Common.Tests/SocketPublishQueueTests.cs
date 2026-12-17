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

/// <summary>What waits for a transport that is down gives way to what is new, by number and by age.</summary>
[Trait("Category", "Socket")]
public class SocketPublishQueueTests
{
    private readonly List<int> _published = [];
    private readonly RecordingLogger _logger = new();
    private readonly ManualClock _clock = new();

    [Fact]
    public async Task The_oldest_item_gives_way_when_one_more_than_ten_thousand_wait()
    {
        var queue = Create();
        for (var i = 0; i < 10_000; i++)
        {
            queue.Add(i);
        }
        _logger.Warnings.Should().BeEmpty();

        queue.Add(10_000);
        queue.Add(10_001);
        await PublishAsync(queue);

        _published.Should().Equal(Enumerable.Range(2, 10_000));
        _logger.Warnings.Should().ContainSingle("a second drop within a minute is not logged");
    }

    [Fact]
    public async Task An_item_waits_for_a_minute_and_no_longer()
    {
        var queue = Create();
        queue.Add(1);
        _clock.Advance(TimeSpan.FromMilliseconds(1));
        queue.Add(2);
        _clock.Advance(TimeSpan.FromMinutes(1));

        await PublishAsync(queue);

        _published.Should().Equal(2);
        _logger.Warnings.Should().ContainSingle();
    }

    private SocketPublishQueue<int> Create() => new(item =>
    {
        _published.Add(item);
        return Task.CompletedTask;
    }, _logger, _clock);

    private static async Task PublishAsync(SocketPublishQueue<int> queue)
    {
        queue.Complete();
        await queue.RunAsync(TestContext.Current.CancellationToken);
    }

    private sealed class ManualClock : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan by) => _ticks += by.Ticks;
    }
}
