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

namespace ASC.Web.Files.Core;

public class ResponseStream(Stream stream, long length) : Stream
{
    private HttpResponseMessage _response;
    private Func<Exception, Exception> _readFailure;

    public static async Task<ResponseStream> FromMessageAsync(HttpResponseMessage response)
    {
        var stream = await response.Content.ReadAsStreamAsync();
        var length = response.Content.Headers.ContentLength ?? stream.Length;

        var result = new ResponseStream(stream, length) { _response = response };
        return result;
    }

    /// <summary>
    /// The body of an answer of a service behind the portal. A read of it that fails (a connection that breaks off in
    /// the middle of the body, the timeout) is a failure of that service, and <paramref name="readFailure"/> says what
    /// the caller gets for it. Only the reads are mapped: a failure of the stream the body is copied to (the storage
    /// that saves it) keeps its own exception.
    /// </summary>
    public static async Task<ResponseStream> FromUpstreamMessageAsync(HttpResponseMessage response, Func<Exception, Exception> readFailure)
    {
        var result = await FromMessageAsync(response);
        result._readFailure = readFailure;
        return result;
    }

    private bool IsReadFailure(Exception e)
    {
        return _readFailure is not null && e is HttpRequestException or IOException or OperationCanceledException;
    }

    public override bool CanRead => stream.CanRead;
    public override bool CanSeek => stream.CanSeek;
    public override bool CanWrite => stream.CanWrite;
    public override long Length => length;

    public override long Position
    {
        get => stream.Position;
        set => stream.Position = value;
    }

    public override void Flush()
    {
        stream.Flush();
    }

    public override Task FlushAsync(CancellationToken cancellationToken)
    {
        return stream.FlushAsync(cancellationToken);
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        try
        {
            return stream.Read(buffer, offset, count);
        }
        catch (Exception e) when (IsReadFailure(e))
        {
            throw _readFailure(e);
        }
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = new())
    {
        try
        {
            return await stream.ReadAsync(buffer, cancellationToken);
        }
        catch (Exception e) when (IsReadFailure(e))
        {
            throw _readFailure(e);
        }
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        return stream.Seek(offset, origin);
    }

    public override void SetLength(long value)
    {
        stream.SetLength(value);
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        stream.Write(buffer, offset, count);
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        return stream.WriteAsync(buffer, offset, count, cancellationToken);
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = new())
    {
        return stream.WriteAsync(buffer, cancellationToken);
    }

    public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
    {
        // with a mapping, the copy of Stream reads through ReadAsync above and writes to the destination itself, so a
        // failure of the destination is not mapped
        return _readFailure is null
            ? stream.CopyToAsync(destination, bufferSize, cancellationToken)
            : base.CopyToAsync(destination, bufferSize, cancellationToken);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            stream.Dispose();
            _response?.Dispose();
        }
        base.Dispose(disposing);
    }

    public override void Close()
    {
        stream.Close();
        base.Close();
    }
}