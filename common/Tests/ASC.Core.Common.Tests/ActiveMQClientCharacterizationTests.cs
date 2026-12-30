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
/// What the real ActiveMQ client does around a broker that is down, against <see cref="AmqpBroker"/>.
/// <c>DefaultActiveMQPersistentConnection</c> and <c>EventBusActiveMQ</c> rest on it: which exception they repeat an attempt for,
/// why <c>IsStarted</c> alone does not tell a live connection, who opens the consumers again, when a connection that was given up
/// can be closed, and which messages an acknowledgement takes.
/// </summary>
public sealed class ActiveMQClientCharacterizationTests
{
    private static readonly TimeSpan _deadline = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task StartAsync_NobodyListens_ThrowsTheSocketExceptionInsideOneOfTheClient()
    {
        using var broker = new AmqpBroker();
        using var connection = await new NMSConnectionFactory(broker.Uri).CreateConnectionAsync();

        var start = connection.StartAsync;

        await start.Should().ThrowAsync<NMSException>().WithInnerException(typeof(SocketException));
        connection.IsStarted.Should().BeFalse();
    }

    [Fact]
    public async Task LostConnection_BrokerIsBack_StaysStartedAndUnusable()
    {
        using var broker = new AmqpBroker();
        broker.Open();
        using var connection = await new NMSConnectionFactory(broker.Uri).CreateConnectionAsync();
        var lost = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.ExceptionListener += lost.SetResult;
        await connection.StartAsync();

        broker.Close();
        await lost.Task.WaitAsync(_deadline, TestContext.Current.CancellationToken);
        broker.Open();

        connection.IsStarted.Should().BeTrue();
        var openSession = () => connection.CreateSessionAsync(AcknowledgementMode.ClientAcknowledge);
        await openSession.Should().ThrowAsync<NMSConnectionException>();
        broker.Connections.Should().Be(1);
    }

    [Fact]
    public async Task ConsumerClosedByTheBroker_IsReportedToTheExceptionListenerOfTheConnection()
    {
        using var broker = new AmqpBroker();
        broker.Open();
        using var connection = await new NMSConnectionFactory(broker.Uri).CreateConnectionAsync();
        var reported = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.ExceptionListener += exception => reported.TrySetResult(exception);
        await connection.StartAsync();
        using var session = await connection.CreateSessionAsync(AcknowledgementMode.ClientAcknowledge);
        using var consumer = await session.CreateConsumerAsync(await session.GetQueueAsync(AmqpBroker.QueueName));
        consumer.Listener += _ => { };

        broker.CloseConsumers();

        (await reported.Task.WaitAsync(_deadline, TestContext.Current.CancellationToken)).Message.Should().Contain("the queue was deleted");
    }

    [Fact]
    public async Task ConnectionClosedBeforeTheBrokerAnswers_IsOpenedAllTheSameAndCannotBeClosedAnyMore()
    {
        using var broker = new AmqpBroker();
        broker.Open();
        // takes the connection at once and leads it to the broker later
        using var gate = new TcpListener(IPAddress.Loopback, 0);
        gate.Start();
        using var connection = await new NMSConnectionFactory($"amqp://{gate.LocalEndpoint}").CreateConnectionAsync();
        var starting = connection.StartAsync();
        using var client = await gate.AcceptTcpClientAsync(TestContext.Current.CancellationToken);

        connection.Dispose();
        using var toBroker = new TcpClient();
        await toBroker.ConnectAsync(IPAddress.Loopback, new Uri(broker.Uri).Port, TestContext.Current.CancellationToken);
        var sentByTheClient = client.GetStream().CopyToAsync(toBroker.GetStream(), TestContext.Current.CancellationToken);
        _ = toBroker.GetStream().CopyToAsync(client.GetStream(), TestContext.Current.CancellationToken);
        await starting.WaitAsync(_deadline, TestContext.Current.CancellationToken);
        connection.Dispose();

        broker.Connections.Should().Be(1);
        // it ends when the client closes its socket
        (await Task.WhenAny(sentByTheClient, Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken))).Should().NotBeSameAs(sentByTheClient);
    }

    [Theory]
    [InlineData(AcknowledgementMode.ClientAcknowledge, 2)]
    [InlineData(AcknowledgementMode.IndividualAcknowledge, 1)]
    public async Task Acknowledge_AnotherMessageOfTheSessionIsHandedOut_TakesItTooUnlessTheModeIsIndividual(AcknowledgementMode mode, int settled)
    {
        using var broker = new AmqpBroker();
        broker.Open();
        using var connection = await new NMSConnectionFactory(broker.Uri).CreateConnectionAsync();
        await connection.StartAsync();
        using var session = await connection.CreateSessionAsync(mode);
        var queue = await session.GetQueueAsync(AmqpBroker.QueueName);
        using var producer = await session.CreateProducerAsync(queue);
        await producer.SendAsync(await session.CreateTextMessageAsync("first"));
        await producer.SendAsync(await session.CreateTextMessageAsync("second"));
        using var consumer = await session.CreateConsumerAsync(queue);
        (await consumer.ReceiveAsync(_deadline)).Should().NotBeNull();
        var second = await consumer.ReceiveAsync(_deadline);

        await second.AcknowledgeAsync();

        (await Polling.PollAsync(() => broker.Settled == settled, _deadline)).Should().BeTrue();
        // one more would come within milliseconds
        await Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);
        broker.Settled.Should().Be(settled);
    }

    [Fact]
    public async Task RefusedConsumer_SessionTakesTheNextOne()
    {
        using var broker = new AmqpBroker { RefusesConsumers = true };
        broker.Open();
        using var connection = await new NMSConnectionFactory(broker.Uri).CreateConnectionAsync();
        await connection.StartAsync();
        using var session = await connection.CreateSessionAsync(AcknowledgementMode.ClientAcknowledge);
        var queue = await session.GetQueueAsync(AmqpBroker.QueueName);
        var openConsumer = () => session.CreateConsumerAsync(queue);

        await openConsumer.Should().ThrowAsync<InvalidDestinationException>();
        broker.RefusesConsumers = false;

        await openConsumer.Should().NotThrowAsync();
    }
}
