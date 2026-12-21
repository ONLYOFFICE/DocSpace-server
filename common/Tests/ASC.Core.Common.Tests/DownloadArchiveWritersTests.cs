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
/// The archives a download of several files is packed into: <see cref="CompressToZip"/> and
/// <see cref="CompressToTarGz"/>, read back with the archive classes of .NET.
/// </summary>
public sealed class DownloadArchiveWritersTests : IDisposable
{
    private const string FolderTitle = "Папка/";
    private const string FileTitle = "Папка/Документ №1.docx";
    private static readonly string _longTitle = "long/" + new string('n', 150) + ".txt";
    private static readonly byte[] _first = Encoding.UTF8.GetBytes("the first file");
    private static readonly byte[] _second = Encoding.UTF8.GetBytes("the second file, read from a stream that cannot seek");
    private static readonly DateTime _modified = new(2024, 2, 3, 4, 5, 6);

    private readonly ArchiveTestFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public async Task Zip_FilesAndFolder_AreReadBackWithNamesBytesAndDate()
    {
        // Arrange
        using var archive = new MemoryStream();

        // Act
        using (var zip = new CompressToZip())
        {
            await zip.SetStream(archive);

            await zip.CreateEntry(FolderTitle);
            await zip.PutNextEntry();
            await zip.CloseEntry();

            await zip.CreateEntry(FileTitle, _modified);
            await zip.PutStream(new MemoryStream(_first));
            await zip.CloseEntry();

            await zip.CreateEntry(_longTitle);
            await zip.PutStream(new ForwardOnlyReadStream(_second));
            await zip.CloseEntry();
        }

        // Assert
        archive.CanRead.Should().BeTrue("the stream the archive is written to stays open");

        using var read = new ZipArchive(new MemoryStream(archive.ToArray()), ZipArchiveMode.Read);
        read.Entries.Select(e => e.FullName).Should().Equal(FolderTitle, FileTitle, _longTitle);
        read.Entries[0].Length.Should().Be(0);
        (await ReadAsync(read.Entries[1])).Should().Equal(_first);
        read.Entries[1].LastWriteTime.DateTime.Should().Be(_modified);
        (await ReadAsync(read.Entries[2])).Should().Equal(_second);
    }

    [Fact]
    public async Task Zip_EntryCreatedButNeverPut_IsNotInTheArchive()
    {
        // Arrange
        using var archive = new MemoryStream();

        // Act: the stream of the first file could not be opened, so only CreateEntry ran for it
        using (var zip = new CompressToZip())
        {
            await zip.SetStream(archive);
            await zip.CreateEntry("failed.txt");
            await zip.CreateEntry("stored.txt");
            await zip.PutStream(new MemoryStream(_first));
            await zip.CloseEntry();
        }

        // Assert
        using var read = new ZipArchive(new MemoryStream(archive.ToArray()), ZipArchiveMode.Read);
        read.Entries.Select(e => e.FullName).Should().Equal("stored.txt");
    }

    [Fact]
    public async Task Zip_EntryLeftOpen_IsClosedByTheNextOne()
    {
        // Arrange
        using var archive = new MemoryStream();

        // Act
        using (var zip = new CompressToZip())
        {
            await zip.SetStream(archive);
            await zip.CreateEntry("first.txt");
            await zip.PutStream(new MemoryStream(_first));
            await zip.CreateEntry("second.txt");
            await zip.PutStream(new MemoryStream(_second));
        }

        // Assert
        using var read = new ZipArchive(new MemoryStream(archive.ToArray()), ZipArchiveMode.Read);
        read.Entries.Select(e => e.FullName).Should().Equal("first.txt", "second.txt");
        (await ReadAsync(read.Entries[0])).Should().Equal(_first);
        (await ReadAsync(read.Entries[1])).Should().Equal(_second);
    }

    public static TheoryData<DateTime, DateTime> ZipEntryTimes => new()
    {
        { DateTime.MinValue, new DateTime(1980, 1, 1) },
        { new DateTime(1979, 12, 31, 23, 59, 59), new DateTime(1980, 1, 1) },
        { new DateTime(1980, 1, 1), new DateTime(1980, 1, 1) },
        { new DateTime(1980, 1, 1, 0, 0, 1), new DateTime(1980, 1, 1, 0, 0, 1) },
        { new DateTime(2024, 2, 3, 4, 5, 6, DateTimeKind.Utc), new DateTime(2024, 2, 3, 4, 5, 6) },
        { new DateTime(2024, 2, 3, 4, 5, 6, DateTimeKind.Local), new DateTime(2024, 2, 3, 4, 5, 6) },
        { new DateTime(2107, 12, 31, 23, 59, 57), new DateTime(2107, 12, 31, 23, 59, 57) },
        { new DateTime(2107, 12, 31, 23, 59, 58), new DateTime(2107, 12, 31, 23, 59, 58) },
        { new DateTime(2107, 12, 31, 23, 59, 59), new DateTime(2107, 12, 31, 23, 59, 58) },
        { DateTime.MaxValue, new DateTime(2107, 12, 31, 23, 59, 58) }
    };

    [Theory]
    [MemberData(nameof(ZipEntryTimes))]
    public void Zip_EntryTime_KeepsTheClockTimeInsideTheZipRange(DateTime lastModification, DateTime expected)
    {
        // Act
        var entryTime = CompressToZip.ToEntryTime(lastModification);

        // Assert
        entryTime.DateTime.Should().Be(expected);
    }

