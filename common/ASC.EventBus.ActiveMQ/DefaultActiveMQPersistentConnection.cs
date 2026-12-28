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

using Apache.NMS.AMQP;

namespace ASC.EventBus.ActiveMQ;

public class DefaultActiveMQPersistentConnection(IConnectionFactory connectionFactory,
        ILogger<DefaultActiveMQPersistentConnection> logger, int retryCount = 5, CancellationToken applicationStopping = default)
    : IActiveMQPersistentConnection
{
    private readonly IConnectionFactory _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
    private readonly ILogger<DefaultActiveMQPersistentConnection> _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    private readonly WarningThrottle _connectThrottle = new();
    private readonly WarningThrottle _lossThrottle = new();
    private readonly CancellationTokenSource _disposeCts = new();
    private readonly Lock _connectionLock = new();
    // null while there is no open connection: a lost one still says that it is started
    private volatile IConnection _connection;
    private Task<bool> _connecting;
    private volatile bool _disposed;

    public event EventHandler ConnectionLost;

    public bool IsConnected => _connection is not null && !_disposed;

    public TimeSpan AnswerTimeout { get; init; } = TimeSpan.FromSeconds(15);

    private bool IsStopping => _disposed || applicationStopping.IsCancellationRequested;

    public void Dispose()
    {
        IConnection connection;

        lock (_connectionLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            connection = _connection;
        }

        // ends the attempts to connect
        _disposeCts.Cancel();

        CloseConnection(connection);
    }

    public Task<bool> TryConnectAsync()
    {
        lock (_connectionLock)
        {
            if (IsConnected)
            {
                return Task.FromResult(true);
            }

            if (_connecting is not { IsCompleted: false })
            {
                _connecting = Task.Run(ConnectAsync);
            }

            return _connecting;
        }
    }

    private async Task<bool> ConnectAsync()
    {
        if (IsStopping)
        {
            return false;
        }

        _logger.InformationActiveMQTryingConnect();

        var builder = new ResiliencePipelineBuilder();

        var pipeline = builder.AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = retryCount,
            Delay = TimeSpan.FromSeconds(1),
            BackoffType = DelayBackoffType.Exponential,
            // the client hides the socket exception inside its own
            ShouldHandle = new PredicateBuilder().Handle<NMSException>().Handle<SocketException>().Handle<TimeoutException>(),
            OnRetry = args =>
            {
                if (_connectThrottle.ShouldLog())
                {
                    _logger.WarningActiveMQCouldNotConnect(args.Duration.TotalSeconds, args.Outcome.Exception);
                }

                return ValueTask.CompletedTask;
            }
        }).Build();

        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(_disposeCts.Token, applicationStopping);

        try
        {
            await pipeline.ExecuteAsync(async token => await OpenConnectionAsync(token), stopping.Token);
        }
        catch (OperationCanceledException) when (IsStopping)
        {
            // the service stops, there is nothing to connect for
            return false;
        }

        if (IsConnected)
        {
            if (_connection is NmsConnection connection)
            {
                _logger.InformationActiveMQAcquiredPersistentConnection(connection.ConnectionInfo.ConfiguredUri.Host);
            }

            return true;
        }

        if (!IsStopping)
        {
            _logger.CriticalActiveMQCouldNotBeCreated();
        }

        return false;
    }

    private async Task OpenConnectionAsync(CancellationToken cancellationToken)
    {
        var connection = await _connectionFactory.CreateConnectionAsync();
        var starting = Task.CompletedTask;
        var failed = false;

        try
        {
            connection.ExceptionListener += exception =>
            {
                Volatile.Write(ref failed, true);
                OnConnectionException(connection, exception);
            };

            // the client takes no token
            starting = connection.StartAsync();
            await starting.WaitAsync(AnswerTimeout, cancellationToken);

            KeepConnection(connection, () => Volatile.Read(ref failed));
        }
        catch (TimeoutException) when (!starting.IsCompleted)
        {
            _ = CloseConnectionAfterAsync(starting, connection);

            throw;
        }
        catch
        {
            CloseConnection(connection);

            throw;
        }
    }

    // one closed before its start is over would be opened all the same when the broker answers, and closed by nobody
    private async Task CloseConnectionAfterAsync(Task starting, IConnection connection)
    {
        await starting.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        CloseConnection(connection);
    }

    private void KeepConnection(IConnection connection, Func<bool> hasFailed)
    {
        lock (_connectionLock)
        {
            if (_disposed)
            {
                // Dispose came first and would not close it
                throw new OperationCanceledException();
            }

            if (hasFailed())
            {
                throw new NMSConnectionException("The connection was lost as soon as it was open");
            }

            _connection = connection;
        }
    }

    private void OnConnectionException(IConnection connection, Exception exception)
    {
        lock (_connectionLock)
        {
            // one that is not kept yet is left to the attempt that opens it
            if (_disposed || _connection != connection)
            {
                return;
            }

            _connection = null;
        }

        if (_lossThrottle.ShouldLog())
        {
            _logger.WarningActiveMQConnectionLost(exception);
        }

        ConnectionLost?.Invoke(this, EventArgs.Empty);

        // closed outside of its own listener
        _ = Task.Run(() => CloseConnection(connection));
    }

    private void CloseConnection(IConnection connection)
    {
        try
        {
            connection?.Dispose();
        }
        catch (Exception ex) when (ex is IOException or NMSException)
        {
            _logger.CriticalDefaultActiveMQPersistentConnection(ex);
        }
    }

    public async Task<ISession> CreateSessionAsync(AcknowledgementMode acknowledgementMode)
    {
        var connection = _connection;

        if (connection is null || _disposed)
        {
            throw new InvalidOperationException("No ActiveMQ connections are available to perform this action");
        }

        try
        {
            return await connection.CreateSessionAsync(acknowledgementMode).WaitAsync(AnswerTimeout);
        }
        catch (TimeoutException ex)
        {
            // the next caller opens another one
            OnConnectionException(connection, ex);

            throw;
        }
    }
}
