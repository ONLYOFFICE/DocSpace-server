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

namespace ASC.Files.Core.Text;

/// <summary>
/// A document to extract text from.
/// </summary>
/// <param name="Open">
/// Opens the content of the document at its start. Whoever calls it disposes the stream, and calls it only when it
/// is about to read: an extractor that queues its documents has no open stream per waiting one.
/// </param>
/// <param name="Length">The size of the content in bytes, or 0 when the storage does not report it, such as for a Google Docs document.</param>
/// <param name="Extension">The extension of the file name, with the dot; tells the format when the content does not.</param>
public readonly record struct DocumentContent(Func<CancellationToken, Task<Stream>> Open, long Length, string Extension)
{
    private static readonly TimeSpan _idleTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Opens the document and reads it with <paramref name="read"/>, the stream disposed when it ends. A read that brings
    /// no byte for 30 seconds, or a document not read within <paramref name="readTimeout"/>, its opening included, ends
    /// it with a <see cref="TimeoutException"/>; a cancelled <paramref name="cancellationToken"/> with an
    /// <see cref="OperationCanceledException"/>. Both limits work through the token given to the storage and to
    /// <paramref name="read"/>: a stream that does not watch it is not interrupted while it reads, and an opening that
    /// does not watch it goes on after the call has ended, its stream disposed when it arrives and a failure of it logged
    /// with <paramref name="logger"/> at the debug level.
    /// </summary>
    public async Task<T> ReadAsync<T>(TimeSpan readTimeout, Func<Stream, CancellationToken, Task<T>> read, ILogger logger, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(readTimeout);

        try
        {
            await using var content = new IdleTimeoutStream(await OpenAsync(deadline.Token, logger), _idleTimeout);

            return await read(content, deadline.Token);
        }
        catch (OperationCanceledException e) when (deadline.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"The storage did not send the document within {readTimeout}.", e);
        }
    }

    private async Task<Stream> OpenAsync(CancellationToken cancellationToken, ILogger logger)
    {
        var opening = Open(cancellationToken);

        try
        {
            return await opening.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            _ = DisposeWhenOpenedAsync(opening, logger);

            throw;
        }
    }

    private static async Task DisposeWhenOpenedAsync(Task<Stream> opening, ILogger logger)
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
}
