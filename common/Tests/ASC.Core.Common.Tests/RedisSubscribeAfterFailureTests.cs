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
/// A subscribe that fails while Redis is down, on the real StackExchange.Redis and StackExchange.Redis.Extensions clients with the
/// protobuf serializer the services use, against a Redis stub on loopback that starts after the failure. Characterization: the
/// library keeps the handler of the failed call and subscribes it once the connection is up, which the guards in
/// <c>RedisCacheNotify.SubscribeAsync</c> and in its task-handler <c>Subscribe</c> rest on.
/// On the same clients: what <c>RedisCacheNotify.Unsubscribe</c> does to the other actions of the type.
/// </summary>
[Trait("Category", "Caching")]
public class RedisSubscribeAfterFailureTests
{
    private static readonly TimeSpan _deadline = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task SubscribeAsync_FailedWhileRedisWasDown_ItsHandlerReceivesOnceRedisIsUp()
    {
        var port = RedisStub.ReservePort();
        using var connections = CreateConnections(port);
        var database = CreateClient(connections).GetDefaultDatabase();
        var channel = new RedisChannel("asc:channel:characterization", RedisChannel.PatternMode.Pattern);
        var received = new ConcurrentQueue<string>();

        var failedCall = () => database.SubscribeAsync<DistributedTaskCancelation>(channel, item =>
        {
            received.Enqueue(item?.Id ?? "no item");

            return Task.CompletedTask;
        });

        (await failedCall.Should().ThrowAsync<Exception>()).Which.Should().Match<Exception>(e => e is RedisException || e is TimeoutException);

        await using var redis = RedisStub.Start(port);
        (await PollAsync(() => redis.HasSubscriber(channel.ToString()))).Should().BeTrue();
        await database.PublishAsync(channel, new DistributedTaskCancelation { Id = "published after the failure" });

        (await PollAsync(() => !received.IsEmpty)).Should().BeTrue();
        received.Should().Equal("published after the failure");
    }

    [Fact]
    public async Task RedisCacheNotify_SubscribeFailedWhileRedisWasDownThenSucceeded_DeliversEachLaterMessageOnce()
    {
        var port = RedisStub.ReservePort();
        using var connections = CreateConnections(port);
        var client = CreateClient(connections);
        var subscriber = new RedisCacheNotify<DistributedTaskCancelation>(client, NullLogger<RedisCacheNotify<DistributedTaskCancelation>>.Instance);
        var publisher = new RedisCacheNotify<DistributedTaskCancelation>(client, NullLogger<RedisCacheNotify<DistributedTaskCancelation>>.Instance);
        var received = new ConcurrentQueue<string>();
        Action<DistributedTaskCancelation> onChange = item => received.Enqueue(item.Id);

        var failedCall = () => subscriber.SubscribeAsync(onChange, CacheNotifyAction.Remove);
        (await failedCall.Should().ThrowAsync<Exception>()).Which.Should().Match<Exception>(e => e is RedisException || e is TimeoutException);

        await using var redis = RedisStub.Start(port);
        (await PollAsync(() => connections.GetConnection().IsConnected && redis.SubscriberCount > 0)).Should().BeTrue();
        await subscriber.SubscribeAsync(onChange, CacheNotifyAction.Remove);
        await publisher.PublishAsync(new DistributedTaskCancelation { Id = "first" }, CacheNotifyAction.Remove);
        await publisher.PublishAsync(new DistributedTaskCancelation { Id = "second" }, CacheNotifyAction.Remove);

        (await PollAsync(() => received.Count >= 2 && received.Contains("second"))).Should().BeTrue();
        received.Should().BeEquivalentTo("first", "second");
    }

