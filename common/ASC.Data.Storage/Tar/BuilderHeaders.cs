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

namespace ASC.Data.Storage.Tar;

public static class BuilderHeaders
{
    // the layout of a tar header block
    private const int BlockSize = 512;
    private const int SizeOffset = 124;
    private const int SizeLength = 12;
    private const int ChecksumOffset = 148;
    private const int ChecksumLength = 8;

    // the largest size the octal digits of the size field hold
    private const long MaxOctalSize = 0x1_FFFF_FFFF;

    /// <summary>
    /// Builds the tar header of a file whose data is added to the archive apart from it, as the S3 backup does when it
    /// joins stored objects into a tar: the header alone, without the data, its padding and the end of the archive.
    /// The result is one header block, preceded by the GNU long name blocks when the name does not fit the name field
    /// of the header.
    /// </summary>
    public static byte[] CreateHeader(string name, long size)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(size);

        using var stream = new MemoryStream();
        using (var writer = new TarWriter(stream, TarEntryFormat.Gnu, leaveOpen: true))
        {
            writer.WriteEntry(new GnuTarEntry(TarEntryType.RegularFile, name));
        }

        // the writer knows the entry as an empty file and ends the archive with two empty blocks: the blocks before
        // them are the header, and the last of these is the entry's own block, which gets the real size
        var header = stream.GetBuffer().AsSpan(0, (int)stream.Length - 2 * BlockSize).ToArray();
        var block = header.AsSpan(header.Length - BlockSize);

        WriteSize(block.Slice(SizeOffset, SizeLength), size);
        WriteChecksum(block);

        return header;
    }

    private static void WriteSize(Span<byte> field, long size)
    {
        field.Clear();

        if (size <= MaxOctalSize)
        {
            // octal digits padded with zeros, ended by a NUL
            Encoding.ASCII.GetBytes(Convert.ToString(size, 8).PadLeft(SizeLength - 1, '0'), field);
        }
        else
        {
            // the GNU form of a number that the octal digits cannot hold: the high bit of the first byte and the
            // number as big-endian binary in the last bytes
            field[0] = 0x80;
            BinaryPrimitives.WriteInt64BigEndian(field[^sizeof(long)..], size);
        }
    }

    private static void WriteChecksum(Span<byte> block)
    {
        // the sum of the bytes of the block, counted with the checksum field filled with spaces
        var field = block.Slice(ChecksumOffset, ChecksumLength);
        field.Fill((byte)' ');

        var checksum = 0;
        foreach (var value in block)
        {
            checksum += value;
        }

        // six octal digits, a NUL and a space
        Encoding.ASCII.GetBytes(Convert.ToString(checksum, 8).PadLeft(ChecksumLength - 2, '0'), field);
        field[ChecksumLength - 2] = 0;
    }
}
