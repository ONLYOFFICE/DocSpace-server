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
namespace ASC.Files.TextExtraction;

/// <summary>
/// Extracts the text of a document in-process, as Markdown, in a sandbox with a memory and a time limit
/// (<see cref="TextExtractionSettings"/>). A document the sandbox cannot convert or that exceeds a limit gives
/// <see langword="null"/> and one warning with the reason; a failure of the extractor itself throws. A sandbox that
/// cannot be created throws <see cref="TextExtractionUnavailableException"/> for every document: its native library
/// keeps the failure of its first load for the life of the process, and the limits come from the settings. That cause
/// is logged as an error the first time and then at most once a minute per instance. One instance is registered per
/// <see cref="ExtractionPriority"/> (<see cref="TextExtractorServiceExtensions.AddTextExtractor"/>).
/// </summary>
/// <remarks>
/// A document first waits for its turn among the documents of <paramref name="priority"/>
/// (<see cref="TextExtractionPool.EnterAsync"/>), under its cancellation token, with no sandbox and without its stream
/// opened. With its turn it is read asynchronously on the caller's side, straight into the memory of its sandbox when
/// its size is known, and only then waits in the <paramref name="priority"/> queue of the pool, whose threads do
/// nothing but parse. A storage that sends no byte of the document for 30 seconds, or does not send all of it within
/// <see cref="TextExtractionSettings.ReadTimeout"/> of the turn, its opening included, ends the extraction with a
/// <see cref="TimeoutException"/>, and a cancelled token ends it with an <see cref="OperationCanceledException"/>;
/// either way the turn goes to the next document. Neither stops a storage that ignores the token: the opening of a
/// WebDAV or Google Drive file of unknown size copies the whole body before it gives the stream, and goes on outside
/// the turn after the extraction has ended, its stream disposed when it arrives.
/// </remarks>
public sealed class BuiltinTextExtractor(
    TextExtractionPool pool,
    TextExtractionSettings settings,
    ILogger<BuiltinTextExtractor> logger,
    ExtractionPriority priority) : ITextExtractor
{
    private const int ReadBytes = 81920;

    private static readonly TimeSpan _readIdleTimeout = TimeSpan.FromSeconds(30);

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

    private readonly WarningThrottle _unavailable = new();

    internal ExtractionPriority Priority => priority;

    public async Task<string?> ExtractAsync(DocumentContent document, CancellationToken cancellationToken)
    {
        if (document.Length > settings.MaxInputBytes)
        {
            logger.WarningFileTooLarge(document.Length, settings.MaxInputBytes);

            return null;
        }

        return await pool.EnterAsync(priority, turn => ConvertAsync(document, turn, cancellationToken), cancellationToken);
    }

    private async Task<string?> ConvertAsync(DocumentContent document, ExtractionTurn turn, CancellationToken cancellationToken)
    {
        using var session = CreateSession();

        try
        {
            if (!await ReadInputAsync(session, document, cancellationToken))
            {
                return null;
            }

            return await turn.RunAsync(token => Convert(session, token), cancellationToken);
        }
        catch (AnyDocException e) when (_documentFaults.Contains(e.Code))
        {
            logger.WarningTextNotExtracted(e.Code, e);

            return null;
        }
    }

    private AnyDocSession CreateSession()
    {
        try
        {
            return AnyDocSession.Create(new AnyDocLimits(settings.MaxMemoryBytes, settings.Timeout));
        }
        catch (Exception e)
        {
            if (_unavailable.ShouldLog())
            {
                logger.ErrorSandboxNotCreated(priority, e);
            }

            throw new TextExtractionUnavailableException(e);
        }
    }

    private async Task<bool> ReadInputAsync(AnyDocSession session, DocumentContent document, CancellationToken cancellationToken)
    {
        var extension = Encoding.UTF8.GetByteCount(document.Extension) <= AnyDocSession.MaxExtensionBytes ? document.Extension : string.Empty;

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(settings.ReadTimeout);

        try
        {
            await using var content = new IdleTimeoutStream(await OpenAsync(document, deadline.Token), _readIdleTimeout);

            if (document.Length == 0)
            {
                using var buffer = await content.ReadAtMostAsync(settings.MaxInputBytes, deadline.Token);

                if (buffer.Length > settings.MaxInputBytes)
                {
                    logger.WarningFileOfUnknownSizeTooLarge(settings.MaxInputBytes);

                    return false;
                }

                var length = (int)buffer.Length;
                buffer.GetBuffer().AsSpan(0, length).CopyTo(session.GetInputMemory(length, extension).Span);

                return true;
            }

            if (!await FillAsync(content, session.GetInputMemory((int)document.Length, extension), deadline.Token))
            {
                logger.WarningContentLengthMismatch(document.Length);

                return false;
            }

            return true;
        }
        catch (OperationCanceledException e) when (deadline.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"The storage did not send the document within {settings.ReadTimeout}.", e);
        }
    }

    private async Task<Stream> OpenAsync(DocumentContent document, CancellationToken cancellationToken)
    {
        var opening = document.Open(cancellationToken);

        try
        {
            return await opening.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            _ = DisposeWhenOpenedAsync(opening);

            throw;
        }
    }

    private async Task DisposeWhenOpenedAsync(Task<Stream> opening)
    {
        try
        {
            await using var stream = await opening;
        }
        catch (OperationCanceledException)
        {
            // the storage honoured the token, so nothing was opened
        }
        catch (Exception e)
        {
            logger.DebugAbandonedOpenFailed(e);
        }
    }

    private static async Task<bool> FillAsync(Stream content, Memory<byte> input, CancellationToken cancellationToken)
    {
        var filled = 0;

        while (filled < input.Length)
        {
            var read = await content.ReadAsync(input.Slice(filled, Math.Min(ReadBytes, input.Length - filled)), cancellationToken);

            if (read == 0)
            {
                return false;
            }

            filled += read;
        }

        return await content.ReadAsync(new byte[1], cancellationToken) == 0;
    }

    private static string Convert(AnyDocSession session, CancellationToken cancellationToken)
    {
        session.Convert(cancellationToken);

        return session.ReadOutput();
    }
}
