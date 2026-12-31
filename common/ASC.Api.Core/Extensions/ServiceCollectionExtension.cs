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

using ASC.Common.Threading.DistributedLock.InMemoryLock;
using ASC.Common.Threading.HeartBeat.Abstractions;
using ASC.Common.Threading.HeartBeat.InMemoryHeartBeat;
using ASC.Common.Threading.HeartBeat.RedisHeartBeat;
using ASC.EventBus.RedisMQ;

using Microsoft.Extensions.Caching.Memory;

using ZiggyCreatures.Caching.Fusion.Backplane.StackExchangeRedis;

namespace ASC.Api.Core.Extensions;

public static class ServiceCollectionExtension
{
    /// <summary>
    /// The options of the cache <c>AddHybridCache</c> registers, a new object per call. Public for the tests that
    /// show how the cache behaves: they build theirs with these options instead of a copy of them.
    /// </summary>
    public static FusionCacheOptions CreateHybridCacheOptions()
    {
        return new FusionCacheOptions
        {
            DistributedCacheKeyModifierMode = CacheKeyModifierMode.None,
            DefaultEntryOptions = new FusionCacheEntryOptions
            {
                Duration = TimeSpan.MaxValue,
                LockTimeout = TimeSpan.FromSeconds(5),
                FactoryHardTimeout = TimeSpan.FromSeconds(5)
            }
        };
    }

    /// <summary>
    /// The options of the "memory" cache <c>AddMemoryCache</c> registers, a new object per call. Public for the tests
    /// that show how the cache behaves: they build theirs with these options instead of a copy of them.
    /// </summary>
    /// <param name="memoryLevelOnly">For the cache of a host without Redis, which has the memory level alone.</param>
    public static FusionCacheOptions CreateMemoryCacheOptions(bool memoryLevelOnly = false)
    {
        var options = new FusionCacheOptions
        {
            CacheName = "memory",
            DistributedCacheKeyModifierMode = CacheKeyModifierMode.None,
            DefaultEntryOptions = new FusionCacheEntryOptions
            {
                Duration = TimeSpan.MaxValue,
                SkipDistributedCacheRead = true,
                SkipDistributedCacheWrite = true,
                // L1-only cache + backplane: with automatic notifications every factory fill in one
                // process evicted the same key from every other process's L1, which then re-read the DB,
                // filled, and notified back — keys shared by all services (tenant -1 settings such as
                // BaseDomain) were never served from cache (measured 2026-09-03: ~2.7k core_settings
                // reads per service per test run). Only explicit invalidations must cross the backplane:
                // see CacheExtention.RemoveAndNotifyAsync / RemoveByTagAndNotifyAsync.
                SkipBackplaneNotifications = true
            }
        };

        if (memoryLevelOnly)
        {
            // The mark of a removal by tag is kept at the memory level alone, and a read past the duration of the mark
            // answers its stale value (MemoryCacheTagRemovalBehaviourTests). In the source of FusionCache 2.10.0 that
            // read writes the mark again without a lock, so a removal of the same tag at that moment could be
            // replaced by it; no test shows that race. The mark therefore lasts as long as FusionCache keeps its copy
            // at a distributed level, not its hour for the memory level: the write is no more frequent than it was
            // with the distributed cache of the process for a level.
            options.TagsDefaultEntryOptions.Duration = MemoryLevelOnlyTagMarkDuration;
        }

        return options;
    }

    /// <summary>How long the mark of a removal by tag lasts in the "memory" cache of a host without Redis before it is written again.</summary>
    public static readonly TimeSpan MemoryLevelOnlyTagMarkDuration = TimeSpan.FromHours(24);

