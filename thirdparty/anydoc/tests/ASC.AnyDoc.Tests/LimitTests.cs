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

namespace ASC.AnyDoc.Tests;

public sealed class LimitTests
{
    private static readonly Lazy<byte[]> _slowDocument = new(() => Documents.LargeDocx(32 * 1024 * 1024));

    [Fact]
    public void Convert_DecompressionBomb_ThrowsMemoryLimit()
    {
        var convert = () => Documents.Convert(Documents.Sample("bomb.docx"), "docx", TestContext.Current.CancellationToken);

        convert.Should().Throw<AnyDocException>().Which.Code.Should().Be(AnyDocErrorCode.MemoryLimit);
    }

    [Fact]
    public void GetInputMemory_InputOverTheMemoryLimit_ThrowsMemoryLimit()
    {
        using var session = AnyDocSession.Create(new AnyDocLimits(64L * 1024 * 1024, TimeSpan.FromSeconds(60)));

        var input = () => session.GetInputMemory(128 * 1024 * 1024, "docx").Length;

        input.Should().Throw<AnyDocException>().Which.Code.Should().Be(AnyDocErrorCode.MemoryLimit);
    }

    [Fact]
    public void Convert_LongerThanTheTimeout_ThrowsTimeout()
    {
        var limits = Documents.DefaultLimits with { Timeout = TimeSpan.FromMilliseconds(100) };

        var convert = () => Documents.Convert(_slowDocument.Value, "docx", TestContext.Current.CancellationToken, limits);

        convert.Should().Throw<AnyDocException>().Which.Code.Should().Be(AnyDocErrorCode.Timeout);
    }

    [Fact]
    public void Convert_TokenCancelledWhileRunning_ThrowsOperationCanceledWithCancelled()
    {
        using var cancellation = new CancellationTokenSource();
        using var session = AnyDocSession.Create(Documents.DefaultLimits);
        _slowDocument.Value.CopyTo(session.GetInputMemory(_slowDocument.Value.Length, "docx").Span);

        var stopwatch = Stopwatch.StartNew();
        cancellation.CancelAfter(TimeSpan.FromMilliseconds(100));
        var convert = () => session.Convert(cancellation.Token);

        convert.Should().Throw<OperationCanceledException>()
            .Where(exception => exception.CancellationToken == cancellation.Token)
            .WithInnerException<AnyDocException>().Which.Code.Should().Be(AnyDocErrorCode.Cancelled);
        stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void Convert_TokenCancelledBefore_ThrowsOperationCanceledWithoutConverting()
    {
        var convert = () => Documents.Convert(Documents.Sample("sample.docx"), "docx", new CancellationToken(canceled: true));

        convert.Should().Throw<OperationCanceledException>()
            .WithInnerException<AnyDocException>().Which.Code.Should().Be(AnyDocErrorCode.Cancelled);
    }

    [Fact]
    public void Convert_SlowDocumentWithinTheLimits_ReturnsItsText()
    {
        var markdown = Documents.Convert(_slowDocument.Value, "docx", TestContext.Current.CancellationToken);

        markdown.Should().Contain("Paragraph 0 of a generated document");
    }

    [Theory]
    [InlineData(0L, 1000)]
    [InlineData(-1L, 1000)]
    [InlineData(1024L, 0)]
    public void Create_LimitOutOfRange_ThrowsArgumentOutOfRange(long maxMemoryBytes, int timeoutMicroseconds)
    {
        var create = () => AnyDocSession.Create(new AnyDocLimits(maxMemoryBytes, TimeSpan.FromMicroseconds(timeoutMicroseconds)));

        create.Should().Throw<ArgumentOutOfRangeException>();
    }
}