    [Theory]
    [MemberData(nameof(ZipEntryTimes))]
    public async Task Zip_FileModifiedOutsideTheZipRange_IsStoredWithTheNearestDate(DateTime lastModification, DateTime expected)
    {
        // Arrange
        using var archive = new MemoryStream();

        // Act
        using (var zip = new CompressToZip())
        {
            await zip.SetStream(archive);
            await zip.CreateEntry("dated.txt", lastModification);
            await zip.PutStream(new MemoryStream(_first));
            await zip.CloseEntry();
        }

        // Assert: a zip timestamp counts in steps of two seconds
        using var read = new ZipArchive(new MemoryStream(archive.ToArray()), ZipArchiveMode.Read);
        read.Entries.Single().LastWriteTime.DateTime.Should().BeCloseTo(expected, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task TarGz_FilesAndFolder_AreReadBackWithNamesBytesAndDate()
    {
        // Arrange
        using var archive = new MemoryStream();

        // Act
        using (var tarGz = new CompressToTarGz(_folder.CreateTempStream()))
        {
            await tarGz.SetStream(archive);

            await tarGz.CreateEntry(FolderTitle);
            await tarGz.PutNextEntry();
            await tarGz.CloseEntry();

            await tarGz.CreateEntry(FileTitle, _modified);
            await tarGz.PutStream(new MemoryStream(_first));
            await tarGz.CloseEntry();

            await tarGz.CreateEntry(_longTitle);
            await tarGz.PutStream(new ForwardOnlyReadStream(_second));
            await tarGz.CloseEntry();
        }

        // Assert
        archive.CanRead.Should().BeTrue("the stream the archive is written to stays open");

        var entries = await ReadTarGzAsync(archive.ToArray());
        entries.Select(e => (e.Type, e.Name)).Should().Equal(
            (TarEntryType.Directory, FolderTitle),
            (TarEntryType.RegularFile, FileTitle),
            (TarEntryType.RegularFile, _longTitle));
        entries[1].Data.Should().Equal(_first);
        entries[1].Modified.Should().Be(new DateTimeOffset(_modified, TimeSpan.Zero));
        entries[2].Data.Should().Equal(_second);
    }

    [Fact]
    public async Task TarGz_FileFromAStreamThatCannotSeek_LeavesNoTemporaryFile()
    {
        // Arrange
        using var archive = new MemoryStream();

        // Act
        using (var tarGz = new CompressToTarGz(_folder.CreateTempStream()))
        {
            await tarGz.SetStream(archive);
            await tarGz.CreateEntry("buffered.txt");
            await tarGz.PutStream(new ForwardOnlyReadStream(_second));
            await tarGz.CloseEntry();

            // Assert: while the archive is still being written
            Directory.GetFiles(_folder.TempFilesPath).Should().BeEmpty();
        }
    }

    [Fact]
    public async Task TarGz_EntryCreatedButNeverPut_IsNotInTheArchive()
    {
        // Arrange
        using var archive = new MemoryStream();

        // Act: the stream of the first file could not be opened, so only CreateEntry ran for it
        using (var tarGz = new CompressToTarGz(_folder.CreateTempStream()))
        {
            await tarGz.SetStream(archive);
            await tarGz.CreateEntry("failed.txt");
            await tarGz.CreateEntry("stored.txt");
            await tarGz.PutStream(new MemoryStream(_first));
            await tarGz.CloseEntry();
        }

        // Assert
        var entries = await ReadTarGzAsync(archive.ToArray());
        entries.Select(e => e.Name).Should().Equal("stored.txt");
    }

    public static TheoryData<DateTime, DateTime> TarEntryTimes => new()
    {
        { DateTime.MinValue, DateTime.UnixEpoch },
        { new DateTime(1969, 12, 31, 23, 59, 59), DateTime.UnixEpoch },
        { DateTime.UnixEpoch, DateTime.UnixEpoch },
        { new DateTime(1970, 1, 1, 0, 0, 1), new DateTime(1970, 1, 1, 0, 0, 1) },
        { new DateTime(2024, 2, 3, 4, 5, 6, DateTimeKind.Local), new DateTime(2024, 2, 3, 4, 5, 6) }
    };

    [Theory]
    [MemberData(nameof(TarEntryTimes))]
    public void TarGz_EntryTime_KeepsTheClockTimeAndNeverPrecedes1970(DateTime lastModification, DateTime expected)
    {
        // Act
        var entryTime = CompressToTarGz.ToEntryTime(lastModification);

        // Assert
        entryTime.Should().Be(new DateTimeOffset(expected, TimeSpan.Zero));
    }

    private static async Task<byte[]> ReadAsync(ZipArchiveEntry entry)
    {
        await using var stream = await entry.OpenAsync(TestContext.Current.CancellationToken);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, TestContext.Current.CancellationToken);

        return copy.ToArray();
    }

    private static async Task<List<(TarEntryType Type, string Name, byte[] Data, DateTimeOffset Modified)>> ReadTarGzAsync(byte[] archive)
    {
        var entries = new List<(TarEntryType Type, string Name, byte[] Data, DateTimeOffset Modified)>();

        await using var gzip = new GZipStream(new MemoryStream(archive), CompressionMode.Decompress);
        await using var reader = new TarReader(gzip);
        while (await reader.GetNextEntryAsync(cancellationToken: TestContext.Current.CancellationToken) is { } entry)
        {
            using var copy = new MemoryStream();
            if (entry.DataStream is not null)
            {
                await entry.DataStream.CopyToAsync(copy, TestContext.Current.CancellationToken);
            }

            entries.Add((entry.EntryType, entry.Name, copy.ToArray(), entry.ModificationTime));
        }

        return entries;
    }
}
