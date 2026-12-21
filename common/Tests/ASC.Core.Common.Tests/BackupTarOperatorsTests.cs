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
/// The tar archives of a backup: the writers (<see cref="ZipWriteOperator"/>, the chunked
/// <see cref="ChunkZipWriteOperator"/> and <see cref="S3ZipWriteOperator"/>, the header that
/// <see cref="BuilderHeaders"/> builds for the S3 tar) and the readers that unpack them for a restore
/// (<see cref="ZipReadOperator"/>, <see cref="TarReadOperator"/>).
/// </summary>
public sealed class BackupTarOperatorsTests : IDisposable
{
    private const int ChunkSize = 4096;
    private const int TarBlockSize = 512;
    private const string CyrillicKey = "storage/Папка/Документ №1.docx";
    private static readonly string _longKey = "storage/" + new string('n', 150) + ".bin";

    // an archive of three files that the backup writers produced while they were built on the SharpZipLib fork
    private const string ArchiveOfTheFork = "H4sIAKbkI2sA/+zVQYrCQBAF0DpKTpB02UlnOwfIJcSMEgYSSCK4HKJHkNnOFdwIKo5eofoKnsSIm3FgcCFplPy3aahNL4pff+jXs5q6pVipWClSV3/fVkQcaVaxjtiYdm6MYfIUOTCt6mFJHvXUOCurrvcPz8sP/OAtKfJJkuUfHf1xSbgJw3/zP9Dxr1twmcftJSAvIQd6nv80K4P8KTkoJnCy//v9b277X2tG/7tRvY+KPCXoKfmWlRxlJ6tAlnKQnZ3LXtbyYxvvtPhiPy1Gswf/uJt/Dm/zP+Ao1Mi/C7axn7K2jWxkSwAAAAAAAAAAAAAAAPDyzgIIIIAAAwBJNenzACgAAA==";

    // a tar of two files as the S3 writer joined it while BuilderHeaders was built on the SharpZipLib fork, gzipped
    private const string S3TarOfTheFork = "H4sIAAAAAAACE8vPSdFP1CupKGGgHTCAAFy0gYGROYINEjc0NDAyYVBgoAcoLS5JLALaVVqcWoRPnV9+XirD8ANZ+Zl5qSkKSZUKJRmpCsHGCuVFmSX4Q2IUDCOQD8z/SQOd/w1NMfO/0Wj+pwcoTk3Oz0tRyE/KSk0uGc0Oo2AUjIJRMGIAAGCsE/wADAAA";

