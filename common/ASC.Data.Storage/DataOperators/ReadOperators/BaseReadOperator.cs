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

namespace ASC.Data.Storage.DataOperators;
public abstract class BaseReadOperator : IDataReadOperator
{
    internal string _tmpdir;
    internal CancellationToken _cancellationToken;

    public string GetFolder()
    {
        return _tmpdir;
    }

    public void SetFolder(string folder)
    {
        _tmpdir = folder;
    }

    public Stream GetEntry(string key)
    {
        _cancellationToken.ThrowIfCancellationRequested();

        var filePath = Path.Combine(_tmpdir, key);
        return File.Exists(filePath) ? File.Open(filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.Read) : null;
    }

    public IEnumerable<string> GetEntries(string key)
    {
        _cancellationToken.ThrowIfCancellationRequested();

        var path = Path.Combine(_tmpdir, key);
        var files = Directory.EnumerateFiles(path);
        return files;
    }

    public IEnumerable<string> GetDirectories(string key)
    {
        _cancellationToken.ThrowIfCancellationRequested();

        var path = Path.Combine(_tmpdir, key);
        var files = Directory.EnumerateDirectories(path);
        return files;
    }

    public void Dispose()
    {
        if (Directory.Exists(_tmpdir))
        {
            Directory.Delete(_tmpdir, true);
        }
    }

    /// <summary>
    /// Unpacks a tar archive into the folder of the operator: its files and folders only, a file that is already there
    /// is replaced. Links, devices and other special entries are left out. An entry whose path leads outside the folder
    /// fails the extraction; a leading slash of the path is dropped, so <c>/a/b</c> is unpacked as <c>a/b</c>. The
    /// extraction stops between two entries once the operator's token is cancelled. An archive that ends without an
    /// empty block after its last entry, also one cut between two entries, fails the extraction with
    /// <see cref="EndOfStreamException"/>; the first of the two empty blocks that end a tar is enough for the reader.
    /// </summary>
    protected void Extract(Stream tarStream)
    {
        var root = Path.GetFullPath(_tmpdir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        // TarReader takes the end of a stream that can seek (the file of a plain tar) for the end of the archive, and
        // refuses an archive without its end only in a stream that cannot: the archive is read through such a view.
        using var reader = new TarReader(tarStream.CanSeek ? new ForwardReadStream(tarStream) : tarStream, leaveOpen: true);
        while (!_cancellationToken.IsCancellationRequested && reader.GetNextEntry() is { } entry)
        {
            switch (entry.EntryType)
            {
                case TarEntryType.Directory:
                    Directory.CreateDirectory(GetExtractPath(root, entry.Name));
                    break;
                // the header that the S3 tar writer built before it moved to TarWriter has no type flag, and such an
                // entry reads as a V7 file
                case TarEntryType.RegularFile or TarEntryType.V7RegularFile or TarEntryType.ContiguousFile:
                    {
                        var path = GetExtractPath(root, entry.Name);
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        using var file = File.Create(path);
                        entry.DataStream?.CopyTo(file);
                        break;
                    }
            }
        }
    }

    private static string GetExtractPath(string root, string entryName)
    {
        var path = Path.GetFullPath(Path.Combine(root, entryName.TrimStart('/', '\\')));

        if (path != root && !path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"The archive entry '{entryName}' leads outside the extraction folder.");
        }

        return path;
    }
}