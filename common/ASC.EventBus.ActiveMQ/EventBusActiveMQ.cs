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

using Microsoft.Extensions.DependencyInjection;

namespace ASC.EventBus.ActiveMQ;

public class EventBusActiveMQ : IEventBus, IDisposable
{
    private readonly ILogger<EventBusActiveMQ> _logger;
    private readonly IEventBusSubscriptionsManager _subsManager;
    private readonly IServiceProvider _serviceProvider;

    // tells the client which acknowledgement to send
    private const string AcknowledgementTypeProperty = "NMS_AMQP_ACK_TYPE";

    private static readonly ConcurrentDictionary<Guid, byte> _rejectedEvents = new();
    private readonly IActiveMQPersistentConnection _persistentConnection;
    private readonly IIntegrationEventSerializer _serializer;
    private ISession _consumerSession;

    // the consumers by event name, opened again on the next connection when theirs is lost
    private readonly ConcurrentDictionary<string, IMessageConsumer> _consumers;

    private readonly int _retryCount;
    private string _queueName;
    private readonly BackgroundRetry _sessionOpening;
    private readonly SemaphoreSlim _consumeSemaphore = new(1, 1);
    private readonly Channel<bool> _connectionLost = Channel.CreateBounded<bool>(1);
    private readonly CancellationTokenSource _disposeCts = new();
    private volatile bool _disposing;

    public EventBusActiveMQ(IActiveMQPersistentConnection persistentConnection,
                            ILogger<EventBusActiveMQ> logger,
                            IServiceProvider serviceProvider,
                            IEventBusSubscriptionsManager subsManager,
                            IIntegrationEventSerializer serializer,
                            string queueName = null,
                            int retryCount = 5)
    {
        _persistentConnection = persistentConnection ?? throw new ArgumentNullException(nameof(persistentConnection));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _subsManager = subsManager ?? new InMemoryEventBusSubscriptionsManager();
        _serializer = serializer;
        _queueName = queueName;
        _serviceProvider = serviceProvider;
        _retryCount = retryCount;
        _subsManager.OnEventRemoved += SubsManager_OnEventRemoved;
        _consumers = new ConcurrentDictionary<string, IMessageConsumer>();
        _persistentConnection.ConnectionLost += PersistentConnection_ConnectionLost;
        _sessionOpening = new BackgroundRetry(OpenConsumerSessionAsync, _logger.WarningCouldNotOpenSession, _disposeCts.Token);

        _ = KeepConsumerSessionAsync();
    }

    private void PersistentConnection_ConnectionLost(object sender, EventArgs e)
    {
        _connectionLost.Writer.TryWrite(true);
    }

    // repeats a failed start and opens the session again after a lost connection: the client does neither
    private async Task KeepConsumerSessionAsync()
    {
        try
        {
            while (await _sessionOpening.RunAsync())
            {
                await _connectionLost.Reader.ReadAsync(_disposeCts.Token);
            }
        }
        catch (OperationCanceledException)
        {
            // there is nothing to open it for
        }
    }

    private async Task OpenConsumerSessionAsync()
    {
        await _consumeSemaphore.WaitAsync(_disposeCts.Token);

        try
        {
            // a connection lost before this attempt is replaced by it
            _connectionLost.Reader.TryRead(out _);

            var session = await CreateConsumerSessionAsync();

            try
            {
                foreach (var (eventName, lostConsumer) in _consumers)
                {
                    var consumer = await CreateConsumerAsync(session, eventName);

                    if (!_consumers.TryUpdate(eventName, consumer, lostConsumer))
                    {
                        // unsubscribed in the meantime
                        consumer.Dispose();
                    }
                }
            }
            catch
            {
                session.Dispose();

                throw;
            }

            var previousSession = _consumerSession;
            _consumerSession = session;

            if (_disposing)
            {
                // Dispose has already closed the session it saw
                session.Dispose();
            }

            // usually lost with its connection; closed for the case when the news of an earlier loss came late
            previousSession?.Dispose();
        }
        finally
        {
            _consumeSemaphore.Release();
        }
    }