    [Fact]
    public async Task RedisCacheNotify_TaskHandlerSubscribeFailedWhileRedisWasDownThenSucceeded_DeliversEachLaterMessageOnce()
    {
        var port = RedisStub.ReservePort();
        using var connections = CreateConnections(port);
        var client = CreateClient(connections);
        var subscriber = new RedisCacheNotify<DistributedTaskCancelation>(client, NullLogger<RedisCacheNotify<DistributedTaskCancelation>>.Instance);
        var publisher = new RedisCacheNotify<DistributedTaskCancelation>(client, NullLogger<RedisCacheNotify<DistributedTaskCancelation>>.Instance);
        var received = new ConcurrentQueue<string>();
        Func<DistributedTaskCancelation, Task> onChange = item =>
        {
            received.Enqueue(item.Id);

            return Task.CompletedTask;
        };

        var failedCall = () => subscriber.Subscribe(onChange, CacheNotifyAction.Remove);
        failedCall.Should().Throw<Exception>().Which.Should().Match<Exception>(e => e is RedisException || e is TimeoutException);

        await using var redis = RedisStub.Start(port);
        (await PollAsync(() => connections.GetConnection().IsConnected && redis.SubscriberCount > 0)).Should().BeTrue();
        subscriber.Subscribe(onChange, CacheNotifyAction.Remove);
        await publisher.PublishAsync(new DistributedTaskCancelation { Id = "first" }, CacheNotifyAction.Remove);
        await publisher.PublishAsync(new DistributedTaskCancelation { Id = "second" }, CacheNotifyAction.Remove);

        (await PollAsync(() => received.Count >= 2 && received.Contains("second"))).Should().BeTrue();
        received.Should().BeEquivalentTo("first", "second");
    }

    [Fact]
    public async Task RedisCacheNotify_UnsubscribeFromOneOfTwoActions_LeavesTheChannelAndStopsBothHandlers()
    {
        var port = RedisStub.ReservePort();
        await using var redis = RedisStub.Start(port);
        using var subscriberConnections = CreateConnections(port);
        using var publisherConnections = CreateConnections(port);
        var subscriber = new RedisCacheNotify<DistributedTaskCancelation>(CreateClient(subscriberConnections), NullLogger<RedisCacheNotify<DistributedTaskCancelation>>.Instance);
        var publisher = new RedisCacheNotify<DistributedTaskCancelation>(CreateClient(publisherConnections), NullLogger<RedisCacheNotify<DistributedTaskCancelation>>.Instance);
        var channel = $"asc:channel:{typeof(DistributedTaskCancelation).FullName}".ToLowerInvariant();
        var inserted = new ConcurrentQueue<string>();
        var updated = new ConcurrentQueue<string>();
        Action<DistributedTaskCancelation> onInsert = item => inserted.Enqueue(item.Id);
        Action<DistributedTaskCancelation> onUpdate = item => updated.Enqueue(item.Id);
        await subscriber.SubscribeAsync(onInsert, CacheNotifyAction.Insert);
        await subscriber.SubscribeAsync(onUpdate, CacheNotifyAction.Update);
        await publisher.PublishAsync(new DistributedTaskCancelation { Id = "insert before" }, CacheNotifyAction.Insert);
        await publisher.PublishAsync(new DistributedTaskCancelation { Id = "update before" }, CacheNotifyAction.Update);
        (await PollAsync(() => !inserted.IsEmpty && !updated.IsEmpty)).Should().BeTrue();

        redis.HasSubscriber(channel).Should().BeTrue();

        subscriber.Unsubscribe(CacheNotifyAction.Insert);

        (await PollAsync(() => !redis.HasSubscriber(channel))).Should().BeTrue("the channel belongs to the type, not to the action");

        // a new subscription shows that a message published after the one below has arrived, so the old handlers had their chance
        var resubscribed = new ConcurrentQueue<string>();
        await publisher.PublishAsync(new DistributedTaskCancelation { Id = "update while unsubscribed" }, CacheNotifyAction.Update);
        await subscriber.SubscribeAsync(item => resubscribed.Enqueue(item.Id), CacheNotifyAction.Any);
        await publisher.PublishAsync(new DistributedTaskCancelation { Id = "update after" }, CacheNotifyAction.Update);
        (await PollAsync(() => !resubscribed.IsEmpty)).Should().BeTrue();

        resubscribed.Should().Equal("update after");
        inserted.Should().Equal("insert before");
        updated.Should().Equal("update before");
    }

