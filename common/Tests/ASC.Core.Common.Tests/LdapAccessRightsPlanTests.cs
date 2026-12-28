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
/// A synchronization with LDAP takes no right away that the LDAP groups still give: between the taking and the giving the
/// user would be no administrator, and what listens to a demotion would act on it. No stand has an LDAP server.
/// </summary>
public class LdapAccessRightsPlanTests
{
    private const AccessRight Full = AccessRight.FullAccess;
    private const AccessRight Documents = AccessRight.Documents;
    private const AccessRight People = AccessRight.People;

    private static Dictionary<AccessRight, List<string>> Rights(params (AccessRight Right, string UserId)[] rights) =>
        rights.GroupBy(r => r.Right).ToDictionary(g => g.Key, g => g.Select(r => r.UserId).ToList());

    /// <summary>The rights after the changes, of users who held <paramref name="held"/>, with each state on the way.</summary>
    private static List<HashSet<(AccessRight, string)>> Apply(IEnumerable<LdapAccessRightChange> changes, params (AccessRight, string)[] held)
    {
        var states = new List<HashSet<(AccessRight, string)>> { held.ToHashSet() };
        foreach (var change in changes)
        {
            var next = states[^1].ToHashSet();
            if (change.Kind == LdapAccessRightChangeKind.Give)
            {
                next.Add((change.Right, change.UserId));
            }
            else if (change.Kind == LdapAccessRightChangeKind.TakeIfHeld && !next.Contains((change.Right, change.UserId)))
            {
                continue;
            }
            else if (change.Right == Full)
            {
                // as WebItemSecurity does: the loss of the full access takes the rights to each product too
                next.RemoveWhere(r => r.Item2 == change.UserId);
            }
            else
            {
                next.Remove((change.Right, change.UserId));
            }

            states.Add(next);
        }

        return states;
    }

    [Theory]
    [InlineData(Full)]
    [InlineData(Documents)]
    public void ARightTheGroupsStillGive_IsHeldAllAlong(AccessRight right)
    {
        var changes = LdapAccessRightsPlan.Changes(Rights((right, "a")), Rights((right, "a")), currentUserId: null);

        Apply(changes, (right, "a")).Where(state => !state.Contains((right, "a"))).Should().BeEmpty();
    }

    [Fact]
    public void AnAdministratorOfOneProduct_WhoGetsTheFullAccess_IsAnAdministratorAllAlong()
    {
        var states = Apply(LdapAccessRightsPlan.Changes(Rights((Documents, "a")), Rights((Full, "a")), currentUserId: null), (Documents, "a"));

        states.Should().OnlyContain(state => state.Count > 0);
        states[^1].Should().Contain((Full, "a"));
    }

    [Fact]
    public void TheFullAccessTheGroupsNoLongerGive_IsTaken_BeforeTheOtherRightIsGiven()
    {
        var states = Apply(LdapAccessRightsPlan.Changes(Rights((Full, "a")), Rights((Documents, "a")), currentUserId: null), (Full, "a"), (People, "a"));

        states[^1].Should().BeEquivalentTo([(Documents, "a")]);
    }

    [Fact]
    public void AUserInNoGroup_LosesTheRecordedRights_AndNobodyElseIsTouched()
    {
        LdapAccessRightsPlan.Changes(Rights((Documents, "gone"), (People, "gone")), Rights(), currentUserId: null)
            .Should().BeEquivalentTo([
                new LdapAccessRightChange(Documents, "gone", LdapAccessRightChangeKind.Take),
                new LdapAccessRightChange(People, "gone", LdapAccessRightChangeKind.Take)]);
    }

    /// <summary>The giving of the full access may be refused: the rights to take do not wait for it.</summary>
    [Fact]
    public void AUserInNoGroup_LosesTheRecordedRights_BeforeTheFullAccessIsGiven()
    {
        LdapAccessRightsPlan.Changes(Rights((Documents, "gone"), (Full, "gone")), Rights((Full, "a")), currentUserId: null).Take(3)
            .Should().Equal(
                new LdapAccessRightChange(Full, "gone", LdapAccessRightChangeKind.Take),
                new LdapAccessRightChange(Documents, "gone", LdapAccessRightChangeKind.Take),
                new LdapAccessRightChange(Full, "a", LdapAccessRightChangeKind.Give));
    }

    [Fact]
    public void ARightGivenByHand_IsTakenFromAUserOfAGroup_WhenHeld()
    {
        var changes = LdapAccessRightsPlan.Changes(Rights(), Rights((Documents, "a")), currentUserId: null);

        changes.Should().Contain(new LdapAccessRightChange(People, "a", LdapAccessRightChangeKind.TakeIfHeld))
            .And.NotContain(c => c.Right == Documents && c.Kind != LdapAccessRightChangeKind.Give);
    }

    [Fact]
    public void WhoeverStartsTheSynchronization_KeepsARecordedRight()
    {
        LdapAccessRightsPlan.Changes(Rights((Full, "me"), (Full, "other")), Rights(), currentUserId: "me")
            .Should().Equal(new LdapAccessRightChange(Full, "other", LdapAccessRightChangeKind.Take));
    }
}
