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

namespace ASC.Data.Backup.Tests.Tests;

/// <summary>
/// An HTTP endpoint on 127.0.0.1 that reads each request's head, notes the bucket of its path (path style) and never
/// answers, so an S3 client waits on it until its own timeout. Closing it resets every open connection.
/// </summary>
public sealed class SilentS3Sink : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly ConcurrentBag<TcpClient> _connections = [];
    private readonly ConcurrentDictionary<string, bool> _buckets = new();
    private readonly CancellationTokenSource _stop = new();
    private int _disposed;

    public SilentS3Sink()
    {
        _listener.Start();
        _ = AcceptAsync();
    }

    public string Url => $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";

    /// <summary>Polls until <paramref name="count"/> distinct buckets were asked for or the deadline passes; returns how many were.</summary>
    public async Task<int> WaitForBucketsAsync(int count, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;

        while (_buckets.Count < count && DateTime.UtcNow < deadline)
        {
            await Task.Delay(250, TestContext.Current.CancellationToken);
        }

        return _buckets.Count;
    }

    private async Task AcceptAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                _connections.Add(client);
                _ = ReadHeadAsync(client);
            }
        }
        catch (Exception) when (_stop.IsCancellationRequested)
        {
            // the sink was closed
        }
    }

    private async Task ReadHeadAsync(TcpClient client)
    {
        try
        {
            var buffer = new byte[4096];
            var read = await client.GetStream().ReadAsync(buffer, _stop.Token);
            var requestLine = Encoding.ASCII.GetString(buffer, 0, read).Split("\r\n")[0];
            var path = requestLine.Split(' ').ElementAtOrDefault(1) ?? "";
            var bucket = path.TrimStart('/').Split('/', '?')[0];

            if (bucket.Length > 0)
            {
                _buckets.TryAdd(bucket, true);
            }
        }
        catch (Exception) when (_stop.IsCancellationRequested)
        {
            // the sink was closed while the request was read
        }
        catch (IOException)
        {
            // the client gave up on its own
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _stop.Cancel();
        _listener.Stop();

        foreach (var connection in _connections)
        {
            connection.Dispose();
        }

        _stop.Dispose();
    }
}
