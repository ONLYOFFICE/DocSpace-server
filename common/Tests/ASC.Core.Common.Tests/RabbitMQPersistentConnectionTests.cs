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
/// The connection of a service to RabbitMQ around its first attempts, the stop of the service and a lost connection.
/// </summary>
public sealed class RabbitMQPersistentConnectionTests
{
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(15);
    private static readonly ShutdownEventArgs _loss = new(ShutdownInitiator.Library, 0, "end of stream");

    [Fact]
    public async Task TryConnectAsync_BrokerRefusesEveryAttempt_WarnsOnce()
    {
        var attempts = 0;
        var logger = new RecordingLogger<DefaultRabbitMQPersistentConnection>();
        var connection = new DefaultRabbitMQPersistentConnection(CreateFactory(() =>
        {
            attempts++;

            return RefuseAsync();
        }), logger, retryCount: 2);

        var connect = connection.TryConnectAsync;

        await connect.Should().ThrowAsync<BrokerUnreachableException>();
        attempts.Should().Be(3);
        logger.Warnings.Should().ContainSingle();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TryConnectAsync_ServiceStopsWhileTheBrokerIsDown_MakesNoMoreAttempts(bool disposed)
    {
        using var stopping = new CancellationTokenSource();
        var attempts = 0;
        var logger = new RecordingLogger<DefaultRabbitMQPersistentConnection>();
        var connection = new DefaultRabbitMQPersistentConnection(CreateFactory(() =>
        {
            attempts++;

            return RefuseAsync();
        }), logger, retryCount: 1, stopping.Token);
        // the first attempt is over by now, the next one is a second away
        var connecting = connection.TryConnectAsync();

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
        logger.ErrorExceptions.Should().BeEmpty();
    }

    [Fact]
    public async Task TryConnectAsync_ConnectionIsMadeAfterDispose_ClosesIt()
    {
        var opening = new TaskCompletionSource<IConnection>(TaskCreationOptions.RunContinuationsAsynchronously);
        var made = new FakeConnection();
        var logger = new RecordingLogger<DefaultRabbitMQPersistentConnection>();
        var connection = new DefaultRabbitMQPersistentConnection(CreateFactory(() => opening.Task), logger);
        var connecting = connection.TryConnectAsync();

        connection.Dispose();
        opening.SetResult(made.Connection);

        (await connecting.WaitAsync(_patience, TestContext.Current.CancellationToken)).Should().BeFalse();
        made.Disposals.Should().Be(1);
        logger.ErrorExceptions.Should().BeEmpty();
    }

    [Fact]
    public async Task TryConnectAsync_ConnectionIsLostAtOnceAndRecovers_StopsTheOutageClockUntilTheNextLoss()
    {
        var lost = new FakeConnection { IsOpen = () => false };
        var connection = new DefaultRabbitMQPersistentConnection(CreateFactory(() => Task.FromResult(lost.Connection)), NullLogger<DefaultRabbitMQPersistentConnection>.Instance);

        (await connection.TryConnectAsync()).Should().BeFalse();
        connection.GetDisconnectedTime().Should().NotBeNull();
        // the client has not kept the handler that was added to a lost connection
        lost.ShutdownHandlers.Clear();

        await lost.RecoverAsync();

        connection.GetDisconnectedTime().Should().BeNull();

        await lost.LoseAsync(_loss);

        connection.GetDisconnectedTime().Should().NotBeNull();
    }

    [Fact]
    public async Task TryConnectAsync_ConnectionIsLostRightAfterItIsFoundOpen_KeepsTheOutageClockRunning()
    {
        var made = new FakeConnection();
        made.IsOpen = () =>
        {
            made.IsOpen = () => false;
            made.LoseAsync(_loss).GetAwaiter().GetResult();

            return true;
        };
        var connection = new DefaultRabbitMQPersistentConnection(CreateFactory(() => Task.FromResult(made.Connection)), NullLogger<DefaultRabbitMQPersistentConnection>.Instance);

        await connection.TryConnectAsync();

        connection.GetDisconnectedTime().Should().NotBeNull();
    }

    [Fact]
    public async Task Recovery_ConnectionIsRecoveredAgainAndAgain_KeepsOneShutdownHandler()
    {
        var made = new FakeConnection();
        var connection = new DefaultRabbitMQPersistentConnection(CreateFactory(() => Task.FromResult(made.Connection)), NullLogger<DefaultRabbitMQPersistentConnection>.Instance);
        await connection.TryConnectAsync();

        await made.RecoverAsync();
        await made.RecoverAsync();

        made.ShutdownHandlers.Should().ContainSingle();
    }

    [Fact]
    public async Task Recovery_EveryAttemptFails_WarnsOnceAboutTheLossAndOnceAboutTheAttempts()
    {
        var made = new FakeConnection();
        var logger = new RecordingLogger<DefaultRabbitMQPersistentConnection>();
        var connection = new DefaultRabbitMQPersistentConnection(CreateFactory(() => Task.FromResult(made.Connection)), logger);
        await connection.TryConnectAsync();

        // an attempt that is refused after it was opened raises the shutdown again
        for (var attempt = 0; attempt < 3; attempt++)
        {
            await made.LoseAsync(_loss);
            await made.FailRecoveryAsync(new IOException("refused"));
        }

        logger.Warnings.Should().HaveCount(2);
        logger.Warnings.Should().ContainSingle(warning => warning.Contains("is on shutdown"));
        logger.Warnings.Should().ContainSingle(warning => warning.Contains("recovery attempt failed"));
    }

    [Fact]
    public void Dispose_ConnectionWasNeverMade_DoesNotThrow()
    {
        var connection = new DefaultRabbitMQPersistentConnection(CreateFactory(RefuseAsync), NullLogger<DefaultRabbitMQPersistentConnection>.Instance);

        var dispose = connection.Dispose;

        dispose.Should().NotThrow();
    }

    internal static Task<IConnection> RefuseAsync()
    {
        return Task.FromException<IConnection>(new BrokerUnreachableException(new SocketException((int)SocketError.ConnectionRefused)));
    }

    internal static IConnectionFactory CreateFactory(Func<Task<IConnection>> connect)
    {
        return StubProxy<IConnectionFactory>.Create(new() { [nameof(IConnectionFactory.CreateConnectionAsync)] = _ => connect() });
    }

    /// <summary>
    /// A connection whose losses and recoveries the test raises by hand.
    /// </summary>
    private sealed class FakeConnection
    {
        private AsyncEventHandler<AsyncEventArgs>? _recovered;
        private AsyncEventHandler<ConnectionRecoveryErrorEventArgs>? _recoveryFailed;

        public FakeConnection()
        {
            Connection = StubProxy<IConnection>.Create(new()
            {
                [$"get_{nameof(IConnection.IsOpen)}"] = _ => IsOpen(),
                [$"get_{nameof(IConnection.Endpoint)}"] = _ => new AmqpTcpEndpoint("localhost"),
                [$"add_{nameof(IConnection.ConnectionShutdownAsync)}"] = arguments =>
                {
                    ShutdownHandlers.Add((AsyncEventHandler<ShutdownEventArgs>)arguments![0]!);

                    return null;
                },
                [$"remove_{nameof(IConnection.ConnectionShutdownAsync)}"] = arguments =>
                {
                    ShutdownHandlers.Remove((AsyncEventHandler<ShutdownEventArgs>)arguments![0]!);

                    return null;
                },
                [$"add_{nameof(IConnection.RecoverySucceededAsync)}"] = arguments =>
                {
                    _recovered += (AsyncEventHandler<AsyncEventArgs>)arguments![0]!;

                    return null;
                },
                [$"add_{nameof(IConnection.ConnectionRecoveryErrorAsync)}"] = arguments =>
                {
                    _recoveryFailed += (AsyncEventHandler<ConnectionRecoveryErrorEventArgs>)arguments![0]!;

                    return null;
                },
                [$"add_{nameof(IConnection.CallbackExceptionAsync)}"] = _ => null,
                [$"add_{nameof(IConnection.ConnectionBlockedAsync)}"] = _ => null,
                [nameof(IConnection.DisposeAsync)] = _ =>
                {
                    Disposals++;

                    return ValueTask.CompletedTask;
                }
            });
        }

        public IConnection Connection { get; }

        public Func<bool> IsOpen { get; set; } = () => true;

        public List<AsyncEventHandler<ShutdownEventArgs>> ShutdownHandlers { get; } = [];

        public int Disposals { get; private set; }

        public async Task LoseAsync(ShutdownEventArgs reason)
        {
            foreach (var handler in ShutdownHandlers.ToArray())
            {
                await handler(Connection, reason);
            }
        }

        public Task RecoverAsync()
        {
            return _recovered!(Connection, new AsyncEventArgs());
        }

        public Task FailRecoveryAsync(Exception exception)
        {
            return _recoveryFailed!(Connection, new ConnectionRecoveryErrorEventArgs(exception));
        }
    }
}
