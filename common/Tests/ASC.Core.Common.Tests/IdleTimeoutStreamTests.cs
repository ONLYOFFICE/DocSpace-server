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
/// <see cref="IdleTimeoutStream"/>: a read that brings no byte within the idle timeout ends with a
/// <see cref="TimeoutException"/>, the timeout is counted per read and not for the stream as a whole, and a read the
/// caller cancels stays a cancelled one.
/// </summary>
public sealed class IdleTimeoutStreamTests
{
    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task ReadAsync_NoByteWithinTheIdleTimeout_ThrowsTimeout()
    {
        await using var stream = new IdleTimeoutStream(new StalledStream(), TimeSpan.FromMilliseconds(100));

        var read = () => stream.ReadAsync(new byte[1], TestContext.Current.CancellationToken).AsTask().WaitAsync(_wait, TestContext.Current.CancellationToken);

        (await read.Should().ThrowExactlyAsync<TimeoutException>()).WithInnerException<OperationCanceledException>();
    }

    [Fact]
    public async Task ReadAsync_TokenCancelledBeforeTheIdleTimeout_ThrowsOperationCanceled()
    {
        using var cancellation = new CancellationTokenSource();
        var stalled = new StalledStream();
        await using var stream = new IdleTimeoutStream(stalled, TimeSpan.FromMinutes(10));

        var reading = stream.ReadAsync(new byte[1], cancellation.Token).AsTask();
        await stalled.ReadStarted.WaitAsync(_wait, TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();

        var read = () => reading.WaitAsync(_wait, TestContext.Current.CancellationToken);
        await read.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task ReadAsync_EachReadWithinTheIdleTimeoutButTheStreamLonger_ReadsItWhole()
    {
        var data = Enumerable.Range(0, 12).Select(i => (byte)i).ToArray();
        var idleTimeout = TimeSpan.FromMilliseconds(400);
        await using var stream = new IdleTimeoutStream(new SlowStream(data, TimeSpan.FromMilliseconds(50)), idleTimeout);
        var result = new byte[data.Length];

        var stopwatch = Stopwatch.StartNew();
        var read = await stream.ReadAtLeastAsync(result, result.Length, throwOnEndOfStream: false, TestContext.Current.CancellationToken);

        stopwatch.Elapsed.Should().BeGreaterThan(idleTimeout);
        read.Should().Be(data.Length);
        result.Should().Equal(data);
    }

    [Fact]
    public async Task DisposeAsync_DisposesTheStreamItReads()
    {
        var inner = new StalledStream();
        var stream = new IdleTimeoutStream(inner, TimeSpan.FromSeconds(1));

        await stream.DisposeAsync();

        inner.Closed.Should().BeTrue();
    }

    private sealed class SlowStream(byte[] data, TimeSpan delay) : MemoryStream(data)
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(delay, cancellationToken);

            return Read(buffer.Span[..Math.Min(1, buffer.Length)]);
        }
    }
}
