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

#nullable enable
namespace ASC.Files.Core.Text;

public class DocumentTextExtractor(ITextExtractor extractor, long maxInputBytes, TimeSpan readTimeout, int maxPlainTextReads, ILogger<DocumentTextExtractor> logger) : IDisposable
{
    private const int BinaryCheckLength = 8192;

    private static readonly FrozenSet<string> _plainTextExtensions = new[] { ".txt", ".csv", ".md", ".json" }.ToFrozenSet();

    private static readonly System.Buffers.SearchValues<char> _binaryControlCharacters = System.Buffers.SearchValues.Create(
        "\u0000\u0001\u0002\u0003\u0004\u0005\u0006\u0007\u0008" +
        "\u000E\u000F\u0010\u0011\u0012\u0013\u0014\u0015\u0016\u0017\u0018\u0019" +
        "\u001C\u001D\u001E\u001F");

    private readonly SemaphoreSlim _plainTextReads = new(maxPlainTextReads);

    /// <summary>
    /// The text of a document, with the contract of <see cref="ITextExtractor.ExtractAsync"/>. A <c>.txt</c>, <c>.csv</c>,
    /// <c>.md</c> or <c>.json</c> file is read as UTF-8, a UTF-8, UTF-16 or UTF-32 byte order mark honoured, and never
    /// reaches the extractor. Such a file is <see langword="null"/> with a warning when it is larger than the size limit
    /// of the extraction: by its size before it is opened, or, whatever size the storage reports, once one byte over
    /// the limit is read. It is <see langword="null"/> when its first 8192 characters hold a C0 control character
    /// (U+0000 to U+001F) other than tab, line feed, vertical tab, form feed, carriage return, Ctrl-Z or escape,
    /// decided before the rest is decoded. It is read through <see cref="DocumentContent.ReadAsync{T}"/>: a storage that
    /// sends no byte of it for 30 seconds, or does not send all of it within the read deadline of the constructor, its
    /// opening included, ends the call with a <see cref="TimeoutException"/>. As many such files as the constructor allows
    /// are read and decoded at once; a further one waits under <paramref name="cancellationToken"/>, not opened yet and
    /// its read deadline not started.
    /// </summary>
    public async Task<string?> ExtractAsync(DocumentContent document, CancellationToken cancellationToken)
    {
        if (!_plainTextExtensions.Contains(document.Extension))
        {
            return await extractor.ExtractAsync(document, cancellationToken);
        }

        if (document.Length > maxInputBytes)
        {
            logger.WarningPlainTextFileTooLarge(document.Length, maxInputBytes);

            return null;
        }

        await _plainTextReads.WaitAsync(cancellationToken);

        try
        {
            return await ReadPlainTextAsync(document, cancellationToken);
        }
        finally
        {
            _plainTextReads.Release();
        }
    }

    /// <summary>
    /// The text of a document as <see cref="ExtractAsync"/> gives it, for a caller that cannot go on without it. Throws
    /// <see cref="InvalidDataException"/> for a document whose text could not be extracted, a damaged or a binary one; an
    /// empty text is a document parsed with nothing in it, such as a blank one, and is returned.
    /// </summary>
    public async Task<string> ExtractOrThrowAsync(DocumentContent document, CancellationToken cancellationToken)
    {
        return await ExtractAsync(document, cancellationToken)
               ?? throw new InvalidDataException("The text of the file could not be extracted");
    }

    public void Dispose()
    {
        _plainTextReads.Dispose();
    }

    private async Task<string?> ReadPlainTextAsync(DocumentContent document, CancellationToken cancellationToken)
    {
        await using var content = await document.ReadAsync(readTimeout, (stream, token) => stream.ReadAtMostAsync(maxInputBytes, token), logger, cancellationToken);

        if (content.Length > maxInputBytes)
        {
            logger.WarningPlainTextFileOverTheLimit(maxInputBytes);

            return null;
        }

        using var reader = new StreamReader(content, Encoding.UTF8);

        var buffer = new char[BinaryCheckLength];
        var read = await reader.ReadBlockAsync(buffer, cancellationToken);

        if (buffer.AsSpan(0, read).ContainsAny(_binaryControlCharacters))
        {
            return null;
        }

        var bytes = content.GetBuffer().AsSpan(0, (int)content.Length);
        var preamble = reader.CurrentEncoding.Preamble;

        return reader.CurrentEncoding.GetString(bytes.StartsWith(preamble) ? bytes[preamble.Length..] : bytes);
    }
}
