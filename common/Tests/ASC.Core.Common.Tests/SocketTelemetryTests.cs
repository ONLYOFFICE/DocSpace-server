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

/// <summary>OpenTelemetry collects from every meter and activity source of the process by name, those of other tests included.</summary>
[CollectionDefinition(nameof(SocketTelemetryTests), DisableParallelization = true)]
public class SocketTelemetryCollection;

/// <summary>What the Socket.IO server reports through the OpenTelemetry setup of the services.</summary>
[Collection(nameof(SocketTelemetryTests))]
[Trait("Category", "Socket")]
public class SocketTelemetryTests
{
    [Fact]
    public async Task A_session_reports_its_spans_and_numbers_while_it_is_open()
    {
        var token = TestContext.Current.CancellationToken;
        var spans = new ConcurrentQueue<Activity>();
        var room = "telemetry-" + Guid.NewGuid();
        string? socketId = null;
        var metrics = new ConcurrentQueue<(string Name, string Tag, double Value)>();

        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.ConfigureOpenTelemetry();
        builder.Services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddProcessor(new SimpleActivityExportProcessor(new SpanExporter(spans))));
        builder.Services.ConfigureOpenTelemetryMeterProvider(reader => reader.AddReader(new BaseExportingMetricReader(new NumberExporter(metrics))));
        builder.Services.AddAuthorization();

        await using var app = builder.Build();
        var engine = new EngineIoServer(new EngineIoOptions(), NullLogger.Instance)
        {
            Metrics = new SocketMetrics(app.Services.GetRequiredService<System.Diagnostics.Metrics.IMeterFactory>())
        };
        var server = new SocketIoServer(engine)
        {
            OnConnection = socket =>
            {
                socketId = socket.Id;
                socket.Handlers = new Dictionary<string, Action<SocketIoSocket, JsonElement>> { ["subscribe"] = (member, _) => member.Join(room) }.ToFrozenDictionary();
            }
        };
        app.UseRouting();
        app.UseAuthorization();
        app.MapSocketIo(server);
        await app.StartAsync(token);

        using (var client = new ClientWebSocket())
        {
            await client.ConnectAsync(new Uri(app.Urls.Single().Replace("http://", "ws://") + "/socket.io/?EIO=4&transport=websocket"), token);
            await ReceiveAsync(client, token);
            await SendAsync(client, "40", token);
            await ReceiveAsync(client, token);
            await SendAsync(client, "42[\"subscribe\",{}]", token);
            await WaitAsync(() => server.RoomCount == 1, token);
            server.EmitArray(room, "[\"s:modify-folder\",{}]");
            await ReceiveAsync(client, token);
            await WaitAsync(() => spans.Any(span => room.Equals(span.GetTagItem("docspace.socket.room"))), token);

            // The session is still open: these do not wait for its request to end.
            var clientEvent = spans.Single(span => socketId!.Equals(span.GetTagItem("docspace.socket.id")));
            clientEvent.DisplayName.Should().Be("socket event subscribe");
            var session = clientEvent.Links.Single().Context;
            var handshake = spans.Single(span => span.DisplayName == "socket handshake" && span.ParentSpanId == session.SpanId);
            handshake.GetTagItem("docspace.socket.result").Should().Be("accepted");
            clientEvent.ParentSpanId.ToHexString().Should().Be("0000000000000000");
            clientEvent.TraceId.Should().NotBe(handshake.TraceId);
            var broadcast = spans.Single(span => room.Equals(span.GetTagItem("docspace.socket.room")));
            broadcast.DisplayName.Should().Be("socket broadcast s:modify-folder");
            broadcast.GetTagItem("docspace.socket.recipients").Should().Be(1);

            app.Services.GetRequiredService<MeterProvider>().ForceFlush().Should().BeTrue();
            metrics.Should().Contain([
                ("docspace.socket.connections", "websocket", 1d),
                ("docspace.socket.connections", "polling", 0d),
                ("docspace.socket.rooms", "", 1d),
                ("docspace.socket.packets.queued", "", 0d),
                ("docspace.socket.handshake.duration", "accepted", 1d),
                ("docspace.socket.events.received", "", 1d),
                ("docspace.socket.events.sent", "", 1d)
            ]);

            await SendAsync(client, "1", token);
            await WaitAsync(() => engine.ConnectionCount == 0, token);
        }

        metrics.Clear();
        app.Services.GetRequiredService<MeterProvider>().ForceFlush().Should().BeTrue();
        metrics.Should().Contain([("docspace.socket.connections", "websocket", 0d), ("docspace.socket.closed", "transport close", 1d)]);

        // The request of the session is traced as before, once it ends.
        await WaitAsync(() => spans.Any(span => span.Source.Name == "Microsoft.AspNetCore" && span.GetTagItem("url.path") is "/socket.io/"), token);
    }

    private static async Task WaitAsync(Func<bool> condition, CancellationToken token)
    {
        var deadline = Stopwatch.StartNew();
        while (!condition())
        {
            deadline.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10));
            await Task.Delay(10, token);
        }
    }

    private static Task SendAsync(ClientWebSocket client, string packet, CancellationToken token) =>
        client.SendAsync(Encoding.UTF8.GetBytes(packet), WebSocketMessageType.Text, endOfMessage: true, token);

    private static Task ReceiveAsync(ClientWebSocket client, CancellationToken token) => client.ReceiveAsync(new byte[4096], token).WaitAsync(TimeSpan.FromSeconds(10), token);

    private sealed class SpanExporter(ConcurrentQueue<Activity> spans) : BaseExporter<Activity>
    {
        public override ExportResult Export(in Batch<Activity> batch)
        {
            foreach (var span in batch)
            {
                spans.Enqueue(span);
            }
            return ExportResult.Success;
        }
    }

    private sealed class NumberExporter(ConcurrentQueue<(string, string, double)> metrics) : BaseExporter<Metric>
    {
        public override ExportResult Export(in Batch<Metric> batch)
        {
            foreach (var metric in batch)
            {
                if (!metric.Name.StartsWith("docspace.socket."))
                {
                    continue;
                }
                foreach (ref readonly var point in metric.GetMetricPoints())
                {
                    var tag = "";
                    foreach (var (_, value) in point.Tags)
                    {
                        tag += value;
                    }
                    metrics.Enqueue((metric.Name, tag, metric.MetricType == MetricType.Histogram ? point.GetHistogramCount() : point.GetSumLong()));
                }
            }
            return ExportResult.Success;
        }
    }
}
