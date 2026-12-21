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
/// What <see cref="TextExtractionSettings"/> makes of each value of the section <c>files:textExtraction</c>: a missing
/// key gives the default, an unreadable value the default with a warning, a value out of bounds the nearest bound
/// with a warning (<c>.claude/rules/configuration.md</c> §8).
/// </summary>
public sealed class TextExtractionSettingsTests
{
    private const long MiB = 1024 * 1024;

    [Fact]
    public void EmptySection_GivesTheDefaultsWithoutAWarning()
    {
        var logger = new RecordingLogger<TextExtractionSettings>();

        var settings = new TextExtractionSettings(Configuration(null, null), logger);

        settings.Threads.Should().Be(3);
        settings.MaxMemoryBytes.Should().Be(512 * MiB);
        settings.Timeout.Should().Be(TimeSpan.FromSeconds(60));
        settings.MaxInputBytes.Should().Be(64 * MiB);
        settings.ReadTimeout.Should().Be(TimeSpan.FromMinutes(5));
        settings.MaxOutputBytes.Should().Be(64 * MiB);
        logger.Warnings.Should().BeEmpty();
    }

    [Theory]
    [InlineData("x", 3, true)]
    [InlineData("0", 1, true)]
    [InlineData("-1", 1, true)]
    [InlineData("1", 1, false)]
    [InlineData("16", 16, false)]
    [InlineData("17", 16, true)]
    public void Threads_IsReadWithinOneAndSixteen(string value, int expected, bool warned)
    {
        var logger = new RecordingLogger<TextExtractionSettings>();

        var settings = new TextExtractionSettings(Configuration(TextExtractionSettings.ThreadsKey, value), logger);

        settings.Threads.Should().Be(expected);
        logger.Warnings.Should().HaveCount(warned ? 1 : 0);
    }

    [Theory]
    [InlineData("x", 512 * MiB, true)]
    [InlineData("67108863", 64 * MiB, true)]
    [InlineData("67108864", 64 * MiB, false)]
    [InlineData("536870912", 512 * MiB, false)]
    [InlineData("1073741824", 1024 * MiB, false)]
    [InlineData("1073741825", 1024 * MiB, true)]
    [InlineData("4294967296", 1024 * MiB, true)]
    public void MaxMemoryBytes_IsReadWithin64MiBAndOneGiB(string value, long expected, bool warned)
    {
        var logger = new RecordingLogger<TextExtractionSettings>();

        var settings = new TextExtractionSettings(Configuration(TextExtractionSettings.MaxMemoryBytesKey, value), logger);

        settings.MaxMemoryBytes.Should().Be(expected);
        logger.Warnings.Should().HaveCount(warned ? 1 : 0);
    }

    [Theory]
    [InlineData("x", 60_000, true)]
    [InlineData("0.00:00:00.999", 1_000, true)]
    [InlineData("0.00:00:01", 1_000, false)]
    [InlineData("0.00:02:30", 150_000, false)]
    [InlineData("0.00:10:00", 600_000, false)]
    [InlineData("0.00:10:00.001", 600_000, true)]
    public void Timeout_IsReadWithinOneSecondAndTenMinutes(string value, int expectedMilliseconds, bool warned)
    {
        var logger = new RecordingLogger<TextExtractionSettings>();

        var settings = new TextExtractionSettings(Configuration(TextExtractionSettings.TimeoutKey, value), logger);

        settings.Timeout.Should().Be(TimeSpan.FromMilliseconds(expectedMilliseconds));
        logger.Warnings.Should().HaveCount(warned ? 1 : 0);
    }

    [Theory]
    [InlineData("x", 64 * MiB, true)]
    [InlineData("1048575", 1 * MiB, true)]
    [InlineData("1048576", 1 * MiB, false)]
    [InlineData("10485760", 10 * MiB, false)]
    [InlineData("268435456", 256 * MiB, false)]
    [InlineData("268435457", 256 * MiB, true)]
    [InlineData("1073741824", 256 * MiB, true)]
    public void MaxInputBytes_IsReadWithin1MiBAndHalfOfTheDefaultMemoryLimit(string value, long expected, bool warned)
    {
        var logger = new RecordingLogger<TextExtractionSettings>();

        var settings = new TextExtractionSettings(Configuration(TextExtractionSettings.MaxInputBytesKey, value), logger);

        settings.MaxInputBytes.Should().Be(expected);
        logger.Warnings.Should().HaveCount(warned ? 1 : 0);
    }

    [Theory]
    [InlineData("67108864", null, 32 * MiB, false)]
    [InlineData("67108864", "33554432", 32 * MiB, false)]
    [InlineData("67108864", "33554433", 32 * MiB, true)]
    [InlineData("805306368", null, 64 * MiB, false)]
    [InlineData("805306368", "402653184", 384 * MiB, false)]
    [InlineData("805306368", "402653185", 384 * MiB, true)]
    [InlineData("1073741824", "536870912", 512 * MiB, false)]
    [InlineData("1073741824", "536870913", 512 * MiB, true)]
    public void MaxInputBytes_IsAtMostHalfOfMaxMemoryBytes(string maxMemoryBytes, string? maxInputBytes, long expected, bool warned)
    {
        var logger = new RecordingLogger<TextExtractionSettings>();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [TextExtractionSettings.MaxMemoryBytesKey] = maxMemoryBytes,
            [TextExtractionSettings.MaxInputBytesKey] = maxInputBytes
        }).Build();

        var settings = new TextExtractionSettings(configuration, logger);

        settings.MaxInputBytes.Should().Be(expected);
        logger.Warnings.Should().HaveCount(warned ? 1 : 0);
    }

    internal static IConfiguration Configuration(string? key, string? value)
    {
        var values = new Dictionary<string, string?>();
        if (key != null)
        {
            values[key] = value;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
}
