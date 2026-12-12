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

namespace ASC.Common.Caching;

public static class CacheNotifyExtensions
{
    /// <summary>
    /// How many times <see cref="SubscribeWithRetryAsync{T}"/> tries to subscribe before it gives up.
    /// </summary>
    public const int SubscribeAttempts = 5;

    /// <summary>
    /// The <c>retryDelay</c> <c>DistributedTaskQueueService</c> passes to <see cref="SubscribeWithRetryAsync{T}"/>.
    /// </summary>
    public static readonly TimeSpan SubscribeRetryDelay = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The wait of <see cref="SubscribeWithRetryAsync{T}"/> after its attempt <paramref name="failedAttempt"/> failed.
    /// </summary>
    public static TimeSpan GetSubscribeRetryDelay(TimeSpan retryDelay, int failedAttempt) => retryDelay * failedAttempt;

    /// <summary>
    /// Subscribes through <see cref="ICacheNotify{T}.SubscribeAsync"/>, trying up to <see cref="SubscribeAttempts"/> times.
    /// </summary>
    /// <remarks>
    /// Only a <see cref="RedisException"/> or a <see cref="TimeoutException"/> (a <see cref="RedisTimeoutException"/> among them) is
    /// retried; any other exception reaches the caller at once, and so does the exception of the last attempt. The wait before
    /// attempt N + 1 is N times <paramref name="retryDelay"/>; a cancellation of <paramref name="cancellationToken"/> ends that wait,
    /// while an attempt in progress runs until it ends. A failed attempt of <see cref="RedisCacheNotify{T}"/> leaves its handler
    /// registered with Redis, but that handler delivers nothing, so <paramref name="onChange"/> gets a message published after the
    /// successful attempt once.
    /// </remarks>
    public static async Task SubscribeWithRetryAsync<T>(this ICacheNotify<T> cacheNotify, Action<T> onChange, CacheNotifyAction action,
        ILogger logger, TimeSpan retryDelay, CancellationToken cancellationToken) where T : new()
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await cacheNotify.SubscribeAsync(onChange, action);

                return;
            }
            catch (Exception e) when (e is RedisException or TimeoutException && attempt < SubscribeAttempts)
            {
                logger.WarningCacheNotifySubscribeRetry(typeof(T).Name, attempt, SubscribeAttempts, e);
            }

            await Task.Delay(GetSubscribeRetryDelay(retryDelay, attempt), cancellationToken);
        }
    }
}
