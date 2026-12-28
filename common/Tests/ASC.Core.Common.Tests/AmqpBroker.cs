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
/// An AMQP 1.0 broker inside the test process, with one queue, so the real ActiveMQ client can meet a broker that comes up late or restarts.
/// It ignores the message selectors.
/// </summary>
internal sealed class AmqpBroker : ILinkProcessor, IMessageProcessor, IMessageSource, IAmqpHandler, IDisposable
{
    public const string QueueName = "test_queue";

    private const int SenderCredit = 100;

    private readonly int _port = ReservePort();
    private readonly ConcurrentQueue<AmqpMessage> _queue = new();
    private readonly ConcurrentQueue<ListenerLink> _consumerLinks = new();
    private ContainerHost? _host;
    private TcpListener? _silentListener;
    private int _connections;
    private int _consumers;
    private int _published;
    private int _settled;

    public string Uri => $"amqp://{IPAddress.Loopback}:{_port}";

    /// <summary>How many connections the clients have opened so far.</summary>
    public int Connections => Volatile.Read(ref _connections);

    /// <summary>How many consumers the clients have opened so far.</summary>
    public int Consumers => Volatile.Read(ref _consumers);

    public int Published => Volatile.Read(ref _published);

    /// <summary>How many delivered messages the consumers have acknowledged or rejected so far.</summary>
    public int Settled => Volatile.Read(ref _settled);

    public bool RefusesConsumers { get; set; }

    public int Credit => SenderCredit;

    public void Open()
    {
        _silentListener?.Stop();
        _silentListener = null;

        var host = new ContainerHost(new AmqpAddress(Uri));
        host.Listeners[0].SASL.EnableAnonymousMechanism = true;
        host.Listeners[0].HandlerFactory = _ => this;
        host.RegisterLinkProcessor(this);
        host.Open();
        _host = host;
    }

    /// <summary>
    /// Takes the connections and answers nothing until <see cref="Open"/>, as a frozen broker does: the system accepts them for it.
    /// </summary>
    public void OpenSilently()
    {
        _silentListener = new TcpListener(IPAddress.Loopback, _port);
        _silentListener.Start();
    }

    /// <summary>
    /// Drops every connection and refuses new ones until <see cref="Open"/>.
    /// </summary>
    public void Close()
    {
        _host?.Close();
        _host = null;
        _silentListener?.Stop();
        _silentListener = null;
    }

    /// <summary>
    /// Closes the consumers and keeps their connections, as a broker does when their queue is deleted.
    /// </summary>
    public void CloseConsumers()
    {
        while (_consumerLinks.TryDequeue(out var link))
        {
            link.Close(TimeSpan.Zero, new AmqpError(AmqpErrorCode.ResourceDeleted) { Description = "the queue was deleted" });
        }
    }

    public void Dispose()
    {
        Close();
    }

    public void Process(AttachContext attachContext)
    {
        // the role is the one of the client: true for a consumer
        if (!attachContext.Attach.Role)
        {
            attachContext.Complete(new TargetLinkEndpoint(this, attachContext.Link), SenderCredit);

            return;
        }

        if (RefusesConsumers)
        {
            attachContext.Complete(new AmqpError(AmqpErrorCode.NotFound) { Description = "no such queue" });

            return;
        }

        attachContext.Complete(new SourceLinkEndpoint(this, attachContext.Link), 0);
        _consumerLinks.Enqueue(attachContext.Link);
        Interlocked.Increment(ref _consumers);
    }

    public void Process(MessageContext messageContext)
    {
        _queue.Enqueue(messageContext.Message);
        Interlocked.Increment(ref _published);
        messageContext.Complete();
    }

    public async Task<ReceiveContext> GetMessageAsync(ListenerLink link)
    {
        while (!link.IsClosed)
        {
            if (_queue.TryDequeue(out var message))
            {
                return new ReceiveContext(link, message);
            }

            await Task.Delay(20);
        }

        return null!;
    }

    public void DisposeMessage(ReceiveContext receiveContext, DispositionContext dispositionContext)
    {
        dispositionContext.Complete();

        if (dispositionContext.DeliveryState is AmqpReleased)
        {
            _queue.Enqueue(receiveContext.Message);

            return;
        }

        Interlocked.Increment(ref _settled);
    }

    public bool CanHandle(AmqpEventId id)
    {
        return id == AmqpEventId.ConnectionRemoteOpen;
    }

    public void Handle(AmqpEvent protocolEvent)
    {
        Interlocked.Increment(ref _connections);
    }

    private static int ReservePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
