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

namespace ASC.People.Tests.Tests._01_Profiles;

/// <summary>
/// <c>PUT /people/:userId</c> — updating a member's own basic profile fields (name), the
/// permission boundary around who may edit whom, and request-level validation.
/// </summary>
public class UpdateMemberTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    public static readonly TheoryData<EmployeeType?> SelfUpdaters = new()
    {
        (EmployeeType?)null, EmployeeType.DocSpaceAdmin, EmployeeType.RoomAdmin, EmployeeType.Guest
    };

    /// <remarks>
    /// Defect PG-1 of the register: <c>displayName</c> came back HTML-encoded (<c>O&amp;#39;Hara</c>) while <c>firstName</c> and <c>lastName</c> did not, in the full profile and in the short one alike.
    /// </remarks>
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "PG-1")]
    public async Task UpdateMember_NameWithApostrophe_DisplayNameIsPlainText()
    {
        var user = await InviteContact(EmployeeType.User);
        await _peopleClient.Authenticate(user);

        var firstName = Initializer.Faker.Random.String2(8, "abcdefghijklmnopqrstuvwxyz");
        const string lastName = "O'Hara";
        var expected = $"{firstName} {lastName}";

        var updated = await _profilesApi.UpdateMemberAsync(
            user.Id.ToString(),
            new UpdateMemberRequestDto { FirstName = firstName, LastName = lastName },
            TestContext.Current.CancellationToken);

        updated.Response.DisplayName.Should().Be(expected);

        var full = await _profilesApi.GetProfileByUserIdAsync(user.Id.ToString(), TestContext.Current.CancellationToken);
        full.Response.DisplayName.Should().Be(expected);

        // The short profile, read by the Owner: the filtered list answers 403 to a User
        await _peopleClient.Authenticate(Owner);
        var simple = await _peopleSearchApi.GetSimpleByFilterAsync(filterValue: firstName, cancellationToken: TestContext.Current.CancellationToken);
        simple.Response.Should().ContainSingle(u => u.Id == user.Id).Which.DisplayName.Should().Be(expected);
    }

    [Fact]
    public async Task UpdateMember_PendingAccountByDocSpaceAdmin_AppliesNames()
    {
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _peopleClient.Authenticate(admin);
        var pendingId = await InvitePendingUserAsync();

        var firstName = Initializer.Faker.Random.String2(8, "abcdefghijklmnopqrstuvwxyz");
        var lastName = Initializer.Faker.Random.String2(8, "abcdefghijklmnopqrstuvwxyz");

        var updated = await _profilesApi.UpdateMemberAsync(
            pendingId.ToString(),
            new UpdateMemberRequestDto { FirstName = firstName, LastName = lastName },
            TestContext.Current.CancellationToken);

        updated.Response.FirstName.Should().Be(firstName);
        updated.Response.LastName.Should().Be(lastName);
        updated.Response.DisplayName.Should().Be($"{firstName} {lastName}");
        updated.Response.ActivationStatus.Should().Be(EmployeeActivationStatus.Pending);

        var stored = (await _profilesApi.GetProfileByUserIdAsync(pendingId.ToString(), TestContext.Current.CancellationToken)).Response;
        stored.FirstName.Should().Be(firstName);
        stored.LastName.Should().Be(lastName);
    }

    [Fact]
    public async Task UpdateMember_PendingAccountWithIncorrectName_ShouldReturnValidationErrorAndKeepNames()
    {
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _peopleClient.Authenticate(admin);
        var pendingId = await InvitePendingUserAsync();

        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _profilesApi.UpdateMemberAsync(
                pendingId.ToString(),
                new UpdateMemberRequestDto { FirstName = "12345", LastName = Initializer.Faker.Random.String2(8, "abcdefghijklmnopqrstuvwxyz") },
                TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(400);
        exception.ErrorContent!.ToString().Should().Contain("Incorrect firstname or lastname");

        var stored = (await _profilesApi.GetProfileByUserIdAsync(pendingId.ToString(), TestContext.Current.CancellationToken)).Response;
        stored.FirstName.Should().BeNullOrEmpty();
        stored.LastName.Should().BeNullOrEmpty();
    }

    /// <remarks>
    /// The web client sends the whole profile when it changes another account: the empty names of an invitation sent back with <c>disable</c> are no change of names, so they are neither validated nor refused.
    /// </remarks>
    [Fact]
    public async Task UpdateMember_PendingAccountDisabledWithItsEmptyNames_IsNotRefused()
    {
        await _peopleClient.Authenticate(Owner);
        var pendingId = await InvitePendingUserAsync();

        var updated = await _profilesApi.UpdateMemberAsync(
            pendingId.ToString(),
            new UpdateMemberRequestDto { FirstName = "", LastName = "", Disable = true },
            TestContext.Current.CancellationToken);

        updated.Response.Status.Should().Be(EmployeeStatus.Terminated);
        updated.Response.FirstName.Should().BeNullOrEmpty();
        updated.Response.LastName.Should().BeNullOrEmpty();
    }

    /// <remarks>
    /// <c>InviteContact</c> is no account of this kind: a profile an admin adds through <c>POST api/2.0/people</c> stays <c>Pending</c> until the person follows their own link, so this one registers through the invitation link.
    /// </remarks>
    [Fact]
    public async Task UpdateMember_RegisteredAccountByDocSpaceAdmin_KeepsNames()
    {
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        var userId = await RegisterThroughInvitationLinkAsync();
        await _peopleClient.Authenticate(admin);

        var before = (await _profilesApi.GetProfileByUserIdAsync(userId.ToString(), TestContext.Current.CancellationToken)).Response;
        before.ActivationStatus.Should().NotBe(EmployeeActivationStatus.Pending);
        before.FirstName.Should().NotBeNullOrEmpty();

        var updated = await _profilesApi.UpdateMemberAsync(
            userId.ToString(),
            new UpdateMemberRequestDto
            {
                FirstName = Initializer.Faker.Random.String2(8, "abcdefghijklmnopqrstuvwxyz"),
                LastName = Initializer.Faker.Random.String2(8, "abcdefghijklmnopqrstuvwxyz")
            },
            TestContext.Current.CancellationToken);

        updated.Response.FirstName.Should().Be(before.FirstName);
        updated.Response.LastName.Should().Be(before.LastName);
    }

    /// <remarks>
    /// The change of the email by an administrator leaves <c>NotActivated</c>, which ends the time the names may be corrected.
    /// </remarks>
    [Fact]
    public async Task UpdateMember_PendingAccountWhoseEmailTheAdminChanged_KeepsNames()
    {
        var user = await InviteContact(EmployeeType.User);
        await _peopleClient.Authenticate(Owner);
        var before = (await _profilesApi.GetProfileByUserIdAsync(user.Id.ToString(), TestContext.Current.CancellationToken)).Response;
        before.ActivationStatus.Should().Be(EmployeeActivationStatus.Pending);

        await _emailApi.SendEmailChangeInstructionsAsync(
            new UpdateMemberRequestDto { UserId = user.Id.ToString(), Email = Initializer.Faker.Internet.Email() }, TestContext.Current.CancellationToken);
        var updated = await _profilesApi.UpdateMemberAsync(
            user.Id.ToString(), new UpdateMemberRequestDto { FirstName = "Autotest", LastName = "Renamed" }, TestContext.Current.CancellationToken);

        updated.Response.ActivationStatus.Should().Be(EmployeeActivationStatus.NotActivated);
        updated.Response.FirstName.Should().Be(before.FirstName);
        updated.Response.LastName.Should().Be(before.LastName);
    }

    [Fact]
    public async Task UpdateMember_PendingAccountByRoomAdmin_ShouldThrowAccessDenied()
    {
        await _peopleClient.Authenticate(Owner);
        var pendingId = await InvitePendingUserAsync();

        var roomAdmin = await InviteContact(EmployeeType.RoomAdmin);
        await _peopleClient.Authenticate(roomAdmin);

        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _profilesApi.UpdateMemberAsync(
                pendingId.ToString(),
                new UpdateMemberRequestDto
                {
                    FirstName = Initializer.Faker.Random.String2(8, "abcdefghijklmnopqrstuvwxyz"),
                    LastName = Initializer.Faker.Random.String2(8, "abcdefghijklmnopqrstuvwxyz")
                },
                TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(403);
        exception.ErrorContent!.ToString().Should().Contain("Access denied");
    }

    [Fact]
    public async Task UpdateMember_PendingAccountRenamed_RecordsAUserUpdatedEvent()
    {
        await _peopleClient.Authenticate(Owner);
        var pendingId = await InvitePendingUserAsync();

        await _profilesApi.UpdateMemberAsync(
            pendingId.ToString(),
            new UpdateMemberRequestDto
            {
                FirstName = Initializer.Faker.Random.String2(8, "abcdefghijklmnopqrstuvwxyz"),
                LastName = Initializer.Faker.Random.String2(8, "abcdefghijklmnopqrstuvwxyz")
            },
            TestContext.Current.CancellationToken);

        var events = await PollAuditAsync(MessageAction.UserUpdated, pendingId);
        events.Should().NotBeEmpty();
    }

    [Fact]
    public async Task UpdateMember_OwnNamesWithARefusedPhotoUrl_ShouldThrowAccessDeniedAndKeepNames()
    {
        var user = await InviteContact(EmployeeType.User);
        await _peopleClient.Authenticate(user);
        var before = (await _profilesApi.GetProfileByUserIdAsync(user.Id.ToString(), TestContext.Current.CancellationToken)).Response;

        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _profilesApi.UpdateMemberAsync(
                user.Id.ToString(),
                new UpdateMemberRequestDto
                {
                    FirstName = Initializer.Faker.Random.String2(8, "abcdefghijklmnopqrstuvwxyz"),
                    LastName = Initializer.Faker.Random.String2(8, "abcdefghijklmnopqrstuvwxyz"),
                    Files = "http://169.254.169.254/"
                },
                TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(403);
        exception.ErrorContent!.ToString().Should().Contain("Access denied");

        var after = (await _profilesApi.GetProfileByUserIdAsync(user.Id.ToString(), TestContext.Current.CancellationToken)).Response;
        after.FirstName.Should().Be(before.FirstName);
        after.LastName.Should().Be(before.LastName);
    }

    /// <remarks>
    /// The address passes the check of the URL and the server behind it answers 404, so the call is refused after the contacts were set. The stand has to reach the internet, as for <c>PhotoFromUrlFailureTests</c>: without it the check of the URL refuses the address before the contacts, and the text of the refusal fails the test.
    /// </remarks>
    [Fact]
    public async Task UpdateMember_OwnContactsWithAPhotoUrlThatAnswersAnError_ShouldThrowAccessDeniedAndKeepContacts()
    {
        var user = await InviteContact(EmployeeType.User);
        await _peopleClient.Authenticate(user);
        await _profilesApi.UpdateMemberAsync(
            user.Id.ToString(),
            new UpdateMemberRequestDto { Contacts = [new Contact(type: "phone", value: "+15550100")] },
            TestContext.Current.CancellationToken);
        var before = (await _profilesApi.GetProfileByUserIdAsync(user.Id.ToString(), TestContext.Current.CancellationToken)).Response;
        before.Contacts.Should().ContainSingle().Which.Value.Should().Be("+15550100");

        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _profilesApi.UpdateMemberAsync(
                user.Id.ToString(),
                new UpdateMemberRequestDto
                {
                    Contacts = [new Contact(type: "phone", value: "+15550199")],
                    Files = "https://www.google.com/images/branding/no-such-image.png"
                },
                TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(403);
        exception.ErrorContent!.ToString().Should().Contain("Failed to download photo: NotFound");

        var after = (await _profilesApi.GetProfileByUserIdAsync(user.Id.ToString(), TestContext.Current.CancellationToken)).Response;
        after.Contacts.Should().ContainSingle().Which.Value.Should().Be("+15550100");
    }

    /// <summary>
    /// Invites a User by e-mail as the signed-in caller and returns the account, which stays <c>Pending</c> with no names.
    /// </summary>
    private async Task<Guid> InvitePendingUserAsync()
    {
        var email = Initializer.Faker.Internet.Email();
        var invited = await _profilesApi.InviteUsersAsync(
            new InviteUsersRequestDto([new UserInvitationRequestDto { Type = EmployeeType.User, Email = email }]),
            TestContext.Current.CancellationToken);

        return invited.Response.Single(u => u.DisplayName == email).Id;
    }

    /// <summary>
    /// Registers a User the way a person does it: through the portal's invitation link, with names of their own. Such an account is not <c>Pending</c>; a profile an admin adds through the API is, until the person follows their link.
    /// </summary>
    private async Task<Guid> RegisterThroughInvitationLinkAsync()
    {
        await _webApiClient.Authenticate(Owner);
        var link = (await _portalUsersApi.CreateInvitationLinkAsync(
            new InvitationLinkCreateRequestDto(EmployeeType.User),
            TestContext.Current.CancellationToken)).Response;

        // The short /s/ link redirects to the long one, whose query carries the key (as in ProfileLookupRulesTests)
        using var shortResponse = await _webApiClient.GetAsync(new Uri(link.Url).PathAndQuery, TestContext.Current.CancellationToken);
        var url = (shortResponse.Headers.Location ?? shortResponse.RequestMessage!.RequestUri!).ToString();
        var query = new Uri(url).Query.TrimStart('?');
        var key = Uri.UnescapeDataString(query.Split('&').Single(p => p.StartsWith("key=", StringComparison.Ordinal))["key=".Length..]);

        var member = Initializer.FakerMember.Generate();
        await _peopleClient.Authenticate(null);
        _peopleClient.DefaultRequestHeaders.Add("confirm", query);

        try
        {
            var created = await _profilesApi.AddMemberAsync(new MemberRequestDto
            {
                PasswordHash = Initializer.GetClientPassword(member.Password),
                Email = member.Email,
                FirstName = member.FirstName,
                LastName = member.LastName,
                Type = EmployeeType.User,
                FromInviteLink = true,
                Key = key,
                CultureName = "en-US"
            }, TestContext.Current.CancellationToken);

            return created.Response.Id;
        }
        finally
        {
            _peopleClient.DefaultRequestHeaders.Remove("confirm");
        }
    }

    [Theory]
    [MemberData(nameof(SelfUpdaters))]
    public async Task UpdateMember_UpdatingOwnProfile_ShouldPersistNameChange(EmployeeType? actorType)
    {
        var actor = actorType switch
        {
            null => Owner,
            EmployeeType.Guest => await InviteGuest(),
            _ => await InviteContact(actorType.Value)
        };
        await _peopleClient.Authenticate(actor);

        // Letters only on purpose: a name with an apostrophe is the case of
        // UpdateMember_NameWithApostrophe_DisplayNameIsPlainText, not of this one.
        var firstName = Initializer.Faker.Random.String2(8, "abcdefghijklmnopqrstuvwxyz");
        var lastName = Initializer.Faker.Random.String2(8, "abcdefghijklmnopqrstuvwxyz");

        var updated = await _profilesApi.UpdateMemberAsync(
            actor.Id.ToString(),
            new UpdateMemberRequestDto { FirstName = firstName, LastName = lastName },
            TestContext.Current.CancellationToken);

        updated.Response.Id.Should().Be(actor.Id);
        updated.Response.FirstName.Should().Be(firstName);
        updated.Response.LastName.Should().Be(lastName);
        updated.Response.DisplayName.Should().Be($"{firstName} {lastName}");
    }

    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "79994")]
    public async Task UpdateMember_UserUpdatingOwnProfile_ShouldPersistNameChange()
    {
        var user = await InviteContact(EmployeeType.User);
        await _peopleClient.Authenticate(user);

        // Letters only on purpose: a name with an apostrophe is the case of
        // UpdateMember_NameWithApostrophe_DisplayNameIsPlainText, not of this one.
        var firstName = Initializer.Faker.Random.String2(8, "abcdefghijklmnopqrstuvwxyz");
        var lastName = Initializer.Faker.Random.String2(8, "abcdefghijklmnopqrstuvwxyz");

        var updated = await _profilesApi.UpdateMemberAsync(
            user.Id.ToString(),
            new UpdateMemberRequestDto { FirstName = firstName, LastName = lastName },
            TestContext.Current.CancellationToken);

        updated.Response.Id.Should().Be(user.Id);
        updated.Response.FirstName.Should().Be(firstName);
        updated.Response.LastName.Should().Be(lastName);
        updated.Response.IsCollaborator.Should().BeTrue();
    }

    public static readonly TheoryData<EmployeeType> ForbiddenOwnerUpdaters = new()
    {
        EmployeeType.DocSpaceAdmin, EmployeeType.RoomAdmin, EmployeeType.User, EmployeeType.Guest
    };

    [Theory]
    [MemberData(nameof(ForbiddenOwnerUpdaters))]
    [Trait("Category", "Bug")]
    [Trait("Bug", "79724")]
    public async Task UpdateMember_UpdatingOwner_ShouldThrowAccessDeniedForEveryoneElse(EmployeeType actorType)
    {
        var actor = actorType == EmployeeType.Guest ? await InviteGuest() : await InviteContact(actorType);
        await _peopleClient.Authenticate(actor);

        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _profilesApi.UpdateMemberAsync(
                Owner.Id.ToString(),
                new UpdateMemberRequestDto { FirstName = Initializer.Faker.Person.FirstName, LastName = Initializer.Faker.Person.LastName },
                TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(403);
        exception.ErrorContent!.ToString().Should().Contain("Access denied");
    }

    [Fact]
    public async Task UpdateMember_IncorrectName_ShouldReturnValidationError()
    {
        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _profilesApi.UpdateMemberAsync(
                Owner.Id.ToString(),
                new UpdateMemberRequestDto { FirstName = "12345", LastName = Initializer.Faker.Person.LastName },
                TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(400);
        exception.ErrorContent!.ToString().Should().Contain("Incorrect firstname or lastname");
    }

    /// <summary>
    /// The typographic apostrophe (U+2019) is accepted in a name like the straight one ("O’Brien"). It forms no
    /// link, address or phone number, which is what the name rule keeps out of the letters the portal sends
    /// (<c>core:username:regex</c> in buildtools/config).
    /// </summary>
    [Fact]
    public async Task UpdateMember_NameWithTypographicApostrophe_ShouldPersistName()
    {
        var updated = await _profilesApi.UpdateMemberAsync(
            Owner.Id.ToString(),
            new UpdateMemberRequestDto { FirstName = "Seán", LastName = "O’Brien" },
            TestContext.Current.CancellationToken);

        updated.Response.FirstName.Should().Be("Seán");
        updated.Response.LastName.Should().Be("O’Brien");
    }

    /// <summary>The straight apostrophe (U+0027) is accepted in a name and stored as sent ("O'Brien").</summary>
    [Fact]
    public async Task UpdateMember_NameWithStraightApostrophe_ShouldPersistName()
    {
        var updated = await _profilesApi.UpdateMemberAsync(
            Owner.Id.ToString(),
            new UpdateMemberRequestDto { FirstName = "Liam", LastName = "O'Brien" },
            TestContext.Current.CancellationToken);

        updated.Response.FirstName.Should().Be("Liam");
        updated.Response.LastName.Should().Be("O'Brien");
    }

    /// <summary>
    /// A full stop stays refused in a name, initials included: with it a name could carry a domain
    /// ("example.com") into the letters the portal sends.
    /// </summary>
    [Theory]
    [InlineData("J. R.")]
    [InlineData("example.com")]
    public async Task UpdateMember_NameWithFullStop_ShouldReturnValidationError(string firstName)
    {
        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _profilesApi.UpdateMemberAsync(
                Owner.Id.ToString(),
                new UpdateMemberRequestDto { FirstName = firstName, LastName = Initializer.Faker.Random.String2(8, "abcdefghijklmnopqrstuvwxyz") },
                TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(400);
        exception.ErrorContent!.ToString().Should().Contain("Incorrect firstname or lastname");
    }

    [Fact]
    public async Task UpdateMember_UserWithLongNames_ShouldReturnValidationError()
    {
        var user = await InviteContact(EmployeeType.User);
        await _peopleClient.Authenticate(user);

        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _profilesApi.UpdateMemberAsync(
                user.Id.ToString(),
                new UpdateMemberRequestDto { FirstName = new string('a', 260), LastName = new string('a', 260) },
                TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(400);
        exception.ErrorContent!.ToString().Should().Contain("FirstName must be a string with a maximum length of 255");
        exception.ErrorContent!.ToString().Should().Contain("LastName must be a string with a maximum length of 255");
    }

    [Fact]
    public async Task UpdateMember_GuestWithLongNames_ShouldReturnValidationError()
    {
        var guest = await InviteGuest();
        await _peopleClient.Authenticate(guest);

        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _profilesApi.UpdateMemberAsync(
                guest.Id.ToString(),
                new UpdateMemberRequestDto { FirstName = new string('a', 260), LastName = new string('a', 260) },
                TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(400);
        exception.ErrorContent!.ToString().Should().Contain("FirstName must be a string with a maximum length of 255");
        exception.ErrorContent!.ToString().Should().Contain("LastName must be a string with a maximum length of 255");
    }

    [Fact]
    public async Task UpdateMember_Anonymous_ShouldThrowUnauthorized()
    {
        await _peopleClient.Authenticate(null);

        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _profilesApi.UpdateMemberAsync(
                Owner.Id.ToString(),
                new UpdateMemberRequestDto { FirstName = Initializer.Faker.Person.FirstName, LastName = Initializer.Faker.Person.LastName },
                TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(401);
    }

    [Fact]
    public async Task UpdateMember_NonExistentUser_ShouldThrowNotFound()
    {
        var target = await InviteContact(EmployeeType.RoomAdmin);
        await TerminateUser(target);
        await _profilesApi.RemoveUsersAsync(new UpdateMembersRequestDto([target.Id]), TestContext.Current.CancellationToken);

        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _profilesApi.UpdateMemberAsync(
                target.Id.ToString(),
                new UpdateMemberRequestDto { FirstName = Initializer.Faker.Person.FirstName, LastName = Initializer.Faker.Person.LastName },
                TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(404);
        exception.ErrorContent!.ToString().Should().Contain("The user could not be found");
    }
}