    /// <summary>The JSON options of the values the cache of <c>AddHybridCache</c> writes to its distributed level.</summary>
    public static JsonSerializerOptions CreateHybridCacheJsonOptions()
    {
        return new JsonSerializerOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            WriteIndented = true
        };
    }

    public static bool IsRedisEnabled(IConfiguration configuration)
    {
        // Redis is the only dependency the service graph connects to before the host is built
        // (GetRedisConnectionMultiplexerAsync). The OpenAPI document generator serves no request and is killed
        // after 2 minutes, so it must not wait for infrastructure that a build agent may not even have:
        // pretend Redis is turned off and let every consumer fall back to its in-memory path.
        return !OpenApiDocumentGeneration.IsRunning
            && !string.Equals(configuration["Redis:Enabled"], "false", StringComparison.OrdinalIgnoreCase)
            && configuration.GetSection("Redis").Get<RedisConfiguration>() != null;
    }

    public static bool IsRabbitMqEnabled(IConfiguration configuration)
    {
        return !string.Equals(configuration["RabbitMQ:Enabled"], "false", StringComparison.OrdinalIgnoreCase)
            && configuration.GetSection("RabbitMQ").Get<RabbitMQSettings>() != null;
    }

    extension(IServiceCollection services)
    {
        public IServiceCollection AddCacheNotify(IConfiguration configuration)
        {
            if (OpenApiDocumentGeneration.IsRunning)
            {
                // Nothing publishes or consumes notifications while a document is generated, and no broker is
                // guaranteed to be reachable on a build agent. Short-circuiting here rather than gating
                // IsRabbitMqEnabled keeps the ActiveMQ branch below - which has no such switch - out of the way too.
                return services.AddSingleton(typeof(ICacheNotify<>), typeof(MemoryCacheNotify<>));
            }

            var redisConfiguration = configuration.GetSection("Redis").Get<RedisConfiguration>();
            var kafkaConfiguration = configuration.GetSection("kafka").Get<KafkaSettings>();
            var rabbitMqConfiguration = configuration.GetSection("RabbitMQ").Get<RabbitMQSettings>();

            if (redisConfiguration != null && IsRedisEnabled(configuration))
            {
                services.AddStackExchangeRedisExtensions<RedisProtobufSerializer>(serviceProvider => new List<RedisConfiguration> { serviceProvider.GetRequiredService<RedisConfiguration>() });

                services.AddSingleton(typeof(ICacheNotify<>), typeof(RedisCacheNotify<>));
            }
            else if (rabbitMqConfiguration != null && IsRabbitMqEnabled(configuration))
            {
                services.AddSingleton(typeof(ICacheNotify<>), typeof(RabbitMQCache<>));
            }
            else if (kafkaConfiguration != null && !string.IsNullOrEmpty(kafkaConfiguration.BootstrapServers))
            {
                services.AddSingleton(typeof(ICacheNotify<>), typeof(KafkaCacheNotify<>));
            }
            else
            {
                services.AddSingleton(typeof(ICacheNotify<>), typeof(MemoryCacheNotify<>));
            }

            return services;
        }

        public IServiceCollection AddHybridCache(IConnectionMultiplexer connection)
        {
            var cacheBuilder = services
                .AddFusionCache()
                .WithSystemTextJsonSerializer(CreateHybridCacheJsonOptions())
                .WithOptions(CreateHybridCacheOptions())
#pragma warning disable CA2000 // MemoryCache is owned and disposed by FusionCache
                .WithMemoryCache(new MemoryCache(new MemoryCacheOptions { ExpirationScanFrequency = TimeSpan.FromSeconds(10) }))
#pragma warning restore CA2000
                .WithRegisteredLogger();

            if (connection != null)
            {
                //    hack for csp
                services.AddStackExchangeRedisCache(config =>
                {
                    config.ConnectionMultiplexerFactory = () => Task.FromResult(connection);
                });

                cacheBuilder.WithBackplane(new RedisBackplane(new RedisBackplaneOptions { ConnectionMultiplexerFactory = () => Task.FromResult(connection) }));
            }
            else
            {
                // For the services that take IDistributedCache themselves; the cache below does not use it.
                services.AddDistributedMemoryCache();
            }

            // A distributed cache kept in the memory of this process is no level of the cache: no other process reads
            // it, and it cost a JSON copy of every value written and a parse of every value read past the memory level.
            cacheBuilder.TryWithRegisteredDistributedCache(ignoreMemoryDistributedCache: true);

            return services;
        }

        public IServiceCollection AddMemoryCache(IConnectionMultiplexer connection)
        {
            var cacheBuilder = services
                .AddFusionCache("memory")
                .WithSystemTextJsonSerializer(new JsonSerializerOptions
                {
                    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                    WriteIndented = true
                })
                .WithOptions(CreateMemoryCacheOptions(memoryLevelOnly: connection == null))
#pragma warning disable CA2000 // MemoryCache is owned and disposed by FusionCache
                .WithMemoryCache(new MemoryCache(new MemoryCacheOptions()))
#pragma warning restore CA2000
                .WithRegisteredLogger();

            if (connection != null)
            {
                cacheBuilder.WithBackplane(new RedisBackplane(new RedisBackplaneOptions { ConnectionMultiplexerFactory = () => Task.FromResult(connection) }));

                cacheBuilder.WithRegisteredDistributedCache(false);
            }
            else
            {
                // For the services that take IDistributedCache themselves; the cache does not use it. A distributed
                // cache kept in the memory of this process is no level of the cache: with one, and no backplane, a
                // read of a kept entry also asked for the two marks of a clear (MemoryCacheReadCostTests).
                services.AddDistributedMemoryCache();
            }

            return services;
        }

        public IServiceCollection AddDistributedLock(IConfiguration configuration)
        {
            var redisConfiguration = configuration.GetSection("Redis").Get<RedisConfiguration>();

            if (redisConfiguration != null && IsRedisEnabled(configuration))
            {
                services.AddSingleton<Medallion.Threading.IDistributedLockProvider>(sp =>
                {
                    var database = sp.GetRequiredService<IRedisClient>().GetDefaultDatabase().Database;
                    var cfg = sp.GetRequiredService<IConfiguration>();

                    return new RedisDistributedSynchronizationProvider(database, opt =>
                    {
                        if (TimeSpan.TryParse(cfg["core:lock:expiry"], out var expiry))
                        {
                            opt.Expiry(expiry);
                        }

                        if (TimeSpan.TryParse(cfg["core:lock:extendInterval"], out var extendInterval))
                        {
                            opt.ExtensionCadence(extendInterval);
                        }

                        if (TimeSpan.TryParse(cfg["core:lock:minValidityTime"], out var minValidityTime))
                        {
                            opt.MinValidityTime(minValidityTime);
                        }

                        if (TimeSpan.TryParse(cfg["core:lock:minSleepTime"], out var minSleepTime)
                            && TimeSpan.TryParse(cfg["core:lock:maxSleepTime"], out var maxSleepTime))
                        {
                            opt.BusyWaitSleepTime(minSleepTime, maxSleepTime);
                        }
                    });
                });

                return services.AddSingleton<IDistributedLockProvider, RedisLockProvider>(sp =>
                {
                    var redisClient = sp.GetRequiredService<IRedisClient>();
                    var logger = sp.GetRequiredService<ILogger<RedisLockProvider>>();
                    var cfg = sp.GetRequiredService<IConfiguration>();
                    var internalProvider = sp.GetRequiredService<Medallion.Threading.IDistributedLockProvider>();

                    return new RedisLockProvider(redisClient, logger, internalProvider, opt =>
                    {
                        if (TimeSpan.TryParse(cfg["core:lock:expiry"], out var expiry))
                        {
                            opt.Expiry(expiry);
                        }

                        if (TimeSpan.TryParse(cfg["core:lock:extendInterval"], out var extendInterval))
                        {
                            opt.ExtendInterval(extendInterval);
                        }

                        if (TimeSpan.TryParse(cfg["core:lock:minTimeout"], out var minTimeout))
                        {
                            opt.MinTimeout(minTimeout);
                        }
                    });
                });
            }

            var zooKeeperConfiguration = configuration.GetSection("Zookeeper").Get<ZooKeeperConfiguration>();

            if (zooKeeperConfiguration != null)
            {
                services.AddSingleton<Medallion.Threading.IDistributedLockProvider>(_ =>
                {
                    return new ZooKeeperDistributedSynchronizationProvider(new ZooKeeperPath(zooKeeperConfiguration.DirectoryPath), zooKeeperConfiguration.Connection,
                        options =>
                        {
                            if (zooKeeperConfiguration.ConnectionTimeout.HasValue)
                            {
                                options.ConnectTimeout(zooKeeperConfiguration.ConnectionTimeout.Value);
                            }

                            if (zooKeeperConfiguration.SessionTimeout.HasValue)
                            {
                                options.SessionTimeout(zooKeeperConfiguration.SessionTimeout.Value);
                            }
                        });
                });

                return services.AddSingleton<IDistributedLockProvider, ZooKeeperDistributedLockProvider>(sp =>
                {
                    var internalProvider = sp.GetRequiredService<Medallion.Threading.IDistributedLockProvider>();
                    var logger = sp.GetRequiredService<ILogger<ZooKeeperDistributedLockProvider>>();
                    var cfg = sp.GetRequiredService<IConfiguration>();

                    return TimeSpan.TryParse(cfg["core:lock:minTimeout"], out var minTimeout)
                        ? new ZooKeeperDistributedLockProvider(internalProvider, logger, minTimeout)
                        : new ZooKeeperDistributedLockProvider(internalProvider, logger);
                    
                });
            }

            return services.AddSingleton<IDistributedLockProvider, InMemoryLockProvider>();
        }

        public IServiceCollection AddEventBus(IConfiguration configuration)
        {
            services.AddSingleton<IEventBusSubscriptionsManager, InMemoryEventBusSubscriptionsManager>();

            if (OpenApiDocumentGeneration.IsRunning)
            {
                // Same reasoning as in AddCacheNotify: no integration event crosses the process while a document
                // is generated, so never hand out a bus that would dial a broker.
                return services.AddSingleton<IEventBus, EventBusInMemory>();
            }

            var rabbitMqConfiguration = configuration.GetSection("RabbitMQ").Get<RabbitMQSettings>();
            var activeMqConfiguration = configuration.GetSection("ActiveMQ").Get<ActiveMQSettings>();
            var redisConfiguration = configuration.GetSection("Redis").Get<RedisConfiguration>();

            if (rabbitMqConfiguration != null && IsRabbitMqEnabled(configuration))
            {
                services.AddSingleton<IRabbitMQPersistentConnection>(sp =>
                {
                    var cfg = sp.GetRequiredService<IConfiguration>();

                    var logger = sp.GetRequiredService<ILogger<DefaultRabbitMQPersistentConnection>>();

                    var connectionFactory = rabbitMqConfiguration.GetConnectionFactory();

                    var retryCount = 5;

                    if (!string.IsNullOrEmpty(cfg["core:eventBus:connectRetryCount"]))
                    {
                        retryCount = int.Parse(cfg["core:eventBus:connectRetryCount"]);
                    }

                    var lifetime = sp.GetRequiredService<IHostApplicationLifetime>();

                    return new DefaultRabbitMQPersistentConnection(connectionFactory, logger, retryCount, lifetime.ApplicationStopping);
                });

                services.AddSingleton<IEventBus, EventBusRabbitMQ>(sp =>
                {
                    var cfg = sp.GetRequiredService<IConfiguration>();

                    var rabbitMqPersistentConnection = sp.GetRequiredService<IRabbitMQPersistentConnection>();
                    var logger = sp.GetRequiredService<ILogger<EventBusRabbitMQ>>();
                    var eventBusSubscriptionsManager = sp.GetRequiredService<IEventBusSubscriptionsManager>();

                    var serializer = new ProtobufSerializer();

                    var subscriptionClientName = "asc_event_bus_default_queue";

                    if (!string.IsNullOrEmpty(cfg["core:eventBus:subscriptionClientName"]))
                    {
                        subscriptionClientName = cfg["core:eventBus:subscriptionClientName"];
                    }

                    var retryCount = 5;

                    if (!string.IsNullOrEmpty(cfg["core:eventBus:connectRetryCount"]))
                    {
                        retryCount = int.Parse(cfg["core:eventBus:connectRetryCount"]);
                    }

                    ushort prefetchCount = 10;

                    if (!string.IsNullOrEmpty(cfg["core:eventBus:prefetchCount"]))
                    {
                        prefetchCount = ushort.Parse(cfg["core:eventBus:prefetchCount"]);
                    }

                    return new EventBusRabbitMQ(rabbitMqPersistentConnection, logger, sp, eventBusSubscriptionsManager, serializer, subscriptionClientName, retryCount, prefetchCount);
                });
            }
            else if (activeMqConfiguration != null)
            {
                services.AddSingleton<IActiveMQPersistentConnection>(sp =>
                {
                    var cfg = sp.GetRequiredService<IConfiguration>();

                    var logger = sp.GetRequiredService<ILogger<DefaultActiveMQPersistentConnection>>();

                    var lifetime = sp.GetRequiredService<IHostApplicationLifetime>();

                    var factory = new NMSConnectionFactory(activeMqConfiguration.Uri);

                    var retryCount = 5;

                    if (!string.IsNullOrEmpty(cfg["core:eventBus:connectRetryCount"]))
                    {
                        retryCount = int.Parse(cfg["core:eventBus:connectRetryCount"]);
                    }

                    return new DefaultActiveMQPersistentConnection(factory, logger, retryCount, lifetime.ApplicationStopping);
                });

                services.AddSingleton<IEventBus, EventBusActiveMQ>(sp =>
                {
                    var cfg = sp.GetRequiredService<IConfiguration>();

                    var activeMqPersistentConnection = sp.GetRequiredService<IActiveMQPersistentConnection>();
                    var logger = sp.GetRequiredService<ILogger<EventBusActiveMQ>>();
                    var eventBusSubscriptionsManager = sp.GetRequiredService<IEventBusSubscriptionsManager>();

                    var serializer = new ProtobufSerializer();

                    var subscriptionClientName = "asc_event_bus_default_queue";

                    if (!string.IsNullOrEmpty(cfg["core:eventBus:subscriptionClientName"]))
                    {
                        subscriptionClientName = cfg["core:eventBus:subscriptionClientName"];
                    }

                    var retryCount = 5;

                    if (!string.IsNullOrEmpty(cfg["core:eventBus:connectRetryCount"]))
                    {
                        retryCount = int.Parse(cfg["core:eventBus:connectRetryCount"]);
                    }

                    return new EventBusActiveMQ(activeMqPersistentConnection, logger, sp, eventBusSubscriptionsManager, serializer, subscriptionClientName, retryCount);
                });
            }
            else if (redisConfiguration != null && IsRedisEnabled(configuration))
            {
                services.AddSingleton<IEventBus, EventBusRedisMQ>(sp =>
                {
                    var cfg = sp.GetRequiredService<IConfiguration>();

                    var redisPersistentConnection = sp.GetRequiredService<RedisPersistentConnection>();
                    var logger = sp.GetRequiredService<ILogger<EventBusRedisMQ>>();
                    var eventBusSubscriptionsManager = sp.GetRequiredService<IEventBusSubscriptionsManager>();

                    var serializer = new ProtobufSerializer();

                    var retryCount = 5;

                    if (!string.IsNullOrEmpty(cfg["core:eventBus:connectRetryCount"]))
                    {
                        retryCount = int.Parse(cfg["core:eventBus:connectRetryCount"]);
                    }

                    return new EventBusRedisMQ(redisPersistentConnection, logger, eventBusSubscriptionsManager, serializer, sp, retryCount);
                });
            }
            else
            {
                services.AddSingleton<IEventBus, EventBusInMemory>();
            }

            return services;
        }

        public IServiceCollection AddHeartBeat(IConfiguration configuration)
        {
            var redisConfiguration = configuration.GetSection("Redis").Get<RedisConfiguration>();
            if (redisConfiguration != null && IsRedisEnabled(configuration))
            {
                services.AddSingleton<IHeartBeatFactory, RedisHeartBeatFactory>(sp =>
                {
                    var redisDatabase = sp.GetRequiredService<IRedisClient>().GetDefaultDatabase();

                    return new RedisHeartBeatFactory(redisDatabase);
                });

                services.AddSingleton<IHeartBeatMonitor, RedisHeartBeatMonitor>(sp =>
                {
                    var redisDatabase = sp.GetRequiredService<IRedisClient>().GetDefaultDatabase();

                    return new RedisHeartBeatMonitor(redisDatabase);
                });
            }
            else
            {
                services.AddSingleton<IHeartBeatFactory, InMemoryHeartBeatFactory>();
                services.AddSingleton<IHeartBeatMonitor, InMemoryHeartBeatMonitor>();
            }

            return services;
        }

        /// <summary>
        /// Registers the default HTTP client and the standard named clients that shared code asks for by name.
        /// </summary>
        /// <remarks>
        /// Every service host calls this: <see cref="BaseStartup"/> and <see cref="BaseWorkerStartup"/>, and ApiSystem
        /// and Site.Core, which derive from neither, because the same code runs in all of them. Two hosts do not:
        /// Web.HealthChecks.UI, which references no DocSpace project, and the ASC.Migration.Runner tool.
        /// <see cref="IHttpClientFactory"/> does not refuse a name that was never registered.
        /// It returns a client with the default handler, which keeps cookies. Every client created for that name
        /// within one handler's lifetime (two minutes by default) shares one cookie container, for as long as those
        /// clients live. Before this was
        /// shared, the workers registered only the default client. <c>WebDavStorage</c> in Files.Worker then
        /// replayed one Nextcloud account's session cookie on requests made for another account (bug 83399).
        /// <c>RequestHelper</c> also sent OAuth token refreshes with cookies, the worker side of the defect that
        /// bug 81139 fixed for the API hosts.
        /// The registry of resilience pipelines comes with them: shared code takes the deadlines of its requests from it
        /// by name (<c>OFormRequestManager</c> of Files.Core, which every host that creates <c>FileStorageService</c>
        /// needs), and adds its own defaults when the host registered none. Without this call the registry was there
        /// only because other registrations happened to add a pipeline.
        /// </remarks>
        public IServiceCollection AddStandardHttpClients()
        {
            services.AddResiliencePipelineRegistry<string>();
            services.AddHttpClient();
            services.AddHttpClient("customHttpClient", _ => { })
                .ConfigurePrimaryHttpMessageHandler(_ => new SocketsHttpHandler
                {
                    AllowAutoRedirect = false
                });
            services.AddHttpClient("customHttpClientSslIgnore", _ => { })
                .ConfigurePrimaryHttpMessageHandler(_ =>
                {
                    var handler = new SocketsHttpHandler { AllowAutoRedirect = false };
                    handler.SslOptions.RemoteCertificateValidationCallback = (_, _, _, _) => true;
                    return handler;
                });
            services.AddHttpClient("customHttpClientNoCookie", _ => { })
                .ConfigurePrimaryHttpMessageHandler(_ => new SocketsHttpHandler
                {
                    UseCookies = false
                });
            services.AddHttpClient(UrlValidator.PinnedHttpClient)
                .SetHandlerLifetime(TimeSpan.FromMinutes(5))
                .ConfigureHttpClient(c => c.Timeout = TimeSpan.FromSeconds(10))
                .ConfigurePrimaryHttpMessageHandler(_ => new SocketsHttpHandler
                {
                    AllowAutoRedirect = false,
                    ConnectCallback = UrlValidator.PinnedConnectCallback
                });
            services.AddHttpClient(UrlValidator.PinnedHttpClientSslIgnore)
                .SetHandlerLifetime(TimeSpan.FromMinutes(5))
                .ConfigureHttpClient(c => c.Timeout = TimeSpan.FromSeconds(10))
                .ConfigurePrimaryHttpMessageHandler(_ =>
                {
                    var handler = new SocketsHttpHandler
                    {
                        AllowAutoRedirect = false,
                        ConnectCallback = UrlValidator.PinnedConnectCallback
                    };
                    handler.SslOptions.RemoteCertificateValidationCallback = (_, _, _, _) => true;
                    return handler;
                });

            return services;
        }
    }

    /// <summary>Marks a worker type name as taken in the service collection it is registered in.</summary>
    private sealed record ActivePassiveHostedServiceName(string Name);

    extension(IServiceCollection services)
    {
        /// <remarks>
        /// Add a IHostedService for given type. 
        /// Only one copy of this instance type will active in multi process architecture.
        /// </remarks>
        public void AddActivePassiveHostedService<T>(IConfiguration configuration,
            string workerTypeName = null) where T : ActivePassiveBackgroundService<T>
        {
            var typeName = workerTypeName ?? typeof(T).GetFormattedName();

            // The name has to be unique within one host, so it is kept in the host's own collection: a list of the
            // process refused the second host built in it.
            var marker = new ActivePassiveHostedServiceName(typeName);
            if (services.Any(d => !d.IsKeyedService && marker.Equals(d.ImplementationInstance)))
            {
                throw new Exception($"Service with name '{typeName}' already registered. Please, rename service name");
            }

            services.AddSingleton(marker);

            services.AddScoped<IRegisterInstanceDao<T>, RegisterInstanceDao<T>>();
            services.AddScoped<IRegisterInstanceManager<T>, RegisterInstanceManager<T>>();
            services.AddHostedService<RegisterInstanceWorkerService<T>>();
            services.Configure<InstanceWorkerOptions<T>>(x =>
            {
                configuration.GetSection("core:hosting").Bind(x);
                x.WorkerTypeName = typeName;
            });

            services.AddHostedService<T>();
        }

        public IServiceCollection AddDistributedTaskQueue()
        {
            services.AddSingleton<IDistributedTaskQueueFactory, DefaultDistributedTaskQueueFactory>();

            return services;
        }

        /// <summary>
        /// Drops every background service when the process was started by the OpenAPI document generator.
        /// </summary>
        /// <remarks>
        /// The generator waits for the application to start before it reads the endpoints, so a hosted service
        /// that registers an instance in the database or opens a queue connection delays - or fails - the whole
        /// document generation on an agent that has no such infrastructure. None of them does anything useful here.
        /// Call it right before <c>builder.Build()</c>, after every other registration.
        /// </remarks>
        public IServiceCollection SkipBackgroundServicesForDocumentGeneration()
        {
            if (OpenApiDocumentGeneration.IsRunning)
            {
                services.RemoveAll<IHostedService>();
            }

            return services;
        }

        public IServiceCollection AddStartupTask<T>()
            where T : class, IStartupTask
        {
            services.AddTransient<IStartupTask, T>();

            return services;
        }

        public async Task<IConnectionMultiplexer> GetRedisConnectionMultiplexerAsync(IConfiguration configuration, string clientName)
        {
            var redisConfiguration = configuration.GetSection("Redis").Get<RedisConfiguration>();

            if (redisConfiguration == null || !IsRedisEnabled(configuration))
            {
                return null;
            }

            var configurationOption = redisConfiguration.ConfigurationOptions;
            configurationOption.DefaultDatabase = redisConfiguration.Database;
            configurationOption.ClientName = clientName;

            var redisConnection = await RedisPersistentConnection.InitializeAsync(configurationOption);

            services
                .AddSingleton(redisConfiguration)
                .AddSingleton(redisConnection)
                .AddSingleton<IConnectionMultiplexer>(sp => sp.GetRequiredService<RedisPersistentConnection>().GetConnection());

            return redisConnection.GetConnection();

        }
    }
}