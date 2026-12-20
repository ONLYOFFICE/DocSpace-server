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

namespace ASC.Core.Caching;

/// <summary>
/// The subscriptions of a notification action, kept per portal, source and action in the "memory" cache. A process
/// that saves a subscription tells every process, itself included, through <see cref="NotifyRecord"/>, and each
/// one changes the store it keeps, so a change costs no read of the whole action. A process that keeps no store
/// of the action does nothing: its next read takes the stored rows.
/// </summary>
[Singleton]
public class SubscriptionServiceCache
{
    internal readonly IFusionCache Cache;
    internal readonly ICacheNotify<SubscriptionRecord> NotifyRecord;

    public SubscriptionServiceCache(ICacheNotify<SubscriptionRecord> notifyRecord, IFusionCacheProvider cacheProvider)
    {
        Cache = cacheProvider.GetMemoryCache();
        NotifyRecord = notifyRecord;

        notifyRecord.Subscribe(s =>
        {
            var store = GetSubsciptionsStore(s.Tenant, s.SourceId, s.ActionId);
            if (store != null)
            {
                lock (store)
                {
                    store.SaveSubscription(s);
                }
            }
        }, CacheNotifyAction.InsertOrUpdate);
    }

    private SubscriptionsStore GetSubsciptionsStore(int tenant, string sourceId, string actionId)
    {
        return Cache.TryGet<SubscriptionsStore>(GetKey(tenant, sourceId, actionId)).GetValueOrDefault();
    }

    public static string GetKey(int tenant, string sourceId, string actionId)
    {
        return $"sub/{tenant}/{sourceId}/{actionId}";
    }
}

[Scope]
public class CachedSubscriptionService(DbSubscriptionService service, SubscriptionServiceCache subscriptionServiceCache)
    : ISubscriptionService
{
    private readonly DbSubscriptionService _service = service ?? throw new ArgumentNullException(nameof(service));
    private readonly IFusionCache _cache = subscriptionServiceCache.Cache;
    private readonly ICacheNotify<SubscriptionRecord> _notifyRecord = subscriptionServiceCache.NotifyRecord;
    private static readonly TimeSpan _cacheExpiration = TimeSpan.FromMinutes(5);


    public async Task<IEnumerable<SubscriptionRecord>> GetSubscriptionsAsync(int tenant, string sourceId, string actionId)
    {
        var store = await GetSubsciptionsStoreAsync(tenant, sourceId, actionId);
        lock (store)
        {
            return store.GetSubscriptions();
        }
    }

    public async Task<string[]> GetRecipientsAsync(int tenant, string sourceID, string actionID, string objectID)
    {
        return await _service.GetRecipientsAsync(tenant, sourceID, actionID, objectID);
    }

    public async Task<SubscriptionRecord> GetSubscriptionAsync(int tenant, string sourceId, string actionId, string recipientId, string objectId)
    {
        var store = await GetSubsciptionsStoreAsync(tenant, sourceId, actionId);
        lock (store)
        {
            return store.GetSubscription(recipientId, objectId);
        }
    }

    public async Task SaveSubscriptionAsync(SubscriptionRecord s)
    {
        await _service.SaveSubscriptionAsync(s);
        await _notifyRecord.PublishAsync(s, CacheNotifyAction.InsertOrUpdate);
    }

    public async Task<IEnumerable<SubscriptionMethod>> GetSubscriptionMethodsAsync(int tenant, string sourceId, string actionId, string recipientId)
    {
        var store = await GetSubsciptionsStoreAsync(tenant, sourceId, actionId);
        lock (store)
        {
            return store.GetSubscriptionMethods(recipientId);
        }
    }


    private async Task<SubscriptionsStore> GetSubsciptionsStoreAsync(int tenant, string sourceId, string actionId)
    {
        return await _cache.GetOrSetAsync(SubscriptionServiceCache.GetKey(tenant, sourceId, actionId), async _ =>
        {
            var records = await _service.GetSubscriptionsAsync(tenant, sourceId, actionId);
            var methods = await _service.GetSubscriptionMethodsAsync(tenant, sourceId, actionId, null);

            return new SubscriptionsStore(records, methods);
        }, _cacheExpiration);
    }
    public async Task<bool> IsUnsubscribeAsync(int tenant, string sourceId, string actionId, string recipientId, string objectId)
    {
        return await _service.IsUnsubscribeAsync(tenant, sourceId, actionId, recipientId, objectId);
    }
}

internal class SubscriptionsStore
{
    private readonly List<SubscriptionRecord> _records;
    private Dictionary<string, List<SubscriptionRecord>> _recordsByRec;

    private readonly List<SubscriptionMethod> _methods;
    private Dictionary<string, List<SubscriptionMethod>> _methodsByRec;

    public SubscriptionsStore(IEnumerable<SubscriptionRecord> records, IEnumerable<SubscriptionMethod> methods)
    {
        _records = records.ToList();
        _methods = methods.ToList();
        BuildSubscriptionsIndex(records);
        BuildMethodsIndex(methods);
    }

    public IEnumerable<SubscriptionRecord> GetSubscriptions()
    {
        return _records.ToList();
    }

    public SubscriptionRecord GetSubscription(string recipientId, string objectId)
    {
        return _recordsByRec.TryGetValue(recipientId, out var value) ?
            value.Find(s => (s.ObjectId ?? string.Empty) == (objectId ?? string.Empty)) :
            null;
    }

    public void SaveSubscription(SubscriptionRecord s)
    {
        // The DB stores a missing object as "", and a record built by SubscriptionManager carries null:
        // keep both forms identical in the store, otherwise the record added here is never found again.
        s.ObjectId ??= string.Empty;

        var old = GetSubscription(s.RecipientId, s.ObjectId);
        if (old != null)
        {
            old.Subscribed = s.Subscribed;
        }
        else
        {
            _records.Add(s);
            BuildSubscriptionsIndex(_records);
        }
    }

    public IEnumerable<SubscriptionMethod> GetSubscriptionMethods(string recipientId)
    {
        return string.IsNullOrEmpty(recipientId) ?
            _methods.ToList() :
            _methodsByRec.TryGetValue(recipientId, out var value) ? value.ToList() : [];
    }

    private void BuildSubscriptionsIndex(IEnumerable<SubscriptionRecord> records)
    {
        _recordsByRec = records.GroupBy(r => r.RecipientId).ToDictionary(g => g.Key, g => g.ToList());
    }

    private void BuildMethodsIndex(IEnumerable<SubscriptionMethod> methods)
    {
        _methodsByRec = methods.GroupBy(r => r.Recipient).ToDictionary(g => g.Key, g => g.ToList());
    }
}