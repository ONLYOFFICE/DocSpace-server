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
/// The reader the integration suites find dropped socket events with (<c>SocketHubRefusals</c> of ASC.Tests.Common) knows
/// the line Web.Studio really writes: with another text it would report nothing, and each suite would pass.
/// </summary>
[Trait("Category", "Socket")]
public class SocketHubRefusalsTests : IDisposable
{
    private static readonly DateTime _start = new(2026, 12, 15, 10, 0, 0, DateTimeKind.Local);

    private readonly string _directory = Directory.CreateTempSubdirectory("socket-refusals").FullName;

    public void Dispose() => Directory.Delete(_directory, true);

    [Fact]
    public async Task The_dropped_events_of_the_run_are_counted_by_hub_and_method()
    {
        var message = await DropEventAsync("files", "create-nothing");
        await WriteLogAsync(
            $"2026-12-15 09:59:59,999|WARN|[5]|ASC.Core.Notify.Socket.SocketServiceClient - {message}|",
            $"2026-12-15 10:00:00,001|WARN|[5]|ASC.Core.Notify.Socket.SocketServiceClient - {message}|",
            $"2026-12-15 10:00:01,001|WARN|[5]|ASC.Core.Notify.Socket.SocketServiceClient - {message}|",
            "2026-12-15 10:00:02,001|WARN|[5]|ASC.Core.Notify.Socket.SocketServiceClient - another warning|");

        var refusals = await SocketHubRefusals.FindAsync(_directory, _start);

        refusals.Should().BeEquivalentTo(new Dictionary<string, int> { ["files/create-nothing"] = 2 });
    }

    [Fact]
    public async Task An_event_the_hub_failed_on_is_counted_too()
    {
        var message = await DropEventAsync("files", "bad-body", new FailingHub());
        await WriteLogAsync($"2026-12-15 10:00:00,001|ERROR|[5]|ASC.Core.Notify.Socket.SocketServiceClient - {message}|");

        var refusals = await SocketHubRefusals.FindAsync(_directory, _start);

        refusals.Should().ContainKey("files/bad-body");
    }

    [Fact]
    public async Task A_log_archived_during_the_run_is_read_too()
    {
        var message = await DropEventAsync("files", "create-nothing");
        await WriteLogAsync($"2026-12-15 10:00:00,001|WARN|[5]|ASC.Core.Notify.Socket.SocketServiceClient - {message}|");
        var log = Path.Combine(_directory, "web.studio.log");
        var archived = Path.Combine(_directory, "web.studio.12-15.0.zip");
        using (var archive = ZipFile.Open(archived, ZipArchiveMode.Create))
        {
            archive.CreateEntryFromFile(log, "web.studio.log");
        }
        File.SetLastWriteTime(archived, _start.AddMinutes(1));
        File.Delete(log);

        var refusals = await SocketHubRefusals.FindAsync(_directory, _start);

        refusals.Should().ContainKey("files/create-nothing");
    }

    [Fact]
    public async Task The_log_of_the_monolith_is_read_too()
    {
        var message = await DropEventAsync("files", "create-nothing");
        await WriteLogAsync($"2026-12-15 10:00:00,001|WARN|[5]|ASC.Core.Notify.Socket.SocketServiceClient - {message}|");
        File.Move(Path.Combine(_directory, "web.studio.log"), Path.Combine(_directory, "monolith.log"));

        var refusals = await SocketHubRefusals.FindAsync(_directory, _start);

        refusals.Should().ContainKey("files/create-nothing");
    }

    [Fact]
    public async Task A_run_without_a_log_of_web_studio_is_an_error_and_not_a_run_without_refusals()
    {
        var find = () => SocketHubRefusals.FindAsync(_directory, _start);

        await find.Should().ThrowAsync<FileNotFoundException>();
    }

    /// <summary>Sends an event to a hub that has no method for it, or fails on it, and returns the line the service logs.</summary>
    private static async Task<string> DropEventAsync(string hub, string method, ILocalSocketHub? localHub = null)
    {
        var logger = new RecordingLogger<SocketServiceClient>();
        var channel = System.Threading.Channels.Channel.CreateUnbounded<SocketData>();
        var cluster = new SocketCluster(new MemoryCacheNotify<SocketEventItem>(), new MemoryCacheNotify<SocketBroadcastItem>(), NullLogger<SocketCluster>.Instance);
        await using var services = new ServiceCollection().AddSingleton(localHub ?? new EmptyHub()).BuildServiceProvider();
        using var service = new SocketService(logger, channel.Reader, cluster, services);
        await channel.Writer.WriteAsync(new SocketData(hub, method, "{}"u8.ToArray()), TestContext.Current.CancellationToken);
        channel.Writer.Complete();

        await service.StartAsync(TestContext.Current.CancellationToken);
        await service.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        return logger.Warnings.Concat(logger.Errors).Single();
    }

    private sealed class FailingHub : ILocalSocketHub
    {
        public bool Dispatch(string hub, string method, ReadOnlySpan<byte> body) => throw new JsonException("bad");
    }

    private sealed class EmptyHub : ILocalSocketHub
    {
        public bool Dispatch(string hub, string method, ReadOnlySpan<byte> body) => false;
    }

    private async Task WriteLogAsync(params string[] lines)
    {
        var path = Path.Combine(_directory, "web.studio.log");
        await File.WriteAllLinesAsync(path, lines, TestContext.Current.CancellationToken);
        File.SetLastWriteTime(path, _start.AddMinutes(1));
    }
}
