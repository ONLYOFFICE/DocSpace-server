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
/// The cache of the static <see cref="Regex"/> methods the Textile formatter relies on: the runtime keeps the parsed
/// form of <see cref="Regex.CacheSize"/> patterns, parses a pattern again once more patterns than that are in
/// rotation, and the formatter raises the size on its first use. The tests of this class change the size of the
/// process, so they are kept in one class and run one after another.
/// </summary>
public class RegexStaticCacheTests
{
    // patterns no other test uses, so that no other test brings them into the cache
    private static readonly string[] _patterns = ["^a{1,2}b7$", "^c{1,2}d7$", "^e{1,2}f7$", "^g{1,2}h7$"];

    [Fact]
    public void StaticRegexMethods_MorePatternsInRotationThanCacheSize_ParseThemAgain()
    {
        // Arrange: the formatter's own change of the size must not land in the middle of the measurement
        RuntimeHelpers.RunClassConstructor(typeof(TextileFormatter).TypeHandle);
        var size = Regex.CacheSize;

        try
        {
            // Act
            Regex.CacheSize = 2;
            var rotating = AllocatedByMatching();

            Regex.CacheSize = size;
            var kept = AllocatedByMatching();

            // Assert: a match with a kept pattern allocates nothing, a parsed pattern allocates its tree and code
            rotating.Should().BeGreaterThan(100_000);
            kept.Should().BeLessThan(rotating / 10);
        }
        finally
        {
            Regex.CacheSize = size;
        }
    }

    [Fact]
    public void TextileFormatter_FirstUse_RaisesTheStaticRegexCache()
    {
        // Act
        TextileFormatter.FormatString("a line");

        // Assert
        TextileFormatter.RegexCacheSize.Should().Be(256);
        Regex.CacheSize.Should().BeGreaterThanOrEqualTo(TextileFormatter.RegexCacheSize);
    }

    private static long AllocatedByMatching()
    {
        foreach (var pattern in _patterns)
        {
            Regex.IsMatch("ab7", pattern);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var round = 0; round < 100; round++)
        {
            foreach (var pattern in _patterns)
            {
                Regex.IsMatch("ab7", pattern);
            }
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }
}
