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
/// <c>StringExtension.CompareNatural</c>, the comparison behind the sorting of listings by title, answers what the
/// code it replaced answers: the pinned cases say what that is, the generated titles compare the two directly.
/// </summary>
public class NaturalTitleComparerTests
{
    private const string Alphabet = "aAbBzZ  0123456789__--..()eEéÉеЕёЖßıİ́中😀";

    [Theory]
    [InlineData("a2", "a10", -1)]
    [InlineData("a10", "a2", 1)]
    [InlineData("Room", "room", 0)]
    [InlineData("a", "ab", -1)]
    [InlineData("ab", "a", 1)]
    [InlineData("", "", 0)]
    [InlineData("", "a", -1)]
    [InlineData("file 007", "file 7", 0)]
    [InlineData("file 007b", "file 7a", 1)]
    [InlineData("1", "a", -1)]
    [InlineData("9223372036854775807", "9223372036854775806", 1)]
    [InlineData("9223372036854775808", "9223372036854775807", 0)]
    [InlineData("99999999999999999999 a", "99999999999999999998 b", -1)]
    public void CompareNatural_PinnedCases(string x, string y, int expected)
    {
        Math.Sign(StringExtension.CompareNatural(x, y)).Should().Be(expected);
        Math.Sign(StringExtension.CompareNaturalLegacy(x, y)).Should().Be(expected);
        Math.Sign(x.EnumerableComparer(y)).Should().Be(expected);
    }

    [Fact]
    public void CompareNatural_AnswersWhatTheLegacyComparisonAnswers()
    {
        var random = new Random(20261212);
        var titles = new List<string>();

        for (var i = 0; i < 1500; i++)
        {
            var length = random.Next(0, 14);
            var title = new StringBuilder(length);

            for (var j = 0; j < length; j++)
            {
                title.Append(Alphabet[random.Next(Alphabet.Length)]);
            }

            titles.Add(title.ToString());

            // titles that differ late, the way "Room 0012" and "Room 12 (copy)" do
            titles.Add("Room " + random.Next(0, 30).ToString(random.Next(2) == 0 ? "0000" : "0", CultureInfo.InvariantCulture) + title);
        }

        var pairs = 0;

        for (var i = 0; i < titles.Count; i++)
        {
            for (var j = 0; j < 120; j++)
            {
                var other = titles[random.Next(titles.Count)];

                StringExtension.CompareNatural(titles[i], other).Should().Be(StringExtension.CompareNaturalLegacy(titles[i], other),
                    "the titles are {0} and {1}", Escape(titles[i]), Escape(other));
                pairs++;
            }
        }

        pairs.Should().Be(360000);
    }

    [Theory]
    [InlineData("a٣", "a٣")]
    [InlineData("a٣", "a3")]
    [InlineData("a12٣", "a124")]
    public void CompareNatural_LeavesDigitsOutsideAsciiToTheLegacyComparison(string x, string y)
    {
        var legacy = Record.Exception(() => StringExtension.CompareNaturalLegacy(x, y));
        var current = Record.Exception(() => StringExtension.CompareNatural(x, y));

        legacy.Should().BeOfType<FormatException>();
        current.Should().BeOfType<FormatException>();
    }

    private static string Escape(string value)
    {
        return string.Concat(value.Select(c => c < 0x80 && !char.IsControl(c) ? c.ToString() : "\\u" + ((int)c).ToString("x4", CultureInfo.InvariantCulture)));
    }
}
