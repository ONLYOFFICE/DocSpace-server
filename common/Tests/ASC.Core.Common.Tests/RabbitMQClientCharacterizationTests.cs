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
/// What the real RabbitMQ client does, against an AMQP peer on loopback, where the code rests on it.
/// <c>DefaultRabbitMQPersistentConnection</c>: a recovery handler added to a connection that is already lost is called, and the
/// shutdown handler has to be added again. <c>RabbitMQCache</c>: a channel cannot be closed from its own failure handler.
/// </summary>
public sealed class RabbitMQClientCharacterizationTests
{
    private const byte FrameEnd = 0xCE;

    private static readonly TimeSpan _deadline = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task LostConnection_HandlersAreAddedToIt_KeepsTheRecoveryHandlerAndNotTheShutdownOne()
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(_deadline);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var factory = new ConnectionFactory
        {
            HostName = IPAddress.Loopback.ToString(),
            Port = ((IPEndPoint)listener.LocalEndpoint).Port,
            NetworkRecoveryInterval = TimeSpan.FromMilliseconds(100)
        };

        var opening = factory.CreateConnectionAsync(deadline.Token);
        var peer = await AcceptConnectionAsync(listener, deadline.Token);
        await using var connection = await opening;
        using var lost = new SemaphoreSlim(0);
        connection.ConnectionShutdownAsync += (_, _) => Signal(lost);

        peer.Dispose();
        await lost.WaitAsync(deadline.Token);

        using var recovered = new SemaphoreSlim(0);
        connection.RecoverySucceededAsync += (_, _) => Signal(recovered);
        var lateHandlerCalls = 0;
        connection.ConnectionShutdownAsync += (_, _) =>
        {
            lateHandlerCalls++;

            return Task.CompletedTask;
        };

        lateHandlerCalls.Should().Be(1);

        peer = await AcceptConnectionAsync(listener, deadline.Token);
        (await recovered.WaitAsync(_deadline, deadline.Token)).Should().BeTrue();
        // the handlers run in the order they were added, so this one runs after the late one
        using var lostAgain = new SemaphoreSlim(0);
        connection.ConnectionShutdownAsync += (_, _) => Signal(lostAgain);

        peer.Dispose();
        await lostAgain.WaitAsync(deadline.Token);

        lost.CurrentCount.Should().Be(1);
        lateHandlerCalls.Should().Be(1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FailedConsumer_ChannelIsClosedByItsHandlerOrAfterIt_OnlyTheLatterEnds(bool insideTheHandler)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(_deadline);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var factory = new ConnectionFactory
        {
            HostName = IPAddress.Loopback.ToString(),
            Port = ((IPEndPoint)listener.LocalEndpoint).Port,
            // how long the connection waits at its end for the channel that never closes
            ContinuationTimeout = TimeSpan.FromSeconds(1)
        };
        var opening = factory.CreateConnectionAsync(deadline.Token);
        using var peer = await AcceptConnectionAsync(listener, deadline.Token);
        await using var connection = await opening;
        var stream = peer.GetStream();
        var openingChannel = connection.CreateChannelAsync(cancellationToken: deadline.Token);
        // channel.open, channel.open-ok
        await SkipMethodAsync(stream, 20, 10, deadline.Token);
        await SendMethodAsync(stream, 1, 20, 11, [0, 0, 0, 0], deadline.Token);
        var channel = await openingChannel;
        var closing = new TaskCompletionSource<Task?>(TaskCreationOptions.RunContinuationsAsynchronously);
        channel.CallbackExceptionAsync += async (_, _) =>
        {
            if (!insideTheHandler)
            {
                closing.SetResult(null);

                return;
            }

            var closed = channel.DisposeAsync().AsTask();
            closing.SetResult(closed);
            await closed;
        };

        var consuming = channel.BasicConsumeAsync("test_queue", true, string.Empty, false, false, null, new FailingConsumer(channel), deadline.Token);
        // basic.consume, basic.consume-ok with the tag of the consumer
        await SkipMethodAsync(stream, 60, 20, deadline.Token);
        await SendMethodAsync(stream, 1, 60, 21, [1, .. "c"u8], deadline.Token);
        await consuming;
        // closed here when the handler has left that to the test
        var disposed = await closing.Task.WaitAsync(deadline.Token) ?? channel.DisposeAsync().AsTask();

        // channel.close, channel.close-ok
        await SkipMethodAsync(stream, 20, 40, deadline.Token);
        await SendMethodAsync(stream, 1, 20, 41, [], deadline.Token);

        var ended = await Task.WhenAny(disposed, Task.Delay(TimeSpan.FromSeconds(2), deadline.Token)) == disposed;
        ended.Should().Be(!insideTheHandler);

        // the connection has nobody to wait for any more
        peer.Dispose();
    }

    private static Task Signal(SemaphoreSlim semaphore)
    {
        semaphore.Release();

        return Task.CompletedTask;
    }

    /// <summary>
    /// Takes the next connection of the client and answers as much of AMQP 0-9-1 as it needs to be open.
    /// </summary>
    private static async Task<TcpClient> AcceptConnectionAsync(TcpListener listener, CancellationToken cancellationToken)
    {
        var peer = await listener.AcceptTcpClientAsync(cancellationToken);
        var stream = peer.GetStream();
        var protocolHeader = new byte[8];
        await stream.ReadExactlyAsync(protocolHeader, cancellationToken);

        // connection.start: version 0-9, no server properties, the mechanism and the locale
        await SendMethodAsync(stream, 0, 10, 10, [0, 9, 0, 0, 0, 0, 0, 0, 0, 5, .. "PLAIN"u8, 0, 0, 0, 5, .. "en_US"u8], cancellationToken);
        await SkipMethodAsync(stream, 10, 11, cancellationToken);

        // connection.tune: any number of channels, frames of 128 KB, the heartbeat is left to the client
        await SendMethodAsync(stream, 0, 10, 30, [0, 0, 0, 2, 0, 0, 0, 0], cancellationToken);
        await SkipMethodAsync(stream, 10, 31, cancellationToken);
        await SkipMethodAsync(stream, 10, 40, cancellationToken);

        // connection.open-ok
        await SendMethodAsync(stream, 0, 10, 41, [0], cancellationToken);

        return peer;
    }

    private static async Task SendMethodAsync(NetworkStream stream, byte channel, byte methodClass, byte method, byte[] arguments, CancellationToken cancellationToken)
    {
        // a method frame: type, channel, size, class (10 is the connection, 20 the channel, 60 the consumers), method, arguments, end
        byte[] frame = [1, 0, channel, 0, 0, 0, (byte)(4 + arguments.Length), 0, methodClass, 0, method, .. arguments, FrameEnd];

        await stream.WriteAsync(frame, cancellationToken);
    }

    private static async Task SkipMethodAsync(NetworkStream stream, byte methodClass, byte method, CancellationToken cancellationToken)
    {
        var header = new byte[7];
        await stream.ReadExactlyAsync(header, cancellationToken);
        var payload = new byte[BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(3)) + 1];
        await stream.ReadExactlyAsync(payload, cancellationToken);

        payload[..4].Should().Equal(0, methodClass, 0, method);
    }

    private sealed class FailingConsumer(IChannel channel) : AsyncDefaultBasicConsumer(channel)
    {
        public override Task HandleBasicConsumeOkAsync(string consumerTag, CancellationToken cancellationToken = default)
        {
            throw new InvalidOperationException("the consumer failed");
        }
    }
}