    private async void SubsManager_OnEventRemoved(object sender, string eventName)
    {
        try
        {
            if (_consumers.TryRemove(eventName, out var consumer))
            {
                using (consumer)
                {
                    await consumer.CloseAsync();
                }
            }

            if (_subsManager.IsEmpty)
            {
                _queueName = string.Empty;

                if (_consumerSession is not null)
                {
                    await _consumerSession.CloseAsync();
                }
            }
        }
        catch (Exception ex)
        {
            // nobody awaits this handler: an exception leaving it would end the process
            _logger.WarningCouldNotCloseConsumer(eventName, ex);
        }
    }

    public async Task PublishAsync(IntegrationEvent @event)
    {
        // an open connection is enough: the attempt that opened it may have failed on a consumer
        if (!_persistentConnection.IsConnected)
        {
            await _sessionOpening.LastAttempt;
        }

        if (!_persistentConnection.IsConnected)
        {
            await _persistentConnection.TryConnectAsync();
        }

        //Policy.Handle<SocketException>()
        //    .WaitAndRetry(_retryCount, retryAttempt => TimeSpan.FromSeconds(Math.Pow(2, retryAttempt)), (ex, time) =>
        //    {
        //        _logger.WarningCouldNotPublishEvent(@event.Id, time.TotalSeconds, ex);
        //    });

        using var session = await _persistentConnection.CreateSessionAsync(AcknowledgementMode.ClientAcknowledge);
        var destination = await session.GetQueueAsync(_queueName);

        using var producer = await session.CreateProducerAsync(destination);
        producer.DeliveryMode = MsgDeliveryMode.Persistent;

        var body = _serializer.Serialize(@event);

        var request = await session.CreateStreamMessageAsync();
        var eventName = @event.GetType().Name;

        request.Properties["eventName"] = eventName;

        request.WriteBytes(body);

        await producer.SendAsync(request);
    }

    public async Task SubscribeAsync<T, TH>()
    where T : IntegrationEvent
    where TH : IIntegrationEventHandler<T>
    {
        await _sessionOpening.LastAttempt;

        var eventName = _subsManager.GetEventKey<T>();

        _logger.InformationSubscribing(eventName, typeof(TH).GetGenericTypeName());

        // a call repeated after the consumer could not be opened finds its handler registered already
        _subsManager.AddSubscriptionIfMissing<T, TH>();

        await StartBasicConsumeAsync(eventName);
    }

    private async Task<ISession> CreateConsumerSessionAsync()
    {
        if (!_persistentConnection.IsConnected)
        {
            await _persistentConnection.TryConnectAsync();
        }

        _logger.TraceCreatingConsumerSession();

        // ClientAcknowledge would acknowledge with one event every other the session has handed out, handled or not
        return await _persistentConnection.CreateSessionAsync(AcknowledgementMode.IndividualAcknowledge);
    }

    private async Task<IMessageConsumer> CreateConsumerAsync(ISession session, string eventName)
    {
        var destination = await session.GetQueueAsync(_queueName);

        var messageSelector = $"eventName='{eventName}'";

        var opening = session.CreateConsumerAsync(destination, messageSelector);

        try
        {
            var consumer = await opening.WaitAsync(_persistentConnection.AnswerTimeout);

            consumer.Listener += Consumer_Listener;

            return consumer;
        }
        catch when (!opening.IsCompleted)
        {
            _ = CloseOnceOpenAsync(opening);

            throw;
        }
    }

    // nobody waits for it any more, and without a listener it would keep the messages it is given
    private static async Task CloseOnceOpenAsync(Task<IMessageConsumer> opening)
    {
        await ((Task)opening).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        if (opening.IsCompletedSuccessfully)
        {
            (await opening).Dispose();
        }
    }

    private async Task StartBasicConsumeAsync(string eventName)
    {
        _logger.TraceStartingBasicConsume();

        await _consumeSemaphore.WaitAsync();
        try
        {
            // one consumer hands its event to every handler of it
            if (!_consumers.ContainsKey(eventName))
            {
                var consumer = await CreateConsumerAsync(_consumerSession, eventName);

                _consumers[eventName] = consumer;

                // unsubscribed while it was being opened, when there was nothing to close yet
                if (!_subsManager.HasSubscriptionsForEvent(eventName) && _consumers.TryRemove(eventName, out _))
                {
                    consumer.Dispose();
                }
            }
        }
        finally
        {
            _consumeSemaphore.Release();
        }
    }

