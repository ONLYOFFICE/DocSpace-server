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

namespace ASC.Core.Common.Tests;

/// <summary>
/// How the archive classes of .NET behave where the code relies on it: the download archives
/// (<see cref="CompressToZip"/>, <see cref="CompressToTarGz"/>) and the tar archives of a backup
/// (<see cref="ChunkZipWriteOperator"/>, <see cref="S3ZipWriteOperator"/>, <see cref="ZipReadOperator"/>,
/// <see cref="TarReadOperator"/>).
/// </summary>
public class ArchiveLibraryBehaviourTests
{
    /// <summary>
    /// The chunked backup writers compare the length of the file under the gzip stream with the chunk size after each
    /// entry and upload the file from its start, so a flush has to leave nothing of the entry in the compressor.
    /// </summary>
    [Fact]
    public void GZipStream_Flush_PutsEverythingWrittenSoFarIntoTheTarget()
    {
        // Arrange
        var data = new byte[300_000];
        new Random(1).NextBytes(data);
        using var target = new MemoryStream();
        using var gzip = new GZipStream(target, CompressionLevel.Optimal, leaveOpen: true);

        // Act
        gzip.Write(data);
        gzip.Flush();

        // Assert: what the target holds decompresses to all of the data, although the stream is not ended
        using var decompress = new GZipStream(new MemoryStream(target.ToArray()), CompressionMode.Decompress);
        var read = new byte[data.Length];
        decompress.ReadAtLeast(read, read.Length, throwOnEndOfStream: false).Should().Be(data.Length);
        read.Should().Equal(data);
    }

    /// <summary>
    /// GZipStream does not ask for the trailer of a gzip stream, so by itself it does not tell a backup that was cut
    /// short from a whole one: the readers rely on <see cref="TarReader"/> for that.
    /// </summary>
    [Fact]
    public void GZipStream_StreamWithoutItsTrailer_ReadsToTheEndWithoutAnError()
    {
        // Arrange
        var data = new byte[10_000];
        new Random(2).NextBytes(data);
        using var compressed = new MemoryStream();
        using (var gzip = new GZipStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(data);
        }

        const int trailerLength = 8;
        var cut = compressed.ToArray()[..^trailerLength];

        // Act
        using var decompress = new GZipStream(new MemoryStream(cut), CompressionMode.Decompress);
        using var read = new MemoryStream();
        decompress.CopyTo(read);

        // Assert
        read.ToArray().Should().Equal(data);
    }

    /// <summary>
    /// A tar.gz backup is read through a GZipStream, which cannot seek: there TarReader refuses an archive that ends
    /// after a whole entry without the two empty blocks that end a tar.
    /// </summary>
    [Fact]
    public void TarReader_StreamThatCannotSeek_ArchiveWithoutItsEnd_Throws()
    {
        // Arrange
        var archive = TarOfTwoEntriesWithoutItsEnd();
        using var reader = new TarReader(new ForwardOnlyReadStream(archive));

        // Act
        var act = () =>
        {
            while (reader.GetNextEntry() is { } entry)
            {
                entry.DataStream?.CopyTo(Stream.Null);
            }
        };

        // Assert
        act.Should().Throw<EndOfStreamException>();
    }

    /// <summary>
    /// A plain tar backup is read from its file, which can seek: there TarReader takes the end of the file after a
    /// whole entry for the end of the archive, so such a cut is not noticed.
    /// </summary>
    [Fact]
    public void TarReader_StreamThatCanSeek_ArchiveWithoutItsEnd_EndsAfterTheLastWholeEntry()
    {
        // Arrange
        var archive = TarOfTwoEntriesWithoutItsEnd();
        using var reader = new TarReader(new MemoryStream(archive));

        // Act
        var names = new List<string>();
        while (reader.GetNextEntry() is { } entry)
        {
            names.Add(entry.Name);
        }

        // Assert
        names.Should().Equal("a.txt", "b.txt");
    }

