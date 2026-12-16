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
/// The zones of a letter line that the Textile formatter hands through unformatted (<c>NoTextileEncoder</c>): a line
/// is answered as the replace over the whole line answered it, a line without a zone comes back as the same string,
/// and the formatter's output for letter texts is the one it gave before the lines without a zone were skipped.
/// </summary>
public class TextileZonesTests
{
    private const string CodePrefix = @"(?<=(^|\s)<code(" + HtmlAttributesPattern + ")>)";
    private const string PrePrefix = @"(?<=(^|\s)<pre(" + HtmlAttributesPattern + ")>)";

    // Textile.Globals.HtmlAttributesPattern, which is internal
    private const string HtmlAttributesPattern = @"(\s+\w+=((""[^""]+"")|('[^']+')))*";

    private static readonly string[,] _modifiers =
    {
        { "\"", "&#34;" }, { "%", "&#37;" }, { "*", "&#42;" }, { "+", "&#43;" }, { "-", "&#45;" }, { "<", "&lt;" }, { "=", "&#61;" },
        { ">", "&gt;" }, { "?", "&#63;" }, { "^", "&#94;" }, { "_", "&#95;" }, { "~", "&#126;" }, { "@", "&#64;" }, { "'", "&#39;" },
        { "|", "&#124;" }, { "!", "&#33;" }, { "(", "&#40;" }, { ")", "&#41;" }, { ".", "&#46;" }, { "x", "&#120;" }
    };

    // the prefix and the suffix of each zone the block modifiers pass: NoTextileBlockModifier, CodeBlockModifier, PreBlockModifier
    private static readonly (string Prefix, string Suffix)[] _zones =
    [
        (@"(?<=^|\s)<notextile>", @"</notextile>(?=(\s|$)?)"),
        ("==", "=="),
        (CodePrefix, "(?=</code>)"),
        (PrePrefix, "(?=</pre>)")
    ];

    private static readonly string[][] _exceptions = [null!, ["<", ">"]];

    public static TheoryData<string> LinesWithoutAZone =>
    [
        "",
        "   ",
        "Hello, \"world\" - it's 100% *bold* text (x) ~ _done_!",
        "<td style=\"width: 180px;\">Check ready forms</td>",
        "==unterminated zone",
        "====",
        "==a\nb==",
        "= = not a zone = =",
        "<notextile>unterminated",
        "&lt;b&gt; &amp; &#42;entities&#42; outside a zone"
    ];

    public static TheoryData<string> LinesWithAZone =>
    [
        "==<b>raw</b> & more==",
        "before ==a*b== between ==c_d== after",
        "==a====b==",
        "==&lt;b&gt; &amp; \"q\"==",
        "==a*b==\n==c_d==",
        "<notextile>x*y</notextile>",
        "text <notextile>a_b & c</notextile> tail",
        "<code>a*b</code>",
        " <code class=\"x\">1 < 2 && y</code> and <code>z</code>",
        "<pre>a_b</pre>",
        "p. <pre lang='cs'>x</pre> <pre>y.z</pre>",
        "==a== <notextile>b</notextile> <code>c</code> <pre>d</pre>"
    ];

    public static TheoryData<string, string> Letters => new()
    {
        { "h1. Welcome, ==John \"JD\" Doe==!",
          "<h1>Welcome, John \"JD\" Doe!</h1>\n" },
        { "Open the room \"Forms & reports\":\"https://example.com/rooms/12?a=1&b=2\" -- it is *ready*.",
          "<p>Open the room <a href=\"https://example.com/rooms/12?a=1&b=2\">Forms & reports</a> &#8212; it is <strong>ready</strong>.</p>\n" },
        { "==<table cellspacing=\"0\"><tr><td style=\"width: 180px;\">Check *ready* forms</td></tr></table>==\n\nTruly yours, ==ONLYOFFICE== Team (c) -- 100% yours",
          "<p><table cellspacing=\"0\"><tr><td style=\"width: 180px;\">Check *ready* forms</td></tr></table></p>\n<p>Truly yours, ONLYOFFICE Team&#169; &#8212; 100% yours</p>\n" },
        { "* first ==&lt;script&gt; &amp; more==\n* second\n\nbq. quoted 'text' ... 2 x 4",
          "<ul>\n<li >first &lt;script&gt; &amp; more</li>\n<li >second</li>\n</ul>\n<blockquote><p>quoted &#8216;text&#8217; ... 2 &#215; 4</p></blockquote>\n" }
    };