    private readonly ArchiveTestFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public async Task ZipWriteOperator_Archive_IsRestoredByZipReadOperator()
    {
        // Arrange
        var entries = BackupEntries();
        var archivePath = _folder.File("backup.tar.gz");
        var reported = 0;

        // Act
        await using (var writer = new ZipWriteOperator(_folder.CreateTempStream(), archivePath))
        {
            foreach (var (key, data) in entries)
            {
                await writer.WriteEntryAsync(key, new MemoryStream(data), () =>
                {
                    reported++;
                    return Task.CompletedTask;
                });
            }
        }

        // Assert
        reported.Should().Be(entries.Count);
        AssertGzipIsEnded(await File.ReadAllBytesAsync(archivePath, TestContext.Current.CancellationToken));
        AssertRestored(archivePath, entries);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChunkedWriter_Chunks_JoinIntoOneArchive(bool s3)
    {
        // Arrange
        var entries = BackupEntries();
        var holder = new RecordingSessionHolder(ChunkSize);
        var session = new CommonChunkedUploadSession(-1);
        IDataWriteOperator writer = s3
            ? new S3ZipWriteOperator(_folder.CreateTempStream(), session, holder)
            : new ChunkZipWriteOperator(_folder.CreateTempStream(), session, holder);

        // Act
        await using (writer)
        {
            foreach (var (key, data) in entries)
            {
                await writer.WriteEntryAsync(key, new ForwardOnlyReadStream(data), () => Task.CompletedTask);
            }
        }

        // Assert
        var chunks = holder.ChunksInOrder();
        chunks.Count.Should().BeGreaterThan(2, "the archive is larger than the chunk size several times over");
        chunks.SkipLast(1).Should().OnlyContain(chunk => chunk.Length == holder.MaxChunkUploadSize);

        var archive = chunks.SelectMany(chunk => chunk).ToArray();
        writer.Hash.Should().Be(Convert.ToHexString(SHA256.HashData(archive)));
        writer.StoragePath.Should().Be(RecordingSessionHolder.FinalizedPath);
        AssertGzipIsEnded(archive);

        var archivePath = _folder.File("chunked.tar.gz");
        await File.WriteAllBytesAsync(archivePath, archive, TestContext.Current.CancellationToken);
        AssertRestored(archivePath, entries);
    }

    [Fact]
    public void ZipReadOperator_ArchiveCutOnAnEntryBoundary_FailsInsteadOfRestoringAPart()
    {
        // Arrange: what a writer had put into the file after two whole entries, without the end of the tar and of the gzip
        using var archive = new MemoryStream();
        using (var gzip = new GZipStream(archive, CompressionLevel.Optimal, leaveOpen: true))
        using (var writer = new TarWriter(gzip, TarEntryFormat.Gnu, leaveOpen: true))
        {
            writer.WriteEntry(new GnuTarEntry(TarEntryType.RegularFile, "a.txt") { DataStream = new MemoryStream(new byte[700]) });
            writer.WriteEntry(new GnuTarEntry(TarEntryType.RegularFile, "b.txt") { DataStream = new MemoryStream(new byte[700]) });
            gzip.Flush();

            File.WriteAllBytes(_folder.File("cut.tar.gz"), archive.ToArray());
        }

        // Act
        var act = () => new ZipReadOperator(_folder.File("cut.tar.gz"), false, TestContext.Current.CancellationToken);

        // Assert
        act.Should().Throw<EndOfStreamException>();
    }

    [Fact]
    public void TarReadOperator_ArchiveCutOnAnEntryBoundary_FailsInsteadOfRestoringAPart()
    {
        // Arrange: a plain tar of two whole entries without the two empty blocks that end it
        using var archive = new MemoryStream();
        using (var writer = new TarWriter(archive, TarEntryFormat.Gnu, leaveOpen: true))
        {
            writer.WriteEntry(new GnuTarEntry(TarEntryType.RegularFile, "a.txt") { DataStream = new MemoryStream(new byte[700]) });
            writer.WriteEntry(new GnuTarEntry(TarEntryType.RegularFile, "b.txt") { DataStream = new MemoryStream(new byte[700]) });
        }

        File.WriteAllBytes(_folder.File("cut.tar"), archive.ToArray()[..^(2 * TarBlockSize)]);

        // Act
        var act = () => new TarReadOperator(_folder.File("cut.tar"), false, TestContext.Current.CancellationToken);

        // Assert
        act.Should().Throw<EndOfStreamException>();
    }

    [Fact]
    public void TarReadOperator_ArchiveWithTheFirstOfItsTwoClosingBlocks_IsReadAsWhole()
    {
        // Arrange: the reader takes the first empty block after an entry for the end of the archive
        using var archive = new MemoryStream();
        using (var writer = new TarWriter(archive, TarEntryFormat.Gnu, leaveOpen: true))
        {
            writer.WriteEntry(new GnuTarEntry(TarEntryType.RegularFile, "a.txt") { DataStream = new MemoryStream(new byte[700]) });
            writer.WriteEntry(new GnuTarEntry(TarEntryType.RegularFile, "b.txt") { DataStream = new MemoryStream(new byte[700]) });
        }

        File.WriteAllBytes(_folder.File("one-block.tar"), archive.ToArray()[..^TarBlockSize]);

        // Act
        using var reader = new TarReadOperator(_folder.File("one-block.tar"), false, TestContext.Current.CancellationToken);

        // Assert
        ReadEntry(reader, "a.txt").Should().HaveCount(700);
        ReadEntry(reader, "b.txt").Should().HaveCount(700);
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("a/../../outside.txt")]
    // a folder next to the extraction folder whose name starts with the name of that folder
    [InlineData("../unsafe.tar-next/outside.txt")]
    public void ZipReadOperator_EntryThatLeadsOutsideTheFolder_FailsAndWritesNothingThere(string entryName)
    {
        // Arrange
        var archivePath = WriteTarGz("unsafe.tar.gz", new GnuTarEntry(TarEntryType.RegularFile, entryName) { DataStream = new MemoryStream([1, 2, 3]) });

        // Act
        var act = () => new ZipReadOperator(archivePath, false, TestContext.Current.CancellationToken);

        // Assert
        act.Should().Throw<InvalidDataException>();
        Directory.GetFiles(_folder.Path, "outside.txt", SearchOption.AllDirectories).Should().BeEmpty();
    }

    [Fact]
    public void ZipReadOperator_EntryWithARootedPath_IsUnpackedInsideTheFolder()
    {
        // Arrange
        var archivePath = WriteTarGz("rooted.tar.gz", new GnuTarEntry(TarEntryType.RegularFile, "/etc/rooted.txt") { DataStream = new MemoryStream([1, 2, 3]) });

        // Act
        using var reader = new ZipReadOperator(archivePath, false, TestContext.Current.CancellationToken);

        // Assert
        File.ReadAllBytes(Path.Combine(reader.GetFolder(), "etc", "rooted.txt")).Should().Equal(1, 2, 3);
    }

    [Fact]
    public void ZipReadOperator_Links_AreLeftOut()
    {
        // Arrange
        var archivePath = WriteTarGz("links.tar.gz",
            new GnuTarEntry(TarEntryType.RegularFile, "a.txt") { DataStream = new MemoryStream([1, 2, 3]) },
            new GnuTarEntry(TarEntryType.SymbolicLink, "symbolic") { LinkName = _folder.File("links.tar.gz") },
            new GnuTarEntry(TarEntryType.HardLink, "hard") { LinkName = "a.txt" },
            new GnuTarEntry(TarEntryType.Directory, "folder/"));

        // Act
        using var reader = new ZipReadOperator(archivePath, false, TestContext.Current.CancellationToken);

        // Assert
        Directory.GetFileSystemEntries(reader.GetFolder()).Select(Path.GetFileName).Should().BeEquivalentTo("a.txt", "folder");
    }

    [Fact]
    public void ZipReadOperator_CancelledToken_UnpacksNothing()
    {
        // Arrange
        var archivePath = WriteTarGz("cancelled.tar.gz", new GnuTarEntry(TarEntryType.RegularFile, "a.txt") { DataStream = new MemoryStream([1, 2, 3]) });
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        // Act
        using var reader = new ZipReadOperator(archivePath, false, cancellation.Token);

        // Assert
        Directory.Exists(reader.GetFolder()).Should().BeFalse();
    }

    [Fact]
    public void ZipReadOperator_ArchiveWrittenWithTheFork_IsRestored()
    {
        // Arrange
        var archivePath = _folder.File("fork.tar.gz");
        File.WriteAllBytes(archivePath, Convert.FromBase64String(ArchiveOfTheFork));

        // Act & Assert
        AssertRestored(archivePath,
        [
            ("a.txt", Encoding.UTF8.GetBytes("first")),
            ("dir/" + new string('n', 150) + ".txt", Encoding.UTF8.GetBytes("second")),
            ("Папка/Документ №1.docx", Encoding.UTF8.GetBytes("третий"))
        ]);
    }

    [Fact]
    public void TarReadOperator_TarJoinedByTheS3WriterWithTheFork_IsRestored()
    {
        // Arrange
        var archivePath = _folder.File("fork-s3.tar");
        using (var gzip = new GZipStream(new MemoryStream(Convert.FromBase64String(S3TarOfTheFork)), CompressionMode.Decompress))
        using (var tar = File.Create(archivePath))
        {
            gzip.CopyTo(tar);
        }

        // Act
        using var reader = new TarReadOperator(archivePath, false, TestContext.Current.CancellationToken);

        // Assert
        ReadEntry(reader, "old/a.txt").Should().Equal(Encoding.UTF8.GetBytes("joined by the S3 writer"));
        ReadEntry(reader, "old/b.txt").Should().Equal(Encoding.UTF8.GetBytes("second object"));
    }

    [Fact]
    public void BuilderHeaders_HeadersJoinedWithTheData_AreRestoredByTarReadOperator()
    {
        // Arrange: the S3 writer puts a header, the data of the object and the padding to a whole block, and two empty
        // blocks after the last object
        var entries = BackupEntries();
        var archivePath = _folder.File("joined.tar");
        using (var tar = File.Create(archivePath))
        {
            foreach (var (key, data) in entries)
            {
                // Act
                var header = BuilderHeaders.CreateHeader(key, data.Length);

                (header.Length % TarBlockSize).Should().Be(0);
                tar.Write(header);
                tar.Write(data);
                tar.Write(new byte[(TarBlockSize - data.Length % TarBlockSize) % TarBlockSize]);
            }

            tar.Write(new byte[2 * TarBlockSize]);
        }

        // Assert
        using var reader = new TarReadOperator(archivePath, false, TestContext.Current.CancellationToken);
        foreach (var (key, data) in entries)
        {
            ReadEntry(reader, key).Should().Equal(data);
        }
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(1L)]
    // the largest size the octal digits of the header hold, and the first one that is stored as a binary number
    [InlineData(0x1_FFFF_FFFFL)]
    [InlineData(0x2_0000_0000L)]
    [InlineData(5L * 1024 * 1024 * 1024 * 1024)]
    public void BuilderHeaders_Header_TellsTheNameAndTheSize(long size)
    {
        // Act
        var header = BuilderHeaders.CreateHeader(_longKey, size);

        // Assert: the reader takes the header from a stream that cannot seek, so it does not look for the data
        using var reader = new TarReader(new ForwardOnlyReadStream(header));
        var entry = reader.GetNextEntry();
        entry.Should().NotBeNull();
        entry!.Name.Should().Be(_longKey);
        entry.Length.Should().Be(size);
        entry.EntryType.Should().Be(TarEntryType.RegularFile);
    }

    [Fact]
    public void BuilderHeaders_SizeField_IsOctalWhileItsDigitsHoldTheSizeAndBinaryAbove()
    {
        // Arrange: where a tar header keeps the size of its entry
        const int sizeOffset = 124;
        const int sizeLength = 12;

        // Act
        var octal = BuilderHeaders.CreateHeader("a.txt", 0x1_FFFF_FFFF).AsSpan(sizeOffset, sizeLength).ToArray();
        var binary = BuilderHeaders.CreateHeader("a.txt", 0x2_0000_0000).AsSpan(sizeOffset, sizeLength).ToArray();

        // Assert
        octal.Should().Equal(Encoding.ASCII.GetBytes("77777777777\0"));
        binary.Should().Equal(0x80, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0);
    }

    [Fact]
    public void BuilderHeaders_NegativeSize_IsRefused()
    {
        // Act
        var act = () => BuilderHeaders.CreateHeader("a.txt", -1);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    private static List<(string Key, byte[] Data)> BackupEntries()
    {
        // data that does not compress, so that the archive is as large as the files and takes many chunks
        var large = new byte[40 * ChunkSize + 123];
        new Random(20261217).NextBytes(large);

        return
        [
            ("databases/core/tenants.xml", Encoding.UTF8.GetBytes("<tenants />")),
            (_longKey, [1, 2, 3]),
            (CyrillicKey, Encoding.UTF8.GetBytes("документ")),
            ("storage/empty.bin", []),
            ("storage/large.bin", large),
            ("storage/after-large.txt", Encoding.UTF8.GetBytes("the entry after the large one"))
        ];
    }

    private string WriteTarGz(string fileName, params TarEntry[] entries)
    {
        var archivePath = _folder.File(fileName);

        using var file = File.Create(archivePath);
        using var gzip = new GZipStream(file, CompressionLevel.Optimal);
        using var writer = new TarWriter(gzip, TarEntryFormat.Gnu);
        foreach (var entry in entries)
        {
            writer.WriteEntry(entry);
        }

        return archivePath;
    }

    /// <summary>
    /// A gzip stream ends with a trailer whose last four bytes are the length of the data it holds, which GZipStream
    /// does not ask for when it reads: a writer that left the trailer out would pass the restore below all the same.
    /// </summary>
    private static void AssertGzipIsEnded(byte[] archive)
    {
        using var gzip = new GZipStream(new MemoryStream(archive), CompressionMode.Decompress);
        using var tar = new MemoryStream();
        gzip.CopyTo(tar);

        BinaryPrimitives.ReadUInt32LittleEndian(archive.AsSpan(^sizeof(uint)..)).Should().Be((uint)tar.Length);
    }

    private static void AssertRestored(string archivePath, List<(string Key, byte[] Data)> entries)
    {
        using var reader = new ZipReadOperator(archivePath, false, TestContext.Current.CancellationToken);

        foreach (var (key, data) in entries)
        {
            ReadEntry(reader, key).Should().Equal(data, "the entry {0} is restored", key);
        }

        Directory.GetFiles(reader.GetFolder(), "*", SearchOption.AllDirectories).Should().HaveCount(entries.Count);
    }

    private static byte[] ReadEntry(IDataReadOperator reader, string key)
    {
        using var stream = reader.GetEntry(key);
        stream.Should().NotBeNull("the entry {0} is in the archive", key);

        using var copy = new MemoryStream();
        stream.CopyTo(copy);

        return copy.ToArray();
    }

    /// <summary>Keeps the chunks a writer uploads instead of sending them to a storage.</summary>
    private sealed class RecordingSessionHolder(long chunkSize) : CommonChunkedUploadSessionHolder(null, "backup", null, chunkSize)
    {
        public const string FinalizedPath = "finalized";

        private readonly ConcurrentDictionary<int, byte[]> _chunks = new();

        public List<byte[]> ChunksInOrder()
        {
            _chunks.Keys.Order().Should().Equal(Enumerable.Range(1, _chunks.Count), "the chunks are numbered from 1 without a gap");

            return _chunks.OrderBy(chunk => chunk.Key).Select(chunk => chunk.Value).ToList();
        }

        public override async Task<(string, string)> UploadChunkAsync(CommonChunkedUploadSession uploadSession, Stream stream, long length, int chunkNumber)
        {
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy);
            copy.Length.Should().Be(length);
            _chunks.TryAdd(chunkNumber, copy.ToArray()).Should().BeTrue("a chunk number is used once");

            return (FinalizedPath, chunkNumber.ToString(CultureInfo.InvariantCulture));
        }

        public override Task<string> FinalizeAsync(CommonChunkedUploadSession uploadSession)
        {
            return Task.FromResult(FinalizedPath);
        }
    }
}
