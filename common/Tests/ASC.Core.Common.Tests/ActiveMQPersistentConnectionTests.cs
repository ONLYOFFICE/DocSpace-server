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
/// The connection of a service to ActiveMQ: its attempts, the stop of the service and a lost connection. The client is the real one
/// wherever the broker of a test is <see cref="AmqpBroker"/>.
/// </summary>
public sealed class ActiveMQPersistentConnectionTests
{
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _shortTimeout = TimeSpan.FromMilliseconds(500);

    private readonly RecordingLogger<DefaultActiveMQPersistentConnection> _logger = new();

    [Fact]
    public async Task TryConnectAsync_BrokerComesUpBetweenTheAttempts_Connects()
    {
        using var broker = new AmqpBroker();
        using var connection = new DefaultActiveMQPersistentConnection(new NMSConnectionFactory(broker.Uri), _logger);

        var connecting = connection.TryConnectAsync();
        (await Polling.PollAsync(() => connecting.IsCompleted || _logger.Warnings.Count > 0, _patience)).Should().BeTrue();
        broker.Open();

        (await connecting.WaitAsync(_patience, TestContext.Current.CancellationToken)).Should().BeTrue();
        connection.IsConnected.Should().BeTrue();
    }

    [Fact]
    public async Task TryConnectAsync_BrokerRefusesEveryAttempt_WarnsOnceAndClosesWhatItHasMade()
    {
        var made = new ConcurrentBag<FakeConnection>();
        using var connection = new DefaultActiveMQPersistentConnection(CreateFactory(() =>
        {
            var refused = new FakeConnection { Start = RefuseAsync };
            made.Add(refused);

            return Task.FromResult(refused.Connection);
        }), _logger, retryCount: 2);

        var connect = connection.TryConnectAsync;

        await connect.Should().ThrowAsync<NMSException>();
        made.Should().HaveCount(3).And.OnlyContain(refused => refused.Disposals == 1);
        _logger.Warnings.Should().ContainSingle();
    }

