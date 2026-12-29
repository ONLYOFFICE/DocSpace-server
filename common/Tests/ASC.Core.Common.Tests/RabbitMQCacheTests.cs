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
/// The cache notifications of an installation without Redis: a service that starts before RabbitMQ publishes and receives them once
/// the broker is up, without a restart.
/// </summary>
[Trait("Category", "Caching")]
public sealed class RabbitMQCacheTests
{
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(15);

    private readonly RecordingLogger<RabbitMQCache<CachedItem>> _logger = new();

    [Fact]
    public async Task PublishAsync_BrokerComesUpAfterTheFailedStart_PublishesAndReceives()
    {
        var brokerIsUp = false;
        var broker = new FakeBroker();
        using var cache = CreateCache(() => Volatile.Read(ref brokerIsUp) ? Task.FromResult(broker.Connect()) : RabbitMQPersistentConnectionTests.RefuseAsync());
        CachedItem? received = null;
        cache.Subscribe(item => received = item, CacheNotifyAction.Remove);
        var publish = () => cache.PublishAsync(new CachedItem { Name = "tariff" }, CacheNotifyAction.Remove);
        await publish.Should().ThrowAsync<BrokerUnreachableException>();

        Volatile.Write(ref brokerIsUp, true);

        await publish.Should().NotThrowAfterAsync(_patience, TimeSpan.FromMilliseconds(100));
        received!.Name.Should().Be("tariff");
        broker.Consumers.Should().Be(1);
    }

    // RabbitMQ 4.3 refuses a queue that is neither durable nor exclusive; a durable one outlives a crash of the broker, so it has to expire
    [Fact]
    public async Task FirstStart_DeclaresADurableQueueThatIsRemovedWhenNobodyUsesIt()
    {
        var broker = new FakeBroker();
        using var cache = CreateCache(() => Task.FromResult(broker.Connect()));

        await cache.PublishAsync(new CachedItem { Name = "tariff" }, CacheNotifyAction.Remove);

        broker.DeclaredQueue.Should().BeEquivalentTo(new
        {
            Durable = true,
            Exclusive = false,
            AutoDelete = true,
            Arguments = new Dictionary<string, object?> { ["x-expires"] = 600_000 }
        });
    }

    [Fact]
    public async Task Start_ChannelIsRefused_ClosesTheConnectionAndOpensAnotherOne()
    {
        var broker = new FakeBroker { RefusedChannels = 1 };
        using var cache = CreateCache(() => Task.FromResult(broker.Connect()));
        var publish = () => cache.PublishAsync(new CachedItem(), CacheNotifyAction.Remove);
        await publish.Should().ThrowAsync<OperationInterruptedException>();

        await publish.Should().NotThrowAfterAsync(_patience, TimeSpan.FromMilliseconds(100));

        broker.Connections.Should().Be(2);
        broker.ClosedConnections.Should().Be(1);
    }

    [Fact]
    public async Task RepeatedStart_BrokerStaysDown_WarnsOnce()
    {
        var attempts = 0;
        using var cache = CreateCache(() =>
        {
            Interlocked.Increment(ref attempts);

            return RabbitMQPersistentConnectionTests.RefuseAsync();
        });

        // the third attempt begins after two failed ones, a second and two seconds apart
        (await Polling.PollAsync(() => Volatile.Read(ref attempts) >= 3, _patience)).Should().BeTrue();
        _logger.Warnings.Should().ContainSingle();
    }

