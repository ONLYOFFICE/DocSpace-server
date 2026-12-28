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
/// What the real RabbitMQ client does with handlers added to a connection that is already lost, against an AMQP peer on
/// loopback. <c>DefaultRabbitMQPersistentConnection</c> rests on it: the recovery handler it adds is called, and it adds the
/// shutdown handler again.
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
        await SendMethodAsync(stream, 10, [0, 9, 0, 0, 0, 0, 0, 0, 0, 5, .. "PLAIN"u8, 0, 0, 0, 5, .. "en_US"u8], cancellationToken);
        await SkipMethodAsync(stream, 11, cancellationToken);

        // connection.tune: any number of channels, frames of 128 KB, the heartbeat is left to the client
        await SendMethodAsync(stream, 30, [0, 0, 0, 2, 0, 0, 0, 0], cancellationToken);
        await SkipMethodAsync(stream, 31, cancellationToken);
        await SkipMethodAsync(stream, 40, cancellationToken);

        // connection.open-ok
        await SendMethodAsync(stream, 41, [0], cancellationToken);

        return peer;
    }

    private static async Task SendMethodAsync(NetworkStream stream, byte method, byte[] arguments, CancellationToken cancellationToken)
    {
        // a method frame on channel 0: type, channel, size, class 10 (connection), method, arguments, end
        byte[] frame = [1, 0, 0, 0, 0, 0, (byte)(4 + arguments.Length), 0, 10, 0, method, .. arguments, FrameEnd];

        await stream.WriteAsync(frame, cancellationToken);
    }

    private static async Task SkipMethodAsync(NetworkStream stream, byte method, CancellationToken cancellationToken)
    {
        var header = new byte[7];
        await stream.ReadExactlyAsync(header, cancellationToken);
        var payload = new byte[BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(3)) + 1];
        await stream.ReadExactlyAsync(payload, cancellationToken);

        payload[..4].Should().Equal(0, 10, 0, method);
    }
}
