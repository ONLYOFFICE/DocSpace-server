---
paths:
  - "**/*.cs"
---

# Caching

## Checklist

- Caches are FusionCache: no static `ConcurrentDictionary`, `Lazy<T>` singleton, raw `IMemoryCache`/`IDistributedCache` (Rule #1)
- A holder of what one scope has already read is not a cache: it is a `[Scope]` object or a field of one, never static or a singleton, with no static field of its own; its summary says what a write in the same scope does to it, and a unit test shows what it keeps and what it drops (Rule #1)
- A value one process gets and another reads, or that outlives a restart, uses the default cache (Which instance)
- The `"memory"` cache is cleared only through `RemoveAndNotifyAsync`/`RemoveByTagAndNotifyAsync`; neither cache is cleared whole except by `ClearAndNotifyAsync` on the `"memory"` one (Two FusionCache instances)
- A value the processes share with no copy per process (a counter, a one-time mark) goes through `TryGetSharedAsync`/`SetSharedAsync`/`RemoveSharedAsync`; a secret is kept there as a keyed hash (Shared values)
- An unknown refresh answer keeps the entry; a known one is written by `SetAsync`, not a remove (Which instance)
- Every `GetOrSet`/`Set` passes an explicit duration (Rules)
- Every key and tag embeds `tenantId`; tags come from `CacheExtention`, keys from a `Get*CacheKey` method (Rules)
- `ICacheNotify<T>` contracts keep their `[ProtoMember(n)]` numbers; `Subscribe` only from singletons (Cross-node)
- Code does not assume cross-node consistency or a non-null `IConnectionMultiplexer` (No-Redis mode)
- An entry option that skips the memory level is set from `HasDistributedCache`: without Redis the default cache has no distributed level (No-Redis mode)

## Rule #1: Always use FusionCache — never hand-roll caches
Do NOT suggest or implement caching via `Interlocked`, static `ConcurrentDictionary`, `Lazy<T>` singletons, or raw `IMemoryCache`/`IDistributedCache`. This project standardizes on FusionCache; hand-rolled caches have no cross-node invalidation, no telemetry, and no expiration discipline.

A holder of what one scope has already read is not a cache in this sense, and may keep its answers in a dictionary: `FolderByIdMemo`, `SubjectRecordsMemo`, `NewTagOwnerMemo`. It lives and dies with one request or one operation, so no other node and no later request can see a stale answer of it. Three conditions keep it so:

- it is registered `[Scope]`, or is an instance field of a `[Scope]` object, and has no static field, a read-only one included; a value that has to outlive the scope goes to FusionCache;
- its summary says what a write in the same scope does to the answers it keeps (dropped, or kept until the scope ends);
- it has a unit test of what it keeps and what it drops.

## Two FusionCache instances — don't mix them up
- **Default `IFusionCache`** (inject directly): L1 memory + **L2 Redis** + backplane. Distributed — visible to all nodes. Used by `SettingsManager`, `FileTrackerHelper`, `CspSettingsHelper`.
- **Named `"memory"`** (inject `IFusionCacheProvider`, call `.GetMemoryCache()`): **L1-only** (no Redis reads/writes), wired to the Redis backplane **but with `SkipBackplaneNotifications = true` by default** — a factory fill or a plain `SetAsync` stays local. An L1-only cache that notified on every fill made every other process evict and re-read the same key from the DB (tenant -1 settings like `BaseDomain` were re-read ~2.7k times per service per test run, 2026-09-03). Invalidations that other nodes must see go through `CacheExtention.RemoveAndNotifyAsync` / `RemoveByTagAndNotifyAsync` — **never call bare `RemoveAsync`/`RemoveByTagAsync` on the memory cache**, they would only clear the local node. Used by most `Cached*Service` classes in `common/ASC.Core.Common/Caching/`.
- Registration: `common/ASC.Api.Core/Extensions/ServiceCollectionExtension.cs` (`AddHybridCache`, `AddMemoryCache(connection)`). Note: no-arg `services.AddMemoryCache()` is Microsoft's `IMemoryCache` — a different thing.
- **Dropping everything**: `CacheExtention.ClearAndNotifyAsync` on the `"memory"` cache, for the one case where all the processes keep is stale at once (a restore on a standalone installation, `RestorePortalTask`: once its data is written, and when it fails or is cancelled after it began to write). Never call `ClearAsync` on either cache yourself: both keep the mark of a clear under one key of the distributed level, so a clear of the `"memory"` cache with the default options drops the default cache of every process as well (queued tasks, editing sessions, marks). `ClearAndNotifyAsync` keeps the mark out of that level and reaches the other processes over the backplane (`MemoryCacheClearBehaviourTests`, which also shows the bare `ClearAsync` dropping an entry of the default cache).

## Which instance: who obtains the value, who reads it
- **`"memory"`** fits a value every process computes for itself from a source all processes share (the DB, stored settings) and can compute again after a restart: losing it costs one read, never a different decision.
- **The default distributed `IFusionCache`** (or a stored setting, when the value must outlive the cache) is required when one process obtains the value and another reads it (a worker asks an external service, an API process decides on the answer), when the value must survive a restart, or when a decision falls back on the "last known answer". In `"memory"` the other processes get at most a notification that their entry is stale, never the value, and a restart forgets it. Seen in review: a setup wizard in the API process decided by a "last known answer" of an external service that only the background worker had received.
- **A failure keeps the known value.** A refresh that gets an unknown answer (timeout, unreadable body) leaves the entry alone; a known answer is written with `SetAsync`, not by removing the entry. `RemoveAsync` drops the entry with its fail-safe copy, so the next read has nothing to fall back on (seen in review: a daily worker pass that met a silent external service erased the last good answer, and the next anonymous request decided as if there had never been one).

## Shared values: `TryGetSharedAsync`, `SetSharedAsync`, `RemoveSharedAsync`
- A value one process writes and another has to read at once, with no copy per process — an attempt counter, a one-time mark, a key sent to a user — goes to the **default** cache through these three helpers of `CacheExtention`. With a distributed level they read and write that level alone (no memory copy, no backplane message); without one the memory of the process. They set the skip-memory option from `HasDistributedCache` themselves (No-Redis mode below), so the caller sets none.
- While the distributed level fails they fall back to the memory of the process: a counter goes on counting per process instead of reading as absent, and the level is read again once it answers. A value another process wrote before the outage is not seen meanwhile.
- The value ends at its duration after it was written: there is no sliding expiration, a read does not prolong it.
- A read followed by a write through them is still a check-then-act (`failure-paths.md` §5): two requests at once count as one.
- A secret (a code sent to a user) is kept there as a keyed hash, not as the value: the distributed level is readable by everything that reaches Redis (`SmsKeyStorage.HashKey`).
- Guard: `SharedCacheValueTests`, on the real cache with the options the hosts register.

## Rules
- **Always pass an explicit duration** to `GetOrSet`/`Set` — the configured default is `TimeSpan.MaxValue` (never expires).
- **Tenant scoping is manual**: every cache key and tag must embed `tenantId`. There is no ambient prefix; omitting it leaks data across tenants.
- **Tags come from `CacheExtention`** (`common/ASC.Common/Caching/CacheExtention.cs`) — the central tag registry (`user-{tenant}-{id}`, `settings-{tenant}-{name}`, ...). Never build tag strings inline; add new helpers there.
- **Keys** are built by static `Get*CacheKey` methods on the owning service (concatenation without separators: `tenant + "users" + userId`) — a fixed key of one value per installation (tenant `-1`) too, not a key field. A format string that such a method fills is fine. Older code keeps several fixed keys in fields (`*CacheKey` constants and static fields) and fills some key formats inline; this rule does not ask for them to be rewritten, but a key you add or change goes through a method.
- **Canonical pattern** — cache-aside wrapper: `Cached*Service` wraps the EF service; reads use `GetOrSetAsync(key, factory, duration, [tags])`, writes call the inner service then `RemoveByTagAsync(tag)`. Reference examples: `CachedUserService.cs`, `CachedTenantService.cs`, `CachedQuotaService.cs` in `common/ASC.Core.Common/Caching/`.

## Cross-node invalidation: `ICacheNotify<T>`
- Pub/sub notifications (Redis pattern channel / RabbitMQ fanout / Kafka / in-memory fallback — picked by config in `AddCacheNotify`). Distinct from the event bus (`ASC.EventBus.*`), which is for domain integration events.
- `T` must be `[ProtoContract]` with explicit `[ProtoMember(n)]` numbers; contracts live in `common/ASC.Core.Common/protos/`. Renumbering members is a wire-breaking change during rolling deploys.
- Subscribe only from `[Singleton]` constructors/startup — `Subscribe` blocks (sync-over-async) and handlers cannot be selectively removed.
- Two serializers coexist: cache **values** are System.Text.Json (FusionCache L2), cache **notifications** and the event bus are protobuf.

## Config & no-Redis mode
- Redis config is outside this repo: `buildtools/config/redis.json` (loaded via `pathToConf`); env vars override it.
- With `Redis:Enabled=false` there is no backplane and `MemoryCacheNotify` is process-local — code must not assume cross-node cache consistency, and `IConnectionMultiplexer` may be `null`.
- An installation without Redis is one process (`ASC.Monolith`): several processes without Redis are not a supported setup (decided 2026-12-17), so an invalidation that only the backplane carries (`RemoveAndNotifyAsync`, `RemoveByTagAndNotifyAsync`, `ClearAndNotifyAsync`) needs no second transport there.
- With `Redis:Enabled=false` the default `IFusionCache` has **no distributed level**: `AddHybridCache` does not take the in-process `MemoryDistributedCache` for one (`HybridCacheRegistrationTests`), and `HasDistributedCache` is false. A read with `SkipMemoryCacheRead` or `SkipMemoryCache` then finds nothing, whatever was written. Set such an option from the cache, `options.SetSkipMemoryCache(hybridCache.HasDistributedCache)`, as `NotifyDeduplicationService`, `CspSettingsHelper`, `DistributedTaskQueue.LoadKeysForUpdate` and `WalletRenewalRules.SharedReadOptions` do, and pin both cases with a test on the real cache (`WalletRenewalSharedReadTests`).
- `IDistributedCache` itself stays registered without Redis (the in-process one), for the few services that take it directly (`TelegramServiceClient`, the CSP fallback); it is not a second level of any FusionCache.
- The `"memory"` cache has no distributed level without Redis either (`AddMemoryCache`, `MemoryCacheReadCostTests`): with the in-process one taken for a level and no backplane, a read of a kept entry also asked for the two marks of a clear, three lookups where one is enough. The mark of a removal by tag is kept there in the memory of the process alone, for `MemoryLevelOnlyTagMarkDuration` before it is written again.
