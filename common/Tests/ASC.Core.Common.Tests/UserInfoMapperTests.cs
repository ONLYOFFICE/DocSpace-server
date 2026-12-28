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
/// The lookup of a user by password hash reads the stored row with a compiled query and maps it in memory, where it
/// projected the row in the query before: both ways of <see cref="UserInfoMapper"/> have to fill the same.
/// </summary>
public class UserInfoMapperTests
{
    [Fact]
    public void Map_OfAStoredUser_FillsWhatTheProjectionFills()
    {
        var stored = new StoredUser
        {
            TenantId = 7,
            UserName = "administrator",
            FirstName = "Ada",
            LastName = "Lovelace",
            Id = Guid.Parse("66faa6e4-f133-11ea-b126-00ffeec8b4ef"),
            Sex = true,
            BirthDate = new DateTime(1990, 12, 10, 0, 0, 0, DateTimeKind.Utc),
            Status = EmployeeStatus.Terminated,
            ActivationStatus = EmployeeActivationStatus.Activated,
            Email = "ada@example.com",
            WorkFromDate = new DateTime(2020, 1, 2, 0, 0, 0, DateTimeKind.Utc),
            TerminatedDate = new DateTime(2026, 3, 4, 0, 0, 0, DateTimeKind.Utc),
            Title = "Engineer",
            CultureName = "en-GB",
            Contacts = "mail|ada@example.org|phone|+15550100",
            MobilePhone = "+15550101",
            MobilePhoneActivation = MobilePhoneActivationStatus.Activated,
            Location = "London",
            Notes = "notes",
            Sid = "S-1-5-21",
            SsoNameId = "ada",
            SsoSessionId = "session",
            Removed = true,
            CreateDate = new DateTime(2019, 5, 6, 7, 8, 9, DateTimeKind.Utc),
            LastModified = new DateTime(2026, 7, 8, 9, 10, 11, DateTimeKind.Utc),
            CreatedBy = Guid.Parse("a1b2c3d4-0000-4000-8000-000000000001"),
            Spam = true
        };

        var mapped = stored.Map();

        mapped.Should().BeEquivalentTo(Projected(stored));
        mapped.Email.Should().Be("ada@example.com");
        mapped.TenantId.Should().Be(7);
        mapped.Removed.Should().BeTrue();
        mapped.ContactsList.Should().Equal("mail", "ada@example.org", "phone", "+15550100");
    }

    [Fact]
    public void Map_OfAStoredUserWithNoOptionalValues_FillsWhatTheProjectionFills()
    {
        var stored = new StoredUser
        {
            TenantId = 1,
            Id = Guid.Parse("66faa6e4-f133-11ea-b126-00ffeec8b4ef"),
            Email = "ada@example.com",
            LastModified = new DateTime(2026, 7, 8, 9, 10, 11, DateTimeKind.Utc)
        };

        var mapped = stored.Map();

        mapped.Should().BeEquivalentTo(Projected(stored));
        mapped.Id.Should().Be(stored.Id);
        mapped.LastModified.Should().Be(stored.LastModified);
    }

    [Fact]
    public void Map_OfNoStoredUser_GivesNoUser()
    {
        StoredUser? stored = null;

        stored!.Map().Should().BeNull();
    }

    /// <remarks>
    /// A caller changes a copy of the account the user cache holds, so the list of the original must not follow the copy.
    /// </remarks>
    [Fact]
    public void Contacts_SetOnAClone_LeaveTheContactsOfTheOriginal()
    {
        var original = new UserInfo { Contacts = "mail|ada@example.org" };

        var copy = (UserInfo)original.Clone();
        copy.Contacts = "phone|+15550100";

        copy.ContactsList.Should().Equal("phone", "+15550100");
        original.Contacts.Should().Be("mail|ada@example.org");
        original.ContactsList.Should().Equal("mail", "ada@example.org");
    }

    private static UserInfo Projected(StoredUser stored)
    {
        return new[] { stored }.AsQueryable().Project().Single();
    }
}
