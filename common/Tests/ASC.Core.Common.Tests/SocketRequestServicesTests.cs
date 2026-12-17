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
/// The request of a WebSocket lasts as long as the session: the services of its scope are released once the socket is
/// open, and the session works without them.
/// </summary>
[Trait("Category", "Socket")]
public class SocketRequestServicesTests
{
    private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task WebSocketSession_Open_KeepsNoServiceOfItsRequest(bool upgrade, bool disposeFails)
    {
        var token = TestContext.Current.CancellationToken;
        var requests = new ConcurrentQueue<(HttpContext Context, RequestService Service)>();
        await using var app = await StartAsync(requests, disposeFails);
        var address = app.Urls.Single() + "/socket.io/?EIO=4&transport=";

        var sid = "";
        if (upgrade)
        {
            var open = await _http.GetStringAsync(address + "polling", token);
            sid = "&sid=" + JsonDocument.Parse(open[1..]).RootElement.GetProperty("sid").GetString();
        }

        using var client = new ClientWebSocket();
        await client.ConnectAsync(new Uri(address.Replace("http://", "ws://") + "websocket" + sid), token);
        if (upgrade)
        {
            await SendAsync(client, "2probe", token);
            (await ReceiveAsync(client, token)).Should().Be("3probe");
            await SendAsync(client, "5", token);
        }
        else
        {
            (await ReceiveAsync(client, token)).Should().StartWith("0{");
        }

        // The request of the WebSocket is the last one, and it is still running.
        var (context, service) = requests.Last();
        context.WebSockets.IsWebSocketRequest.Should().BeTrue();
        service.Disposed.Should().BeTrue();
        if (!disposeFails)
        {
            context.RequestServices.Should().BeNull();
        }

        await SendAsync(client, "40", token);
        (await ReceiveAsync(client, token)).Should().StartWith("40{");
    }