    [Fact]
    public async Task Dispose_BrokerNeverCameUp_StopsTheAttempts()
    {
        var attempts = 0;
        var cache = CreateCache(() =>
        {
            Interlocked.Increment(ref attempts);

            return RabbitMQPersistentConnectionTests.RefuseAsync();
        });

        cache.Dispose();
        // the pause before the first repeated attempt is a second
        await Task.Delay(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        attempts.Should().Be(1);
    }

    [Fact]
    public async Task Dispose_ConnectionIsMadeAfterIt_ClosesTheConnection()
    {
        var opening = new TaskCompletionSource<IConnection>(TaskCreationOptions.RunContinuationsAsynchronously);
        var broker = new FakeBroker();
        var cache = CreateCache(() => opening.Task);

        cache.Dispose();
        opening.SetResult(broker.Connect());

        (await Polling.PollAsync(() => broker.ClosedConnections == 1, _patience)).Should().BeTrue();
    }

    [Fact]
    public async Task SubscriberFails_ChannelCannotBeOpenedAgainAtOnce_ReceivesAgainLater()
    {
        var broker = new FakeBroker();
        using var cache = CreateCache(() => Task.FromResult(broker.Connect()));
        var received = 0;
        cache.Subscribe(_ => received++, CacheNotifyAction.Remove);
        var publish = () => cache.PublishAsync(new CachedItem(), CacheNotifyAction.Remove);
        await publish.Should().NotThrowAsync();

        broker.RefusedChannels = 1;
        await broker.RaiseCallbackExceptionAsync(new InvalidOperationException("a subscriber failed"));

        (await Polling.PollAsync(() => broker.Consumers == 2, _patience)).Should().BeTrue();
        await publish.Should().NotThrowAfterAsync(_patience, TimeSpan.FromMilliseconds(100));
        received.Should().Be(2);
    }

    [Fact]
    public async Task SubscriberFails_TwiceBeforeTheNewChannelIsOpen_KeepsOneConsumer()
    {
        var opening = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var broker = new FakeBroker();
        using var cache = CreateCache(() => Task.FromResult(broker.Connect()));
        var publish = () => cache.PublishAsync(new CachedItem(), CacheNotifyAction.Remove);
        await publish.Should().NotThrowAsync();
        broker.ChannelOpened = opening.Task;

        await broker.RaiseCallbackExceptionAsync(new InvalidOperationException("a subscriber failed"));
        await broker.RaiseCallbackExceptionAsync(new InvalidOperationException("a subscriber failed"));
        opening.SetResult();

        (await Polling.PollAsync(() => broker.Consumers >= 2, _patience)).Should().BeTrue();
        await publish.Should().NotThrowAfterAsync(_patience, TimeSpan.FromMilliseconds(100));
        broker.OpenConsumers.Should().Be(1);
    }

    [Fact]
    public async Task SubscriberFails_AgainWhileItsChannelIsBeingClosed_ReplacesTheChannelOnce()
    {
        var broker = new FakeBroker();
        using var cache = CreateCache(() => Task.FromResult(broker.Connect()));
        var publish = () => cache.PublishAsync(new CachedItem(), CacheNotifyAction.Remove);
        await publish.Should().NotThrowAsync();
        broker.ChannelClosing = () => _ = broker.RaiseCallbackExceptionAsync(new InvalidOperationException("the last delivery failed too"));

        await broker.RaiseCallbackExceptionAsync(new InvalidOperationException("a subscriber failed"));
        (await Polling.PollAsync(() => broker.Consumers == 2, _patience)).Should().BeTrue();
        broker.ChannelClosing = null;
        // a second replacement would follow the pause of two seconds
        await Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);

        broker.Consumers.Should().Be(2);
    }

    private RabbitMQCache<CachedItem> CreateCache(Func<Task<IConnection>> connect)
    {
        return new RabbitMQCache<CachedItem>(RabbitMQPersistentConnectionTests.CreateFactory(connect), _logger);
    }

    [ProtoBuf.ProtoContract]
    public sealed class CachedItem
    {
        [ProtoBuf.ProtoMember(1)]
        public string? Name { get; set; }
    }

    private sealed record QueueDeclaration(bool Durable, bool Exclusive, bool AutoDelete, IDictionary<string, object?>? Arguments);

