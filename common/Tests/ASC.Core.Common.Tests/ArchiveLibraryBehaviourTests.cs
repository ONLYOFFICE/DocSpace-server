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
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GZipStream_Flush_PutsEverythingWrittenSoFarIntoTheTarget(bool asynchronous)
    {
        // Arrange
        var data = new byte[300_000];
        new Random(1).NextBytes(data);
        using var target = new MemoryStream();
        await using var gzip = new GZipStream(target, CompressionLevel.Optimal, leaveOpen: true);

        // Act
        if (asynchronous)
        {
            await gzip.WriteAsync(data, TestContext.Current.CancellationToken);
            await gzip.FlushAsync(TestContext.Current.CancellationToken);
        }
        else
        {
            gzip.Write(data);
            gzip.Flush();
        }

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

    /// <summary>
    /// <see cref="CompressToTarGz"/> gives a folder entry no data stream at all: the entry refuses one, also an absent
    /// one, and is written without it.
    /// </summary>
    [Fact]
    public void GnuTarEntry_Folder_RefusesADataStreamAndIsWrittenWithoutOne()
    {
        // Arrange
        var folder = new GnuTarEntry(TarEntryType.Directory, "folder/");

        // Act
        var setData = () => folder.DataStream = new MemoryStream([1, 2, 3]);
        var setNone = () => folder.DataStream = null;
        using var archive = new MemoryStream();
        using (var writer = new TarWriter(archive, TarEntryFormat.Gnu, leaveOpen: true))
        {
            writer.WriteEntry(folder);
        }

        // Assert
        setData.Should().Throw<InvalidOperationException>();
        setNone.Should().Throw<InvalidOperationException>();
        archive.Position = 0;
        using var reader = new TarReader(archive);
        var read = reader.GetNextEntry();
        read!.EntryType.Should().Be(TarEntryType.Directory);
        read.Name.Should().Be("folder/");
    }

    /// <summary>
    /// A tar header holds the modification time as octal digits of the seconds since 1970. TarWriter takes an earlier
    /// time and writes it in the binary form of GNU tar instead (the first byte of the field is 0xFF);
    /// <c>CompressToTarGz.ToEntryTime</c> moves such a time to 1970, so the field keeps its digits.
    /// </summary>
    [Theory]
    [InlineData(1969, false)]
    [InlineData(1601, false)]
    [InlineData(1970, true)]
    public void TarWriter_ModificationTimeBefore1970_IsWrittenInTheBinaryFormNotInOctalDigits(int year, bool octal)
    {
        // Arrange
        const int timeOffset = 136;
        var time = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        // Act
        var asGiven = TarHeaderOf(new DateTimeOffset(time));
        var moved = TarHeaderOf(CompressToTarGz.ToEntryTime(time));

        // Assert
        (asGiven[timeOffset] != 0xFF).Should().Be(octal);
        Encoding.ASCII.GetString(moved, timeOffset, 11).Should().MatchRegex("^[0-7]{11}$");
    }

    private static byte[] TarHeaderOf(DateTimeOffset modificationTime)
    {
        using var archive = new MemoryStream();
        using (var writer = new TarWriter(archive, TarEntryFormat.Gnu, leaveOpen: true))
        {
            writer.WriteEntry(new GnuTarEntry(TarEntryType.RegularFile, "a.txt") { ModificationTime = modificationTime });
        }

        return archive.ToArray()[..512];
    }

    /// <summary>
    /// <see cref="CompressToZip"/> sets no encoding for the names of its entries: ZipArchive writes a name with
    /// characters outside ASCII in UTF-8 and says so in the entry (bit 11 of its flags), which is what other
    /// programs read the name by.
    /// </summary>
    [Fact]
    public void ZipArchive_EntryNameOutsideAscii_IsWrittenInUtf8AndMarkedSo()
    {
        // Arrange
        const string name = "Документ №1.docx";
        using var target = new MemoryStream();

        // Act
        using (var archive = new ZipArchive(target, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = archive.CreateEntry(name).Open();
            entry.Write([1, 2, 3]);
        }

        // Assert: the local header of the first entry: its flags at offset 6, the length of the name at 26, the name at 30
        var bytes = target.ToArray();
        var flags = BitConverter.ToUInt16(bytes, 6);
        var nameLength = BitConverter.ToUInt16(bytes, 26);
        (flags & 0x0800).Should().Be(0x0800);
        Encoding.UTF8.GetString(bytes, 30, nameLength).Should().Be(name);
    }

    /// <summary>
    /// <see cref="CompressToTarGz"/> sets nothing for large files: TarWriter writes the size of an entry of 8 GiB or
    /// more, which the octal digits of a tar header cannot hold, in the binary form of GNU tar (the first byte of the
    /// field is 0x80), and writes all of its data.
    /// </summary>
    [Fact]
    public void TarWriter_EntryOfEightGiB_IsWrittenWithItsSizeInTheBinaryForm()
    {
        // Arrange
        const long size = 8L * 1024 * 1024 * 1024;
        var target = new CountingStream();

        // Act
        using (var writer = new TarWriter(target, TarEntryFormat.Gnu, leaveOpen: true))
        {
            writer.WriteEntry(new GnuTarEntry(TarEntryType.RegularFile, "large.bin") { DataStream = new ZeroStream(size) });
        }

        // Assert: the header, the data and the two empty blocks that end an archive; the size field is at offset 124
        const int sizeOffset = 124;
        target.Length.Should().Be(512 + size + 2 * 512);
        target.Start[sizeOffset].Should().Be(0x80);
        BinaryPrimitives.ReadInt64BigEndian(target.Start.AsSpan(sizeOffset + 4, 8)).Should().Be(size);
    }

    /// <summary>
    /// The extraction of a plugin archive (<c>WebPluginManager</c>) counts the bytes of an entry against the size its
    /// header declares. ZipArchive does not hand out the data beyond that size: it gives the declared number of bytes
    /// and then fails the read, so an entry that is longer than declared ends in an error either way.
    /// </summary>
    [Fact]
    public void ZipArchiveEntry_DataLongerThanItsDeclaredSize_IsCutAtThatSizeAndFailsTheRead()
    {
        // Arrange: an entry of 1000 bytes whose headers declare 500
        const int declared = 500;
        using var target = new MemoryStream();
        using (var archive = new ZipArchive(target, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = archive.CreateEntry("plugin.js").Open();
            entry.Write(Enumerable.Range(0, 1000).Select(i => (byte)(i % 7)).ToArray());
        }

        var bytes = target.ToArray();
        const int localUncompressedSize = 22;
        const int centralUncompressedSize = 24;
        var central = bytes.AsSpan().IndexOf(new byte[] { 0x50, 0x4b, 0x01, 0x02 });
        BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(localUncompressedSize)).Should().Be(1000, "control: the local header holds the size");
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(localUncompressedSize), declared);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(central + centralUncompressedSize), declared);

        // Act
        using var read = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var zipEntry = read.Entries.Single();
        using var stream = zipEntry.Open();
        var buffer = new byte[4096];
        long total = 0;
        Exception? failure = null;
        try
        {
            int count;
            while ((count = stream.Read(buffer)) > 0)
            {
                total += count;
            }
        }
        catch (Exception e)
        {
            failure = e;
        }

        // Assert
        zipEntry.Length.Should().Be(declared);
        total.Should().BeLessThanOrEqualTo(declared);
        failure.Should().BeOfType<InvalidDataException>();
    }

    /// <summary>A stream that keeps the first 512 bytes written to it and counts the rest.</summary>
    private sealed class CountingStream : Stream
    {
        private long _length;

        public byte[] Start { get; } = new byte[512];

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => _length;

        public override long Position { get => _length; set => throw new NotSupportedException(); }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
            Write(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (_length < Start.Length)
            {
                var kept = (int)Math.Min(Start.Length - _length, buffer.Length);
                buffer[..kept].CopyTo(Start.AsSpan((int)_length));
            }

            _length += buffer.Length;
        }
    }

    /// <summary>A stream of the given length that reads as zeros, with no memory behind it.</summary>
    private sealed class ZeroStream(long length) : Stream
    {
        private long _position;

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => length;

        public override long Position { get => _position; set => _position = value; }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            var read = (int)Math.Min(buffer.Length, length - _position);
            buffer[..read].Clear();
            _position += read;

            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            _position = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => _position + offset,
                _ => length + offset
            };

            return _position;
        }

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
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
