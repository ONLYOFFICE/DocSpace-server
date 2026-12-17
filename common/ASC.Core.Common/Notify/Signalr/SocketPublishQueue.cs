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

namespace ASC.Core.Notify.Socket;

/// <summary>
/// What waits to be published to the other processes. A transport that is down or slow fills it: over
/// <see cref="Capacity"/> the oldest item gives way to the new one, and an item that has waited longer than
/// <see cref="MaxAge"/> when its turn comes is dropped instead of published, so a transport that comes back does not bring events of long
/// ago (a file shown as being edited, a logout of a user who has signed in again). The drops are logged once a minute.
/// </summary>
public sealed class SocketPublishQueue<T>
{
    /// <summary>How many items may wait.</summary>
    public const int Capacity = 10_000;

    /// <summary>How long an item may wait for its turn: a minute. The time its own publish takes comes on top.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(1);

    private readonly Channel<(T Item, long QueuedAt)> _waiting;
    private readonly Func<T, Task> _publish;
    private readonly ILogger _logger;
    private readonly TimeProvider _time;
    private readonly WarningThrottle _droppedThrottle = new();

    /// <param name="publish">Publishes one item; does not throw.</param>
    /// <param name="logger">Gets the warning about dropped items.</param>
    /// <param name="time">The clock the age is measured by; the system's when null.</param>
    public SocketPublishQueue(Func<T, Task> publish, ILogger logger, TimeProvider time = null)
    {
        _publish = publish;
        _logger = logger;
        _time = time ?? TimeProvider.System;
        _waiting = Channel.CreateBounded<(T, long)>(
            new BoundedChannelOptions(Capacity) { SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest },
            _ => WarnDropped());
    }

    /// <summary>Queues an item. Never waits.</summary>
    public void Add(T item) => _waiting.Writer.TryWrite((item, _time.GetTimestamp()));

    /// <summary>No item follows: <see cref="RunAsync"/> ends once it has published what waits.</summary>
    public void Complete() => _waiting.Writer.TryComplete();

    /// <summary>Publishes the items one after another, in the order they were queued, until <see cref="Complete"/> or <paramref name="stopped"/>.</summary>
    public async Task RunAsync(CancellationToken stopped)
    {
        await foreach (var (item, queuedAt) in _waiting.Reader.ReadAllAsync(stopped))
        {
            if (_time.GetElapsedTime(queuedAt) > MaxAge)
            {
                WarnDropped();
                continue;
            }

            await _publish(item);
        }
    }

    private void WarnDropped()
    {
        if (_droppedThrottle.ShouldLog())
        {
            _logger.WarningSocketEventsDropped(Capacity, MaxAge.TotalSeconds);
        }
    }
}