    private static RedisConnectionPoolManager CreateConnections(int port)
    {
        return new RedisConnectionPoolManager(CreateConfiguration(port), NullLogger<RedisConnectionPoolManager>.Instance);
    }

    private static RedisClient CreateClient(RedisConnectionPoolManager connections)
    {
        return new RedisClient(connections, new RedisProtobufSerializer(), CreateConfiguration(0));
    }

    // the keys of buildtools/config/redis.json, with timeouts short enough for a test
    private static RedisConfiguration CreateConfiguration(int port) => new()
    {
        Hosts = [new RedisHost { Host = "127.0.0.1", Port = port }],
        ConnectTimeout = 1000,
        SyncTimeout = 1000,
        ConnectRetry = 2,
        Database = 0,
        PoolSize = 1
    };

    private static async Task<bool> PollAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + _deadline;

        while (true)
        {
            var met = condition();
            if (met || DateTime.UtcNow >= deadline)
            {
                return met;
            }

            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>
    /// Speaks as much RESP2 as StackExchange.Redis needs to connect, subscribe and publish; any other command gets an error reply.
    /// </summary>
    private sealed class RedisStub : IAsyncDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _stop = new();
        private readonly ConcurrentDictionary<Connection, byte> _connections = new();
        private readonly Task _accepting;

        private RedisStub(int port)
        {
            _listener = new TcpListener(IPAddress.Loopback, port);
            _listener.Start();
            _accepting = AcceptAsync();
        }

        public int SubscriberCount => _connections.Keys.Count(connection => !connection.Subscriptions.IsEmpty);

        public static int ReservePort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();

            return port;
        }

        public static RedisStub Start(int port) => new(port);

        public bool HasSubscriber(string channelOrPattern) => _connections.Keys.Any(connection => connection.Subscriptions.ContainsKey(channelOrPattern));

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            _listener.Stop();
            foreach (var connection in _connections.Keys)
            {
                connection.Dispose();
            }

