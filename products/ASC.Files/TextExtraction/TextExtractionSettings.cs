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


namespace ASC.Files.TextExtraction;

/// <summary>
/// The limits of the built-in text extraction and the size limit of the plain-text files
/// <see cref="ASC.Files.Core.Text.DocumentTextExtractor"/> reads, section
/// <c>files:textExtraction</c>. A missing value takes its default;
/// an unreadable one takes the default and a value out of bounds the nearest bound, each with a warning.
/// </summary>
[Singleton]
public sealed class TextExtractionSettings
{
    public const string ThreadsKey = "files:textExtraction:threads";
    public const string MaxMemoryBytesKey = "files:textExtraction:maxMemoryBytes";
    public const string TimeoutKey = "files:textExtraction:timeout";
    public const string MaxInputBytesKey = "files:textExtraction:maxInputBytes";

    private const long MiB = 1024 * 1024;

    public TextExtractionSettings(IConfiguration configuration, ILogger<TextExtractionSettings> logger)
    {
        Threads = configuration.ReadInt(ThreadsKey, 3, 1, 16, logger);
        MaxMemoryBytes = configuration.ReadLong(MaxMemoryBytesKey, 512 * MiB, 64 * MiB, 1024 * MiB, logger);
        Timeout = configuration.ReadInterval(TimeoutKey, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(600), logger);
        var maxInputBytes = MaxMemoryBytes / 2;
        MaxInputBytes = configuration.ReadLong(MaxInputBytesKey, Math.Min(64 * MiB, maxInputBytes), 1 * MiB, maxInputBytes, logger);
    }

    /// <summary>
    /// How many documents are parsed at once in the process: a count of dedicated threads, 1 up to 16, by default 3,
    /// whatever the number of processors. Whether or not OpenSearch is configured, also how many plain-text files
    /// <see cref="ASC.Files.Core.Text.DocumentTextExtractor"/> reads at once per <see cref="ExtractionPriority"/>, not on
    /// these threads and not counted with the documents. Example: <c>4</c>.
    /// </summary>
    public int Threads { get; init; }

    /// <summary>
    /// The memory one parse may use, the document and its Markdown included, in bytes: 64 MiB up to 1 GiB, by
    /// default 512 MiB. The process may hold this much for each of the <see cref="Threads"/> at once. Example:
    /// <c>536870912</c>.
    /// </summary>
    public long MaxMemoryBytes { get; init; }

    /// <summary>
    /// How long one parse may run: 1 second up to 10 minutes, by default 1 minute. Example: <c>"0.00:01:00"</c>.
    /// </summary>
    public TimeSpan Timeout { get; init; }

    /// <summary>
    /// The largest document that is parsed, and, whether or not OpenSearch is configured, the largest <c>.txt</c>,
    /// <c>.md</c>, <c>.json</c> or <c>.csv</c> chat attachment and the largest <c>.txt</c> or <c>.md</c> knowledge file
    /// that is read, in bytes: 1 MiB up to half of <see cref="MaxMemoryBytes"/>, since the document is held in the
    /// memory of its parse; by default 64 MiB, or that half when it is smaller. A larger one is not read. The
    /// <c>.csv</c> and <c>.json</c> knowledge files are read by their own strategies, without this limit. Example:
    /// <c>67108864</c>.
    /// </summary>
    public long MaxInputBytes { get; init; }

    /// <summary>
    /// How long a document may take to arrive from its storage once its turn has come, the opening of its stream
    /// included: 5 minutes, not configurable.
    /// </summary>
    public TimeSpan ReadTimeout { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The longest Markdown of a parse that is read, in UTF-8 bytes: 64 MiB, not configurable. Its length is known
    /// before it is decoded into a .NET string, so a longer one is never decoded: the document gives no text.
    /// </summary>
    public long MaxOutputBytes { get; init; } = 64 * MiB;
}
