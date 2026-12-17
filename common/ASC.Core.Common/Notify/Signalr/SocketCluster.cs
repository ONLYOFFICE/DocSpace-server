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
/// Passes socket traffic between the processes through <see cref="ICacheNotify{T}"/>, the channel the cache
/// invalidation of the nodes already uses (Redis, RabbitMQ or Kafka, as configured; in memory without any, which
/// reaches this process only). Two kinds of message: a server event of a service (<see cref="SocketEventItem"/>),
/// which every process with a hub hands to its hub, and a broadcast of a hub (<see cref="SocketBroadcastItem"/>: an
/// event a client relays to its room), which the other hubs deliver to their sockets. A process skips what it
/// published itself: every transport hands a message to the subscribers of the publishing process too (Redis and Kafka
/// in <c>PublishAsync</c>, RabbitMQ and the in-memory channel as any other message), and that process has already
/// delivered it. Best effort, as the Redis adapter of the Node service was: what is published while the transport is
/// down is lost for the other processes, but for what <see cref="SocketPublishQueue{T}"/> still holds when it comes back,
/// and the clients catch up on their next read. The order in which the other
/// processes handle the messages is not promised.
/// </summary>
[Singleton]
public class SocketCluster(
    ICacheNotify<SocketEventItem> events,
    ICacheNotify<SocketBroadcastItem> broadcasts,
    ILogger<SocketCluster> logger)
{
    /// <summary>
    /// How long a failed subscription waits before the next attempt: 30 seconds. Only Redis reports a subscription that
    /// failed; RabbitMQ and Kafka subscribe in the background and report nothing, so with them a channel that could not be
    /// opened when the process started stays without messages until a restart, as the cache invalidation does. Unlike
    /// <see cref="CacheNotifyExtensions.SubscribeWithRetryAsync{T}"/>, the attempts never stop while the process runs: a hub
    /// that gave up would serve its sockets without the events of the other processes until a restart.
    /// </summary>
    public TimeSpan SubscribeRetryDelay { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long a publish may take before its caller goes on without it: 5 seconds. A transport that hangs must not
    /// hold the events behind this one for as long as its own timeouts allow.
    /// </summary>
    public TimeSpan PublishTimeout { get; init; } = TimeSpan.FromSeconds(5);

    // A transport that is down is a lasting condition: per process, one warning a minute for the failed publishes (events and
    // broadcasts together) and one for the failed subscriptions, not one per event. So is
    // a message that cannot be handled.
    private readonly WarningThrottle _publishThrottle = new();
    private readonly WarningThrottle _subscribeThrottle = new();
    private readonly WarningThrottle _messageThrottle = new();

    /// <summary>This process, as the origin of what it publishes.</summary>
    public string NodeId { get; } = Guid.NewGuid().ToString("N");

    /// <summary>Whether the channel leaves this process: false for the in-memory one, the choice without Redis, RabbitMQ and Kafka.</summary>
    public bool ReachesOtherProcesses => events is not MemoryCacheNotify<SocketEventItem>;

    /// <summary>Publishes a server event for the hubs of the other processes. Never throws.</summary>
    public async Task PublishEventAsync(string hub, string method, byte[] body)
    {
        try
        {
            await events.PublishAsync(new SocketEventItem { Origin = NodeId, Hub = hub, Method = method, Body = body }, CacheNotifyAction.Any)
                .WaitAsync(PublishTimeout);
        }
        catch (Exception e)
        {
            if (_publishThrottle.ShouldLog())
            {
                logger.WarningSocketPublishFailed(e);
            }
        }
    }

    /// <summary>Publishes a broadcast of this hub for the hubs of the other processes. Never throws.</summary>
    public async Task PublishBroadcastAsync(string room, string eventArray, string except)
    {
        try
        {
            await broadcasts.PublishAsync(new SocketBroadcastItem
            {
                Origin = NodeId,
                Room = room,
                EventArray = eventArray,
                Except = except
            }, CacheNotifyAction.Any).WaitAsync(PublishTimeout);
        }
        catch (Exception e)
        {
            if (_publishThrottle.ShouldLog())
            {
                logger.WarningSocketPublishFailed(e);
            }
        }
    }

    /// <summary>
    /// Hands the server events of the other processes to <paramref name="onEvent"/>. Does not wait for the transport:
    /// a subscription that fails (Redis unreachable at start) is tried again every <see cref="SubscribeRetryDelay"/>
    /// until it succeeds or <paramref name="stopped"/> is cancelled.
    /// </summary>
    public void SubscribeEvents(Action<SocketEventItem> onEvent, CancellationToken stopped) =>
        _ = SubscribeUntilDoneAsync(events, item => item.Origin, onEvent, stopped);

    /// <summary>Hands the broadcasts of the other processes to <paramref name="onBroadcast"/>, as <see cref="SubscribeEvents"/>.</summary>
    public void SubscribeBroadcasts(Action<SocketBroadcastItem> onBroadcast, CancellationToken stopped) =>
        _ = SubscribeUntilDoneAsync(broadcasts, item => item.Origin, onBroadcast, stopped);

    private async Task SubscribeUntilDoneAsync<T>(ICacheNotify<T> channel, Func<T, string> origin, Action<T> handler, CancellationToken stopped)
        where T : new()
    {
        void OnMessage(T item)
        {
            if (origin(item) == NodeId)
            {
                return;
            }

            try
            {
                handler(item);
            }
            catch (Exception e)
            {
                if (_messageThrottle.ShouldLog())
                {
                    logger.ErrorSocketMessage(e);
                }
            }
        }

        while (!stopped.IsCancellationRequested)
        {
            try
            {
                await channel.SubscribeAsync(OnMessage, CacheNotifyAction.Any);
                return;
            }
            catch (Exception e)
            {
                if (_subscribeThrottle.ShouldLog())
                {
                    logger.WarningSocketSubscribeFailed(e);
                }
            }

            try
            {
                await Task.Delay(SubscribeRetryDelay, stopped);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
