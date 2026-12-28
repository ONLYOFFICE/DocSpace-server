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

namespace ASC.EventBus.RabbitMQ;

public class DefaultRabbitMQPersistentConnection(IConnectionFactory connectionFactory,
        ILogger<DefaultRabbitMQPersistentConnection> logger, int retryCount = 5, CancellationToken applicationStopping = default)
    : IRabbitMQPersistentConnection
{
    private readonly IConnectionFactory _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
    private readonly ILogger<DefaultRabbitMQPersistentConnection> _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    private readonly WarningThrottle _connectThrottle = new();
    private readonly WarningThrottle _shutdownThrottle = new();
    private readonly WarningThrottle _recoveryThrottle = new();
    private readonly CancellationTokenSource _disposeCts = new();
    // a connection made while the service stops is either seen by Dispose or closed by the attempt that made it
    private readonly Lock _connectionLock = new();
    private IConnection _connection;
    private volatile bool _disposed;
    // running from the first connection attempt or the first shutdown until a connection is acquired or recovered,
    // null while the connection is up. Only the connection code writes it, the health check just reads: a reader
    // that started the clock could race the acquisition and leave it running on a live connection. A reference
    // swaps atomically, so no lock: two writers that both find it stopped start two clocks microseconds apart
    private volatile Stopwatch _outage;

    public bool IsConnected => _connection is { IsOpen: true } && !_disposed;

    private bool IsStopping => _disposed || applicationStopping.IsCancellationRequested;

    public TimeSpan? GetDisconnectedTime()
    {
        // driven by the connection events rather than IsConnected: every failed recovery attempt opens a new
        // connection before it aborts it, and a check landing in that moment must not restart the clock
        return _outage?.Elapsed;
    }

    private void MarkDisconnected()
    {
        // the failed recovery attempts raise the shutdown again: the clock keeps the first outage moment
        _outage ??= Stopwatch.StartNew();
    }

    private void MarkConnected()
    {
        _outage = null;
    }

    public async Task<IChannel> CreateModelAsync()
    {
        if (!IsConnected)
        {
            throw new InvalidOperationException("No RabbitMQ connections are available to perform this action");
        }

        return await _connection.CreateChannelAsync();
    }

    public void Dispose()
    {
        lock (_connectionLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        // ends the attempts to connect
        _disposeCts.Cancel();

        // the broker has never answered
        if (_connection is null)
        {
            return;
        }

        try
        {
            _connection.ConnectionShutdownAsync -= OnConnectionShutdownAsync;
            _connection.CallbackExceptionAsync -= OnCallbackExceptionAsync;
            _connection.ConnectionBlockedAsync -= OnConnectionBlockedAsync;
            _connection.RecoverySucceededAsync -= OnRecoverySucceededAsync;
            _connection.ConnectionRecoveryErrorAsync -= OnConnectionRecoveryErrorAsync;

            _connection.Dispose();
        }
        catch (IOException ex)
        {
            _logger.CriticalDefaultRabbitMQPersistentConnection(ex);
        }
    }

    public async Task<bool> TryConnectAsync()
    {
        _logger.InformationRabbitMQTryingConnect();

        if (_connection != null)
        {
            while (!IsConnected) // waiting automatic recovery connection
            {
                if (IsStopping)
                {
                    return false;
                }

                await Task.Delay(100);
            }

            _logger.InformationRabbitMQAcquiredPersistentConnection(_connection.Endpoint.HostName);

            return true;
        }

        if (IsStopping)
        {
            return false;
        }

        // no connection yet: the clock runs from here, and a failed attempt leaves it running
        MarkDisconnected();

        var builder = new ResiliencePipelineBuilder();

        var pipeline = builder.AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = retryCount,
            Delay = TimeSpan.FromSeconds(1),
            BackoffType = DelayBackoffType.Exponential,
            ShouldHandle = new PredicateBuilder().Handle<BrokerUnreachableException>().Handle<SocketException>(),
            OnRetry = args =>
            {
                if (_connectThrottle.ShouldLog())
                {
                    _logger.WarningRabbitMQCouldNotConnect(args.Duration.TotalSeconds, args.Outcome.Exception);
                }

                return ValueTask.CompletedTask;
            }
        }).Build();

        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(_disposeCts.Token, applicationStopping);
        IConnection connection;

        try
        {
            connection = await pipeline.ExecuteAsync(async token => await _connectionFactory.CreateConnectionAsync(token), stopping.Token);
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            // the service stops, there is nothing to connect for
            return false;
        }

        if (!TryKeepConnection(connection))
        {
            await connection.DisposeAsync();

            return false;
        }

        if (IsConnected)
        {
            MarkConnected();

            if (!IsConnected)
            {
                // lost in between: the line above has stopped the clock that the shutdown handler left running
                MarkDisconnected();
            }

            _logger.InformationRabbitMQAcquiredPersistentConnection(connection.Endpoint.HostName);

            return true;
        }

        if (!IsStopping)
        {
            _logger.CriticalRabbitMQCouldNotBeCreated();
        }

        return false;
    }

    // false when Dispose came first and nobody would close the connection
    private bool TryKeepConnection(IConnection connection)
    {
        lock (_connectionLock)
        {
            if (_disposed)
            {
                return false;
            }

            _connection = connection;

            // also for a connection that is lost already: its recovery has to stop the outage clock
            _connection.ConnectionShutdownAsync += OnConnectionShutdownAsync;
            _connection.CallbackExceptionAsync += OnCallbackExceptionAsync;
            _connection.ConnectionBlockedAsync += OnConnectionBlockedAsync;
            _connection.RecoverySucceededAsync += OnRecoverySucceededAsync;
            _connection.ConnectionRecoveryErrorAsync += OnConnectionRecoveryErrorAsync;

            return true;
        }
    }

    // The handlers below only log. Automatic recovery reconnects on its own and keeps retrying on connectivity
    // errors; waiting for it inside a connection event used to hold the client's shutdown sequence, and with it
    // every channel's shutdown notice, until the recovery was done, and deadlocked when the recovery aborted
    // the connection it had just reopened (a refused topology redeclaration): the abort waited for the handler,
    // the handler for the recovery.

    private Task OnConnectionBlockedAsync(object sender, ConnectionBlockedEventArgs e)
    {
        if (!_disposed)
        {
            // a resource alarm on the broker: the connection is still there, publishes resume once it is unblocked
            _logger.WarningRabbitMQConnectionBlocked(e.Reason);
        }

        return Task.CompletedTask;
    }

    private Task OnCallbackExceptionAsync(object sender, CallbackExceptionEventArgs e)
    {
        if (!_disposed)
        {
            _logger.WarningRabbitMQConnectionThrowException(e.Exception);
        }

        return Task.CompletedTask;
    }

    private Task OnConnectionShutdownAsync(object sender, ShutdownEventArgs reason)
    {
        if (!_disposed)
        {
            MarkDisconnected();

            if (_shutdownThrottle.ShouldLog())
            {
                _logger.WarningRabbitMQConnectionIsOnShutDown(reason.ReplyCode, reason.ReplyText);
            }
        }

        return Task.CompletedTask;
    }

    private Task OnRecoverySucceededAsync(object sender, AsyncEventArgs e)
    {
        if (!_disposed)
        {
            MarkConnected();

            // the client calls a shutdown handler added to a closed connection once and does not keep it
            _connection.ConnectionShutdownAsync -= OnConnectionShutdownAsync;
            _connection.ConnectionShutdownAsync += OnConnectionShutdownAsync;

            _logger.InformationRabbitMQConnectionRecovered();
        }

        return Task.CompletedTask;
    }

    private Task OnConnectionRecoveryErrorAsync(object sender, ConnectionRecoveryErrorEventArgs e)
    {
        if (!_disposed && _recoveryThrottle.ShouldLog())
        {
            _logger.WarningRabbitMQConnectionRecoveryFailed(e.Exception);
        }

        return Task.CompletedTask;
    }
}