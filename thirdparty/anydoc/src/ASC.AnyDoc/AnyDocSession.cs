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

namespace ASC.AnyDoc;

/// <summary>
/// Converts one document to Markdown in a sandbox of its own: <see cref="Create"/>, write the document into
/// <see cref="GetInputMemory"/>, <see cref="Convert"/>, <see cref="ReadOutput"/> (its length first with
/// <see cref="GetOutputLength"/> when it may be too long to decode), <see cref="Dispose"/>.
/// </summary>
/// <remarks>
/// A session is used by one thread at a time, which need not be the thread that created it. The input lives in the
/// sandbox's memory and counts against <see cref="AnyDocLimits.MaxMemoryBytes"/>; no managed copy of it is made.
/// </remarks>
public sealed class AnyDocSession : IDisposable
{
    /// <summary>
    /// The longest file extension, in UTF-8 bytes, that <see cref="GetInputMemory"/> accepts.
    /// </summary>
    public const int MaxExtensionBytes = 64;

    private readonly AnyDocSessionHandle _handle;

    private AnyDocSession(AnyDocSessionHandle handle)
    {
        _handle = handle;
    }

    /// <summary>
    /// Creates a session; the first call in the process loads the native library and its module.
    /// </summary>
    /// <exception cref="InvalidOperationException">The native library implements another ABI version.</exception>
    /// <exception cref="AnyDocException">The module cannot run here (<see cref="AnyDocErrorCode.ModuleLoad"/>), or the session could not be created.</exception>
    public static AnyDocSession Create(AnyDocLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limits.MaxMemoryBytes, nameof(limits));
        ArgumentOutOfRangeException.ThrowIfLessThan(limits.Timeout, TimeSpan.FromMilliseconds(1), nameof(limits));

        AnyDocLibrary.EnsureInitialized();

        var timeoutMillis = (ulong)Math.Ceiling(limits.Timeout.TotalMilliseconds);
        var status = NativeMethods.SessionCreate((ulong)limits.MaxMemoryBytes, timeoutMillis, out var handle);

        if (status != (int)AnyDocErrorCode.Ok)
        {
            handle.Dispose();
            throw new AnyDocException((AnyDocErrorCode)status, "the session could not be created");
        }

        return new AnyDocSession(handle);
    }

    /// <summary>
    /// Allocates the input of <paramref name="length"/> bytes in the sandbox and returns it for the caller to fill.
    /// </summary>
    /// <param name="length">The size of the document in bytes.</param>
    /// <param name="extension">The file extension, with or without the dot; used when the content does not tell the format.</param>
    /// <returns>
    /// The input buffer, to be written until <see cref="Convert"/> or <see cref="Dispose"/>. An asynchronous read into it
    /// has to end, by itself or by its cancellation, before either of them is called.
    /// </returns>
    /// <exception cref="AnyDocException"><see cref="AnyDocErrorCode.MemoryLimit"/> when the input does not fit the memory limit; <see cref="AnyDocErrorCode.InvalidArgument"/> on a second call.</exception>
    public unsafe Memory<byte> GetInputMemory(int length, string extension)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentNullException.ThrowIfNull(extension);

        var extensionBytes = stackalloc byte[MaxExtensionBytes];

        if (!Encoding.UTF8.TryGetBytes(extension, new Span<byte>(extensionBytes, MaxExtensionBytes), out var extensionLength))
        {
            throw new ArgumentException($"The extension is longer than {MaxExtensionBytes} bytes in UTF-8.", nameof(extension));
        }

        ThrowIfFailed(NativeMethods.SessionInput(_handle, (ulong)length, extensionBytes, (nuint)extensionLength, out var input));

        return new AnyDocInputMemory(_handle, input, length).Memory;
    }

    /// <summary>
    /// Converts the input; <paramref name="cancellationToken"/> interrupts a running conversion.
    /// </summary>
    /// <remarks>
    /// The sandbox checks the timeout and a cancellation on the ticks of the host's epoch thread, every 10 ms, so a
    /// conversion ends up to about one tick after its timeout, and a cancellation can take effect one tick after the
    /// token is cancelled.
    /// </remarks>
    /// <exception cref="OperationCanceledException">The token was cancelled before or during the conversion.</exception>
    /// <exception cref="AnyDocException">The document could not be converted, or a limit of the session was exceeded.</exception>
    public void Convert(CancellationToken cancellationToken)
    {
        int status;

        using (cancellationToken.Register(static state => ((AnyDocSession)state!).Cancel(), this))
        {
            status = NativeMethods.SessionConvert(_handle);
        }

        if (status == (int)AnyDocErrorCode.Cancelled)
        {
            var failure = new AnyDocException(AnyDocErrorCode.Cancelled, ReadError());
            throw new OperationCanceledException(failure.Message, failure, cancellationToken);
        }

        ThrowIfFailed(status);
    }

    /// <summary>
    /// The length in UTF-8 bytes of the Markdown of a successful <see cref="Convert"/>, without decoding it.
    /// </summary>
    /// <exception cref="AnyDocException"><see cref="AnyDocErrorCode.InvalidArgument"/> when no conversion succeeded.</exception>
    public long GetOutputLength()
    {
        ThrowIfFailed(NativeMethods.SessionOutput(_handle, out _, out var outputLength));

        return (long)outputLength;
    }

    /// <summary>
    /// The Markdown of a successful <see cref="Convert"/>, decoded from the sandbox's memory.
    /// </summary>
    /// <exception cref="AnyDocException"><see cref="AnyDocErrorCode.InvalidArgument"/> when no conversion succeeded.</exception>
    public string ReadOutput()
    {
        ThrowIfFailed(NativeMethods.SessionOutput(_handle, out var output, out var outputLength));

        var markdown = NativeMethods.ReadUtf8(output, outputLength);
        GC.KeepAlive(_handle);

        return markdown;
    }

    /// <summary>
    /// Releases the sandbox and every buffer it returned.
    /// </summary>
    public void Dispose()
    {
        _handle.Dispose();
    }

    private void Cancel()
    {
        NativeMethods.SessionCancel(_handle);
    }

    private string ReadError()
    {
        var text = NativeMethods.SessionError(_handle, out var message, out var messageLength) == (int)AnyDocErrorCode.Ok
            ? NativeMethods.ReadUtf8(message, messageLength)
            : string.Empty;
        GC.KeepAlive(_handle);

        return text;
    }

    private void ThrowIfFailed(int status)
    {
        if (status != (int)AnyDocErrorCode.Ok)
        {
            throw new AnyDocException((AnyDocErrorCode)status, ReadError());
        }
    }
}
