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

namespace ASC.Web.Files.Core.Compress;

/// <summary>
/// Archives the data stream into the .tar.gz format.
/// </summary>
[Scope]
public class CompressToTarGz(TempStream tempStream) : ICompress
{
    private GZipStream _gzipStream;
    private TarWriter _tarWriter;
    private string _entryTitle;
    private DateTime? _entryTime;

    /// <summary>
    /// Initializes and sets a new output stream for archiving.
    /// </summary>
    /// <param name="stream">Accepts a new stream, it will contain an archive upon completion of work.</param>
    public Task SetStream(Stream stream)
    {
        _gzipStream = new GZipStream(stream, CompressionLevel.Optimal, leaveOpen: true);
        _tarWriter = new TarWriter(_gzipStream, TarEntryFormat.Gnu, leaveOpen: true);

        return Task.CompletedTask;
    }

    /// <summary>
    /// Creates an archive entity (a separate file in the archive).
    /// </summary>
    /// <param name="title">The file name with an extension.</param>
    /// <param name="lastModification">The date and time when the file was last modified.</param>
    public Task CreateEntry(string title, DateTime? lastModification = null)
    {
        // the entry is written by PutStream or PutNextEntry: one that was created but never put leaves no trace in the archive
        _entryTitle = title;
        _entryTime = lastModification;

        return Task.CompletedTask;
    }

    /// <summary>
    /// Transfers the file itself to the archive.
    /// </summary>
    /// <param name="readStream">The file data.</param>
    public async Task PutStream(Stream readStream)
    {
        // a tar header holds the size of the entry and comes before its data, so the data has to be of a known length:
        // a stream that cannot tell it is copied to a temporary file first
        var (buffered, isNew) = await tempStream.TryGetBufferedAsync(readStream);
        try
        {
            await _tarWriter.WriteEntryAsync(CreateTarEntry(TarEntryType.RegularFile, buffered));
        }
        finally
        {
            if (isNew)
            {
                await buffered.DisposeAsync();
            }
        }
    }

    /// <summary>
    /// Puts an entry to the output stream.
    /// </summary>
    public async Task PutNextEntry()
    {
        var entryType = _entryTitle.EndsWith('/') ? TarEntryType.Directory : TarEntryType.RegularFile;

        await _tarWriter.WriteEntryAsync(CreateTarEntry(entryType, null));
    }

    /// <summary>
    /// Closes the current entry.
    /// </summary>
    public Task CloseEntry()
    {
        // an entry is written whole by PutStream or PutNextEntry, there is nothing left to close
        return Task.CompletedTask;
    }

    /// <summary>
    /// Returns the resource title (does not affect the work of the class).
    /// </summary>
    public Task<string> GetTitle() => Task.FromResult(FilesUCResource.FilesWillBeCompressedTarGz);

    /// <summary>
    /// Returns the archive extension (does not affect the work of the class).
    /// </summary>
    public Task<string> GetArchiveExtension() => Task.FromResult(CompressToArchive.TarExt);

    /// <summary>
    /// Performs the application-defined tasks associated with freeing, releasing, or resetting unmanaged resources.
    /// </summary>
    public void Dispose()
    {
        _tarWriter?.Dispose();
        _tarWriter = null;
        _gzipStream?.Dispose();
        _gzipStream = null;
    }

    private GnuTarEntry CreateTarEntry(TarEntryType entryType, Stream dataStream)
    {
        var entry = new GnuTarEntry(entryType, _entryTitle);

        // a folder entry takes no data, not even an absent one
        if (dataStream != null)
        {
            entry.DataStream = dataStream;
        }

        if (_entryTime.HasValue)
        {
            entry.ModificationTime = ToEntryTime(_entryTime.Value);
        }

        return entry;
    }

    /// <summary>
    /// The modification time of an entry: the date and time as they are given, whatever their kind, and never before
    /// 1970: a tar header holds the time as octal digits of the seconds since then, and TarWriter writes an earlier
    /// time in the binary form of GNU tar instead.
    /// </summary>
    internal static DateTimeOffset ToEntryTime(DateTime lastModification)
    {
        var entryTime = lastModification < DateTime.UnixEpoch ? DateTime.UnixEpoch : lastModification;

        return new DateTimeOffset(DateTime.SpecifyKind(entryTime, DateTimeKind.Unspecified), TimeSpan.Zero);
    }
}
