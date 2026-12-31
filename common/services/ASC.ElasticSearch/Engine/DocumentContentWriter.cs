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

namespace ASC.ElasticSearch;

/// <summary>
/// Writes the JSON of a search item with the content of its file as base64, reading the content by blocks. The client
/// serializes a request whole: the file, its base64 as a string and the JSON around it stood in memory at once, and
/// four files of 8 to 10 MB raised the memory of the process by about 300 MB.
/// </summary>
internal sealed class DocumentContentWriter
{
    // a multiple of 3, so that only the last block of the content is padded
    private const int BlockSize = 48 * 1024;

    private readonly ReadOnlyMemory<byte> _head;
    private readonly ReadOnlyMemory<byte> _tail;
    private readonly Stream _content;

    private DocumentContentWriter(ReadOnlyMemory<byte> head, ReadOnlyMemory<byte> tail, Stream content)
    {
        _head = head;
        _tail = tail;
        _content = content;
    }

    /// <summary>
    /// The failure of the content while it was read for a request, or null. The client gives its caller a request whose
    /// body failed while it was written as a failed request without a status, an OpenSearchClientException or, by the kind
    /// of the failure, the UnexpectedOpenSearchClientException that derives from it, with the failure among its inner
    /// exceptions (OpenSearchRequestBodyFailureTests.Client_BodyThatFailsWhileItIsWritten_ThrowsAFailedRequestWithoutAStatus_WithTheFailureInside),
    /// which reads as a failure of OpenSearch: this tells the two apart.
    /// </summary>
    public Exception ContentFailure { get; private set; }

    /// <summary>
    /// Prepares the JSON around the content: the item is serialized with a mark in place of the content.
    /// </summary>
    /// <param name="data">The item to index; its document is taken for the time of the call.</param>
    /// <param name="content">The content of the file, a seekable stream.</param>
    /// <param name="serialize">The serializer of the client, so the JSON is the one the client would send.</param>
    public static DocumentContentWriter Create<T>(T data, Stream content, Func<T, byte[]> serialize) where T : class, ISearchItemDocument
    {
        var json = SerializeMarked(data, serialize, out var mark);

        var position = json.AsSpan().IndexOf(Encoding.ASCII.GetBytes(mark));
        if (position < 0)
        {
            throw new InvalidOperationException("The serialized item has no document data.");
        }

        return new DocumentContentWriter(json.AsMemory(0, position), json.AsMemory(position + mark.Length), content);
    }

    /// <summary>
    /// The JSON of the item with <paramref name="mark"/> in place of the content of its document.
    /// </summary>
    internal static byte[] SerializeMarked<T>(T data, Func<T, byte[]> serialize, out string mark) where T : class, ISearchItemDocument
    {
        mark = Guid.NewGuid().ToString("N");
        var document = data.Document;

        try
        {
            data.Document = new Document { Data = mark };

            return serialize(data);
        }
        finally
        {
            data.Document = document;
        }
    }

    /// <summary>
    /// Writes the item. The content is read from its start each time, so a refused request can be sent again.
    /// </summary>
    public async Task WriteAsync(Stream target, CancellationToken cancellationToken)
    {
        await target.WriteAsync(_head, cancellationToken);

        var block = ArrayPool<byte>.Shared.Rent(BlockSize);
        var encoded = ArrayPool<byte>.Shared.Rent(Base64.GetMaxEncodedToUtf8Length(BlockSize));

        try
        {
            _content.Position = 0;

            int read;
            while ((read = await ReadBlockAsync(block.AsMemory(0, BlockSize), cancellationToken)) > 0)
            {
                Base64.EncodeToUtf8(block.AsSpan(0, read), encoded, out _, out var written);
                await target.WriteAsync(encoded.AsMemory(0, written), cancellationToken);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(block);
            ArrayPool<byte>.Shared.Return(encoded);
        }

        await target.WriteAsync(_tail, cancellationToken);
    }

    private async ValueTask<int> ReadBlockAsync(Memory<byte> block, CancellationToken cancellationToken)
    {
        try
        {
            return await _content.ReadAtLeastAsync(block, block.Length, false, cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            ContentFailure = e;

            throw;
        }
    }
}
