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
/// How socket traffic passes between the processes through <see cref="ICacheNotify{T}"/>. Two clusters on one
/// <see cref="MemoryCacheNotify{T}"/> stand for two processes on one transport: the in-memory channel, like RabbitMQ,
/// hands a publisher its own messages too, so the skip of the own origin is what keeps a process from handling an event
/// twice.
/// </summary>
[Trait("Category", "Socket")]
public sealed class SocketClusterTests
{
    [Fact]
    public async Task PublishEventAsync_TwoProcesses_TheOtherGetsTheEventAndThePublisherDoesNot()
    {
        var events = new MemoryCacheNotify<SocketEventItem>();
        var broadcasts = new MemoryCacheNotify<SocketBroadcastItem>();
        var publisher = CreateCluster(events, broadcasts);
        var other = CreateCluster(events, broadcasts);
        var ownReceived = new List<SocketEventItem>();
        var otherReceived = new List<SocketEventItem>();
        publisher.SubscribeEvents(ownReceived.Add, TestContext.Current.CancellationToken);
        other.SubscribeEvents(otherReceived.Add, TestContext.Current.CancellationToken);

        await publisher.PublishEventAsync("files", "change-tariff", "{\"room\":\"5-quota\"}"u8.ToArray());

        ownReceived.Should().BeEmpty();
        otherReceived.Should().ContainSingle();
        otherReceived[0].Origin.Should().Be(publisher.NodeId);
        otherReceived[0].Hub.Should().Be("files");
        otherReceived[0].Method.Should().Be("change-tariff");
        Encoding.UTF8.GetString(otherReceived[0].Body).Should().Be("{\"room\":\"5-quota\"}");
    }

    [Theory]
    [InlineData("1-quota", "[\"s:modify-folder\",{}]", "sid-1")]
    [InlineData("1-quota", "[\"s:modify-folder\",{}]", null)]
    public async Task PublishBroadcastAsync_TwoProcesses_TheOtherGetsTheBroadcastAndThePublisherDoesNot(string room, string eventArray,
        string? except)
    {
        var events = new MemoryCacheNotify<SocketEventItem>();
        var broadcasts = new MemoryCacheNotify<SocketBroadcastItem>();
        var publisher = CreateCluster(events, broadcasts);
        var other = CreateCluster(events, broadcasts);
        var ownReceived = new List<SocketBroadcastItem>();
        var otherReceived = new List<SocketBroadcastItem>();
        publisher.SubscribeBroadcasts(ownReceived.Add, TestContext.Current.CancellationToken);
        other.SubscribeBroadcasts(otherReceived.Add, TestContext.Current.CancellationToken);

        await publisher.PublishBroadcastAsync(room, eventArray, except);

        ownReceived.Should().BeEmpty();
        otherReceived.Should().ContainSingle().Which.Should().BeEquivalentTo(new SocketBroadcastItem
        {
            Origin = publisher.NodeId,
            Room = room,
            EventArray = eventArray,
            Except = except
        });
    }

    [Fact]
    public void SocketItems_ThroughProtobuf_KeepEveryField()
    {
        // The Redis, RabbitMQ and Kafka channels carry the items as protobuf; the in-memory one passes the object itself
        var item = new SocketEventItem { Origin = "n1", Hub = "files", Method = "plugin-event", Body = [1, 2, 3] };
        var broadcast = new SocketBroadcastItem { Origin = "n2", Room = "r", EventArray = "[\"e\"]", Except = "sid" };

        RoundTrip(item).Should().BeEquivalentTo(item);
        RoundTrip(broadcast).Should().BeEquivalentTo(broadcast);

        static T RoundTrip<T>(T value)
        {
            using var stream = new MemoryStream();
            ProtoBuf.Serializer.Serialize(stream, value);
            stream.Position = 0;
            return ProtoBuf.Serializer.Deserialize<T>(stream);
        }
    }

    [Fact]
    public async Task PublishEventAsync_TransportFails_DoesNotThrowAndWarnsOncePerMinute()
    {
        var logger = new RecordingLogger<SocketCluster>();
        var cluster = new SocketCluster(new FailingCacheNotify<SocketEventItem>(), new FailingCacheNotify<SocketBroadcastItem>(), logger);

        await cluster.PublishEventAsync("files", "change-tariff", []);
        await cluster.PublishBroadcastAsync("1-quota", "[]", null);

        logger.Warnings.Should().ContainSingle();
    }