    [Fact]
    public async Task RequestServices_DisposeFails_WarnsOncePerMinute()
    {
        var logger = new RecordingLogger();
        await using var app = await StartAsync([], disposeFails: true, logger: logger);

        for (var i = 0; i < 2; i++)
        {
            using var client = await OpenWebSocketAsync(app, TestContext.Current.CancellationToken);
        }

        logger.Warnings.Should().ContainSingle();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WebSocketSession_Opened_RunsAfterThePipelineHasReturned(bool upgrade)
    {
        var token = TestContext.Current.CancellationToken;
        var returned = 0;
        await using var app = await StartAsync([], disposeFails: false, async (context, next) =>
        {
            await next(context);
            Interlocked.Increment(ref returned);
        });
        var address = app.Urls.Single() + "/socket.io/?EIO=4&transport=";

        var sid = "";
        if (upgrade)
        {
            var open = await _http.GetStringAsync(address + "polling", token);
            sid = "&sid=" + JsonDocument.Parse(open[1..]).RootElement.GetProperty("sid").GetString();
        }
        var before = Volatile.Read(ref returned);

        using var client = new ClientWebSocket();
        await client.ConnectAsync(new Uri(address.Replace("http://", "ws://") + "websocket" + sid), token);
        Volatile.Read(ref returned).Should().Be(before + 1);

        await SendAsync(client, upgrade ? "2probe" : "40", token);
        (await ReceiveAsync(client, token)).Should().StartWith(upgrade ? "3probe" : "0{");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WebSocketRequest_PipelineStepRefuses_OpensNoSession(bool before)
    {
        var token = TestContext.Current.CancellationToken;
        SocketIoServer? server = null;
        await using var app = await StartAsync([], disposeFails: false, async (context, next) =>
        {
            if (!before)
            {
                await next(context);
            }
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
        }, created => server = created);

        using var client = new ClientWebSocket();
        client.Options.CollectHttpResponseDetails = true;
        var connect = () => client.ConnectAsync(new Uri(app.Urls.Single().Replace("http://", "ws://") + "/socket.io/?EIO=4&transport=websocket"), token);

        await connect.Should().ThrowAsync<WebSocketException>();
        client.HttpStatusCode.Should().Be(HttpStatusCode.Forbidden);
        server!.Engine.ConnectionCount.Should().Be(0);
    }

    [Fact]
    public async Task WebSocketSession_MessageLongerThanTheBuffer_ArrivesWhole()
    {
        var token = TestContext.Current.CancellationToken;
        await using var app = await StartAsync([], disposeFails: false);

        using var client = new ClientWebSocket();
        await client.ConnectAsync(new Uri(app.Urls.Single().Replace("http://", "ws://") + "/socket.io/?EIO=4&transport=websocket"), token);
        await ReceiveAsync(client, token);
        await SendAsync(client, "40", token);
        await ReceiveAsync(client, token);

        // Two bytes a character: a part may end inside one.
        var text = "a" + new string('\u044f', 5_000);
        await SendAsync(client, "42" + JsonSerializer.Serialize(new object[] { "echo", text }), token);

        var answer = await ReceiveAsync(client, token);
        JsonDocument.Parse(answer[2..]).RootElement[1].GetString().Should().Be(text);
    }

    [Theory]
    [InlineData("/socket.io", HttpStatusCode.OK)]
    [InlineData("/socket.io/", HttpStatusCode.OK)]
    [InlineData("/socket.io/portal", HttpStatusCode.NotFound)]
    [InlineData("/socket.io/settings", HttpStatusCode.NotFound)]
    [InlineData("/socket.io/x/@self", HttpStatusCode.NotFound)]
    public async Task SocketIoEndpoint_LongerPath_IsNotServed(string path, HttpStatusCode expected)
    {
        // TenantStatusFilter lets a path that ends with "portal", "settings" or "@self" through while a portal is restored.
        await using var app = await StartAsync([], disposeFails: false);

        using var answer = await _http.GetAsync($"{app.Urls.Single()}{path}?EIO=4&transport=polling", TestContext.Current.CancellationToken);

        answer.StatusCode.Should().Be(expected);
    }

    [Fact]
    public async Task PollingSession_WithoutAnUpgrade_IsAnsweredByItsPolls()
    {
        var token = TestContext.Current.CancellationToken;
        await using var app = await StartAsync([], disposeFails: false);
        var address = app.Urls.Single() + "/socket.io/?EIO=4&transport=polling";
        var open = await _http.GetStringAsync(address, token);
        address += "&sid=" + JsonDocument.Parse(open[1..]).RootElement.GetProperty("sid").GetString();

        using (await _http.PostAsync(address, new StringContent("40"), token)) { }
        (await _http.GetStringAsync(address, token)).Should().StartWith("40{");
        using (await _http.PostAsync(address, new StringContent("42[\"echo\",1]\u001e42[\"echo\",2]"), token)) { }

        (await _http.GetStringAsync(address, token)).Should().Be("42[\"echo\",1]\u001e42[\"echo\",2]");
    }

    [Fact]
    public async Task WebSocketSession_MessageOverThePayloadLimit_Ends()
    {
        var token = TestContext.Current.CancellationToken;
        SocketIoServer? server = null;
        await using var app = await StartAsync([], disposeFails: false, created: created => server = created, options: new EngineIoOptions { MaxPayload = 5_000 });
        using var client = await OpenWebSocketAsync(app, token);
        var connection = server!.Engine.Connections.Single();

        await SendAsync(client, "42[\"echo\",\"" + new string('a', 5_000 - 13) + "\"]", token);
        (await ReceiveAsync(client, token)).Should().StartWith("42[\"echo\"");
        connection.IsClosed.Should().BeFalse();

        await SendAsync(client, "42[\"echo\",\"" + new string('a', 5_000 - 12) + "\"]", token);
        await connection.Closed.WaitAsync(TimeSpan.FromSeconds(10), token);
    }

    /// <summary>
    /// What the close of a session rests on in the WebSocket of the server: a cancelled receive ends the socket of a peer
    /// that never answers the close frame.
    /// </summary>
    [Fact]
    public async Task Close_PeerNeverAnswersTheCloseFrame_EndsTheConnectionAfterTheGracePeriod()
    {
        var token = TestContext.Current.CancellationToken;
        SocketIoServer? server = null;
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var app = await StartAsync([], disposeFails: false, WatchConnection(ended), created => server = created, new EngineIoOptions { CloseGracePeriod = TimeSpan.FromSeconds(1) });
        // ClientWebSocket answers a close frame only when it reads one, and this client stops reading.
        using var client = await OpenWebSocketAsync(app, token);

        server!.Engine.Connections.Single().Close("ping timeout");

        await ended.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
        server.Engine.ConnectionCount.Should().Be(0);
    }

    /// <summary>
    /// The same while the server is inside a send the peer does not read: the close frame is asked for during that send,
    /// and the session still ends.
    /// </summary>
    [Fact]
    public async Task Close_DuringASendThePeerDoesNotRead_EndsTheConnection()
    {
        var token = TestContext.Current.CancellationToken;
        SocketIoServer? server = null;
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var app = await StartAsync([], disposeFails: false, WatchConnection(ended), created => server = created, new EngineIoOptions { CloseGracePeriod = TimeSpan.FromSeconds(1), MaxQueuedCharacters = 100_000_000 });
        using var client = await OpenWebSocketAsync(app, token);
        var connection = server!.Engine.Connections.Single();
        for (var i = 0; i < 20; i++)
        {
            connection.SendMessage("2[\"" + new string('a', 1_000_000) + "\"]").Should().BeTrue();
        }
        await Task.Delay(TimeSpan.FromMilliseconds(500), token);
        ended.Task.IsCompleted.Should().BeFalse();

        connection.Close("ping timeout");

        await ended.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
        server.SocketCount.Should().Be(0);
    }

    private static Func<HttpContext, RequestDelegate, Task> WatchConnection(TaskCompletionSource ended) => (context, next) =>
    {
        context.Features.Get<Microsoft.AspNetCore.Connections.Features.IConnectionLifetimeFeature>()!.ConnectionClosed.Register(() => ended.TrySetResult());
        return next(context);
    };

    private static async Task<ClientWebSocket> OpenWebSocketAsync(WebApplication app, CancellationToken token)
    {
        var client = new ClientWebSocket();
        await client.ConnectAsync(new Uri(app.Urls.Single().Replace("http://", "ws://") + "/socket.io/?EIO=4&transport=websocket"), token);
        (await ReceiveAsync(client, token)).Should().StartWith("0{");
        await SendAsync(client, "40", token);
        (await ReceiveAsync(client, token)).Should().StartWith("40{");
        return client;
    }

    private static async Task<WebApplication> StartAsync(
        ConcurrentQueue<(HttpContext, RequestService)> requests,
        bool disposeFails,
        Func<HttpContext, RequestDelegate, Task>? step = null,
        Action<SocketIoServer>? created = null,
        EngineIoOptions? options = null,
        ILogger? logger = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddAuthorization();
        builder.Services.AddScoped(_ => new RequestService(disposeFails));

        var app = builder.Build();
        app.UseSocketIoSessions();
        if (step is not null)
        {
            app.Use(next => context => step(context, next));
        }
        app.Use(next => context =>
        {
            requests.Enqueue((context, context.RequestServices.GetRequiredService<RequestService>()));
            return next(context);
        });
        app.UseRouting();
        app.UseAuthorization();
        var server = new SocketIoServer(new EngineIoServer(options ?? new EngineIoOptions(), logger ?? NullLogger.Instance))
        {
            OnConnection = socket => socket.Handlers = new Dictionary<string, Action<SocketIoSocket, JsonElement>> { ["echo"] = (sender, data) => sender.Emit("echo", data) }.ToFrozenDictionary()
        };
        created?.Invoke(server);
        app.MapSocketIo(server);
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    private static Task SendAsync(ClientWebSocket client, string packet, CancellationToken token) =>
        client.SendAsync(Encoding.UTF8.GetBytes(packet), WebSocketMessageType.Text, endOfMessage: true, token);

    private static async Task<string> ReceiveAsync(ClientWebSocket client, CancellationToken token)
    {
        // A server that does not answer fails the test here, not as a hang.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        var buffer = new byte[4096];
        using var message = new MemoryStream();
        WebSocketReceiveResult part;
        do
        {
            part = await client.ReceiveAsync(buffer, deadline.Token);
            message.Write(buffer, 0, part.Count);
        }
        while (!part.EndOfMessage);
        return Encoding.UTF8.GetString(message.ToArray());
    }

    private sealed class RequestService(bool disposeFails) : IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose()
        {
            Disposed = true;
            if (disposeFails)
            {
                throw new InvalidOperationException("dispose");
            }
        }
    }
}
