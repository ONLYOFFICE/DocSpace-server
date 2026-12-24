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

namespace ASC.Site.Core.Tests;

/// <summary>
/// <see cref="PasswordStamps.Resolve"/>: the rows read for all portals of a region at once are matched to the
/// accounts by portal and user, the lower date of the events query and the two regions put together.
/// </summary>
public class PasswordStampsTests
{
    private static readonly Guid _john = Guid.Parse("1da65485-c067-49dc-b4a8-8bcb4db09332");
    private static readonly Guid _mary = Guid.Parse("29fd6c92-d3ba-4d41-8339-191e82c5ff72");

    private static readonly DateTime _earlier = new(2026, 1, 10, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime _later = new(2026, 3, 5, 12, 30, 0, DateTimeKind.Utc);

    [Fact]
    public void NoEventAndNoChange_GivesTheMinimalDate()
    {
        var result = PasswordStamps.Resolve([User(1, _john)], [], []);

        result[(1, _john)].Should().Be(DateTime.MinValue);
    }

    [Fact]
    public void EventLaterThanChange_GivesTheEventDate()
    {
        var result = PasswordStamps.Resolve(
            [User(1, _john)],
            [new PasswordInstructionsEvent(1, _john.ToString(), _later)],
            [new PasswordChange(1, _john, _earlier)]);

        result[(1, _john)].Should().Be(_later);
    }

    [Fact]
    public void ChangeLaterThanEvent_GivesTheChangeDate()
    {
        var result = PasswordStamps.Resolve(
            [User(1, _john)],
            [new PasswordInstructionsEvent(1, _john.ToString(), _earlier)],
            [new PasswordChange(1, _john, _later)]);

        result[(1, _john)].Should().Be(_later);
    }

    [Fact]
    public void ChangeWithoutDate_GivesTheEventDate()
    {
        var result = PasswordStamps.Resolve(
            [User(1, _john)],
            [new PasswordInstructionsEvent(1, _john.ToString(), _earlier)],
            [new PasswordChange(1, _john, null)]);

        result[(1, _john)].Should().Be(_earlier);
    }

    [Fact]
    public void RowsOfAListedUserOnAnotherListedPortal_AreNotTaken()
    {
        // John is on portal 1, Mary on portal 2; the lists of the query also match John's rows on portal 2.
        var result = PasswordStamps.Resolve(
            [User(1, _john), User(2, _mary)],
            [new PasswordInstructionsEvent(2, _john.ToString(), _later)],
            [new PasswordChange(2, _john, _later)]);

        result.Should().HaveCount(2);
        result[(1, _john)].Should().Be(DateTime.MinValue);
        result[(2, _mary)].Should().Be(DateTime.MinValue);
    }

    [Fact]
    public void EachAccountOfSeveralPortals_GetsItsOwnDate()
    {
        var result = PasswordStamps.Resolve(
            [User(1, _john), User(2, _mary)],
            [new PasswordInstructionsEvent(1, _john.ToString(), _earlier)],
            [new PasswordChange(2, _mary, _later)]);

        result[(1, _john)].Should().Be(_earlier);
        result[(2, _mary)].Should().Be(_later);
    }

    [Fact]
    public void TargetInAnotherCaseOrNotAnId_IsMatchedOrSkipped()
    {
        // The target column compares without case, so the query returns an upper-case id too.
        var result = PasswordStamps.Resolve(
            [User(1, _john)],
            [
                new PasswordInstructionsEvent(1, _john.ToString().ToUpperInvariant(), _later),
                new PasswordInstructionsEvent(1, "not-an-id", _later.AddDays(1)),
                new PasswordInstructionsEvent(1, null, _later.AddDays(1))
            ],
            []);

        result[(1, _john)].Should().Be(_later);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoEventRowsOfOneAccount_GiveTheLaterDateInAnyOrder(bool laterFirst)
    {
        // Resolve does not rely on the query to have grouped the rows of one account.
        var lower = new PasswordInstructionsEvent(1, _john.ToString(), _earlier);
        var upper = new PasswordInstructionsEvent(1, _john.ToString().ToUpperInvariant(), _later);

        var result = PasswordStamps.Resolve([User(1, _john)], laterFirst ? [upper, lower] : [lower, upper], []);

        result[(1, _john)].Should().Be(_later);
    }

    [Fact]
    public void ChangeWithoutDateAndNoEvent_GivesTheMinimalDate()
    {
        var result = PasswordStamps.Resolve([User(1, _john)], [], [new PasswordChange(1, _john, null)]);

        result[(1, _john)].Should().Be(DateTime.MinValue);
    }

    [Fact]
    public void AccountListedTwice_GivesOneEntry()
    {
        var result = PasswordStamps.Resolve(
            [User(1, _john), User(1, _john)],
            [new PasswordInstructionsEvent(1, _john.ToString(), _later)],
            []);

        result.Should().ContainSingle();
        result[(1, _john)].Should().Be(_later);
    }

    [Fact]
    public void EventsOfInterestSince_EveryAccountHasADatedChange_GivesTheEarliest()
    {
        var since = PasswordStamps.EventsOfInterestSince(
            [User(1, _john), User(2, _mary)],
            [new PasswordChange(1, _john, _later), new PasswordChange(2, _mary, _earlier)]);

        since.Should().Be(_earlier);
    }

    [Fact]
    public void EventsOfInterestSince_AccountWithoutChangeRow_GivesNoDate()
    {
        var since = PasswordStamps.EventsOfInterestSince(
            [User(1, _john), User(2, _mary)],
            [new PasswordChange(1, _john, _later)]);

        since.Should().BeNull();
    }

    [Fact]
    public void EventsOfInterestSince_AccountWithChangeWithoutDate_GivesNoDate()
    {
        var since = PasswordStamps.EventsOfInterestSince(
            [User(1, _john), User(2, _mary)],
            [new PasswordChange(1, _john, _later), new PasswordChange(2, _mary, null)]);

        since.Should().BeNull();
    }

    [Fact]
    public void EventsOfInterestSince_ChangeOfAListedUserOnAnotherListedPortal_IsNotThatAccounts()
    {
        // Mary has no change on portal 2; John's row on portal 2 must not stand in for it.
        var since = PasswordStamps.EventsOfInterestSince(
            [User(1, _john), User(2, _mary)],
            [new PasswordChange(1, _john, _later), new PasswordChange(2, _john, _earlier)]);

        since.Should().BeNull();
    }

    [Fact]
    public void EventsOfInterestSince_NoAccounts_GivesNoDate()
    {
        PasswordStamps.EventsOfInterestSince([], []).Should().BeNull();
    }

    [Fact]
    public void EventsAfterTheDate_GiveTheSameStampsAsAllEvents()
    {
        // What the lower date of the query relies on: dropping the events that are not later than it changes no stamp.
        TenantUser[] users = [User(1, _john), User(2, _mary)];
        PasswordChange[] changes = [new(1, _john, _earlier), new(2, _mary, _later)];
        PasswordInstructionsEvent[] events =
        [
            new(1, _john.ToString(), _earlier),
            new(1, _john.ToString(), _earlier.AddDays(-30)),
            new(2, _mary.ToString(), _earlier.AddDays(1)),
            new(2, _mary.ToString(), _later.AddDays(1))
        ];

        var since = PasswordStamps.EventsOfInterestSince(users, changes);
        var bounded = PasswordStamps.Resolve(users, events.Where(e => e.Date > since), changes);

        since.Should().Be(_earlier);
        bounded.Should().Equal(PasswordStamps.Resolve(users, events, changes));
        bounded[(2, _mary)].Should().Be(_later.AddDays(1));
    }

    [Fact]
    public void ByRegion_SamePortalIdAndUserInBothRegions_KeepsBoth()
    {
        var result = PasswordStamps.ByRegion(
            new Dictionary<(int TenantId, Guid UserId), DateTime> { [(1, _john)] = _earlier },
            new Dictionary<(int TenantId, Guid UserId), DateTime> { [(1, _john)] = _later });

        result.Should().HaveCount(2);
        result[(TenantRegion.Eu, 1, _john)].Should().Be(_earlier);
        result[(TenantRegion.Us, 1, _john)].Should().Be(_later);
    }

    private static TenantUser User(int tenantId, Guid userId)
    {
        return new TenantUser { TenantId = tenantId, UserId = userId };
    }
}
