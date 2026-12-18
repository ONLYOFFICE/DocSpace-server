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
/// The checks an uploaded web plugin archive passes before anything of it is unpacked
/// (<c>WebPluginManager.AnalyzeZip</c>), and how its entries are told apart and found.
/// </summary>
public class WebPluginArchiveCheckTests
{
    private const long MaxFileSize = 1000;
    private const long MaxEntriesCount = 5;
    private const long MaxCompressionRatio = 100;
    private const int MaxDirectoryDepth = 2;

    private static readonly byte[] _content = Encoding.UTF8.GetBytes("export default {};");

    [Fact]
    public void AnalyzeZip_PluginArchive_Passes()
    {
        // Arrange
        using var archive = Archive(("config.json", _content), ("plugin.js", _content), ("assets/", []), ("assets/logo.png", _content));

        // Act
        var act = () => Analyze(archive);

        // Assert
        act.Should().NotThrow();
    }

    [Fact]
    public void AnalyzeZip_MoreEntriesThanAllowed_IsRefused()
    {
        // Arrange
        using var archive = Archive(Enumerable.Range(0, (int)MaxEntriesCount + 1).Select(i => ($"file{i}.js", _content)).ToArray());

        // Act
        var act = () => Analyze(archive);

        // Assert
        act.Should().Throw<Exception>().WithMessage("Too many entries in zip file.");
    }

    [Theory]
    [InlineData("../plugin.js")]
    [InlineData("assets/../plugin.js")]
    [InlineData(@"assets\..\plugin.js")]
    public void AnalyzeZip_PathThatLeavesTheArchiveRoot_IsRefused(string entryName)
    {
        // Arrange
        using var archive = Archive((entryName, _content));

        // Act
        var act = () => Analyze(archive);

        // Assert
        act.Should().Throw<Exception>().WithMessage("Unsafe path detected: *");
    }

    [Theory]
    [InlineData("config.json", "config.json")]
    [InlineData("/config.json", "config.json")]
    [InlineData("assets/images/logo.png", "assets/images/logo.png")]
    [InlineData(@"assets\images\logo.png", "assets/images/logo.png")]
    [InlineData(@"\assets\logo.png", "assets/logo.png")]
    public void GetEntryName_SeparatesFoldersByASlashAndDropsTheLeadingOne(string written, string expected)
    {
        // Arrange
        using var archive = Archive((written, _content));

        // Act
        var name = WebPluginManager.GetEntryName(archive.Entries.Single());

        // Assert
        name.Should().Be(expected);
    }

    [Fact]
    public void AnalyzeZip_FileDeeperThanAllowedWrittenWithBackslashes_IsRefused()
    {
        // Arrange: an archive made on Windows may separate folders by a backslash, which is no separator on Linux
        using var archive = Archive((@"assets\images\logo.png", _content));

        // Act
        var act = () => Analyze(archive);

        // Assert
        act.Should().Throw<Exception>().WithMessage("The entry assets/images/logo.png exceeds the maximum directory depth.");
    }

    [Fact]
    public void FindEntry_NameWrittenWithALeadingSlashOrBackslashes_IsFound()
    {
        // Arrange
        using var archive = Archive(("/config.json", _content), (@"assets\logo.png", _content));

        // Act & Assert
        WebPluginManager.FindEntry(archive, "config.json")!.FullName.Should().Be("/config.json");
        WebPluginManager.FindEntry(archive, "assets/logo.png")!.FullName.Should().Be(@"assets\logo.png");
    }

    [Fact]
    public void AnalyzeZip_EmptyFile_IsRefused()
    {
        // Arrange
        using var archive = Archive(("plugin.js", []));

        // Act
        var act = () => Analyze(archive);

        // Assert
        act.Should().Throw<Exception>().WithMessage("The entry plugin.js has unknown size");
    }

    [Fact]
    public void AnalyzeZip_FileOverTheSizeLimit_IsRefused()
    {
        // Arrange: bytes that do not compress, one more than allowed
        var large = new byte[MaxFileSize + 1];
        new Random(3).NextBytes(large);
        using var archive = Archive(("plugin.js", large));

        // Act
        var act = () => Analyze(archive);

        // Assert
        act.Should().Throw<Exception>().WithMessage("The entry plugin.js exceeds the maximum size.");
    }

    [Fact]
    public void AnalyzeZip_FileOfTheSizeLimit_Passes()
    {
        // Arrange
        var large = new byte[MaxFileSize];
        new Random(3).NextBytes(large);
        using var archive = Archive(("plugin.js", large));

        // Act
        var act = () => Analyze(archive);

        // Assert
        act.Should().NotThrow();
    }

    [Fact]
    public void AnalyzeZip_FileCompressedBeyondTheRatio_IsRefused()
    {
        // Arrange: zeros compress far beyond 100 to 1; the size limit is lifted so that the ratio is what refuses
        using var archive = Archive(("plugin.js", new byte[1_000_000]));

        // Act
        var act = () => WebPluginManager.AnalyzeZip(archive, long.MaxValue, MaxEntriesCount, MaxCompressionRatio, MaxDirectoryDepth);

        // Assert
        act.Should().Throw<Exception>().WithMessage("The entry plugin.js exceeds the maximum compression ratio.");
    }

    [Fact]
    public void AnalyzeZip_FileDeeperThanAllowed_IsRefused()
    {
        // Arrange
        using var archive = Archive(("assets/images/logo.png", _content));

        // Act
        var act = () => Analyze(archive);

        // Assert
        act.Should().Throw<Exception>().WithMessage("The entry assets/images/logo.png exceeds the maximum directory depth.");
    }

    [Fact]
    public void FindEntry_NameInAnotherCase_IsFound()
    {
        // Arrange
        using var archive = Archive(("Config.JSON", _content), ("plugin.js", _content));

        // Act & Assert
        WebPluginManager.FindEntry(archive, "config.json")!.FullName.Should().Be("Config.JSON");
        WebPluginManager.FindEntry(archive, "plugin.css").Should().BeNull();
    }

    [Fact]
    public void IsDirectory_TellsFoldersByTheSlashOrTheAttribute()
    {
        // Arrange
        const int directoryAttribute = 0x10;
        using var stream = new MemoryStream();
        using (var write = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            write.CreateEntry("assets/");
            write.CreateEntry("windows\\");
            write.CreateEntry("flagged").ExternalAttributes = directoryAttribute;
            write.CreateEntry("plugin.js");
        }

        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);

        // Act
        var folders = archive.Entries.Where(WebPluginManager.IsDirectory).Select(e => e.FullName);

        // Assert
        folders.Should().Equal("assets/", "windows\\", "flagged");
    }

    private static void Analyze(ZipArchive archive)
    {
        WebPluginManager.AnalyzeZip(archive, MaxFileSize, MaxEntriesCount, MaxCompressionRatio, MaxDirectoryDepth);
    }

    private static ZipArchive Archive(params (string Name, byte[] Data)[] entries)
    {
        var stream = new MemoryStream();
        using (var write = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, data) in entries)
            {
                using var entry = write.CreateEntry(name).Open();
                entry.Write(data);
            }
        }

        return new ZipArchive(stream, ZipArchiveMode.Read);
    }
}