    /// <summary>
    /// A tar header holds the size of its entry and precedes the data, so TarWriter cannot write data of an unknown
    /// length into an archive it cannot go back in: <see cref="CompressToTarGz"/> copies such data to a temporary file.
    /// </summary>
    [Fact]
    public void TarWriter_DataThatCannotSeekIntoAnArchiveThatCannotSeek_IsRefused()
    {
        // Arrange
        using var gzip = new GZipStream(new MemoryStream(), CompressionLevel.Optimal);
        using var writer = new TarWriter(gzip, TarEntryFormat.Gnu, leaveOpen: true);
        var entry = new GnuTarEntry(TarEntryType.RegularFile, "a.txt") { DataStream = new ForwardOnlyReadStream([1, 2, 3]) };

        // Act
        var act = () => writer.WriteEntry(entry);

        // Assert
        act.Should().Throw<IOException>();
    }

    /// <summary>
    /// A zip archive takes one entry at a time, so <see cref="CompressToZip"/> closes the entry that was left open
    /// before it puts the next one.
    /// </summary>
    [Fact]
    public void ZipArchive_EntryCreatedWhileAnotherIsOpen_IsRefused()
    {
        // Arrange
        using var archive = new ZipArchive(new MemoryStream(), ZipArchiveMode.Create);
        using var open = archive.CreateEntry("first.txt").Open();

        // Act
        var act = () => archive.CreateEntry("second.txt");

        // Assert
        act.Should().Throw<IOException>();
    }

    /// <summary>
    /// A zip timestamp holds the years 1980 to 2107 and ZipArchiveEntry refuses any other date, so
    /// <see cref="CompressToZip"/> stores such a date as the nearest bound.
    /// </summary>
    [Theory]
    [InlineData(1979, 12, 31, 23, 59, 59)]
    [InlineData(2108, 1, 1, 0, 0, 0)]
    public void ZipArchiveEntry_LastWriteTimeOutsideTheZipRange_IsRefused(int year, int month, int day, int hour, int minute, int second)
    {
        // Arrange
        using var archive = new ZipArchive(new MemoryStream(), ZipArchiveMode.Create);
        var entry = archive.CreateEntry("dated.txt");

        // Act
        var act = () => entry.LastWriteTime = new DateTimeOffset(year, month, day, hour, minute, second, TimeSpan.Zero);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    /// <summary>
    /// <see cref="CompressToZip"/> sets no option for large archives: ZipArchive writes an entry over 4 GiB in the
    /// Zip64 form on its own, and reads it back.
    /// </summary>
    [Fact]
    public void ZipArchive_EntryOverFourGiB_IsWrittenAndReadBack()
    {
        // Arrange
        const long megabyte = 1024 * 1024;
        const long megabytes = 4 * 1024 + 1;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

        try
        {
            // Act: zeros compress to a file of a few megabytes
            using (var file = File.Create(path))
            using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
            {
                var block = new byte[megabyte];
                using (var large = archive.CreateEntry("large.bin").Open())
                {
                    for (var i = 0; i < megabytes; i++)
                    {
                        large.Write(block);
                    }
                }

                using var small = archive.CreateEntry("after.txt").Open();
                small.Write([1, 2, 3]);
            }

            // Assert
            using var read = new ZipArchive(File.OpenRead(path), ZipArchiveMode.Read);
            read.Entries.Select(e => (e.FullName, e.Length)).Should().Equal(("large.bin", megabytes * megabyte), ("after.txt", 3L));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static byte[] TarOfTwoEntriesWithoutItsEnd()
    {
        const int endOfArchiveLength = 2 * 512;

        using var archive = new MemoryStream();
        using (var writer = new TarWriter(archive, TarEntryFormat.Gnu, leaveOpen: true))
        {
            writer.WriteEntry(new GnuTarEntry(TarEntryType.RegularFile, "a.txt") { DataStream = new MemoryStream(new byte[700]) });
            writer.WriteEntry(new GnuTarEntry(TarEntryType.RegularFile, "b.txt") { DataStream = new MemoryStream(new byte[700]) });
        }

        return archive.ToArray()[..^endOfArchiveLength];
    }
}
