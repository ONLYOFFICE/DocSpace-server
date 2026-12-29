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
/// The ActiveMQ event bus of a service whose broker comes up late or restarts: it publishes and handles events again without a restart
/// of the service. The client is the real one, <see cref="AmqpBroker"/> is its broker.
/// </summary>
public sealed class EventBusActiveMQTests
{
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(100);

    private readonly RecordingLogger<EventBusActiveMQ> _logger = new();
    private readonly TestEventHandler _handler = new();
    private readonly StubSerializer _serializer = new();

    [Fact]
    public async Task PublishAsync_BrokerComesUpAfterTheFailedStart_PublishesWithoutARestart()
    {
        using var broker = new AmqpBroker();
        using var connection = CreateConnection(broker);
        using var bus = CreateBus(connection);
        var publish = () => bus.PublishAsync(new TestEvent());
        await publish.Should().ThrowAsync<NMSException>();

        broker.Open();

        await publish.Should().NotThrowAfterAsync(_patience, _pollInterval);
        broker.Published.Should().Be(1);
    }

    [Fact]
    public async Task SubscribeAsync_BrokerComesUpAfterTheFailedStart_HandlesEvents()
    {
        using var broker = new AmqpBroker();
        using var connection = CreateConnection(broker);
        using var bus = CreateBus(connection);
        var subscribe = () => bus.SubscribeAsync<TestEvent, TestEventHandler>();
        await subscribe.Should().ThrowAsync<NMSException>();

        broker.Open();
        await subscribe.Should().NotThrowAfterAsync(_patience, _pollInterval);
        await bus.PublishAsync(new TestEvent());

        (await Polling.PollAsync(() => _handler.Handled == 1, _patience)).Should().BeTrue();
    }

    [Fact]
    public async Task SubscribeAsync_BrokerRefusedTheConsumer_RepeatedCallOpensIt()
    {
        using var broker = new AmqpBroker { RefusesConsumers = true };
        broker.Open();
        using var connection = CreateConnection(broker);
        using var bus = CreateBus(connection);
        var subscribe = () => bus.SubscribeAsync<TestEvent, TestEventHandler>();
        await subscribe.Should().ThrowAsync<InvalidDestinationException>();

        broker.RefusesConsumers = false;
        await subscribe.Should().NotThrowAsync();
        await bus.PublishAsync(new TestEvent());

        (await Polling.PollAsync(() => _handler.Handled == 1, _patience)).Should().BeTrue();
        broker.Connections.Should().Be(1);
    }

    [Fact]
    public async Task SubscribeAsync_BrokerDoesNotAnswer_FailsAndClosesTheConsumerOnceItIsOpen()
    {
        var opening = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new FakeSession { ConsumerOpened = opening.Task };
        using var bus = CreateBus(new StubConnection(() => Task.FromResult(session.Session)) { AnswerTimeout = TimeSpan.FromMilliseconds(500) });

        var subscribing = bus.SubscribeAsync<TestEvent, TestEventHandler>();
        (await Polling.PollAsync(() => subscribing.IsCompleted, _patience)).Should().BeTrue();
        subscribing.Exception!.InnerException.Should().BeOfType<TimeoutException>();
        opening.SetResult();

        // it has no listener and would keep the messages it is given
        (await Polling.PollAsync(() => session.ConsumerDisposals == 1, _patience)).Should().BeTrue();
        await bus.SubscribeAsync<TestEvent, TestEventHandler>();
        session.Consumers.Should().Be(2);
        session.ConsumerDisposals.Should().Be(1);
    }

    [Fact]
    public async Task SubscribeAsync_SecondHandlerOfTheEvent_SharesTheConsumer()
    {
        using var broker = new AmqpBroker();
        broker.Open();
        using var connection = CreateConnection(broker);
        using var bus = CreateBus(connection);
        await bus.SubscribeAsync<TestEvent, TestEventHandler>();

        await bus.SubscribeAsync<TestEvent, OtherTestEventHandler>();
        await bus.PublishAsync(new TestEvent());

        (await Polling.PollAsync(() => _handler.Handled == 2, _patience)).Should().BeTrue();
        broker.Consumers.Should().Be(1);
    }

    [Fact]
    public async Task ConnectionLost_BrokerIsBackAtOnce_HandlesEventsAgain()
    {
        using var broker = new AmqpBroker();
        broker.Open();
        using var connection = CreateConnection(broker);
        using var bus = CreateBus(connection);
        await bus.SubscribeAsync<TestEvent, TestEventHandler>();

        broker.Close();
        broker.Open();

        await AssertHandlesEventsAsync(bus);
    }