    private async void Consumer_Listener(IMessage objMessage)
    {
        try
        {
            await HandleMessageAsync(objMessage);
        }
        catch (Exception ex)
        {
            // nobody awaits this handler: an exception leaving it would end the process
            _logger.WarningCouldNotSettleMessage(ex);
        }
    }

    private async Task HandleMessageAsync(IMessage objMessage)
    {
        string eventName = null;
        Type eventType;
        IntegrationEvent @event;

        try
        {
            eventName = objMessage.Properties["eventName"]?.ToString();
            eventType = _subsManager.GetEventTypeByName(eventName);

            if (eventType is null)
            {
                // unsubscribed after the broker had sent it: not acknowledged, so the broker still has it
                _logger.WarningNoSubscription(eventName);

                return;
            }

            @event = (IntegrationEvent)_serializer.Deserialize(ReadBody((IStreamMessage)objMessage), eventType);
        }
        catch (Exception ex)
        {
            // it would not be read the next time either
            _logger.WarningCouldNotReadEvent(eventName, ex);

            await objMessage.AcknowledgeAsync();

            return;
        }

        var message = @event.ToString();

        try
        {
            if (message.ToLowerInvariant().Contains("throw-fake-exception"))
            {
                throw new InvalidOperationException($"Fake exception requested: \"{message}\"");
            }

            if (await ProcessEventAsync(eventName, eventType, @event))
            {
                _rejectedEvents.TryRemove(@event.Id, out _);
                await objMessage.AcknowledgeAsync();
            }
        }
        catch (IntegrationEventRejectExeption ex)
        {
            _logger.WarningProcessingMessage(message, ex);

            // the first time it goes back to the broker, which gives it out again at once; the second time it is dropped
            if (!_rejectedEvents.TryRemove(ex.EventId, out _))
            {
                _rejectedEvents.TryAdd(ex.EventId, 0);
                objMessage.Properties[AcknowledgementTypeProperty] = (int)AckType.RELEASED;
            }

            await objMessage.AcknowledgeAsync();
        }
        catch (Exception ex)
        {
            _logger.WarningProcessingMessage(message, ex);

            await objMessage.AcknowledgeAsync();
        }
    }

    private static byte[] ReadBody(IStreamMessage message)
    {
        var buffer = new byte[4 * 1024];

        using var body = new MemoryStream();

        int read;

        while ((read = message.ReadBytes(buffer)) > 0)
        {
            body.Write(buffer, 0, read);

            if (read < buffer.Length)
            {
                break;
            }
        }

        return body.ToArray();
    }

    public void Unsubscribe<T, TH>()
        where T : IntegrationEvent
        where TH : IIntegrationEventHandler<T>
    {
        var eventName = _subsManager.GetEventKey<T>();

        _logger.InformationUnsubscribing(eventName);

        _subsManager.RemoveSubscription<T, TH>();
    }

    private static void PreProcessEvent(IntegrationEvent @event)
    {
        if (_rejectedEvents.IsEmpty)
        {
            return;
        }

        if (_rejectedEvents.ContainsKey(@event.Id))
        {
            @event.Redelivered = true;
        }
    }

    // false when the event has been unsubscribed in the meantime
    private async Task<bool> ProcessEventAsync(string eventName, Type eventType, IntegrationEvent @event)
    {
        _logger.TraceProcessingEvent(eventName);

        PreProcessEvent(@event);

        if (_subsManager.HasSubscriptionsForEvent(eventName))
        {
            await using var scope = _serviceProvider.CreateAsyncScope();
            var subscriptions = _subsManager.GetHandlersForEvent(eventName);

            foreach (var subscription in subscriptions)
            {
                var handler = scope.ServiceProvider.GetService(subscription.HandlerType);
                if (handler == null)
                {
                    continue;
                }

                var concreteType = typeof(IIntegrationEventHandler<>).MakeGenericType(eventType);

                await Task.Yield();
                await (Task)concreteType.GetMethod("Handle").Invoke(handler, [@event]);
            }

            return true;
        }
        else
        {
            _logger.WarningNoSubscription(eventName);

            return false;
        }
    }

    public void Dispose()
    {
        _disposing = true;
        _persistentConnection.ConnectionLost -= PersistentConnection_ConnectionLost;
        _disposeCts.Cancel();

        foreach (var consumer in _consumers.Values)
        {
            consumer.Dispose();
        }

        _consumerSession?.Dispose();

        _subsManager.Clear();
    }
}