    /// <summary>
    /// Hands each published message to the consumer of the last channel, before the publish returns.
    /// </summary>
    private sealed class FakeBroker
    {
        private IAsyncBasicConsumer? _consumer;
        private AsyncEventHandler<CallbackExceptionEventArgs>? _callbackException;
        private int _connections;
        private int _closedConnections;
        private int _consumers;
        private int _openConsumers;

        public int RefusedChannels { get; set; }

        public int Connections => Volatile.Read(ref _connections);

        public int ClosedConnections => Volatile.Read(ref _closedConnections);

        public int Consumers => Volatile.Read(ref _consumers);

        public int OpenConsumers => Volatile.Read(ref _openConsumers);

        public Task ChannelOpened { get; set; } = Task.CompletedTask;

        public Action? ChannelClosing { get; set; }

        public QueueDeclaration? DeclaredQueue { get; private set; }

        public IConnection Connect()
        {
            Interlocked.Increment(ref _connections);
            var isOpen = true;

            return StubProxy<IConnection>.Create(new()
            {
                ["get_IsOpen"] = _ => isOpen,
                [nameof(IConnection.CreateChannelAsync)] = _ => RefusedChannels-- > 0
                    ? Task.FromException<IChannel>(new OperationInterruptedException(new ShutdownEventArgs(ShutdownInitiator.Peer, 504, "CHANNEL_ERROR")))
                    : CreateChannelAsync(),
                [nameof(IConnection.Dispose)] = _ =>
                {
                    if (isOpen)
                    {
                        isOpen = false;
                        Interlocked.Increment(ref _closedConnections);
                    }

                    return null;
                }
            });
        }

        public async Task RaiseCallbackExceptionAsync(Exception exception)
        {
            try
            {
                await _callbackException!.Invoke(this, new CallbackExceptionEventArgs(new Dictionary<string, object>(), exception));
            }
            catch (OperationInterruptedException)
            {
                // the client drops what this handler throws
            }
        }

        private async Task<IChannel> CreateChannelAsync()
        {
            await ChannelOpened;
            var isOpen = true;
            var isConsuming = false;

            return StubProxy<IChannel>.Create(new()
            {
                [nameof(IChannel.ExchangeDeclareAsync)] = _ => Task.CompletedTask,
                [nameof(IChannel.QueueDeclareAsync)] = arguments =>
                {
                    DeclaredQueue = new QueueDeclaration((bool)arguments![1]!, (bool)arguments[2]!, (bool)arguments[3]!, (IDictionary<string, object?>?)arguments[4]);

                    return Task.FromResult(new QueueDeclareOk("test_queue", 0, 0));
                },
                [nameof(IChannel.QueueBindAsync)] = _ => Task.CompletedTask,
                ["add_CallbackExceptionAsync"] = arguments =>
                {
                    _callbackException = (AsyncEventHandler<CallbackExceptionEventArgs>)arguments![0]!;

                    return null;
                },
                [nameof(IChannel.BasicConsumeAsync)] = arguments =>
                {
                    _consumer = arguments!.OfType<IAsyncBasicConsumer>().Single();
                    Interlocked.Increment(ref _openConsumers);
                    Interlocked.Increment(ref _consumers);
                    isConsuming = true;

                    return Task.FromResult("test_consumer");
                },
                [nameof(IChannel.BasicPublishAsync)] = arguments => isOpen
                    ? new ValueTask(_consumer!.HandleBasicDeliverAsync("test_consumer", 1, false, "test_exchange", string.Empty, new RabbitMQ.Client.BasicProperties(), arguments!.OfType<ReadOnlyMemory<byte>>().Single()))
                    : throw new AlreadyClosedException(new ShutdownEventArgs(ShutdownInitiator.Application, 200, "Goodbye")),
                [nameof(IChannel.Dispose)] = _ =>
                {
                    var wasOpen = isOpen;
                    isOpen = false;

                    if (wasOpen && isConsuming)
                    {
                        Interlocked.Decrement(ref _openConsumers);
                        ChannelClosing?.Invoke();
                    }

                    return null;
                }
            });
        }
    }
}
