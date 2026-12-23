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

/// <summary>
/// The input buffer of a session as <see cref="Memory{T}"/>: a stream is read into it asynchronously, it is not handed
/// out once the session is disposed, and a pin keeps the sandbox until it is released.
/// </summary>
public sealed class InputMemoryTests
{
    [Fact]
    public async Task GetInputMemory_FilledByAnAsynchronousRead_IsConverted()
    {
        var document = Documents.Sample("sample.docx");
        await using var content = new MemoryStream(document);
        using var session = AnyDocSession.Create(Documents.DefaultLimits);
        var input = session.GetInputMemory(document.Length, "docx");

        var read = await content.ReadAtLeastAsync(input, input.Length, throwOnEndOfStream: false, TestContext.Current.CancellationToken);
        session.Convert(TestContext.Current.CancellationToken);

        read.Should().Be(document.Length);
        session.ReadOutput().Should().Contain("Text editors");
    }

    [Fact]
    public void GetInputMemory_SpanAfterDispose_ThrowsObjectDisposed()
    {
        var session = AnyDocSession.Create(Documents.DefaultLimits);
        var input = session.GetInputMemory(1, "docx");
        session.Dispose();

        var span = () => input.Span.Length;

        span.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void GetInputMemory_PinAfterDispose_ThrowsObjectDisposed()
    {
        var session = AnyDocSession.Create(Documents.DefaultLimits);
        var input = session.GetInputMemory(1, "docx");
        session.Dispose();

        var pin = () => input.Pin().Dispose();

        pin.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void Pin_HandleDisposedWhilePinned_KeepsTheSessionUntilUnpinned()
    {
        var handle = CreateHandle();
        var session = handle.DangerousGetHandle();
        var pin = new AnyDocInputMemory(handle, 0, 0).Memory.Pin();

        handle.Dispose();
        var freedWhilePinned = NativeMethods.SessionFree(session);
        pin.Dispose();

        freedWhilePinned.Should().Be((int)AnyDocErrorCode.Ok, "the session was still there for this call to release");
    }

    [Fact]
    public void Pin_ReleasedBeforeTheHandleIsDisposed_LetsTheSessionGo()
    {
        var handle = CreateHandle();
        var session = handle.DangerousGetHandle();
        new AnyDocInputMemory(handle, 0, 0).Memory.Pin().Dispose();

        handle.Dispose();
        var freedAgain = NativeMethods.SessionFree(session);

        freedAgain.Should().Be((int)AnyDocErrorCode.InvalidArgument, "disposing the handle had released the session");
    }

    private static AnyDocSessionHandle CreateHandle()
    {
        AnyDocLibrary.EnsureInitialized();

        var status = NativeMethods.SessionCreate((ulong)Documents.DefaultLimits.MaxMemoryBytes, 60_000, out var handle);
        status.Should().Be((int)AnyDocErrorCode.Ok);

        return handle;
    }
}
