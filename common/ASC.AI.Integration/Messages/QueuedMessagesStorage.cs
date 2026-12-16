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

namespace ASC.AI.Integration.Messages;

/// <summary>
/// The messages a user writes while a reply of theirs runs, one queue per reply. The reply runs in one instance of the
/// chat service and the messages reach any of them, so the queue lives in the distributed cache: it is read and written
/// past the memory of the process, whose copy could miss what another instance has just added.
/// </summary>
/// <remarks>
/// A queue exists from <see cref="OpenAsync"/> to <see cref="CloseAsync"/>. One that was never closed (the instance that
/// ran the reply stopped) goes <see cref="Duration"/> after its last change. Every change is made under a lock, so two
/// calls cannot overwrite each other and a late one cannot bring a closed queue back. A failure of the cache is thrown:
/// a message must not be answered as taken when it was not kept.
/// </remarks>
[Scope]
public class QueuedMessagesStorage(IFusionCache hybridCache, IDistributedLockProvider distributedLockProvider)
{
    /// <summary>The most messages one queue holds.</summary>
    public const int MaxMessages = 50;

    /// <summary>The most bytes of UTF-8 the contents of one queue take.</summary>
    public const int MaxBytes = 512 * 1024;

    /// <summary>How long a queue lives after it was opened or last added to.</summary>
    public static readonly TimeSpan Duration = TimeSpan.FromHours(1);

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Opens an empty queue; false when the user already has one of this id.</summary>
    public async Task<bool> OpenAsync(int tenantId, Guid userId, string queueId)
    {
        var key = GetCacheKey(tenantId, userId, queueId);

        await using (await AcquireLockAsync(key))
        {
            if (await GetAsync(key) != null)
            {
                return false;
            }

            await SetAsync(key, []);

            return true;
        }
    }

    /// <summary>
    /// Adds the messages whose id the queue does not hold yet, in the order given: all of them, or none when the queue
    /// is not open or would go over a limit.
    /// </summary>
    public async Task<QueueAppendResult> AppendAsync(int tenantId, Guid userId, string queueId, IEnumerable<QueuedMessage> messages)
    {
        var key = GetCacheKey(tenantId, userId, queueId);

        await using (await AcquireLockAsync(key))
        {
            var current = await GetAsync(key);
            if (current == null)
            {
                return QueueAppendResult.NotOpen;
            }

            var updated = current.Concat(messages).DistinctBy(m => m.Id).ToList();

            if (updated.Count > MaxMessages)
            {
                return QueueAppendResult.TooManyMessages;
            }

            if (updated.Sum(m => Encoding.UTF8.GetByteCount(m.Contents)) > MaxBytes)
            {
                return QueueAppendResult.TooLarge;
            }

            if (updated.Count > current.Count)
            {
                await SetAsync(key, updated);
            }

            return QueueAppendResult.Accepted;
        }
    }

    /// <summary>The messages of the queue, oldest first; none when it is not open.</summary>
    public async Task<IReadOnlyList<QueuedMessage>> ReadAsync(int tenantId, Guid userId, string queueId)
    {
        return await GetAsync(GetCacheKey(tenantId, userId, queueId)) ?? [];
    }

    /// <summary>Drops the queue with whatever it holds.</summary>
    public async Task CloseAsync(int tenantId, Guid userId, string queueId)
    {
        var key = GetCacheKey(tenantId, userId, queueId);

        await using (await AcquireLockAsync(key))
        {
            await hybridCache.RemoveAsync(key, InDistributedLevel);
        }
    }

    public static string GetCacheKey(int tenantId, Guid userId, string queueId)
    {
        return $"ai:queue:{tenantId}:{userId}:{queueId}";
    }

    private async Task<List<QueuedMessage>?> GetAsync(string key)
    {
        var cached = await hybridCache.TryGetAsync<List<QueuedMessage>>(key, InDistributedLevel);

        return cached.HasValue ? cached.Value : null;
    }

    private async Task SetAsync(string key, List<QueuedMessage> messages)
    {
        await hybridCache.SetAsync(key, messages, options => InDistributedLevel(options.SetDuration(Duration)));
    }

    private Task<IDistributedLockHandle> AcquireLockAsync(string key)
    {
        return distributedLockProvider.TryAcquireLockAsync($"{key}_lock", _lockTimeout);
    }

    // No process keeps a copy in memory, so there is none to tell the others to drop either.
    private void InDistributedLevel(FusionCacheEntryOptions options)
    {
        options.SetSkipMemoryCache(hybridCache.HasDistributedCache);
        options.SetSkipBackplaneNotifications(hybridCache.HasDistributedCache);
        options.ReThrowDistributedCacheExceptions = true;
    }
}
