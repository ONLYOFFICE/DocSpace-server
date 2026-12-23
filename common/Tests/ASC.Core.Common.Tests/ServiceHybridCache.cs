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
/// The cache of the services for a test that shows how it behaves: a real FusionCache with the options and the JSON
/// serializer <c>AddHybridCache</c> registers, over the distributed level the test gives it, as a Redis is one.
/// </summary>
internal static class ServiceHybridCache
{
    public static FusionCache Create(IDistributedCache? distributed = null)
    {
        var cache = new FusionCache(ServiceCollectionExtension.CreateHybridCacheOptions());

        if (distributed != null)
        {
            cache.SetupDistributedCache(distributed, new FusionCacheSystemTextJsonSerializer(ServiceCollectionExtension.CreateHybridCacheJsonOptions()));
        }

        return cache;
    }
}

/// <summary>
/// The caches of several processes over one Redis, for a test that shows what reaches another process: real
/// FusionCache instances with the options <c>AddHybridCache</c> and <c>AddMemoryCache</c> register, over one
/// distributed level and a backplane that hands a message to the other caches of the same channel, as the Redis one
/// does.
/// </summary>
internal sealed class ServiceCacheCluster(IDistributedCache level)
{
    private readonly List<BackplaneSubscriptionOptions> _subscribers = [];

    /// <summary>The default cache of one more process.</summary>
    /// <param name="clockOffset">How far the clock of the process is off: the backplane messages it sends carry
    /// times shifted by it, as those of a host whose clock runs behind (negative) or ahead (positive).</param>
    public FusionCache CreateDefaultCache(TimeSpan clockOffset = default)
    {
        var cache = ServiceHybridCache.Create(level);
        cache.SetupBackplane(new Backplane(this, clockOffset));

        return cache;
    }

    /// <summary>The "memory" cache of one more process.</summary>
    public FusionCache CreateMemoryCache()
    {
        var cache = new FusionCache(ServiceCollectionExtension.CreateMemoryCacheOptions());
        cache.SetupDistributedCache(level, new FusionCacheSystemTextJsonSerializer());
        cache.SetupBackplane(new Backplane(this));

        return cache;
    }

    private async ValueTask SendAsync(BackplaneSubscriptionOptions sender, BackplaneMessage message)
    {
        BackplaneSubscriptionOptions[] subscribers;
        lock (_subscribers)
        {
            subscribers = [.. _subscribers];
        }

        foreach (var subscriber in subscribers.Where(subscriber => subscriber != sender && subscriber.ChannelName == sender.ChannelName))
        {
            if (subscriber.IncomingMessageHandlerAsync is { } handleAsync)
            {
                await handleAsync(message);
            }
            else
            {
                subscriber.IncomingMessageHandler?.Invoke(message);
            }
        }
    }

    private sealed class Backplane(ServiceCacheCluster cluster, TimeSpan clockOffset = default) : IFusionCacheBackplane
    {
        private BackplaneSubscriptionOptions? _options;

        public void Subscribe(BackplaneSubscriptionOptions options)
        {
            _options = options;
            lock (cluster._subscribers)
            {
                cluster._subscribers.Add(options);
            }

            options.ConnectHandler?.Invoke(new BackplaneConnectionInfo(false));
        }

        public ValueTask SubscribeAsync(BackplaneSubscriptionOptions options)
        {
            Subscribe(options);

            return ValueTask.CompletedTask;
        }

        public void Unsubscribe()
        {
            lock (cluster._subscribers)
            {
                cluster._subscribers.Remove(_options!);
            }
        }

        public ValueTask UnsubscribeAsync()
        {
            Unsubscribe();

            return ValueTask.CompletedTask;
        }

        public void Publish(BackplaneMessage message, FusionCacheEntryOptions options, CancellationToken token = default)
        {
            PublishAsync(message, options, token).AsTask().GetAwaiter().GetResult();
        }

        public ValueTask PublishAsync(BackplaneMessage message, FusionCacheEntryOptions options, CancellationToken token = default)
        {
            message.Timestamp += clockOffset.Ticks;

            return cluster.SendAsync(_options!, message);
        }
    }
}
