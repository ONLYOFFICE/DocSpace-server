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

public sealed class StreamExtensionsTests
{
    private const int Limit = 200_000;
    private const int BytesPerRead = 1_000;

    [Fact]
    public async Task ReadAtMostAsync_StreamShorterThanTheLimit_ReturnsItWholeFromItsStart()
    {
        var data = Bytes(Limit - 1);
        await using var source = new MemoryStream(data);

        await using var result = await source.ReadAtMostAsync(Limit, TestContext.Current.CancellationToken);

        result.Position.Should().Be(0);
        result.ToArray().Should().Equal(data);
    }

    [Fact]
    public async Task ReadAtMostAsync_StreamOfExactlyTheLimit_ReturnsItWhole()
    {
        var data = Bytes(Limit);
        await using var source = new PartialReadStream(data);

        await using var result = await source.ReadAtMostAsync(Limit, TestContext.Current.CancellationToken);

        result.ToArray().Should().Equal(data);
    }

    [Fact]
    public async Task ReadAtMostAsync_StreamOverTheLimit_ReadsTheLimitAndOneByteMore()
    {
        var data = Bytes(Limit * 2);
        await using var source = new PartialReadStream(data);

        await using var result = await source.ReadAtMostAsync(Limit, TestContext.Current.CancellationToken);

        result.ToArray().Should().Equal(data[..(Limit + 1)]);
        source.Position.Should().Be(Limit + 1);
    }

    [Fact]
    public async Task ReadAtMostAsync_StreamOverTheLimit_KeepsTheBufferAtTheLimitAndOneByteMore()
    {
        await using var source = new PartialReadStream(Bytes(Limit * 2));

        await using var result = await source.ReadAtMostAsync(Limit, TestContext.Current.CancellationToken);

        result.GetBuffer().Length.Should().Be(Limit + 1);
    }

    [Fact]
    public async Task ReadAtMostAsync_StreamReadFromTheMiddle_StartsAtItsPosition()
    {
        var data = Bytes(10);
        await using var source = new MemoryStream(data) { Position = 4 };

        await using var result = await source.ReadAtMostAsync(Limit, TestContext.Current.CancellationToken);

        result.ToArray().Should().Equal(data[4..]);
    }

    [Fact]
    public async Task ReadAtMostAsync_LimitOfLongMaxValue_ReturnsTheStreamWhole()
    {
        var data = Bytes(Limit);
        await using var source = new PartialReadStream(data);

        await using var result = await source.ReadAtMostAsync(long.MaxValue, TestContext.Current.CancellationToken);

        result.ToArray().Should().Equal(data);
    }

    [Fact]
    public async Task ReadAtMostAsync_NegativeLimit_Throws()
    {
        await using var source = new MemoryStream(Bytes(1));

        var read = () => source.ReadAtMostAsync(-1, TestContext.Current.CancellationToken);

        await read.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    private static byte[] Bytes(int count)
    {
        var bytes = new byte[count];
        new Random(count).NextBytes(bytes);

        return bytes;
    }

    private sealed class PartialReadStream(byte[] data) : MemoryStream(data)
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (count == 0)
            {
                throw new InvalidOperationException("A read of zero bytes waits for data on a network stream");
            }

            return base.Read(buffer, offset, Math.Min(count, BytesPerRead));
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            return Task.FromResult(Read(buffer, offset, count));
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var array = new byte[buffer.Length];
            var read = Read(array, 0, array.Length);
            array.AsSpan(0, read).CopyTo(buffer.Span);

            return ValueTask.FromResult(read);
        }
    }
}