    [Fact]
    public async Task SubscribeEvents_SubscriptionFailsFirst_IsTriedAgainUntilItSucceeds()
    {
        var events = new FailingCacheNotify<SocketEventItem>(subscribeFailures: 2);
        var logger = new RecordingLogger<SocketCluster>();
        var cluster = new SocketCluster(events, new MemoryCacheNotify<SocketBroadcastItem>(), logger) { SubscribeRetryDelay = TimeSpan.Zero };
        var received = new List<SocketEventItem>();

        cluster.SubscribeEvents(received.Add, TestContext.Current.CancellationToken);
        await events.Subscribed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        events.SubscribeAttempts.Should().Be(3);
        events.Deliver(new SocketEventItem { Origin = "other", Hub = "files", Method = "m", Body = [] });
        received.Should().ContainSingle();
        logger.Warnings.Should().ContainSingle("the second failure within a minute is not logged");
    }

    [Fact]
    public void SubscribeRetryDelay_ByDefault_IsThirtySeconds()
    {
        CreateCluster(new MemoryCacheNotify<SocketEventItem>(), new MemoryCacheNotify<SocketBroadcastItem>())
            .SubscribeRetryDelay.Should().Be(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task SubscribeEvents_StoppedWhileWaitingToRetry_StopsTrying()
    {
        var events = new FailingCacheNotify<SocketEventItem>(subscribeFailures: int.MaxValue);
        var cluster = new SocketCluster(events, new MemoryCacheNotify<SocketBroadcastItem>(), NullLogger<SocketCluster>.Instance)
        {
            SubscribeRetryDelay = TimeSpan.FromMilliseconds(300)
        };
        using var stopped = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        cluster.SubscribeEvents(_ => { }, stopped.Token);
        events.SubscribeAttempts.Should().Be(1);
        await stopped.CancelAsync();
        await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

        events.SubscribeAttempts.Should().Be(1, "a wait that ignored the stop would have ended after 300 ms and tried again");
    }

    [Fact]
    public async Task SubscribeEvents_HandlerThrows_TheErrorIsLoggedAndTheNextMessageIsHandled()
    {
        var events = new MemoryCacheNotify<SocketEventItem>();
        var logger = new RecordingLogger<SocketCluster>();
        var cluster = new SocketCluster(events, new MemoryCacheNotify<SocketBroadcastItem>(), logger);
        var handled = new List<string>();
        cluster.SubscribeEvents(item =>
        {
            handled.Add(item.Method);
            if (item.Method == "bad")
            {
                throw new InvalidOperationException("bad");
            }
        }, TestContext.Current.CancellationToken);

        var publish = async () =>
        {
            await events.PublishAsync(new SocketEventItem { Origin = "other", Method = "bad" }, CacheNotifyAction.Any);
            await events.PublishAsync(new SocketEventItem { Origin = "other", Method = "bad" }, CacheNotifyAction.Any);
            await events.PublishAsync(new SocketEventItem { Origin = "other", Method = "good" }, CacheNotifyAction.Any);
        };

        await publish.Should().NotThrowAsync();
        handled.Should().Equal("bad", "bad", "good");
        logger.Errors.Should().ContainSingle("the second failure within a minute is not logged");
    }

    [Fact]
    public async Task SocketService_WithALocalHub_DispatchesItsOwnEventsLocallyOnceAndTheOthersFromTheChannel()
    {
        // A process with a hub (Web.Studio, the monolith) hands its own events to the hub directly and gets them from the
        // channel never; the events of the other processes come from the channel
        var events = new MemoryCacheNotify<SocketEventItem>();
        var broadcasts = new MemoryCacheNotify<SocketBroadcastItem>();
        var cluster = CreateCluster(events, broadcasts);
        var otherProcess = CreateCluster(events, broadcasts);
        var hub = new RecordingHub();
        var channel = System.Threading.Channels.Channel.CreateUnbounded<SocketData>();
        var provider = new ServiceCollection().AddSingleton<ILocalSocketHub>(hub).BuildServiceProvider();
        using var service = new SocketService(NullLogger<SocketServiceClient>.Instance, channel.Reader, cluster, provider);

        await service.StartAsync(TestContext.Current.CancellationToken);
        await channel.Writer.WriteAsync(new SocketData("files", "own", "{}"u8.ToArray()), TestContext.Current.CancellationToken);
        await hub.WaitForAsync(1);
        await otherProcess.PublishEventAsync("files", "other", "{}"u8.ToArray());
        await hub.WaitForAsync(2);
        await service.StopAsync(TestContext.Current.CancellationToken);

        hub.Methods.Should().Equal("own", "other");
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public async Task SocketService_ThatReachesNoHub_WarnsWhenItStarts(bool localHub, bool inMemory, bool warns)
    {
        var logger = new RecordingLogger<SocketServiceClient>();
        var cluster = CreateCluster(inMemory ? new MemoryCacheNotify<SocketEventItem>() : new HangingCacheNotify<SocketEventItem>(), new MemoryCacheNotify<SocketBroadcastItem>());

        await SendAsync(logger, cluster, localHub ? new RecordingHub() : null, "m", "m");

        logger.Warnings.Should().HaveCount(warns ? 1 : 0);
    }

    [Fact]
    public async Task SocketService_HubThatFailsOrHasNoMethod_IsLoggedOncePerMinuteAndPerUnknownMethod()
    {
        var logger = new RecordingLogger<SocketServiceClient>();
        var cluster = CreateCluster(new MemoryCacheNotify<SocketEventItem>(), new MemoryCacheNotify<SocketBroadcastItem>());

        await SendAsync(logger, cluster, new RefusingHub(), "fail", "fail", "unknown-1", "unknown-1", "unknown-2");

        logger.Errors.Should().ContainSingle().Which.Should().Contain("files/fail");
        logger.Warnings.Should().HaveCount(2);
        logger.Warnings[0].Should().Contain("files/unknown-1");
        logger.Warnings[1].Should().Contain("files/unknown-2");
    }

    /// <summary>Runs the service of a process for the given events until it has handled them.</summary>
    private static async Task SendAsync(ILogger<SocketServiceClient> logger, SocketCluster cluster, ILocalSocketHub? hub, params string[] methods)
    {
        var channel = System.Threading.Channels.Channel.CreateUnbounded<SocketData>();
        foreach (var method in methods)
        {
            await channel.Writer.WriteAsync(new SocketData("files", method, "{}"u8.ToArray()), TestContext.Current.CancellationToken);
        }
        var services = new ServiceCollection();
        if (hub is not null)
        {
            services.AddSingleton(hub);
        }
        await using var provider = services.BuildServiceProvider();
        using var service = new SocketService(logger, channel.Reader, cluster, provider);

        await service.StartAsync(TestContext.Current.CancellationToken);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (channel.Reader.Count > 0)
        {
            DateTime.UtcNow.Should().BeBefore(deadline);
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
        await service.StopAsync(TestContext.Current.CancellationToken);
    }

    private sealed class RefusingHub : ILocalSocketHub
    {
        public bool Dispatch(string hub, string method, ReadOnlySpan<byte> body) =>
            method == "fail" ? throw new InvalidOperationException("bad") : false;
    }

    [Fact]
    public async Task SocketService_TransportThatHangs_StillDispatchesEveryEventLocally()
    {
        var cluster = new SocketCluster(new HangingCacheNotify<SocketEventItem>(), new MemoryCacheNotify<SocketBroadcastItem>(),
            NullLogger<SocketCluster>.Instance) { PublishTimeout = TimeSpan.FromMinutes(10) };
        var hub = new RecordingHub();
        var channel = System.Threading.Channels.Channel.CreateUnbounded<SocketData>();
        var provider = new ServiceCollection().AddSingleton<ILocalSocketHub>(hub).BuildServiceProvider();
        using var service = new SocketService(NullLogger<SocketServiceClient>.Instance, channel.Reader, cluster, provider);

        await service.StartAsync(TestContext.Current.CancellationToken);
        foreach (var method in new[] { "first", "second", "third" })
        {
            await channel.Writer.WriteAsync(new SocketData("files", method, "{}"u8.ToArray()), TestContext.Current.CancellationToken);
        }
        await hub.WaitForAsync(3);
        await service.StopAsync(TestContext.Current.CancellationToken);

        hub.Methods.Should().Equal("first", "second", "third");
    }

    [Fact]
    public async Task PublishEventAsync_TransportThatHangs_GoesOnAfterTheTimeoutWithAWarning()
    {
        var logger = new RecordingLogger<SocketCluster>();
        var cluster = new SocketCluster(new HangingCacheNotify<SocketEventItem>(), new HangingCacheNotify<SocketBroadcastItem>(), logger)
        {
            PublishTimeout = TimeSpan.FromMilliseconds(100)
        };

        await cluster.PublishEventAsync("files", "m", []).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await cluster.PublishBroadcastAsync("r", "[]", null).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        logger.Warnings.Should().ContainSingle();
        CreateCluster(new MemoryCacheNotify<SocketEventItem>(), new MemoryCacheNotify<SocketBroadcastItem>())
            .PublishTimeout.Should().Be(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task SocketService_WithoutALocalHub_PublishesTheEventForTheOtherProcesses()
    {
        var events = new MemoryCacheNotify<SocketEventItem>();
        var broadcasts = new MemoryCacheNotify<SocketBroadcastItem>();
        var cluster = CreateCluster(events, broadcasts);
        var hubProcess = CreateCluster(events, broadcasts);
        var received = new TaskCompletionSource<SocketEventItem>(TaskCreationOptions.RunContinuationsAsynchronously);
        hubProcess.SubscribeEvents(item => received.TrySetResult(item), TestContext.Current.CancellationToken);
        var channel = System.Threading.Channels.Channel.CreateUnbounded<SocketData>();
        using var service = new SocketService(NullLogger<SocketServiceClient>.Instance, channel.Reader, cluster,
            new ServiceCollection().BuildServiceProvider());

        await service.StartAsync(TestContext.Current.CancellationToken);
        await channel.Writer.WriteAsync(new SocketData("files", "change-tariff", "{}"u8.ToArray()), TestContext.Current.CancellationToken);
        var item = await received.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await service.StopAsync(TestContext.Current.CancellationToken);

        item.Method.Should().Be("change-tariff");
        item.Origin.Should().Be(cluster.NodeId);
    }

    private static SocketCluster CreateCluster(ICacheNotify<SocketEventItem> events, ICacheNotify<SocketBroadcastItem> broadcasts) =>
        new(events, broadcasts, NullLogger<SocketCluster>.Instance);

    private sealed class RecordingHub : ILocalSocketHub
    {
        private readonly Lock _lock = new();

        public List<string> Methods { get; } = [];

        public bool Dispatch(string hub, string method, ReadOnlySpan<byte> body)
        {
            lock (_lock)
            {
                Methods.Add(method);
            }

            return true;
        }

        public async Task WaitForAsync(int count)
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (true)
            {
                lock (_lock)
                {
                    if (Methods.Count >= count)
                    {
                        return;
                    }
                }

                DateTime.UtcNow.Should().BeBefore(deadline, "the hub should have got {0} events", count);
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }
        }
    }

    /// <summary>A transport whose publish never completes.</summary>
    private sealed class HangingCacheNotify<T> : ICacheNotify<T> where T : new()
    {
        public Task PublishAsync(T obj, CacheNotifyAction action) => new TaskCompletionSource().Task;

        public void Subscribe(Action<T> onchange, CacheNotifyAction action) { }

        public void Subscribe(Func<T, Task> onchange, CacheNotifyAction action) { }

        public void Unsubscribe(CacheNotifyAction action) { }
    }

    /// <summary>A transport that fails every publish and the first subscriptions, then delivers by hand.</summary>
    private sealed class FailingCacheNotify<T>(int subscribeFailures = 0) : ICacheNotify<T> where T : new()
    {
        private Action<T>? _handler;

        public int SubscribeAttempts { get; private set; }

        public TaskCompletionSource Subscribed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task PublishAsync(T obj, CacheNotifyAction action) => throw new TimeoutException("publish");

        public void Subscribe(Action<T> onchange, CacheNotifyAction action) => throw new NotSupportedException();

        public Task SubscribeAsync(Action<T> onchange, CacheNotifyAction action)
        {
            SubscribeAttempts++;
            if (SubscribeAttempts <= subscribeFailures)
            {
                throw new TimeoutException($"attempt {SubscribeAttempts}");
            }

            _handler = onchange;
            Subscribed.TrySetResult();
            return Task.CompletedTask;
        }

        public void Subscribe(Func<T, Task> onchange, CacheNotifyAction action) => throw new NotSupportedException();

        public void Unsubscribe(CacheNotifyAction action) { }

        public void Deliver(T item) => _handler!(item);
    }
}
