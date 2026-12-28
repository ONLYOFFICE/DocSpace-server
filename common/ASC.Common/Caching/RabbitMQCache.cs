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

namespace ASC.Common.Caching;

[Singleton]
public class RabbitMQCache<T> : IDisposable, ICacheNotify<T> where T : new()
{
    private static readonly TimeSpan _initialRetryDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _maxRetryDelay = TimeSpan.FromSeconds(30);

    private volatile IConnection _connection;
    private readonly IConnectionFactory _factory;

    private volatile IChannel _consumerChannel;
    private readonly string _exchangeName;
    private readonly string _queueName;

    private readonly ILogger _logger;
    private readonly ConcurrentDictionary<string, List<Action<T>>> _actions;
    private readonly ConcurrentDictionary<string, List<Func<T, Task>>> _funcs = new();
    private volatile bool _disposed;

    // the last finished attempt, or the first one after the start or a failed subscriber while it runs
    private volatile Task _initializeTask;
    private readonly WarningThrottle _initializeThrottle = new();
    private readonly Channel<bool> _subscriberFailed = Channel.CreateBounded<bool>(1);
    private readonly CancellationTokenSource _disposeCts = new();

    public RabbitMQCache(IConfiguration configuration, ILogger<RabbitMQCache<T>> logger)
        : this(configuration.GetSection("rabbitmq").Get<RabbitMQSettings>().GetConnectionFactory(), logger)
    {
    }

    internal RabbitMQCache(IConnectionFactory factory, ILogger<RabbitMQCache<T>> logger)
    {
        _logger = logger;
        var instanceId = Guid.NewGuid();
        _exchangeName = $"asc:cache_notify:event_bus:{typeof(T).FullName}";
        _queueName = $"asc:cache_notify:queue:{typeof(T).FullName}:{instanceId}";
        _actions = new ConcurrentDictionary<string, List<Action<T>>>();

        _factory = factory;
        _initializeTask = InitializeAsync();

        _ = KeepConsumerAsync();
    }

    // the only one that opens anything after the first attempt: repeats a failed one and replaces the channel after a failed subscriber
    private async Task KeepConsumerAsync()
    {
        try
        {
            while (true)
            {
                await RetryUntilOpenAsync();
                await _subscriberFailed.Reader.ReadAsync(_disposeCts.Token);

                _initializeTask = InitializeAsync();
            }
        }
        catch (Exception) when (_disposed)
        {
            // there is nothing to open it for
        }
    }

    private async Task RetryUntilOpenAsync()
    {
        var delay = _initialRetryDelay;

        while (true)
        {
            try
            {
                await _initializeTask;

                return;
            }
            catch (Exception ex) when (!_disposed)
            {
                if (_initializeThrottle.ShouldLog())
                {
                    _logger.WarningCouldNotInitializeRabbitMQ(typeof(T).Name, delay.TotalSeconds, ex);
                }
            }

            await Task.Delay(delay, _disposeCts.Token);

            delay = delay * 2 < _maxRetryDelay ? delay * 2 : _maxRetryDelay;

            // published only once it is over: until then the publishers fail at once with the last error instead of waiting
            var attempt = InitializeAsync();
            await attempt.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            _initializeTask = attempt;
        }
    }

    private async Task InitializeAsync()
    {
        // the failures up to now are answered by this attempt
        _subscriberFailed.Reader.TryRead(out _);

        try
        {
            _consumerChannel?.Dispose();

            await ConnectAsync();

            _consumerChannel = await CreateConsumerChannelAsync();

            await StartBasicConsumeAsync();

            //diligently initializing
            await Task.Delay(100);
        }
        catch
        {
            // the next attempt opens everything anew
            CloseConnection();

            throw;
        }

        if (_disposed)
        {
            // Dispose has closed only what it saw
            CloseConnection();
        }
    }

    private async Task<IChannel> CreateConsumerChannelAsync()
    {
        _logger.TraceCreatingRabbitMQ();

        var channel = await _connection.CreateChannelAsync();

        await channel.ExchangeDeclareAsync(exchange: _exchangeName, type: ExchangeType.Fanout);
        await channel.QueueDeclareAsync(queue: _queueName,
                                        durable: false,
                                        exclusive: false,
                                        autoDelete: true,
                                        arguments: null);

        await channel.QueueBindAsync(_queueName, _exchangeName, string.Empty);

        channel.CallbackExceptionAsync += (_, ea) =>
        {
            _logger.WarningRecreatingRabbitMQ(ea.Exception);

            _subscriberFailed.Writer.TryWrite(true);

            return Task.CompletedTask;
        };

        return channel;
    }

    private async Task StartBasicConsumeAsync()
    {
        _logger.TraceStartingRabbitMQ();

        var consumer = new AsyncEventingBasicConsumer(_consumerChannel);

        consumer.ReceivedAsync += AsyncConsumerOnReceived;

        await _consumerChannel.BasicConsumeAsync(queue: _queueName, autoAck: true, consumer: consumer);
    }

    // only for an attempt: a connection lost later is left to the client, as before
    private async Task ConnectAsync()
    {
        if (IsConnected)
        {
            return;
        }

        CloseConnection();

        _connection = await _factory.CreateConnectionAsync(_disposeCts.Token);
    }

    private void CloseConnection()
    {
        // the closed channel stays in place: a publish running now gets the error of the client
        _consumerChannel?.Dispose();

        var connection = _connection;
        _connection = null;
        connection?.Dispose();
    }

    public bool IsConnected => _connection is { IsOpen: true } && !_disposed;

    private async Task AsyncConsumerOnReceived(object sender, BasicDeliverEventArgs e)
    {
        var body = e.Body.Span.ToArray();

        var data = body.Take(body.Length - 1);

        var obj = BaseProtobufSerializer.Deserialize<T>(data.ToArray());

        var action = (CacheNotifyAction)body[^1];

        if (_actions.TryGetValue(GetKey(action), out var onchange) && onchange != null)
        {
            Parallel.ForEach(onchange, a => a(obj));
        }
        
        if (_funcs.TryGetValue(GetKey(action), out var onchangeFunc) && onchangeFunc != null)
        {
            await Task.WhenAll(onchangeFunc.Select(a => a(obj)));
        }
        
        await Task.CompletedTask;
    }

    public async Task PublishAsync(T obj, CacheNotifyAction action)
    {
        await _initializeTask;

        var objAsByteArray = BaseProtobufSerializer.Serialize(obj);

        var body = new byte[objAsByteArray.Length + 1];

        objAsByteArray.CopyTo(body, 0);

        body[^1] = (byte)action;

        await _consumerChannel.BasicPublishAsync(
                             exchange: _exchangeName,
                             routingKey: string.Empty,
                             mandatory: true,
                             basicProperties: new BasicProperties(),
                             body: body);
    }


    public void Subscribe(Action<T> onchange, CacheNotifyAction action)
    {
        _actions.GetOrAdd(GetKey(action), []).Add(onchange);
    }

    public void Subscribe(Func<T, Task> onchange, CacheNotifyAction action)
    {
        _funcs.GetOrAdd(GetKey(action), []).Add(onchange);
    }

    public void Unsubscribe(CacheNotifyAction action)
    {
        _actions.TryRemove(GetKey(action), out _);
        _funcs.TryRemove(GetKey(action), out _);
    }

    private string GetKey(CacheNotifyAction cacheNotifyAction)
    {
        return $"asc:channel:{cacheNotifyAction}:{typeof(T).FullName}".ToLower();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        // ends the attempts to connect
        _disposeCts.Cancel();

        CloseConnection();
    }
}