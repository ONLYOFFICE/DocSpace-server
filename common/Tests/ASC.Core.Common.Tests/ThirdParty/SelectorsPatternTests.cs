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

namespace ASC.Core.Common.Tests.ThirdParty;

public class SelectorsPatternTests
{
    [Fact]
    public void Pattern_IsOneInstanceForEveryRead()
    {
        var first = Selectors.Pattern;
        var second = Selectors.Pattern;

        second.Should().BeSameAs(first, "SelectorFactory reads the pattern for every entry id it routes, and building a regex per read is the cost this guards against");
    }

    public static TheoryData<string, string, string, string> ThirdPartyIds => new()
    {
        { "sbox-12", "sbox", "12", "" },
        { "drive-5-folder/file.docx", "drive", "5", "folder/file.docx" },
        { "dropbox-7-a-b", "dropbox", "7", "a-b" },
        { "spoint-3-line\nbreak", "spoint", "3", "line\nbreak" }
    };

    [Theory]
    [MemberData(nameof(ThirdPartyIds))]
    public void Pattern_SplitsAThirdPartyId(string id, string selector, string providerId, string path)
    {
        var match = Selectors.Pattern.Match(id);

        match.Success.Should().BeTrue();
        match.Groups["selector"].Value.Should().Be(selector);
        match.Groups["id"].Value.Should().Be(providerId);
        match.Groups["path"].Value.Should().Be(path);
    }

    [Theory]
    [InlineData("123")]
    [InlineData("sbox")]
    [InlineData("sbox-")]
    [InlineData("sbox-abc")]
    public void Pattern_DoesNotMatchAnIdWithoutAProvider(string id)
    {
        Selectors.Pattern.IsMatch(id).Should().BeFalse();
    }
}
