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

namespace ASC.Common.Utils;

public static class StreamExtensions
{
    private const int CopyBufferSize = 81920;

    /// <summary>
    /// Reads a stream of unknown length from its current position into memory, but no more than <paramref name="maxBytes"/>
    /// bytes and one more: a result longer than <paramref name="maxBytes"/> says the stream is over the limit without the
    /// stream being read whole. The result is positioned at its start.
    /// </summary>
    public static MemoryStream ReadAtMost(this Stream stream, long maxBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);

        var result = new MemoryStream();
        var chunk = System.Buffers.ArrayPool<byte>.Shared.Rent(CopyBufferSize);

        try
        {
            int read;
            while (result.Length <= maxBytes && (read = stream.Read(chunk, 0, NextReadBytes(chunk, result, maxBytes))) > 0)
            {
                result.Write(chunk, 0, read);
            }
        }
        finally
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(chunk);
        }

        result.Position = 0;

        return result;
    }

    /// <inheritdoc cref="ReadAtMost"/>
    public static async Task<MemoryStream> ReadAtMostAsync(this Stream stream, long maxBytes, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);

        var result = new MemoryStream();
        var chunk = System.Buffers.ArrayPool<byte>.Shared.Rent(CopyBufferSize);

        try
        {
            int read;
            while (result.Length <= maxBytes && (read = await stream.ReadAsync(chunk.AsMemory(0, NextReadBytes(chunk, result, maxBytes)), cancellationToken)) > 0)
            {
                result.Write(chunk, 0, read);
            }
        }
        finally
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(chunk);
        }

        result.Position = 0;

        return result;
    }

    private static int NextReadBytes(byte[] chunk, MemoryStream result, long maxBytes)
    {
        return (int)Math.Min(chunk.Length, maxBytes + 1 - result.Length);
    }
}
