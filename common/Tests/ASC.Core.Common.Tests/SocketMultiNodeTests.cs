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
/// Several Web.Studio processes serving the hub behind one balancer, as two Kestrel hosts of the real
/// <see cref="SocketHost"/> on one <see cref="MemoryCacheNotify{T}"/>, the transport the processes share. A client is
/// connected to one of them only, the way the frontend connects (WebSocket first, no session id); a server event comes
/// from a third process, the way Files sends one; and a client's relay reaches the clients of the other process.
/// </summary>
[Trait("Category", "Socket")]
public sealed class SocketMultiNodeTests : IAsyncLifetime
{
    private const string Room = "DIR-7";

    private static readonly HttpClient _http = new();

    private readonly MemoryCacheNotify<SocketEventItem> _events = new();
    private readonly MemoryCacheNotify<SocketBroadcastItem> _broadcasts = new();
    private readonly List<Node> _nodes = [];

    public async ValueTask InitializeAsync()
    {
        _nodes.Add(await Node.StartAsync(_events, _broadcasts));
        _nodes.Add(await Node.StartAsync(_events, _broadcasts));
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var node in _nodes)
        {
            await node.DisposeAsync();
        }
    }

    [Fact]
    public async Task ServerEvent_OfAnotherService_ReachesTheClientsOfEveryProcess()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var onFirst = await SocketClient.ConnectAsync(_nodes[0].Address, ct);
        await using var onSecond = await SocketClient.ConnectAsync(_nodes[1].Address, ct);
        await onFirst.SendAsync($"42[\"subscribe\",{{\"roomParts\":\"{Room}\"}}]", ct);
        await onSecond.SendAsync($"42[\"subscribe\",{{\"roomParts\":\"{Room}\"}}]", ct);
        var files = new SocketCluster(_events, _broadcasts, NullLogger<SocketCluster>.Instance);
        var body = "{\"room\":\"1-DIR-7\",\"id\":11,\"data\":\"{}\"}"u8.ToArray();

        // A subscribe has no answer: send the event until it arrives, on a deadline.
        var first = onFirst.WaitForAsync("s:modify-folder", ct);
        var second = onSecond.WaitForAsync("s:modify-folder", ct);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!(first.IsCompleted && second.IsCompleted) && DateTime.UtcNow < deadline)
        {
            await files.PublishEventAsync("files", "create-file", body);
            await Task.WhenAny(Task.WhenAll(first, second), Task.Delay(200, ct));
        }

        first.IsCompletedSuccessfully.Should().BeTrue("the client of the first process is in the room");
        second.IsCompletedSuccessfully.Should().BeTrue("the client of the second process is in the room");

        // Once per client: what is left of the retries above is read first, then one event is published alone.
        await files.PublishEventAsync("files", "create-file", "{\"room\":\"1-DIR-7\",\"id\":12}"u8.ToArray());
        await files.PublishEventAsync("files", "create-file", "{\"room\":\"1-DIR-7\",\"id\":13}"u8.ToArray());
        foreach (var client in new[] { onFirst, onSecond })
        {
            (await client.CountUntilAsync("\"id\":12", "\"id\":13", ct)).Should().Be(1);
        }
        (await second).Should().Contain("\"cmd\":\"create\"").And.Contain("\"id\":11");
    }

    [Fact]
    public async Task ServerEvent_ThatDisconnectsAUser_EndsTheSocketsOfEveryProcess()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var onFirst = await SocketClient.ConnectAsync(_nodes[0].Address, ct);
        await using var onSecond = await SocketClient.ConnectAsync(_nodes[1].Address, ct);
        var people = new SocketCluster(_events, _broadcasts, NullLogger<SocketCluster>.Instance);

        await people.PublishEventAsync("files", "change-my-type", "{\"tenantId\":1,\"user\":{\"id\":\"u1\"},\"admin\":false}"u8.ToArray());

        foreach (var client in new[] { onFirst, onSecond })
        {
            await client.WaitForAsync("s:change-my-type", ct);
            (await client.WaitForPrefixAsync("41", ct)).Should().Be("41");
        }
    }

    [Fact]
    public async Task Relay_OfAClient_ReachesTheClientsOfTheOtherProcess()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var sender = await SocketClient.ConnectAsync(_nodes[0].Address, ct);
        await using var listener = await SocketClient.ConnectAsync(_nodes[1].Address, ct);
        await listener.SendAsync($"42[\"subscribe\",{{\"roomParts\":\"{Room}\"}}]", ct);

        var received = listener.WaitForAsync("refresh-folder", ct);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!received.IsCompleted && DateTime.UtcNow < deadline)
        {
            await sender.SendAsync("42[\"refresh-folder\",7]", ct);
            await Task.WhenAny(received, Task.Delay(200, ct));
        }

        received.IsCompletedSuccessfully.Should().BeTrue("the relay goes to the other process through the backplane");
        (await received).Should().Be("42[\"refresh-folder\",7]");
    }

    [Fact]
    public async Task PollingSession_OfOneProcess_IsUnknownToTheOther()
    {
        // The Engine.IO session lives in the process that opened it, as it did in the Node service: polling (the
        // transport a client with an Authorization header starts on) needs every request of a session on the same
        // process, which only a sticky balancer gives. A WebSocket is one connection and needs nothing.
        var ct = TestContext.Current.CancellationToken;
        var open = await _http.GetStringAsync($"{_nodes[0].Address}/socket.io/?EIO=4&transport=polling", ct);
        var sid = JsonDocument.Parse(open[1..]).RootElement.GetProperty("sid").GetString();

        // A CONNECT to answer: a poll of a session with nothing queued waits for the next ping.
        using var connect = await _http.PostAsync($"{_nodes[0].Address}/socket.io/?EIO=4&transport=polling&sid={sid}", new StringContent("40"), ct);
        using var sameProcess = await _http.GetAsync($"{_nodes[0].Address}/socket.io/?EIO=4&transport=polling&sid={sid}", ct);
        using var otherProcess = await _http.GetAsync($"{_nodes[1].Address}/socket.io/?EIO=4&transport=polling&sid={sid}", ct);

        sameProcess.StatusCode.Should().Be(HttpStatusCode.OK);
        otherProcess.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Process_ThatStops_ClosesItsSocketsAtOnceAndDoesNotWaitForTheShutdownTimeout()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var client = await SocketClient.ConnectAsync(_nodes[0].Address, ct);
        var open = await _http.GetStringAsync($"{_nodes[0].Address}/socket.io/?EIO=4&transport=polling", ct);
        var sid = JsonDocument.Parse(open[1..]).RootElement.GetProperty("sid").GetString();
        var poll = _http.GetAsync($"{_nodes[0].Address}/socket.io/?EIO=4&transport=polling&sid={sid}", ct);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        await _nodes[0].StopAsync();

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(15), "the host gives its requests 30 seconds");
        await client.Closed.WaitAsync(TimeSpan.FromSeconds(10), ct);
        (await (await poll).Content.ReadAsStringAsync(ct)).Should().Be("1");
    }

    [Fact]
    public async Task UpgradedSession_AnswersNoPollAndNoSecondWebSocket()
    {
        var ct = TestContext.Current.CancellationToken;
        var url = $"{_nodes[0].Address}/socket.io/?EIO=4&transport=polling";
        var open = await _http.GetStringAsync(url, ct);
        var sid = JsonDocument.Parse(open[1..]).RootElement.GetProperty("sid").GetString();
        var webSocketUrl = new Uri($"{_nodes[0].Address.Replace("http", "ws", StringComparison.Ordinal)}/socket.io/?EIO=4&transport=websocket&sid={sid}");
        using var upgrade = new ClientWebSocket();
        await upgrade.ConnectAsync(webSocketUrl, ct);

        using var whileProbed = new ClientWebSocket();
        await ((Func<Task>)(() => whileProbed.ConnectAsync(webSocketUrl, ct))).Should().ThrowAsync<WebSocketException>();

        await upgrade.SendAsync("2probe"u8.ToArray(), WebSocketMessageType.Text, true, ct);
        var buffer = new byte[1024];
        var answer = await upgrade.ReceiveAsync(buffer, ct);
        Encoding.UTF8.GetString(buffer, 0, answer.Count).Should().Be("3probe");
        await upgrade.SendAsync("5"u8.ToArray(), WebSocketMessageType.Text, true, ct);
        await upgrade.SendAsync("40"u8.ToArray(), WebSocketMessageType.Text, true, ct);
        answer = await upgrade.ReceiveAsync(buffer, ct);
        Encoding.UTF8.GetString(buffer, 0, answer.Count).Should().StartWith("40");

        using var get = await _http.GetAsync($"{url}&sid={sid}", ct);
        using var post = await _http.PostAsync($"{url}&sid={sid}", new StringContent("42[\"x\"]"), ct);

        get.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        post.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>The proxy finds the process by the mark, which every later request of the session carries.</summary>
    [Fact]
    public async Task NodeAddress_Set_MarksTheSessionIdAndTheSessionWorks()
    {
        var ct = TestContext.Current.CancellationToken;
        var logger = new RecordingLogger<SocketHost>();
        await using var node = await Node.StartAsync(_events, _broadcasts, "10.244.1.126", logger);
        var url = $"{node.Address}/socket.io/?EIO=4&transport=polling";

        var open = await _http.GetStringAsync(url, ct);
        var sid = JsonDocument.Parse(open[1..]).RootElement.GetProperty("sid").GetString();
        using var connect = await _http.PostAsync($"{url}&sid={sid}", new StringContent("40"), ct);
        var answer = await _http.GetStringAsync($"{url}&sid={sid}", ct);
        using var upgrade = new ClientWebSocket();
        await upgrade.ConnectAsync(new Uri($"{node.Address.Replace("http", "ws", StringComparison.Ordinal)}/socket.io/?EIO=4&transport=websocket&sid={sid}"), ct);

        sid.Should().MatchRegex(@"^d457819a\.[A-Za-z0-9_-]{20}$");
        connect.StatusCode.Should().Be(HttpStatusCode.OK);
        answer.Should().StartWith("40{");
        upgrade.State.Should().Be(WebSocketState.Open);
        logger.Warnings.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("studio-0", true)]
    public async Task NodeAddress_MissingOrInvalid_LeavesTheSessionIdUnmarked(string? address, bool warns)
    {
        var logger = new RecordingLogger<SocketHost>();
        await using var node = await Node.StartAsync(_events, _broadcasts, address, logger);

        var open = await _http.GetStringAsync($"{node.Address}/socket.io/?EIO=4&transport=polling", TestContext.Current.CancellationToken);

        JsonDocument.Parse(open[1..]).RootElement.GetProperty("sid").GetString().Should().MatchRegex("^[A-Za-z0-9_-]{20}$");
        logger.Warnings.Should().HaveCount(warns ? 1 : 0);
    }

    /// <summary>One Web.Studio process: its <see cref="SocketHost"/>, the endpoint and the <see cref="SocketService"/>.</summary>
    private sealed class Node : IAsyncDisposable
    {
        private readonly WebApplication _app;

        private Node(WebApplication app)
        {
            _app = app;
            Address = app.Urls.First();
        }

        public string Address { get; }

        public static async Task<Node> StartAsync(ICacheNotify<SocketEventItem> events, ICacheNotify<SocketBroadcastItem> broadcasts, string? address = null, ILogger<SocketHost>? logger = null)
        {
            // Not the environment of the test run: an IDE may set Development, where the host checks at its start that every
            // service can be built, and the ones that read the caller from the portal are not registered here.
            var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Configuration["SOCKET_NODE_ADDRESS"] = address;
            if (logger is not null)
            {
                builder.Services.AddSingleton(logger);
            }
            builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(30));

            // The services of Web.Studio as it registers them, so that they start and stop in the host's own order.
            builder.Services.AddSingleton(events);
            builder.Services.AddSingleton(broadcasts);
            builder.Services.AddSingleton<SocketCluster>();
            builder.Services.AddSingleton(System.Threading.Channels.Channel.CreateUnbounded<SocketData>().Reader);
            builder.Services.AddHostedService<SocketService>();
            builder.Services.AddDocSpaceSocket();
            var app = builder.Build();

            // Every client is a user of portal 1; who may connect is SocketHandshakeRulesTests' subject.
            app.Services.GetRequiredService<SocketHost>().Server.Engine.AuthorizeHandshake =
                _ => ValueTask.FromResult(new HandshakeDecision(true, new SocketUser("u1", 1)));
            app.MapDocSpaceSocket();
            await app.StartAsync();

            return new Node(app);
        }

        public Task StopAsync() => _app.StopAsync();

        public ValueTask DisposeAsync() => _app.DisposeAsync();
    }

    /// <summary>A socket.io client on a WebSocket, as socket.io-client connects with <c>transports: ["websocket", ...]</c>.</summary>
    private sealed class SocketClient : IAsyncDisposable
    {
        private readonly ClientWebSocket _socket = new();
        private readonly System.Threading.Channels.Channel<string> _messages = System.Threading.Channels.Channel.CreateUnbounded<string>();
        private readonly CancellationTokenSource _closed = new();
        private Task _reading = Task.CompletedTask;

        /// <summary>Completes when the connection ends.</summary>
        public Task Closed => _reading;

        public static async Task<SocketClient> ConnectAsync(string address, CancellationToken ct)
        {
            var client = new SocketClient();
            await client._socket.ConnectAsync(new Uri($"{address.Replace("http", "ws", StringComparison.Ordinal)}/socket.io/?EIO=4&transport=websocket"), ct);
            client._reading = client.ReadAsync();
            await client.SendAsync("40", ct);
            await client.WaitForPrefixAsync("40", ct);
            return client;
        }

        public Task SendAsync(string message, CancellationToken ct) =>
            _socket.SendAsync(Encoding.UTF8.GetBytes(message), WebSocketMessageType.Text, true, ct);

        /// <summary>The first event message whose event name is <paramref name="eventName"/>.</summary>
        public Task<string> WaitForAsync(string eventName, CancellationToken ct) => WaitForPrefixAsync($"42[\"{eventName}\"", ct);

        /// <summary>How many messages hold <paramref name="text"/> before the first that holds <paramref name="last"/>.</summary>
        public async Task<int> CountUntilAsync(string text, string last, CancellationToken ct)
        {
            using var deadline = Deadline(ct);
            var count = 0;
            await foreach (var message in _messages.Reader.ReadAllAsync(deadline.Token))
            {
                if (message.Contains(last, StringComparison.Ordinal))
                {
                    return count;
                }
                count += message.Contains(text, StringComparison.Ordinal) ? 1 : 0;
            }

            throw new InvalidOperationException("The socket closed before " + last);
        }

        /// <summary>A wait that ends by itself: a message that never comes fails the test, not the run.</summary>
        private static CancellationTokenSource Deadline(CancellationToken ct)
        {
            var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(20));
            return deadline;
        }

        /// <summary>The first message that starts with <paramref name="prefix"/>.</summary>
        public async Task<string> WaitForPrefixAsync(string prefix, CancellationToken ct)
        {
            using var deadline = Deadline(ct);
            await foreach (var message in _messages.Reader.ReadAllAsync(deadline.Token))
            {
                if (message.StartsWith(prefix, StringComparison.Ordinal))
                {
                    return message;
                }
            }

            throw new InvalidOperationException("The socket closed before " + prefix);
        }

        private async Task ReadAsync()
        {
            var buffer = new byte[64 * 1024];
            try
            {
                while (!_closed.IsCancellationRequested)
                {
                    var result = await _socket.ReceiveAsync(buffer, _closed.Token);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        break;
                    }

                    var message = Encoding.UTF8.GetString(buffer, 0, result.Count);
                    if (message == "2")
                    {
                        await SendAsync("3", _closed.Token);
                        continue;
                    }

                    await _messages.Writer.WriteAsync(message, _closed.Token);
                }
            }
            catch (OperationCanceledException)
            {
                // Disposed.
            }
            catch (WebSocketException)
            {
                // The server went away.
            }
            finally
            {
                _messages.Writer.TryComplete();
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _closed.CancelAsync();
            await _reading;
            _socket.Dispose();
            _closed.Dispose();
        }
    }
}
