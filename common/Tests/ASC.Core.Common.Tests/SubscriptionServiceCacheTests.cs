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
/// <c>SubscriptionServiceCache</c> on the "memory" cache that <c>ServiceCollectionExtension.AddMemoryCache</c>
/// registers: the store of an action that <c>CachedSubscriptionService</c> fills is the object the notifications
/// change, so a change is seen by the next read without a read of the stored rows, and a notification about an
/// action no store is kept for keeps none.
/// </summary>
[Trait("Category", "Caching")]
public class SubscriptionServiceCacheTests
{
    private const int TenantId = 1;
    private const string Source = "source";
    private const string Action = "action";
    private static readonly TimeSpan _duration = TimeSpan.FromMinutes(5);

    [Fact]
    public async Task SavedSubscription_OfAnActionWithAKeptStore_IsAddedToThatStore()
    {
        // Arrange
        await using var provider = CreateServices();
        var (cache, records) = CreateCache(provider);
        var store = await FillAsync(cache, [Record("user", "first")]);

        // Act
        await records.PublishAsync(Record("user", "second"), CacheNotifyAction.InsertOrUpdate);
        var read = await cache.Cache.GetOrSetAsync<SubscriptionsStore>(Key, _ => throw new InvalidOperationException("read"), _duration, token: TestContext.Current.CancellationToken);

        // Assert
        read.Should().BeSameAs(store);
        read.GetSubscriptions().Select(r => r.ObjectId).Should().BeEquivalentTo("first", "second");
        read.GetSubscription("user", "second").Should().NotBeNull();
    }

    [Fact]
    public async Task SavedSubscription_ThatIsKeptAlready_ChangesItsState()
    {
        // Arrange
        await using var provider = CreateServices();
        var (cache, records) = CreateCache(provider);
        var store = await FillAsync(cache, [Record("user", "first")]);

        // Act
        await records.PublishAsync(Record("user", "first", subscribed: false), CacheNotifyAction.InsertOrUpdate);

        // Assert
        store.GetSubscriptions().Should().ContainSingle().Which.Subscribed.Should().BeFalse();
    }

    [Fact]
    public async Task Notification_AboutAnActionWithNoKeptStore_KeepsNone()
    {
        // Arrange
        await using var provider = CreateServices();
        var (cache, records) = CreateCache(provider);

        // Act
        await records.PublishAsync(Record("user", "first"), CacheNotifyAction.InsertOrUpdate);

        // Assert: the next read takes the stored rows
        (await cache.Cache.TryGetAsync<SubscriptionsStore>(Key, token: TestContext.Current.CancellationToken)).HasValue.Should().BeFalse();
    }

    [Fact]
    public async Task Notification_AboutAnotherPortalOrAction_LeavesTheStoreAlone()
    {
        // Arrange
        await using var provider = CreateServices();
        var (cache, records) = CreateCache(provider);
        var store = await FillAsync(cache, [Record("user", "first")]);

        // Act
        await records.PublishAsync(new SubscriptionRecord { Tenant = TenantId + 1, SourceId = Source, ActionId = Action, RecipientId = "user", ObjectId = "second", Subscribed = true }, CacheNotifyAction.InsertOrUpdate);
        await records.PublishAsync(new SubscriptionRecord { Tenant = TenantId, SourceId = Source, ActionId = "another", RecipientId = "user", ObjectId = "second", Subscribed = true }, CacheNotifyAction.InsertOrUpdate);

        // Assert
        store.GetSubscriptions().Should().ContainSingle();
    }

    private static string Key => SubscriptionServiceCache.GetKey(TenantId, Source, Action);

    private static SubscriptionRecord Record(string recipient, string objectId, bool subscribed = true)
    {
        return new SubscriptionRecord { Tenant = TenantId, SourceId = Source, ActionId = Action, RecipientId = recipient, ObjectId = objectId, Subscribed = subscribed };
    }

    // The fill of CachedSubscriptionService, with the stored rows replaced by the rows of the test.
    private static async Task<SubscriptionsStore> FillAsync(SubscriptionServiceCache cache, SubscriptionRecord[] records)
    {
        return await cache.Cache.GetOrSetAsync(Key, _ => Task.FromResult(new SubscriptionsStore(records, [])), _duration, token: TestContext.Current.CancellationToken);
    }

    private static ServiceProvider CreateServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMemoryCache((IConnectionMultiplexer)null!);

        return services.BuildServiceProvider();
    }

    private static (SubscriptionServiceCache Cache, ICacheNotify<SubscriptionRecord> Records) CreateCache(ServiceProvider provider)
    {
        var records = new MemoryCacheNotify<SubscriptionRecord>();

        return (new SubscriptionServiceCache(records, provider.GetRequiredService<IFusionCacheProvider>()), records);
    }
}