    [Fact]
    public async Task ConnectionLost_BrokerIsBackAfterTheAttemptsHaveFailed_HandlesEventsAgain()
    {
        using var broker = new AmqpBroker();
        broker.Open();
        using var connection = CreateConnection(broker);
        using var bus = CreateBus(connection);
        await bus.SubscribeAsync<TestEvent, TestEventHandler>();

        broker.Close();
        (await Polling.PollAsync(() => _logger.Warnings.Count > 0, _patience)).Should().BeTrue();
        broker.Open();

        await AssertHandlesEventsAsync(bus);
        _logger.Warnings.Should().ContainSingle();
    }

    [Fact]
    public async Task ConnectionLost_BrokerRefusesTheConsumerAfterIt_PublishesAndHandlesEventsOnceItIsTaken()
    {
        using var broker = new AmqpBroker();
        broker.Open();
        using var connection = CreateConnection(broker);
        using var bus = CreateBus(connection);
        await bus.SubscribeAsync<TestEvent, TestEventHandler>();
        var publish = () => bus.PublishAsync(new TestEvent());

        broker.Close();
        broker.RefusesConsumers = true;
        broker.Open();
        (await Polling.PollAsync(() => _logger.Warnings.Count > 0, _patience)).Should().BeTrue();

        await publish.Should().NotThrowAsync();
        broker.Published.Should().Be(1);

        broker.RefusesConsumers = false;

        (await Polling.PollAsync(() => _handler.Handled == 1, _patience)).Should().BeTrue();
    }

    [Fact]
    public async Task ConsumerClosedByTheBroker_HandlesEventsAgain()
    {
        using var broker = new AmqpBroker();
        broker.Open();
        using var connection = CreateConnection(broker);
        using var bus = CreateBus(connection);
        await bus.SubscribeAsync<TestEvent, TestEventHandler>();

        broker.CloseConsumers();

        (await Polling.PollAsync(() => broker.Consumers == 2, _patience)).Should().BeTrue();
        await AssertHandlesEventsAsync(bus);
    }

