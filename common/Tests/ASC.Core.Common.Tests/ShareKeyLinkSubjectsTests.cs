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
/// Which ids of a share key and of the RecentByLink tags rank an account (<c>FileSecurity.SelectLinkSubjects</c>), and
/// which records a share key may name (<c>ShareKeyLink</c>). A share key handed out before the release of the fix
/// for the embedded editor can carry the id of a member's or a group's record, and the key has no expiry: these
/// decisions are what keeps such a key from opening anything.
/// </summary>
public class ShareKeyLinkSubjectsTests
{
    private static readonly Guid _link = Guid.Parse("6d8d2b4c-1f0a-4b6e-9a51-3c2d7e9f0a11");
    private static readonly Guid _otherLink = Guid.Parse("0b9c6a3e-5d47-4f28-8e1b-2a4c6d8e0f22");
    private static readonly Guid _thirdLink = Guid.Parse("4e7a1c9b-2f36-4d85-b0a4-7c1e3f5a9b44");
    private static readonly Guid _member = Guid.Parse("9f1e2d3c-4b5a-4968-8776-5a4b3c2d1e33");

    [Fact]
    public void SelectLinkSubjects_KeyOfALink_RanksAsCurrentLink()
    {
        var subjects = FileSecurity.SelectLinkSubjects(_link, [], new HashSet<Guid> { _link });

        subjects.Should().Equal(new FileSecurity.OrderedSubject(_link, SubjectOrderType.CurrentLink));
    }

    [Fact]
    public void SelectLinkSubjects_KeyOfAMembersRecord_RanksNothing()
    {
        var subjects = FileSecurity.SelectLinkSubjects(_member, [], new HashSet<Guid>());

        subjects.Should().BeEmpty();
    }

    [Fact]
    public void SelectLinkSubjects_TagOfAMembersRecord_IsSkipped()
    {
        var subjects = FileSecurity.SelectLinkSubjects(Guid.Empty, [_member, _otherLink], new HashSet<Guid> { _otherLink });

        subjects.Should().Equal(new FileSecurity.OrderedSubject(_otherLink, SubjectOrderType.RecentByLink));
    }

    [Fact]
    public void SelectLinkSubjects_KeyAndTags_KeyFirstThenTagsInOrderOnce()
    {
        var subjects = FileSecurity.SelectLinkSubjects(_link, [_thirdLink, _otherLink, _link, _otherLink], new HashSet<Guid> { _link, _otherLink, _thirdLink });

        subjects.Should().Equal(
            new FileSecurity.OrderedSubject(_link, SubjectOrderType.CurrentLink),
            new FileSecurity.OrderedSubject(_thirdLink, SubjectOrderType.RecentByLink),
            new FileSecurity.OrderedSubject(_otherLink, SubjectOrderType.RecentByLink));
    }

    [Fact]
    public void SelectLinkSubjects_NoKey_RanksNoEmptyId()
    {
        var subjects = FileSecurity.SelectLinkSubjects(Guid.Empty, [Guid.Empty], new HashSet<Guid> { Guid.Empty });

        subjects.Should().BeEmpty();
    }

    [Theory]
    [InlineData(SubjectType.ExternalLink, true)]
    [InlineData(SubjectType.PrimaryExternalLink, true)]
    [InlineData(SubjectType.User, false)]
    [InlineData(SubjectType.Group, false)]
    [InlineData(SubjectType.InvitationLink, false)]
    [InlineData(SubjectType.AiProject, false)]
    public void ShareKeyLink_OnlyExternalLinks(SubjectType subjectType, bool isShareKeyLink)
    {
        ShareKeyLink.Is(subjectType).Should().Be(isShareKeyLink);
        ShareKeyLink.Types.Contains(subjectType).Should().Be(isShareKeyLink);
    }

    [Fact]
    public void ShareKeyLink_CoversEverySubjectType()
    {
        Enum.GetValues<SubjectType>().Should().BeEquivalentTo(
            [SubjectType.User, SubjectType.ExternalLink, SubjectType.Group, SubjectType.InvitationLink, SubjectType.PrimaryExternalLink, SubjectType.AiProject],
            "a new subject type has to be decided here: may a share key name a record of it?");
    }
}
