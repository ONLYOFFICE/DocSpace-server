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
/// <see cref="PrivateTitleMask"/> takes the titles of a private room out of an audit event as the audit trail shows it.
/// Bug 85753: a change of the mask left a title in place where it touched a letter, a digit or a character outside the
/// BMP, so an external link named with an emoji glued to the room title, or a Chinese title inside a longer run of
/// characters, showed the title to administrators outside the room. The change was reverted: a title of three or more
/// characters is taken wherever it stands. Bug 85837: such a title was cut out of a user id, a user name or a group
/// name that held it; the parts of an event that the writers of its action fill with them are now left whole.
/// </summary>
public class PrivateTitleMaskTests
{
    private const string Neutral = "Encrypted room";

    private const string UserId = "d8a18d9a-b32a-44ae-a3c4-aaf4ea5ac2e2";

    // A Chinese title and the same title followed by the word "link" with no space, as Chinese text is written.
    private const string ChineseTitle = "\u7814\u7A76\u8BA1\u5212";
    private const string ChineseLink = "\u94FE\u63A5";

    [Theory]
    // glued to an emoji outside the BMP, on either side
    [InlineData("Plan", "\U0001F517Plan", $"\U0001F517{Neutral}")]
    [InlineData("Plan", "Plan\U0001F525 link", $"{Neutral}\U0001F525 link")]
    // glued to a letter: a longer word, and a language written without spaces
    [InlineData("Plan", "Plans link", $"{Neutral}s link")]
    [InlineData(ChineseTitle, ChineseTitle + ChineseLink, Neutral + ChineseLink)]
    // a word of its own
    [InlineData("Plan B", "Room Plan B archived", $"Room {Neutral} archived")]
    public void TitleOfThreeOrMore_IsTakenWhereverItStands(string title, string part, string expected)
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

    [Theory]
    // the parts the writers of the action fill with a user id, a user name, an email or a group name
    [InlineData(MessageAction.FileKeysSet, 1, "ea5", UserId)]
    [InlineData(MessageAction.RoomFileKeysRevoked, 1, "ea5", UserId)]
    [InlineData(MessageAction.RoomCreateUser, 0, "rjo", "Marjorie Blanda")]
    [InlineData(MessageAction.RoomUserAddedByOrganization, 0, "rjo", "Marjorie Blanda")]
    [InlineData(MessageAction.RoomRemoveUser, 0, "rjo", "Marjorie Blanda")]
    [InlineData(MessageAction.RoomUpdateAccessForUser, 0, "rjo", "Marjorie Blanda")]
    [InlineData(MessageAction.RoomGroupAdded, 0, "ale", "Sales")]
    [InlineData(MessageAction.RoomGroupAdded, 2, "ea5", UserId)]
    [InlineData(MessageAction.RoomUpdateAccessForGroup, 0, "ale", "Sales")]
    [InlineData(MessageAction.RoomUpdateAccessForGroup, 2, "ea5", UserId)]
    [InlineData(MessageAction.RoomGroupRemove, 0, "ale", "Sales")]
    [InlineData(MessageAction.RoomGroupRemove, 1, "ea5", UserId)]
    [InlineData(MessageAction.RoomChangeOwner, 0, "ea5", UserId)]
    [InlineData(MessageAction.RoomChangeOwner, 1, "rjo", "Marjorie Blanda")]
    [InlineData(MessageAction.RoomChangeOwner, 2, "ea5", UserId)]
    [InlineData(MessageAction.RoomChangeOwner, 3, "rjo", "Marjorie Blanda")]
    [InlineData(MessageAction.UserFileUpdated, 0, "rjo", "Marjorie Blanda")]
    [InlineData(MessageAction.RoomInviteResend, 0, "rjo", "marjorie@example.com")]
    [InlineData(MessageAction.RoomInviteResend, 1, "ea5", UserId)]
    public void UserPart_KeepsATitleThatIsAPieceOfIt(MessageAction action, int index, string title, string text)
    {
        MaskPart(action, index, text, title).Should().Be(text);
    }

    [Theory]
    // the other parts of the same events: the file or room title, the roles, a flag, and the part after the last one
    // the map keeps
    [InlineData(MessageAction.FileKeysSet, 0)]
    [InlineData(MessageAction.RoomFileKeysRevoked, 0)]
    [InlineData(MessageAction.RoomCreateUser, 1)]
    [InlineData(MessageAction.RoomRemoveUser, 1)]
    [InlineData(MessageAction.RoomUpdateAccessForUser, 1)]
    [InlineData(MessageAction.RoomUpdateAccessForUser, 2)]
    [InlineData(MessageAction.RoomChangeOwner, 4)]
    [InlineData(MessageAction.UserFileUpdated, 1)]
    [InlineData(MessageAction.RoomInviteResend, 2)]
    [InlineData(MessageAction.RoomUserAddedByOrganization, 1)]
    [InlineData(MessageAction.RoomGroupAdded, 1)]
    [InlineData(MessageAction.RoomGroupAdded, 3)]
    [InlineData(MessageAction.RoomUpdateAccessForGroup, 1)]
    [InlineData(MessageAction.RoomUpdateAccessForGroup, 3)]
    [InlineData(MessageAction.RoomGroupRemove, 2)]
    // any part of another action, such as the name of an external link
    [InlineData(MessageAction.PrivateLinkOpened, 0)]
    [InlineData(MessageAction.PrivateLinkOpened, 1)]
    [InlineData(MessageAction.FolderCreated, 0)]
    public void OtherPart_LosesATitleThatIsAPieceOfIt(MessageAction action, int index)
    {
        MaskPart(action, index, "Marjorie Blanda", "rjo").Should().Be($"Ma{Neutral}rie Blanda");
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

        var result = PrivateTitleMask.Apply(["Plan", json], Neutral, (int)MessageAction.FolderCreated);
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

        return PrivateTitleMask.Apply([part, json], Neutral, (int)MessageAction.FolderCreated)[0];
    }

    // Five parts and the event's JSON, the part at the index holding the text.
    private static string MaskPart(MessageAction action, int index, string text, string title)
    {
        var json = new JsonObject { ["PrivateTitles"] = new JsonArray(title) }.ToJsonString();
        var parts = Enumerable.Repeat("x", 5).ToList();
        parts[index] = text;
        parts.Add(json);

        return PrivateTitleMask.Apply(parts, Neutral, (int)action)[index];
    }
}
