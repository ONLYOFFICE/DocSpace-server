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

public class SelectorsProviderIdTests
{
    public static TheoryData<string> Ids =>
    [
        "{0}-12",
        "{0}-12-",
        "{0}-12-folder|file.docx",
        "{0}-12-a-b-3",
        "{0}-12-line\nbreak",
        "{0}-12\n",
        "{0}-",
        "{0}",
        "{0}-abc",
        "{0}-12x",
        "x{0}-12",
        "{0}x-12",
        "{0}12",
        "{0}112-path",
        "{1}-12-a",
        "other-12-path",
        "",
        "12"
    ];

    [Theory]
    [MemberData(nameof(Ids))]
    public void MatchProviderIdAndIsProviderId_AgreeWithTheProviderRegex(string template)
    {
        foreach (var selector in Selectors.All)
        {
            var id = string.Format(CultureInfo.InvariantCulture, template, selector.Id, selector.Id.ToUpperInvariant());
            var expected = new Regex(@"^" + selector.Id + @"-(?'id'\d+)(-(?'path'.*)){0,1}$", RegexOptions.Singleline).Match(id);

            var actual = Selectors.MatchProviderId(selector.Id, id);

            actual.Success.Should().Be(expected.Success, "for {0}", id);
            actual.Groups["id"].Value.Should().Be(expected.Groups["id"].Value, "for {0}", id);
            actual.Groups["path"].Value.Should().Be(expected.Groups["path"].Value, "for {0}", id);
            Selectors.IsProviderId(selector.Id, id).Should().Be(expected.Success, "for {0}", id);
        }
    }

    [Fact]
    public void MatchProviderId_DoesNotTakeAnotherProvidersId()
    {
        Selectors.MatchProviderId(Selectors.Box.Id, "dropbox-7-a").Success.Should().BeFalse();
        Selectors.MatchProviderId(Selectors.Dropbox.Id, "dropbox-7-a").Groups["path"].Value.Should().Be("a");
    }

    [Fact]
    public void MatchProviderId_ValueAndIndexCoverOnlyThePartAfterThePrefix()
    {
        var match = Selectors.MatchProviderId(Selectors.Box.Id, "box-12-a");

        match.Value.Should().Be("12-a");
        match.Index.Should().Be(4);

        var withNewline = Selectors.MatchProviderId(Selectors.Box.Id, "box-12\n");

        withNewline.Success.Should().BeTrue();
        withNewline.Value.Should().Be("12");

        var pathWithNewline = Selectors.MatchProviderId(Selectors.Box.Id, "box-12-a\n");

        pathWithNewline.Value.Should().Be("12-a\n");
        pathWithNewline.Groups["path"].Value.Should().Be("a\n");

        Selectors.MatchProviderId(Selectors.Box.Id, "box-x").Index.Should().Be(0);
    }

    [Fact]
    public void MatchProviderIdAndIsProviderId_AreNoMatchForNull()
    {
        Selectors.MatchProviderId(Selectors.Box.Id, null).Success.Should().BeFalse();
        Selectors.IsProviderId(Selectors.Box.Id, null).Should().BeFalse();
    }
}