    [Fact]
    public async Task TryConnectAsync_ManyCallersAtOnce_ShareOneConnection()
    {
        using var broker = new AmqpBroker();
        broker.Open();
        using var connection = new DefaultActiveMQPersistentConnection(new NMSConnectionFactory(broker.Uri), _logger);

        var connected = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => connection.TryConnectAsync()));

        connected.Should().OnlyContain(isConnected => isConnected);
        (await connection.TryConnectAsync()).Should().BeTrue();
        broker.Connections.Should().Be(1);
    }

    [Fact]
    public void Dispose_NeverConnected_DoesNotThrow()
    {
        var connection = new DefaultActiveMQPersistentConnection(new NMSConnectionFactory("amqp://127.0.0.1:1"), _logger);

        var dispose = connection.Dispose;

        dispose.Should().NotThrow();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TryConnectAsync_ServiceStopsWhileTheBrokerIsDown_MakesNoMoreAttempts(bool disposed)
    {
        using var stopping = new CancellationTokenSource();
        var attempts = 0;
        var connection = new DefaultActiveMQPersistentConnection(CreateFactory(() =>
        {
            attempts++;

            return Task.FromResult(new FakeConnection { Start = RefuseAsync }.Connection);
        }), _logger, retryCount: 1, stopping.Token);
        var connecting = connection.TryConnectAsync();
        (await Polling.PollAsync(() => _logger.Warnings.Count > 0, _patience)).Should().BeTrue();

        // the next attempt is a second away
        if (disposed)
        {
            connection.Dispose();
        }
        else
        {
            await stopping.CancelAsync();
        }

        (await connecting.WaitAsync(_patience, TestContext.Current.CancellationToken)).Should().BeFalse();
        (await connection.TryConnectAsync()).Should().BeFalse();
        attempts.Should().Be(1);
        _logger.ErrorExceptions.Should().BeEmpty();
    }

    [Fact]
    public async Task TryConnectAsync_BrokerDoesNotAnswerAndTheServiceStops_ClosesTheConnection()
    {
        var starting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var made = new FakeConnection
        {
            Start = () =>
            {
                starting.SetResult();

                return Task.Delay(Timeout.Infinite);
            }
        };
        var connection = new DefaultActiveMQPersistentConnection(CreateFactory(() => Task.FromResult(made.Connection)), _logger);
        var connecting = connection.TryConnectAsync();
        await starting.Task.WaitAsync(_patience, TestContext.Current.CancellationToken);

        connection.Dispose();

        (await connecting.WaitAsync(_patience, TestContext.Current.CancellationToken)).Should().BeFalse();
        made.Disposals.Should().Be(1);
    }

    [Fact]
    public async Task TryConnectAsync_BrokerTakesTheConnectionAndDoesNotAnswer_RepeatsTheAttempt()
    {
        using var broker = new AmqpBroker();
        broker.OpenSilently();
        using var connection = new DefaultActiveMQPersistentConnection(new NMSConnectionFactory(broker.Uri), _logger) { AnswerTimeout = _shortTimeout };

        var connecting = connection.TryConnectAsync();
        (await Polling.PollAsync(() => _logger.Warnings.Count > 0, _patience)).Should().BeTrue();
        broker.Open();

        (await connecting.WaitAsync(_patience, TestContext.Current.CancellationToken)).Should().BeTrue();
        broker.Connections.Should().Be(1);
    }

    [Fact]
    public async Task TryConnectAsync_BrokerAnswersAfterTheTimeLimit_ClosesThatConnectionOnceItIsOpen()
    {
        var answered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var late = new FakeConnection { Start = () => answered.Task };
        var healthy = new FakeConnection();
        var connections = new Queue<FakeConnection>([late, healthy]);
        using var connection = CreateImpatientConnection(connections);

        var connecting = connection.TryConnectAsync();
        (await Polling.PollAsync(() => connecting.IsCompletedSuccessfully, _patience)).Should().BeTrue();
        // one closed before its start is over would be opened by the client all the same, and closed by nobody
        late.Disposals.Should().Be(0);
        answered.SetResult();

        (await Polling.PollAsync(() => late.Disposals == 1, _patience)).Should().BeTrue();
        healthy.Disposals.Should().Be(0);
        connection.IsConnected.Should().BeTrue();
    }

    [Fact]
    public async Task TryConnectAsync_AbandonedConnectionFailsRightAfterTheNextOne_DoesNotHideThatFailure()
    {
        var late = new FakeConnection { Start = () => Task.Delay(Timeout.Infinite) };
        var lost = new FakeConnection();
        lost.Start = () =>
        {
            lost.Fail(new NMSConnectionException("the socket was closed"));
            late.Fail(new NMSConnectionException("the socket was closed"));

            return Task.CompletedTask;
        };
        var connections = new Queue<FakeConnection>([late, lost, new FakeConnection()]);
        using var connection = CreateImpatientConnection(connections);

        (await connection.TryConnectAsync().WaitAsync(_patience, TestContext.Current.CancellationToken)).Should().BeTrue();

        connections.Should().BeEmpty();
        lost.Disposals.Should().Be(1);
    }

    [Fact]
    public async Task CreateSessionAsync_BrokerDoesNotAnswer_FailsAndDropsTheConnection()
    {
        var frozen = new FakeConnection { Session = new TaskCompletionSource<INmsSession>().Task };
        using var connection = CreateImpatientConnection(new([frozen]));
        var losses = 0;
        connection.ConnectionLost += (_, _) => losses++;
        await connection.TryConnectAsync();

        var opening = connection.CreateSessionAsync(AcknowledgementMode.ClientAcknowledge);

        (await Polling.PollAsync(() => opening.IsCompleted, _patience)).Should().BeTrue();
        opening.Exception!.InnerException.Should().BeOfType<TimeoutException>();
        connection.IsConnected.Should().BeFalse();
        losses.Should().Be(1);
        (await Polling.PollAsync(() => frozen.Disposals == 1, _patience)).Should().BeTrue();
    }

    [Fact]
    public async Task TryConnectAsync_ConnectionIsMadeAfterDispose_ClosesIt()
    {
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var opening = new TaskCompletionSource<INmsConnection>(TaskCreationOptions.RunContinuationsAsynchronously);
        var made = new FakeConnection();
        var connection = new DefaultActiveMQPersistentConnection(CreateFactory(() =>
        {
            asked.SetResult();

            return opening.Task;
        }), _logger);
        var connecting = connection.TryConnectAsync();
        await asked.Task.WaitAsync(_patience, TestContext.Current.CancellationToken);

        connection.Dispose();
        opening.SetResult(made.Connection);

        (await connecting.WaitAsync(_patience, TestContext.Current.CancellationToken)).Should().BeFalse();
        made.Disposals.Should().Be(1);
        connection.IsConnected.Should().BeFalse();
    }

    [Fact]
    public async Task TryConnectAsync_ConnectionIsLostBeforeItsStartIsOver_OpensAnotherOne()
    {
        var lost = new FakeConnection();
        lost.Start = () =>
        {
            lost.Fail(new NMSConnectionException("the socket was closed"));

            return Task.CompletedTask;
        };
        var healthy = new FakeConnection();
        var connections = new Queue<FakeConnection>([lost, healthy]);
        using var connection = new DefaultActiveMQPersistentConnection(CreateFactory(() => Task.FromResult(connections.Dequeue().Connection)), _logger);
        var losses = 0;
        connection.ConnectionLost += (_, _) => losses++;

        (await connection.TryConnectAsync()).Should().BeTrue();

        connections.Should().BeEmpty();
        lost.Disposals.Should().Be(1);
        healthy.Disposals.Should().Be(0);
        losses.Should().Be(0);
    }

    private static Task RefuseAsync()
    {
        // what the client throws, see ActiveMQClientCharacterizationTests
        return Task.FromException(new NMSException("refused", new SocketException((int)SocketError.ConnectionRefused)));
    }

    private DefaultActiveMQPersistentConnection CreateImpatientConnection(Queue<FakeConnection> made)
    {
        return new DefaultActiveMQPersistentConnection(CreateFactory(() => Task.FromResult(made.Dequeue().Connection)), _logger) { AnswerTimeout = _shortTimeout };
    }

    private static INmsConnectionFactory CreateFactory(Func<Task<INmsConnection>> createConnection)
    {
        return StubProxy<INmsConnectionFactory>.Create(new()
        {
            [nameof(INmsConnectionFactory.CreateConnectionAsync)] = _ => createConnection()
        });
    }

    private sealed class FakeConnection
    {
        private NmsExceptionListener? _exceptionListener;
        private volatile bool _started;
        private int _disposals;

        public FakeConnection()
        {
            Connection = StubProxy<INmsConnection>.Create(new()
            {
                ["add_ExceptionListener"] = arguments =>
                {
                    _exceptionListener += (NmsExceptionListener)arguments![0]!;

                    return null;
                },
                ["add_ConnectionInterruptedListener"] = _ => null,
                ["add_ConnectionResumedListener"] = _ => null,
                ["get_IsStarted"] = _ => _started,
                [nameof(INmsConnection.StartAsync)] = _ => StartAsync(),
                [nameof(INmsConnection.CreateSessionAsync)] = _ => Session,
                [nameof(INmsConnection.Dispose)] = _ =>
                {
                    Interlocked.Increment(ref _disposals);

                    return null;
                }
            });
        }

        public INmsConnection Connection { get; }

        public Func<Task> Start { get; set; } = () => Task.CompletedTask;

        public Task<INmsSession> Session { get; init; } = Task.FromResult(DefaultResultProxy<INmsSession>.Create());

        public int Disposals => Volatile.Read(ref _disposals);

        public void Fail(Exception exception)
        {
            _exceptionListener?.Invoke(exception);
        }

        private async Task StartAsync()
        {
            await Start();
            _started = true;
        }
    }
}
