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
/// The RabbitMQ event bus of a service that starts before its broker: it connects once the broker is up, without a restart.
/// </summary>
public sealed class EventBusRabbitMQFailedStartTests
{
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(15);

    // the broker closes the channel and keeps the connection
    private static readonly ShutdownEventArgs _channelError = new(ShutdownInitiator.Peer, 404, "NOT_FOUND - no queue");

    [Fact]
    public async Task PublishAsync_BrokerComesUpAfterTheFailedStart_PublishesWithoutARestart()
    {
        var channel = new FakeChannel();
        var connection = new LateBrokerConnection(() => Task.FromResult(channel.Channel));
        await using var bus = CreateBus(connection);

        var publish = () => bus.PublishAsync(new TestEvent());

        await publish.Should().ThrowAsync<BrokerUnreachableException>();
        channel.Calls.Should().NotContain(nameof(IChannel.BasicPublishAsync));

        connection.BringBrokerUp();

        await publish.Should().NotThrowAfterAsync(_patience, TimeSpan.FromMilliseconds(100));
        channel.Calls.Should().ContainSingle(call => call == nameof(IChannel.BasicPublishAsync));
    }

    [Fact]
    public async Task PublishAsync_RepeatedAttemptIsStillConnecting_FailsWithoutWaitingForIt()
    {
        var connection = new LateBrokerConnection();
        await using var bus = CreateBus(connection);
        connection.HoldNextAttempt();
        await connection.AttemptHeld.WaitAsync(_patience, TestContext.Current.CancellationToken);

        var publish = () => bus.PublishAsync(new TestEvent()).WaitAsync(_patience, TestContext.Current.CancellationToken);

        await publish.Should().ThrowAsync<BrokerUnreachableException>();
    }

