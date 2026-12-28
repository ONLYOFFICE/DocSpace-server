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

    [Fact]
    public async Task PublishAsync_BrokerComesUpAfterTheFailedStart_PublishesWithoutARestart()
    {
        var connection = new LateBrokerConnection();
        await using var bus = CreateBus(connection);

        var publish = () => bus.PublishAsync(new TestEvent());

        await publish.Should().ThrowAsync<BrokerUnreachableException>();

        connection.BringBrokerUp();

        await publish.Should().NotThrowAfterAsync(_patience, TimeSpan.FromMilliseconds(100));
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
        var logger = new WarningCounter<EventBusRabbitMQ>();
        await using var bus = CreateBus(connection, logger);

        // the third attempt begins after two failed ones, a second and two seconds apart
        var deadline = DateTime.UtcNow + _patience;
        while (connection.Attempts < 3 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        connection.Attempts.Should().BeGreaterThanOrEqualTo(3);
        logger.Warnings.Should().Be(1);
    }

    [Fact]
    public async Task TryConnectAsync_BrokerRefusesEveryAttempt_WarnsOnce()
    {
        var attempts = 0;
        var factory = StubProxy<IConnectionFactory>.Create(new()
        {
            [nameof(IConnectionFactory.CreateConnectionAsync)] = _ =>
            {
                attempts++;

                return Task.FromException<IConnection>(new BrokerUnreachableException(new SocketException((int)SocketError.ConnectionRefused)));
            }
        });
        var logger = new WarningCounter<DefaultRabbitMQPersistentConnection>();
        var connection = new DefaultRabbitMQPersistentConnection(factory, logger, retryCount: 2);

        var connect = connection.TryConnectAsync;

        await connect.Should().ThrowAsync<BrokerUnreachableException>();
        attempts.Should().Be(3);
        logger.Warnings.Should().Be(1);
    }

    [Fact]
    public async Task SubscribeAsync_ConsumerCouldNotBeStarted_RepeatedCallStartsIt()
    {
        var consumeCalls = 0;
        var (channel, _) = RecordingProxy<IChannel>.Create(DefaultResultProxy<IChannel>.Create(), (method, _) =>
        {
            if (method.Name == nameof(IChannel.BasicConsumeAsync) && ++consumeCalls == 1)
            {
                throw new IOException("the connection was lost");
            }
        });
        var connection = new LateBrokerConnection(channel);
        connection.BringBrokerUp();
        await using var bus = CreateBus(connection);
        var subscribe = () => bus.SubscribeAsync<TestEvent, TestEventHandler>();
        await subscribe.Should().ThrowAsync<IOException>();

        await subscribe.Should().NotThrowAsync();

        consumeCalls.Should().Be(2);
    }

    [Fact]
    public async Task TryConnectAsync_ConnectionIsLostAtOnceAndRecovers_StopsTheOutageClockUntilTheNextLoss()
    {
        // a connection that is not open
        var (lostConnection, recorder) = RecordingProxy<IConnection>.Create(DefaultResultProxy<IConnection>.Create());
        var factory = StubProxy<IConnectionFactory>.Create(new()
        {
            [nameof(IConnectionFactory.CreateConnectionAsync)] = _ => Task.FromResult(lostConnection)
        });
        var connection = new DefaultRabbitMQPersistentConnection(factory, NullLogger<DefaultRabbitMQPersistentConnection>.Instance);

        (await connection.TryConnectAsync()).Should().BeFalse();
        connection.GetDisconnectedTime().Should().NotBeNull();

        var recovered = recorder.Calls.Should().ContainSingle(call => call.Method.Name == $"add_{nameof(IConnection.RecoverySucceededAsync)}").Subject;
        recorder.Calls.Clear();
        await ((AsyncEventHandler<AsyncEventArgs>)recovered.Args[0]!).Invoke(lostConnection, new AsyncEventArgs());

        connection.GetDisconnectedTime().Should().BeNull();

        var shutdown = recorder.Calls.Should().ContainSingle(call => call.Method.Name == $"add_{nameof(IConnection.ConnectionShutdownAsync)}").Subject;
        await ((AsyncEventHandler<ShutdownEventArgs>)shutdown.Args[0]!).Invoke(lostConnection, new ShutdownEventArgs(ShutdownInitiator.Library, 0, "lost again"));

        connection.GetDisconnectedTime().Should().NotBeNull();
    }

    [Fact]
    public void Dispose_ConnectionWasNeverMade_DoesNotThrow()
    {
        var connection = new DefaultRabbitMQPersistentConnection(
            DefaultResultProxy<IConnectionFactory>.Create(),
            NullLogger<DefaultRabbitMQPersistentConnection>.Instance);

        var dispose = connection.Dispose;

        dispose.Should().NotThrow();
    }

    private static EventBusRabbitMQ CreateBus(IRabbitMQPersistentConnection connection, ILogger<EventBusRabbitMQ>? logger = null)
    {
        return new EventBusRabbitMQ(
            connection,
            logger ?? NullLogger<EventBusRabbitMQ>.Instance,
            new ServiceCollection().BuildServiceProvider(),
            new ASC.EventBus.InMemoryEventBusSubscriptionsManager(),
            // the real one would freeze the process-wide protobuf model that ProtoContractSubTypesTests still has to extend
            DefaultResultProxy<IIntegrationEventSerializer>.Create(),
            "test_queue");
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

    private sealed class WarningCounter<T> : ILogger<T>
    {
        private int _warnings;

        public int Warnings => Volatile.Read(ref _warnings);

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                Interlocked.Increment(ref _warnings);
            }
        }
    }

    /// <summary>
    /// A connection whose broker refuses every attempt until <see cref="BringBrokerUp"/>.
    /// </summary>
    private sealed class LateBrokerConnection(IChannel? channel = null) : IRabbitMQPersistentConnection
    {
        private readonly TaskCompletionSource _attemptHeld = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile bool _brokerIsUp;
        private volatile bool _holdNextAttempt;
        private int _attempts;

        public int Attempts => Volatile.Read(ref _attempts);

        public Task AttemptHeld => _attemptHeld.Task;

        public bool IsConnected { get; private set; }

        public void BringBrokerUp()
        {
            _brokerIsUp = true;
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

            if (!_brokerIsUp)
            {
                throw new BrokerUnreachableException(new SocketException((int)SocketError.ConnectionRefused));
            }

            IsConnected = true;

            return true;
        }

        public Task<IChannel> CreateModelAsync()
        {
            return Task.FromResult(channel ?? DefaultResultProxy<IChannel>.Create());
        }

        public void Dispose()
        {
        }
    }
}
