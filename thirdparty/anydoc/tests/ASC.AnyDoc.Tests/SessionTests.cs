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

public sealed class SessionTests
{
    [Fact]
    public void Dispose_Twice_DoesNotThrow()
    {
        var session = AnyDocSession.Create(Documents.DefaultLimits);

        session.Dispose();
        var disposeAgain = session.Dispose;

        disposeAgain.Should().NotThrow();
    }

    [Fact]
    public void GetInputMemory_AfterDispose_ThrowsObjectDisposed()
    {
        var session = AnyDocSession.Create(Documents.DefaultLimits);
        session.Dispose();

        var input = () => session.GetInputMemory(1, "docx").Length;

        input.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void GetInputMemory_SecondCall_ThrowsInvalidArgument()
    {
        using var session = AnyDocSession.Create(Documents.DefaultLimits);
        _ = session.GetInputMemory(1, "docx");

        var input = () => session.GetInputMemory(1, "docx").Length;

        input.Should().Throw<AnyDocException>().Which.Code.Should().Be(AnyDocErrorCode.InvalidArgument);
    }

    [Fact]
    public void GetInputMemory_ExtensionOverTheLimit_ThrowsArgument()
    {
        using var session = AnyDocSession.Create(Documents.DefaultLimits);

        var input = () => session.GetInputMemory(1, new string('x', AnyDocSession.MaxExtensionBytes + 1)).Length;

        input.Should().Throw<ArgumentException>().WithParameterName("extension");
    }

    [Theory]
    [InlineData(AnyDocSession.MaxExtensionBytes, AnyDocErrorCode.Ok)]
    [InlineData(AnyDocSession.MaxExtensionBytes + 1, AnyDocErrorCode.InvalidArgument)]
    public unsafe void SessionInput_ExtensionAroundMaxExtensionBytes_IsTheLimitOfTheNativeLibrary(int extensionLength, AnyDocErrorCode expected)
    {
        NativeMethods.SessionCreate((ulong)Documents.DefaultLimits.MaxMemoryBytes, 60_000, out var handle).Should().Be((int)AnyDocErrorCode.Ok);

        using (handle)
        {
            var extension = stackalloc byte[extensionLength];
            new Span<byte>(extension, extensionLength).Fill((byte)'x');

            var status = NativeMethods.SessionInput(handle, 1, extension, (nuint)extensionLength, out _);

            status.Should().Be((int)expected);
        }
    }

    [Fact]
    public void Convert_WithoutInput_ThrowsInvalidArgument()
    {
        using var session = AnyDocSession.Create(Documents.DefaultLimits);

        var convert = () => session.Convert(CancellationToken.None);

        convert.Should().Throw<AnyDocException>().Which.Code.Should().Be(AnyDocErrorCode.InvalidArgument);
    }

    [Fact]
    public void ReadOutput_AfterAFailedConversion_ThrowsInvalidArgument()
    {
        using var session = AnyDocSession.Create(Documents.DefaultLimits);
        var document = Documents.Sample("damaged.docx");
        document.CopyTo(session.GetInputMemory(document.Length, "docx").Span);
        var convert = () => session.Convert(CancellationToken.None);
        convert.Should().Throw<AnyDocException>();

        var read = session.ReadOutput;

        read.Should().Throw<AnyDocException>().Which.Code.Should().Be(AnyDocErrorCode.InvalidArgument);
    }

    [Fact]
    public void GetOutputLength_AfterAConversion_IsTheUtf8LengthOfTheMarkdown()
    {
        using var session = AnyDocSession.Create(Documents.DefaultLimits);
        var document = Documents.Sample("sample.docx");
        document.CopyTo(session.GetInputMemory(document.Length, "docx").Span);
        session.Convert(CancellationToken.None);

        var length = session.GetOutputLength();

        length.Should().BePositive().And.Be(Encoding.UTF8.GetByteCount(session.ReadOutput()));
    }

    [Fact]
    public void GetOutputLength_AfterAFailedConversion_ThrowsInvalidArgument()
    {
        using var session = AnyDocSession.Create(Documents.DefaultLimits);
        var document = Documents.Sample("damaged.docx");
        document.CopyTo(session.GetInputMemory(document.Length, "docx").Span);
        var convert = () => session.Convert(CancellationToken.None);
        convert.Should().Throw<AnyDocException>();

        var length = session.GetOutputLength;

        length.Should().Throw<AnyDocException>().Which.Code.Should().Be(AnyDocErrorCode.InvalidArgument);
    }

    [Fact]
    public void Convert_ParallelSessions_EachReturnsItsText()
    {
        var docx = Documents.Sample("sample.docx");
        var pdf = Documents.Sample("sample.pdf");

        var results = new string[Environment.ProcessorCount * 2];

        Parallel.For(0, results.Length, index =>
        {
            results[index] = index % 2 == 0 ? Documents.Convert(docx, "docx", TestContext.Current.CancellationToken) : Documents.Convert(pdf, "pdf", TestContext.Current.CancellationToken);
        });

        for (var index = 0; index < results.Length; index++)
        {
            results[index].Should().Contain(index % 2 == 0 ? "Text editors" : "Willingness to relocate");
        }
    }

    [Fact]
    public void Convert_TenMebibyteDocument_AllocatesNoManagedCopyOfTheInput()
    {
        var document = Documents.LargeDocx(10 * 1024 * 1024);
        document.Length.Should().BeGreaterThanOrEqualTo(10 * 1024 * 1024);
        _ = Documents.Convert(Documents.Sample("sample.docx"), "docx", TestContext.Current.CancellationToken);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var markdown = Documents.Convert(document, "docx", TestContext.Current.CancellationToken);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        var outputString = (long)markdown.Length * sizeof(char);
        (allocated - outputString).Should().BeLessThan(1024 * 1024, $"{allocated} bytes allocated for an output string of {outputString} bytes");
    }
}