    [Fact]
    public async Task DisposeAsync_BrokerNeverCameUp_StopsTheAttempts()
    {
        var connection = new LateBrokerConnection();
        var bus = CreateBus(connection);

        await bus.DisposeAsync();
        var attempts = connection.Attempts;
        // the pause before the first repeated attempt is a second
        await Task.Delay(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        connection.Attempts.Should().Be(attempts);
    }

    [Fact]
    public async Task RepeatedStart_BrokerStaysDown_WarnsOnce()
    {
        var connection = new LateBrokerConnection();
        var logger = new RecordingLogger<EventBusRabbitMQ>();
        await using var bus = CreateBus(connection, logger);

        // the third attempt begins after two failed ones, a second and two seconds apart
        (await Polling.PollAsync(() => connection.Attempts >= 3, _patience)).Should().BeTrue();
        logger.Warnings.Should().ContainSingle();
    }

    [Fact]
    public async Task SubscribeAsync_ConsumerCouldNotBeStarted_RepeatedCallStartsIt()
    {
        var consumeCalls = 0;
        var (channel, _) = RecordingProxy<IChannel>.Create(new FakeChannel().Channel, (method, _) =>
        {
            if (method.Name == nameof(IChannel.BasicConsumeAsync) && ++consumeCalls == 1)
            {
                throw new IOException("the connection was lost");
            }
        });
        var connection = new LateBrokerConnection(() => Task.FromResult(channel));
        connection.BringBrokerUp();
        await using var bus = CreateBus(connection);
        var subscribe = () => bus.SubscribeAsync<TestEvent, TestEventHandler>();
        await subscribe.Should().ThrowAsync<IOException>();

        await subscribe.Should().NotThrowAsync();

        consumeCalls.Should().Be(2);
    }

    [Theory]
    [InlineData(nameof(IChannel.QueueBindAsync))]
    [InlineData(nameof(IChannel.BasicConsumeAsync))]
    public async Task SubscribeAsync_BrokerRefusedACallAndClosedTheChannel_RepeatedCallTakesANewOne(string refusedCall)
    {
        var refused = new FakeChannel(refusedCall);
        var refusedAtOnce = new FakeChannel(nameof(IChannel.QueueDeclareAsync));
        var healthy = new FakeChannel();
        var channels = new Queue<FakeChannel>([refused, refusedAtOnce, healthy]);
        var connection = new LateBrokerConnection(() => Task.FromResult(channels.Dequeue().Channel));
        connection.BringBrokerUp();
        await using var bus = CreateBus(connection);
        var subscribe = () => bus.SubscribeAsync<TestEvent, TestEventHandler>();
        await subscribe.Should().ThrowAsync<OperationInterruptedException>();
        await subscribe.Should().ThrowAsync<OperationInterruptedException>();

        await subscribe.Should().NotThrowAsync();

        healthy.Calls.Should().Contain(nameof(IChannel.QueueBindAsync));
        healthy.Calls.Should().ContainSingle(call => call == nameof(IChannel.BasicConsumeAsync));
        refused.Calls.Should().Contain(nameof(IChannel.CloseAsync));
    }

    [Fact]
    public async Task SubscribeAsync_ChannelIsLostWithItsConnection_WaitsForTheRecoveryOfThatChannel()
    {
        var channel = new FakeChannel();
        var opened = 0;
        var connection = new LateBrokerConnection(() =>
        {
            opened++;

            return Task.FromResult(channel.Channel);
        });
        connection.BringBrokerUp();
        await using var bus = CreateBus(connection);
        channel.Close(new ShutdownEventArgs(ShutdownInitiator.Library, 0, "end of stream"));
        var subscribe = () => bus.SubscribeAsync<TestEvent, TestEventHandler>();
        await subscribe.Should().ThrowAsync<AlreadyClosedException>();

        channel.Reopen();
        await subscribe.Should().NotThrowAsync();

        opened.Should().Be(1);
        channel.Calls.Should().NotContain(nameof(IChannel.CloseAsync));
    }

    [Fact]
    public async Task DisposeAsync_ChannelIsOpenedAfterIt_ClosesTheChannel()
    {
        var opening = new TaskCompletionSource<IChannel>(TaskCreationOptions.RunContinuationsAsynchronously);
        var channel = new FakeChannel();
        var connection = new LateBrokerConnection(() => opening.Task);
        connection.BringBrokerUp();
        var bus = CreateBus(connection);

        await bus.DisposeAsync();
        opening.SetResult(channel.Channel);

        (await Polling.PollAsync(() => channel.Calls.Contains(nameof(IChannel.CloseAsync)), _patience)).Should().BeTrue();
    }

    [Fact]
    public async Task Unsubscribe_ConnectionIsGone_WarnsInsteadOfThrowingWhereNobodyCatches()
    {
        var connection = new LateBrokerConnection(() => Task.FromResult(new FakeChannel().Channel));
        connection.BringBrokerUp();
        var logger = new RecordingLogger<EventBusRabbitMQ>();
        await using var bus = CreateBus(connection, logger);
        await bus.SubscribeAsync<TestEvent, TestEventHandler>();
        connection.Stop();
        var uncaught = new UncaughtExceptions();

        uncaught.Collect(bus.Unsubscribe<TestEvent, TestEventHandler>);

        uncaught.Exceptions.Should().BeEmpty();
        logger.Warnings.Should().ContainSingle();
    }

    [Fact]
    public async Task PublishAsync_EveryPublishFindsItsChannelClosed_WarnsOnce()
    {
        var connection = new LateBrokerConnection(() => Task.FromResult(new FakeChannel(nameof(IChannel.BasicPublishAsync), new AlreadyClosedException(_channelError)).Channel));
        connection.BringBrokerUp();
        var logger = new RecordingLogger<EventBusRabbitMQ>();
        await using var bus = CreateBus(connection, logger);
        var publish = () => bus.PublishAsync(new TestEvent());

        await publish.Should().ThrowAsync<AlreadyClosedException>();
        await publish.Should().ThrowAsync<AlreadyClosedException>();

        logger.Warnings.Should().ContainSingle();
    }

    [Fact]
    public async Task PublishAsync_BrokerRefusesEveryAttempt_WarnsOnce()
    {
        var connection = new LateBrokerConnection(() => Task.FromResult(new FakeChannel().Channel));
        connection.BringBrokerUp();
        var logger = new RecordingLogger<EventBusRabbitMQ>();
        await using var bus = CreateBus(connection, logger, retryCount: 2);
        connection.TakeBrokerDown();
        var publish = () => bus.PublishAsync(new TestEvent());

        await publish.Should().ThrowAsync<BrokerUnreachableException>();

        logger.Warnings.Should().ContainSingle();
    }

    [Fact]
    public async Task ConsumerRecreation_BrokerKeepsRefusingTheChannel_WarnsOnce()
    {
        var consuming = new FakeChannel();
        var opened = 0;
        var connection = new LateBrokerConnection(() => Task.FromResult(++opened == 1 ? consuming.Channel : new FakeChannel(nameof(IChannel.QueueDeclareAsync)).Channel));
        connection.BringBrokerUp();
        var logger = new RecordingLogger<EventBusRabbitMQ>();
        await using var bus = CreateBus(connection, logger);
        await bus.SubscribeAsync<TestEvent, TestEventHandler>();

        consuming.Close(_channelError);
        await consuming.Consumer!.HandleChannelShutdownAsync(consuming.Channel, _channelError);

        // the fourth channel is asked for after two failed attempts and the pauses of one and two seconds
        (await Polling.PollAsync(() => opened >= 4, _patience)).Should().BeTrue();
        logger.Warnings.Should().ContainSingle(warning => warning.Contains("could not recreate consumer channel"));
    }

    [Fact]
    public async Task SubscribeAsync_BrokerKeepsRefusingTheConsumerOfAnotherEvent_FailsInsteadOfWaitingForIt()
    {
        var consuming = new FakeChannel();
        var opened = 0;
        var connection = new LateBrokerConnection(() => Task.FromResult(++opened == 1 ? consuming.Channel : new FakeChannel(nameof(IChannel.QueueDeclareAsync)).Channel));
        connection.BringBrokerUp();
        await using var bus = CreateBus(connection, recreationWait: TimeSpan.FromMilliseconds(500));
        await bus.SubscribeAsync<TestEvent, TestEventHandler>();
        consuming.Close(_channelError);
        await consuming.Consumer!.HandleChannelShutdownAsync(consuming.Channel, _channelError);
        (await Polling.PollAsync(() => opened >= 2, _patience)).Should().BeTrue();

        var subscribing = bus.SubscribeAsync<OtherTestEvent, OtherTestEventHandler>();

        (await Polling.PollAsync(() => subscribing.IsCompleted, _patience)).Should().BeTrue();
        subscribing.Exception!.InnerException.Should().BeOfType<TimeoutException>();
    }

    private static EventBusRabbitMQ CreateBus(IRabbitMQPersistentConnection connection, ILogger<EventBusRabbitMQ>? logger = null, int retryCount = 5, TimeSpan? recreationWait = null)
    {
        return new EventBusRabbitMQ(
            connection,
            logger ?? NullLogger<EventBusRabbitMQ>.Instance,
            new ServiceCollection().BuildServiceProvider(),
            new ASC.EventBus.InMemoryEventBusSubscriptionsManager(),
            // the real one would freeze the process-wide protobuf model that ProtoContractSubTypesTests still has to extend
            DefaultResultProxy<IIntegrationEventSerializer>.Create(),
            "test_queue",
            retryCount)
        {
            RecreationWait = recreationWait ?? TimeSpan.FromSeconds(10)
        };
    }

    [ProtoBuf.ProtoContract]
    public sealed record TestEvent() : IntegrationEvent(Guid.NewGuid(), 1);

    private sealed class TestEventHandler : ASC.EventBus.Abstractions.IIntegrationEventHandler<TestEvent>
    {
        public Task Handle(TestEvent @event)
        {
            return Task.CompletedTask;
        }
    }

    [ProtoBuf.ProtoContract]
    public sealed record OtherTestEvent() : IntegrationEvent(Guid.NewGuid(), 1);

    private sealed class OtherTestEventHandler : ASC.EventBus.Abstractions.IIntegrationEventHandler<OtherTestEvent>
    {
        public Task Handle(OtherTestEvent @event)
        {
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// A connection whose broker refuses every attempt until <see cref="BringBrokerUp"/>.
    /// </summary>
    private sealed class LateBrokerConnection(Func<Task<IChannel>>? openChannel = null) : IRabbitMQPersistentConnection
    {
        private readonly TaskCompletionSource _attemptHeld = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile bool _brokerIsUp;
        private volatile bool _holdNextAttempt;
        private volatile bool _stopped;
        private int _attempts;

        public int Attempts => Volatile.Read(ref _attempts);

        public Task AttemptHeld => _attemptHeld.Task;

        public bool IsConnected { get; private set; }

        public void BringBrokerUp()
        {
            _brokerIsUp = true;
        }

        public void TakeBrokerDown()
        {
            _brokerIsUp = false;
            IsConnected = false;
        }

        // the state of a stopping service whose connection is lost: nothing waits for the recovery any more
        public void Stop()
        {
            _stopped = true;
            IsConnected = false;
        }

        public void HoldNextAttempt()
        {
            _holdNextAttempt = true;
        }

        public TimeSpan? GetDisconnectedTime()
        {
            return IsConnected ? null : TimeSpan.Zero;
        }

        public async Task<bool> TryConnectAsync()
        {
            Interlocked.Increment(ref _attempts);

            if (_holdNextAttempt)
            {
                _attemptHeld.TrySetResult();
                await Task.Delay(Timeout.Infinite);
            }

            if (_stopped)
            {
                return false;
            }

            if (!_brokerIsUp)
            {
                throw new BrokerUnreachableException(new SocketException((int)SocketError.ConnectionRefused));
            }

            IsConnected = true;

            return true;
        }

        public Task<IChannel> CreateModelAsync()
        {
            if (!IsConnected)
            {
                throw new InvalidOperationException("No RabbitMQ connections are available to perform this action");
            }

            return openChannel?.Invoke() ?? Task.FromResult(new FakeChannel().Channel);
        }

        public void Dispose()
        {
        }
    }

    /// <summary>
    /// A channel that the broker closes on the named call; a closed one refuses every call, as the client does.
    /// </summary>
    private sealed class FakeChannel
    {
        private readonly string? _refusedCall;
        private readonly Exception _refusal;
        private readonly ConcurrentQueue<string> _calls = new();
        private volatile ShutdownEventArgs? _closeReason;
        private volatile bool _disposed;

        public FakeChannel(string? refusedCall = null, Exception? refusal = null)
        {
            _refusedCall = refusedCall;
            _refusal = refusal ?? new OperationInterruptedException(_channelError);
            Channel = StubProxy<IChannel>.Create(new()
            {
                [nameof(IChannel.BasicQosAsync)] = _ => Answer(nameof(IChannel.BasicQosAsync), Task.CompletedTask),
                [nameof(IChannel.ExchangeDeclareAsync)] = _ => Answer(nameof(IChannel.ExchangeDeclareAsync), Task.CompletedTask),
                [nameof(IChannel.QueueDeclareAsync)] = _ => Answer(nameof(IChannel.QueueDeclareAsync), Task.FromResult(new QueueDeclareOk("test_queue", 0, 0))),
                [nameof(IChannel.QueueBindAsync)] = _ => Answer(nameof(IChannel.QueueBindAsync), Task.CompletedTask),
                [nameof(IChannel.QueueUnbindAsync)] = _ => Answer(nameof(IChannel.QueueUnbindAsync), Task.CompletedTask),
                [nameof(IChannel.BasicPublishAsync)] = _ => Answer(nameof(IChannel.BasicPublishAsync), ValueTask.CompletedTask),
                [nameof(IChannel.BasicConsumeAsync)] = arguments =>
                {
                    Consumer = arguments!.OfType<IAsyncBasicConsumer>().Single();

                    return Answer(nameof(IChannel.BasicConsumeAsync), Task.FromResult("test_consumer"));
                },
                [$"add_{nameof(IChannel.CallbackExceptionAsync)}"] = _ => null,
                [$"get_{nameof(IChannel.IsOpen)}"] = _ => !_disposed && _closeReason is null,
                [$"get_{nameof(IChannel.CloseReason)}"] = _ => _disposed ? throw new ObjectDisposedException(nameof(IChannel)) : _closeReason,
                [nameof(IChannel.CloseAsync)] = _ =>
                {
                    _calls.Enqueue(nameof(IChannel.CloseAsync));
                    _closeReason ??= new ShutdownEventArgs(ShutdownInitiator.Application, 200, "Goodbye");

                    return Task.CompletedTask;
                },
                [nameof(IChannel.Dispose)] = _ =>
                {
                    _disposed = true;

                    return null;
                },
                [nameof(IChannel.DisposeAsync)] = _ =>
                {
                    _disposed = true;

                    return ValueTask.CompletedTask;
                }
            });
        }

        public IChannel Channel { get; }

        public IAsyncBasicConsumer? Consumer { get; private set; }

        public IReadOnlyCollection<string> Calls => _calls;

        public void Close(ShutdownEventArgs reason)
        {
            _closeReason = reason;
        }

        public void Reopen()
        {
            _closeReason = null;
        }

        private object Answer(string call, object result)
        {
            _calls.Enqueue(call);

            if (_closeReason is { } reason)
            {
                throw new AlreadyClosedException(reason);
            }

            if (call == _refusedCall)
            {
                Close(_channelError);

                throw _refusal;
            }

            return result;
        }
    }
}
