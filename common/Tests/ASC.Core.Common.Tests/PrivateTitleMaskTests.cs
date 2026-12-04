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
/// <see cref="PrivateTitleMask"/> takes the titles of a private room out of an audit event and leaves everything around
/// them. Bug 85753: a title of three or more characters was replaced inside any text, so a short title cut into a user
/// id ("...aaf4Private roomac2e2") or a name; now an end of the title that is a word character is not taken where it
/// touches another word character.
/// </summary>
public class PrivateTitleMaskTests
{
    private const string Neutral = "Encrypted room";

    [Theory]
    // a part of a word, a name or an id: glued on both sides, on the right only, on the left only
    [InlineData("rjo", "Added user: Marjorie Blanda", "Added user: Marjorie Blanda")]
    [InlineData("Mar", "Added user: Marjorie Blanda", "Added user: Marjorie Blanda")]
    [InlineData("rie", "Added user: Marjorie Blanda", "Added user: Marjorie Blanda")]
    [InlineData("4ea", "d8a18d9a-b32a-44ae-a3c4-aaf4ea5ac2e2", "d8a18d9a-b32a-44ae-a3c4-aaf4ea5ac2e2")]
    // a combining mark (a name in NFD) and a half of a character outside the BMP continue a word
    [InlineData("Rene", "Added user: Rene\u0301 Blanda", "Added user: Rene\u0301 Blanda")]
    [InlineData("abc", "\U00020000abc", "\U00020000abc")]
    [InlineData("\U0001D504bc", "x\U0001D504bc", "x\U0001D504bc")]
    // a title that stands as a word of its own is taken, also inside a name or an id
    [InlineData("Ann", "Added user: Ann Smith", $"Added user: {Neutral} Smith")]
    [InlineData("b32a", "d8a18d9a-b32a-44ae", $"d8a18d9a-{Neutral}-44ae")]
    [InlineData("Plan B", "Room Plan B archived", $"Room {Neutral} archived")]
    // an end that is not a word character takes its neighbour as it is
    [InlineData("#ab", "x#ab y", $"x{Neutral} y")]
    [InlineData("Plan!", "Plan!s", $"{Neutral}s")]
    public void TitleOfThreeOrMore_IsTakenOnlyWhereItsWordEndsTouchNoWordCharacter(string title, string part, string expected)
    {
        Mask(part, title).Should().Be(expected);
    }

    [Theory]
    [InlineData("ab", "ab, cd", $"{Neutral}, cd")]
    [InlineData("ab", "cd, ab", $"cd, {Neutral}")]
    [InlineData("ab", "abc", "abc")]
    [InlineData("ab", "x ab y", "x ab y")]
    public void ShortTitle_IsTakenOnlyAsAWholeItemOfAList(string title, string part, string expected)
    {
        Mask(part, title).Should().Be(expected);
    }

    [Fact]
    public void TitleFields_AreReplacedWhole_AndTheListOfTitlesIsDropped()
    {
        var json = new JsonObject
        {
            ["PrivateTitles"] = new JsonArray("Plan", "Folder"),
            ["RoomTitle"] = "Plan",
            ["ParentTitle"] = "Folder",
            ["RoomId"] = 7
        }.ToJsonString();

        var result = PrivateTitleMask.Apply(["Plan", json], Neutral);
        var info = JsonNode.Parse(result[^1])!.AsObject();

        result[0].Should().Be(Neutral);
        info.ContainsKey("PrivateTitles").Should().BeFalse();
        info["RoomTitle"]!.GetValue<string>().Should().Be(Neutral);
        info["ParentTitle"]!.GetValue<string>().Should().Be(Neutral);
        info["RoomId"]!.GetValue<int>().Should().Be(7);
    }

    private static string Mask(string part, string title)
    {
        var json = new JsonObject { ["PrivateTitles"] = new JsonArray(title) }.ToJsonString();

        return PrivateTitleMask.Apply([part, json], Neutral)[0];
    }
}