            await _accepting;
            _stop.Dispose();
        }

        private async Task AcceptAsync()
        {
            while (true)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync(_stop.Token);
                }
                catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException)
                {
                    // the stub is stopping
                    return;
                }

                var connection = new Connection(client);
                _connections[connection] = 0;
                _ = ServeAsync(connection);
            }
        }

        private async Task ServeAsync(Connection connection)
        {
            try
            {
                while (await connection.ReadCommandAsync(_stop.Token) is { } command)
                {
                    await HandleAsync(connection, command);
                }
            }
            catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
            {
                // the client closed the connection or the stub is stopping
            }
            finally
            {
                _connections.TryRemove(connection, out _);
                connection.Dispose();
            }
        }

        private async Task HandleAsync(Connection connection, List<byte[]> command)
        {
            var name = Encoding.ASCII.GetString(command[0]).ToUpperInvariant();
            switch (name)
            {
                case "PING":
                    await connection.WriteAsync(connection.Subscriptions.IsEmpty ? "+PONG\r\n"u8.ToArray() : Array(Bulk("pong"), Bulk("")));
                    break;
                case "ECHO":
                    await connection.WriteAsync(Bulk(command[1]));
                    break;
                case "INFO":
                    await connection.WriteAsync(Bulk("# Server\r\nredis_version:7.2.4\r\nredis_mode:standalone\r\n# Replication\r\nrole:master\r\n"));
                    break;
                case "CONFIG":
                    await connection.WriteAsync("*0\r\n"u8.ToArray());
                    break;
                case "CLIENT":
                    await connection.WriteAsync(Encoding.ASCII.GetString(command[1]).Equals("ID", StringComparison.OrdinalIgnoreCase)
                        ? ":1\r\n"u8.ToArray()
                        : "+OK\r\n"u8.ToArray());
                    break;
                case "SELECT":
                case "QUIT":
                    await connection.WriteAsync("+OK\r\n"u8.ToArray());
                    break;
                case "GET":
                    await connection.WriteAsync("$-1\r\n"u8.ToArray());
                    break;
                case "SUBSCRIBE":
                case "PSUBSCRIBE":
                    foreach (var target in command.Skip(1))
                    {
                        connection.Subscriptions[Encoding.UTF8.GetString(target)] = name == "PSUBSCRIBE";
                        await connection.WriteAsync(Array(Bulk(name.ToLowerInvariant()), Bulk(target), Integer(connection.Subscriptions.Count)));
                    }

                    break;
                case "UNSUBSCRIBE":
                case "PUNSUBSCRIBE":
                    foreach (var target in command.Skip(1))
                    {
                        connection.Subscriptions.TryRemove(Encoding.UTF8.GetString(target), out _);
                        await connection.WriteAsync(Array(Bulk(name.ToLowerInvariant()), Bulk(target), Integer(connection.Subscriptions.Count)));
                    }

                    break;
                case "PUBLISH":
                    await connection.WriteAsync(Integer(await PublishAsync(command[1], command[2])));
                    break;
                default:
                    await connection.WriteAsync(Encoding.ASCII.GetBytes($"-ERR unknown command '{name}'\r\n"));
                    break;
            }
        }

        private async Task<int> PublishAsync(byte[] channel, byte[] message)
        {
            var channelName = Encoding.UTF8.GetString(channel);
            var delivered = 0;

            foreach (var connection in _connections.Keys)
            {
                foreach (var (target, isPattern) in connection.Subscriptions)
                {
                    if (!isPattern && target == channelName)
                    {
                        await connection.WriteAsync(Array(Bulk("message"), Bulk(channel), Bulk(message)));
                        delivered++;
                    }
                    else if (isPattern && Regex.IsMatch(channelName, "^" + Regex.Escape(target).Replace("\\*", ".*").Replace("\\?", ".") + "$"))
                    {
                        await connection.WriteAsync(Array(Bulk("pmessage"), Bulk(target), Bulk(channel), Bulk(message)));
                        delivered++;
                    }
                }
            }

            return delivered;
        }

        private static byte[] Bulk(string value) => Bulk(Encoding.UTF8.GetBytes(value));

        private static byte[] Bulk(byte[] value) => [.. Encoding.ASCII.GetBytes($"${value.Length}\r\n"), .. value, .. "\r\n"u8];

        private static byte[] Integer(int value) => Encoding.ASCII.GetBytes($":{value}\r\n");

        private static byte[] Array(params byte[][] items) => [.. Encoding.ASCII.GetBytes($"*{items.Length}\r\n"), .. items.SelectMany(item => item)];

        private sealed class Connection(TcpClient client) : IDisposable
        {
            private readonly NetworkStream _network = client.GetStream();
            private readonly BufferedStream _reader = new(client.GetStream());
            private readonly SemaphoreSlim _writing = new(1, 1);

            public ConcurrentDictionary<string, bool> Subscriptions { get; } = new();

            public async Task<List<byte[]>?> ReadCommandAsync(CancellationToken cancellationToken)
            {
                var header = await ReadLineAsync(cancellationToken);
                if (header is null)
                {
                    return null;
                }

                var count = int.Parse(header.AsSpan(1), CultureInfo.InvariantCulture);
                var command = new List<byte[]>(count);
                for (var i = 0; i < count; i++)
                {
                    var length = int.Parse((await ReadLineAsync(cancellationToken))!.AsSpan(1), CultureInfo.InvariantCulture);
                    var value = new byte[length + 2];
                    await _reader.ReadExactlyAsync(value, cancellationToken);
                    command.Add(value[..length]);
                }

                return command;
            }

            public async Task WriteAsync(byte[] reply)
            {
                await _writing.WaitAsync();
                try
                {
                    await _network.WriteAsync(reply);
                }
                finally
                {
                    _writing.Release();
                }
            }

            public void Dispose()
            {
                client.Dispose();
            }

            private async Task<string?> ReadLineAsync(CancellationToken cancellationToken)
            {
                var line = new StringBuilder();
                var buffer = new byte[1];
                while (true)
                {
                    if (await _reader.ReadAsync(buffer, cancellationToken) == 0)
                    {
                        return null;
                    }

                    if (buffer[0] == '\n')
                    {
                        return line.ToString().TrimEnd('\r');
                    }

                    line.Append((char)buffer[0]);
                }
            }
        }
    }
}