    [Fact]
    public async Task ConsumerClosedByTheBroker_EachTimeItIsOpened_ConnectsWithGrowingPauses()
    {
        using var broker = new AmqpBroker();
        broker.Open();
        using var connection = CreateConnection(broker);
        using var bus = CreateBus(connection);
        await bus.SubscribeAsync<TestEvent, TestEventHandler>();

        for (var watch = Stopwatch.StartNew(); watch.Elapsed < TimeSpan.FromSeconds(4);)
        {
            broker.CloseConsumers();
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        // the first one and those after the pauses of one and two seconds, the next pause is four
        broker.Connections.Should().BeInRange(2, 3);
        await AssertHandlesEventsAsync(bus);
    }

    [Fact]
    public async Task ConnectionLost_EventIsBeingHandled_WarnsAndHandlesTheNextOnes()
    {
        using var broker = new AmqpBroker();
        broker.Open();
        using var connection = CreateConnection(broker);
        using var bus = CreateBus(connection);
        await bus.SubscribeAsync<TestEvent, TestEventHandler>();
        var release = _handler.HoldNextEvent();
        await bus.PublishAsync(new TestEvent());
        (await Polling.PollAsync(() => _handler.Held, _patience)).Should().BeTrue();

        broker.Close();
        broker.Open();
        (await Polling.PollAsync(() => broker.Consumers == 2, _patience)).Should().BeTrue();
        release.SetResult();

        await AssertHandlesEventsAsync(bus);
        _logger.Warnings.Should().Contain(warning => warning.Contains("could not acknowledge"));
    }

    [Fact]
    public async Task Received_EventCannotBeRead_IsAcknowledgedWithAWarningAndTheNextOneIsHandled()
    {
        using var broker = new AmqpBroker();
        broker.Open();
        using var connection = CreateConnection(broker);
        using var bus = CreateBus(connection);
        await bus.SubscribeAsync<TestEvent, TestEventHandler>();

        _serializer.FailNextRead();
        await bus.PublishAsync(new TestEvent());
        (await Polling.PollAsync(() => broker.Settled == 1, _patience)).Should().BeTrue();
        await bus.PublishAsync(new TestEvent());

        (await Polling.PollAsync(() => _handler.Handled == 1, _patience)).Should().BeTrue();
        _logger.Warnings.Should().ContainSingle();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Received_BodyIsNotTheOneOfAnEvent_IsAcknowledgedWithAWarning(bool isStream)
    {
        using var broker = new AmqpBroker();
        broker.Open();
        using var connection = CreateConnection(broker);
        using var bus = CreateBus(connection);
        await bus.SubscribeAsync<TestEvent, TestEventHandler>();
        using var session = await connection.CreateSessionAsync(AcknowledgementMode.AutoAcknowledge);
        using var producer = await session.CreateProducerAsync(await session.GetQueueAsync(AmqpBroker.QueueName));
        var streamMessage = await session.CreateStreamMessageAsync();
        streamMessage.WriteString("not bytes");
        INmsMessage message = isStream ? streamMessage : await session.CreateTextMessageAsync("not a stream");
        message.Properties["eventName"] = nameof(TestEvent);

        await producer.SendAsync(message);

        (await Polling.PollAsync(() => broker.Settled == 1, _patience)).Should().BeTrue();
        _logger.Warnings.Should().ContainSingle().Which.Should().Contain("could not read");
    }

    [Fact]
    public async Task Received_AnotherEventIsStillBeingHandled_AcknowledgesOnlyTheHandledOne()
    {
        using var broker = new AmqpBroker();
        broker.Open();
        using var connection = CreateConnection(broker);
        using var bus = CreateBus(connection);
        await bus.SubscribeAsync<TestEvent, TestEventHandler>();
        var release = _handler.HoldNextEvent();
        await bus.PublishAsync(new TestEvent());
        (await Polling.PollAsync(() => _handler.Held, _patience)).Should().BeTrue();

        await bus.PublishAsync(new TestEvent());
        (await Polling.PollAsync(() => _handler.Handled == 1 && broker.Settled > 0, _patience)).Should().BeTrue();
        // an acknowledgement of the whole session settles the two within milliseconds
        await Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);
        broker.Settled.Should().Be(1);

        release.SetResult();
        (await Polling.PollAsync(() => broker.Settled == 2, _patience)).Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Received_EventIsUnsubscribedBeforeItOrWhileItIsRead_IsLeftToTheBroker(bool before)
    {
        var session = new FakeSession();
        using var bus = CreateBus(new StubConnection(() => Task.FromResult(session.Session)));
        await bus.SubscribeAsync<TestEvent, TestEventHandler>();
        var acknowledged = 0;
        var message = StubProxy<INmsStreamMessage>.Create(new()
        {
            ["get_Properties"] = _ => new PrimitiveMap { ["eventName"] = nameof(TestEvent) },
            [nameof(INmsStreamMessage.ReadBytes)] = _ => 0,
            [nameof(INmsStreamMessage.AcknowledgeAsync)] = _ =>
            {
                acknowledged++;

                return Task.CompletedTask;
            }
        });

        if (before)
        {
            bus.Unsubscribe<TestEvent, TestEventHandler>();
        }
        else
        {
            _serializer.Reading = bus.Unsubscribe<TestEvent, TestEventHandler>;
        }

        session.Deliver(message);

        (await Polling.PollAsync(() => _logger.Warnings.Count > 0, _patience)).Should().BeTrue();
        _logger.Warnings.Should().ContainSingle().Which.Should().Contain("No subscription");
        acknowledged.Should().Be(0);
    }

    [Fact]
    public async Task Received_HandlerIsTooBusy_GetsTheEventAgainAtOnce()
    {
        using var broker = new AmqpBroker();
        broker.Open();
        using var connection = CreateConnection(broker);
        using var bus = CreateBus(connection);
        await bus.SubscribeAsync<TestEvent, TestEventHandler>();
        _serializer.Event = new TestEvent();
        _handler.IsTooBusy = true;

        await bus.PublishAsync(new TestEvent());

        (await Polling.PollAsync(() => broker.Settled == 1, _patience)).Should().BeTrue();
        _handler.Rejected.Should().Be(1);
        _handler.Handled.Should().Be(1);
    }

    [Fact]
    public async Task Dispose_BrokerNeverCameUp_StopsTheAttempts()
    {
        using var broker = new AmqpBroker();
        using var connection = CreateConnection(broker);
        var bus = CreateBus(connection);
        var publish = () => bus.PublishAsync(new TestEvent());
        await publish.Should().ThrowAsync<NMSException>();

        bus.Dispose();
        broker.Open();
        // the pause before the first repeated attempt is a second
        await Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);

        broker.Connections.Should().Be(0);
    }

    [Fact]
    public async Task Dispose_SessionIsOpenedAfterIt_ClosesTheSession()
    {
        var opening = new TaskCompletionSource<INmsSession>(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new FakeSession();
        var bus = CreateBus(new StubConnection(() => opening.Task));

        bus.Dispose();
        opening.SetResult(session.Session);

        (await Polling.PollAsync(() => session.Disposals > 0, _patience)).Should().BeTrue();
    }

    [Fact]
    public async Task ConnectionLost_NewsComesWhenTheSessionIsOpenAgain_ClosesTheSessionItReplaces()
    {
        var sessions = new ConcurrentQueue<FakeSession>();
        var connection = new StubConnection(() =>
        {
            var session = new FakeSession();
            sessions.Enqueue(session);

            return Task.FromResult(session.Session);
        });
        using var bus = CreateBus(connection);
        await bus.SubscribeAsync<TestEvent, TestEventHandler>();

        connection.RaiseConnectionLost();

        (await Polling.PollAsync(() => sessions.First().Disposals == 1, _patience)).Should().BeTrue();
        sessions.Should().HaveCount(2).And.OnlyContain(session => session.Consumers == 1);
        sessions.Last().Disposals.Should().Be(0);
    }

    [Fact]
    public async Task Unsubscribe_ConsumerIsBeingOpenedAgain_ClosesItOnceItIsOpen()
    {
        var opening = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new FakeSession { ConsumerOpened = opening.Task };
        var sessions = new Queue<FakeSession>([new FakeSession(), second]);
        var connection = new StubConnection(() => Task.FromResult(sessions.Dequeue().Session));
        using var bus = CreateBus(connection);
        await bus.SubscribeAsync<TestEvent, TestEventHandler>();
        connection.RaiseConnectionLost();
        (await Polling.PollAsync(() => second.Consumers == 1, _patience)).Should().BeTrue();

        bus.Unsubscribe<TestEvent, TestEventHandler>();
        opening.SetResult();

        (await Polling.PollAsync(() => second.ConsumerDisposals == 1, _patience)).Should().BeTrue();
        _logger.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task Unsubscribe_ConsumerIsBeingOpenedForTheFirstTime_ClosesItOnceItIsOpen()
    {
        var opening = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new FakeSession { ConsumerOpened = opening.Task };
        using var bus = CreateBus(new StubConnection(() => Task.FromResult(session.Session)));
        var subscribing = bus.SubscribeAsync<TestEvent, TestEventHandler>();
        (await Polling.PollAsync(() => session.Consumers == 1, _patience)).Should().BeTrue();

        bus.Unsubscribe<TestEvent, TestEventHandler>();
        opening.SetResult();

        await subscribing.WaitAsync(_patience, TestContext.Current.CancellationToken);
        session.ConsumerDisposals.Should().Be(1);
        _logger.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task Unsubscribe_ConsumerCannotBeClosed_WarnsInsteadOfThrowingWhereNobodyCatches()
    {
        var session = new FakeSession { ConsumerClosed = Task.FromException(new NMSConnectionException("the connection was lost")) };
        using var bus = CreateBus(new StubConnection(() => Task.FromResult(session.Session)));
        await bus.SubscribeAsync<TestEvent, TestEventHandler>();
        var uncaught = new UncaughtExceptions();

        uncaught.Collect(bus.Unsubscribe<TestEvent, TestEventHandler>);

        uncaught.Exceptions.Should().BeEmpty();
        _logger.Warnings.Should().ContainSingle();
    }

    private async Task AssertHandlesEventsAsync(EventBusActiveMQ bus)
    {
        var handled = _handler.Handled;
        var publish = () => bus.PublishAsync(new TestEvent());

        await publish.Should().NotThrowAfterAsync(_patience, _pollInterval);
        (await Polling.PollAsync(() => _handler.Handled > handled, _patience)).Should().BeTrue();
    }

    private static DefaultActiveMQPersistentConnection CreateConnection(AmqpBroker broker)
    {
        return new DefaultActiveMQPersistentConnection(new NMSConnectionFactory(broker.Uri), NullLogger<DefaultActiveMQPersistentConnection>.Instance, retryCount: 1);
    }

    private EventBusActiveMQ CreateBus(IActiveMQPersistentConnection connection)
    {
        return new EventBusActiveMQ(
            connection,
            _logger,
            new ServiceCollection().AddSingleton(_handler).AddSingleton(new OtherTestEventHandler(_handler)).BuildServiceProvider(),
            new ASC.EventBus.InMemoryEventBusSubscriptionsManager(),
            _serializer,
            AmqpBroker.QueueName);
    }

    [ProtoBuf.ProtoContract]
    public sealed record TestEvent() : IntegrationEvent(Guid.NewGuid(), 1);

    private sealed class TestEventHandler : ASC.EventBus.Abstractions.IIntegrationEventHandler<TestEvent>
    {
        private volatile TaskCompletionSource? _held;
        private int _handled;

        public int Handled => Volatile.Read(ref _handled);

        public bool Held { get; private set; }

        public bool IsTooBusy { get; set; }

        public int Rejected { get; private set; }

        public TaskCompletionSource HoldNextEvent()
        {
            return _held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public async Task Handle(TestEvent @event)
        {
            // as the handlers of the file operations do
            if (IsTooBusy && !@event.Redelivered)
            {
                Rejected++;

                throw new ASC.EventBus.Exceptions.IntegrationEventRejectExeption(@event.Id);
            }

            if (Interlocked.Exchange(ref _held, null) is { } held)
            {
                Held = true;
                await held.Task;
            }

            Count();
        }

        public void Count()
        {
            Interlocked.Increment(ref _handled);
        }
    }

    private sealed class OtherTestEventHandler(TestEventHandler counter) : ASC.EventBus.Abstractions.IIntegrationEventHandler<TestEvent>
    {
        public Task Handle(TestEvent @event)
        {
            counter.Count();

            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// The real serializer would freeze the process-wide protobuf model that ProtoContractSubTypesTests still has to extend.
    /// </summary>
    private sealed class StubSerializer : IIntegrationEventSerializer
    {
        private int _failNextRead;

        public Action? Reading { get; set; }

        public TestEvent? Event { get; set; }

        public void FailNextRead()
        {
            Volatile.Write(ref _failNextRead, 1);
        }

        public byte[] Serialize<T>(T? item)
        {
            return [1, 2, 3];
        }

        public object Deserialize(byte[] serializedObject, Type type)
        {
            return Read();
        }

        public T Deserialize<T>(byte[] serializedObject)
        {
            return (T)(object)Read();
        }

        private TestEvent Read()
        {
            Reading?.Invoke();

            return Interlocked.Exchange(ref _failNextRead, 0) == 0 ? Event ?? new TestEvent() : throw new InvalidDataException("not an event");
        }
    }

    private sealed class FakeSession
    {
        private NmsMessageListener? _listener;
        private int _disposals;
        private int _consumers;
        private int _consumerDisposals;

        public FakeSession()
        {
            var consumer = StubProxy<IMessageConsumer>.Create(new()
            {
                ["add_Listener"] = arguments =>
                {
                    _listener = (NmsMessageListener)arguments![0]!;

                    return null;
                },
                [nameof(IMessageConsumer.CloseAsync)] = _ => ConsumerClosed,
                [nameof(IMessageConsumer.Dispose)] = _ => Count(ref _consumerDisposals)
            });
            Session = StubProxy<INmsSession>.Create(new()
            {
                [nameof(INmsSession.GetQueueAsync)] = _ => Task.FromResult(DefaultResultProxy<INmsQueue>.Create()),
                [nameof(INmsSession.CreateConsumerAsync)] = _ => CreateConsumerAsync(consumer),
                [nameof(INmsSession.CloseAsync)] = _ => Task.CompletedTask,
                [nameof(INmsSession.Dispose)] = _ => Count(ref _disposals)
            });
        }

        public INmsSession Session { get; }

        public Task ConsumerOpened { get; init; } = Task.CompletedTask;

        public Task ConsumerClosed { get; init; } = Task.CompletedTask;

        public int Disposals => Volatile.Read(ref _disposals);

        public int Consumers => Volatile.Read(ref _consumers);

        public int ConsumerDisposals => Volatile.Read(ref _consumerDisposals);

        public void Deliver(INmsMessage message)
        {
            _listener!(message);
        }

        private async Task<IMessageConsumer> CreateConsumerAsync(IMessageConsumer consumer)
        {
            Interlocked.Increment(ref _consumers);
            await ConsumerOpened;

            return consumer;
        }

        private static object? Count(ref int counter)
        {
            Interlocked.Increment(ref counter);

            return null;
        }
    }

    private sealed class StubConnection(Func<Task<INmsSession>> openSession) : IActiveMQPersistentConnection
    {
        public bool IsConnected => true;

        public TimeSpan AnswerTimeout { get; init; } = TimeSpan.FromSeconds(15);

        public event EventHandler? ConnectionLost;

        public void RaiseConnectionLost()
        {
            ConnectionLost?.Invoke(this, EventArgs.Empty);
        }

        public Task<bool> TryConnectAsync()
        {
            return Task.FromResult(true);
        }

        public Task<INmsSession> CreateSessionAsync(AcknowledgementMode acknowledgementMode)
        {
            return openSession();
        }

        public void Dispose()
        {
        }
    }
}
