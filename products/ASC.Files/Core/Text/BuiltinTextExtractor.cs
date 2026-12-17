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

/// <summary>
/// Extracts the text of a document in-process, as Markdown, in a sandbox with a memory and a time limit
/// (<see cref="TextExtractionSettings"/>), on the threads of <see cref="TextExtractionPool"/>. A document the sandbox
/// cannot convert or that exceeds a limit gives <see langword="null"/> and one warning with the reason; a failure of
/// the extractor itself throws. Its documents wait in the <paramref name="priority"/> queue of the pool; one instance
/// is registered per <see cref="ExtractionPriority"/> (<see cref="TextExtractorServiceExtensions.AddTextExtractor"/>).
/// </summary>
public sealed class BuiltinTextExtractor(
    TextExtractionPool pool,
    TextExtractionSettings settings,
    ILogger<BuiltinTextExtractor> logger,
    ExtractionPriority priority) : ITextExtractor
{
    private static readonly FrozenSet<AnyDocErrorCode> _documentFaults = new[]
    {
        AnyDocErrorCode.Unsupported,
        AnyDocErrorCode.Malformed,
        AnyDocErrorCode.Encrypted,
        AnyDocErrorCode.MissingPart,
        AnyDocErrorCode.NeedsOcr,
        AnyDocErrorCode.ResourceLimit,
        AnyDocErrorCode.MemoryLimit,
        AnyDocErrorCode.Timeout,
        AnyDocErrorCode.Internal
    }.ToFrozenSet();

    internal ExtractionPriority Priority => priority;

    public async Task<string?> ExtractAsync(DocumentContent document, CancellationToken cancellationToken)
    {
        if (document.Length > settings.MaxInputBytes)
        {
            logger.WarningFileTooLarge(document.Length, settings.MaxInputBytes);

            return null;
        }

        return await pool.RunAsync(token => Extract(document, token), priority, cancellationToken);
    }

    private string? Extract(DocumentContent document, CancellationToken cancellationToken)
    {
        try
        {
            using var session = AnyDocSession.Create(new AnyDocLimits(settings.MaxMemoryBytes, settings.Timeout));

            var extension = Encoding.UTF8.GetByteCount(document.Extension) <= AnyDocSession.MaxExtensionBytes ? document.Extension : string.Empty;

            if (document.Length == 0)
            {
                if (!ReadInputOfUnknownLength(session, document.Stream, extension))
                {
                    logger.WarningFileOfUnknownSizeTooLarge(settings.MaxInputBytes);

                    return null;
                }
            }
            else if (!ReadInput(session, document.Stream, (int)document.Length, extension))
            {
                logger.WarningContentLengthMismatch(document.Length);

                return null;
            }

            session.Convert(cancellationToken);

            return session.ReadOutput();
        }
        catch (AnyDocException e) when (_documentFaults.Contains(e.Code))
        {
            logger.WarningTextNotExtracted(e.Code, e);

            return null;
        }
    }

    private static bool ReadInput(AnyDocSession session, Stream content, int contentLength, string extension)
    {
        var input = session.GetInputSpan(contentLength, extension);

        if (content.ReadAtLeast(input, contentLength, throwOnEndOfStream: false) < contentLength)
        {
            return false;
        }

        Span<byte> next = stackalloc byte[1];

        return content.Read(next) == 0;
    }

    private bool ReadInputOfUnknownLength(AnyDocSession session, Stream content, string extension)
    {
        using var buffer = content.ReadAtMost(settings.MaxInputBytes);

        if (buffer.Length > settings.MaxInputBytes)
        {
            return false;
        }

        var length = (int)buffer.Length;
        buffer.GetBuffer().AsSpan(0, length).CopyTo(session.GetInputSpan(length, extension));

        return true;
    }
}