    [Theory]
    [MemberData(nameof(LinesWithoutAZone))]
    [MemberData(nameof(LinesWithAZone))]
    public void EncodeNoTextileZones_AnyLine_AnswersAsTheReplaceOverTheWholeLine(string line)
    {
        foreach (var (prefix, suffix) in _zones)
        {
            foreach (var exceptions in _exceptions)
            {
                NoTextileEncoder.EncodeNoTextileZones(line, prefix, suffix, exceptions)
                    .Should().Be(ReferenceEncode(line, prefix, suffix, exceptions), $"zone {prefix} ... {suffix}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(LinesWithoutAZone))]
    [MemberData(nameof(LinesWithAZone))]
    public void DecodeNoTextileZones_AnyLineAndItsEncodedForm_AnswersAsTheReplaceOverTheWholeLine(string line)
    {
        foreach (var (prefix, suffix) in _zones)
        {
            foreach (var exceptions in _exceptions)
            {
                var encoded = ReferenceEncode(line, prefix, suffix, null);

                NoTextileEncoder.DecodeNoTextileZones(line, prefix, suffix, exceptions)
                    .Should().Be(ReferenceDecode(line, prefix, suffix, exceptions), $"zone {prefix} ... {suffix}");
                NoTextileEncoder.DecodeNoTextileZones(encoded, prefix, suffix, exceptions)
                    .Should().Be(ReferenceDecode(encoded, prefix, suffix, exceptions), $"encoded zone {prefix} ... {suffix}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(LinesWithoutAZone))]
    public void EncodeAndDecodeNoTextileZones_LineWithoutAZone_ComesBackAsTheSameString(string line)
    {
        foreach (var (prefix, suffix) in _zones)
        {
            NoTextileEncoder.EncodeNoTextileZones(line, prefix, suffix).Should().BeSameAs(line);
            NoTextileEncoder.DecodeNoTextileZones(line, prefix, suffix).Should().BeSameAs(line);
        }
    }

    [Theory]
    [MemberData(nameof(LinesWithAZone))]
    public void EncodeNoTextileZones_LineWithAZone_IsChangedForTheZoneItHolds(string line)
    {
        // Guards the two theories above against a list of lines that holds no zone at all
        _zones.Any(zone => NoTextileEncoder.EncodeNoTextileZones(line, zone.Prefix, zone.Suffix) != line).Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(Letters))]
    public void FormatString_LetterText_IsFormattedAsBeforeTheZonesWereSkipped(string text, string expected)
    {
        TextileFormatter.FormatString(text).Replace("\r\n", "\n").Should().Be(expected);
    }

    // The encoder as it was: the replace runs over every line, and its evaluator is called at each position.
    private static string ReferenceEncode(string line, string prefix, string suffix, string[]? exceptions)
    {
        return Regex.Replace(line, "(" + prefix + "(?<notex>.+?)" + suffix + ")*", m =>
        {
            var value = m.Groups["notex"].Value;
            if (value.Length == 0)
            {
                return string.Empty;
            }

            value = value.Replace("&", "&amp;");
            for (var i = 0; i < _modifiers.GetLength(0); ++i)
            {
                if (exceptions == null || Array.IndexOf(exceptions, _modifiers[i, 0]) < 0)
                {
                    value = value.Replace(_modifiers[i, 0], _modifiers[i, 1]);
                }
            }

            return prefix + value + suffix;
        });
    }

    private static string ReferenceDecode(string line, string prefix, string suffix, string[]? exceptions)
    {
        return Regex.Replace(line, "(" + prefix + "(?<notex>.+?)" + suffix + ")*", m =>
        {
            var value = m.Groups["notex"].Value;
            for (var i = 0; i < _modifiers.GetLength(0); ++i)
            {
                if (exceptions == null || Array.IndexOf(exceptions, _modifiers[i, 0]) < 0)
                {
                    value = value.Replace(_modifiers[i, 1], _modifiers[i, 0]);
                }
            }

            return value.Replace("&amp;", "&");
        });
    }
}
