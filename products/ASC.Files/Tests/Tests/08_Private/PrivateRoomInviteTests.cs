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


namespace ASC.Files.Tests.Tests._08_Privacy;

/// <summary>
/// Inviting people into a private room: who can be invited with which role, what the invitation gives and what it
/// leaves alone (the file keys are a separate step), and what a request that names several people does.
/// Membership, the account key and the wrapped file keys are three separate things; each test reads them back.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
[SlowClass]
public class PrivateRoomInviteTests(AspireAppFixture fixture) : PrivateRoomMembersTestBase(fixture)
{
    public static TheoryData<EmployeeType, FileShare> JoiningRoles => new()
    {
        { EmployeeType.User, FileShare.Read },
        { EmployeeType.User, FileShare.Editing },
        { EmployeeType.User, FileShare.ContentCreator },
        { EmployeeType.RoomAdmin, FileShare.RoomManager }
    };

    [Theory]
    [MemberData(nameof(JoiningRoles))]
    public async Task AKeyedUser_JoinsARoomWithFiles_WithTheRole_AndNothingElseChanges(EmployeeType type, FileShare access)
    {
        var reader = await KeyedMember(EmployeeType.User);
        var invitee = await KeyedMember(type);
        var scene = await StagePrivate((reader, FileShare.Read));
        var readerKeys = await AsAsync(reader, () => OwnFileKeys(scene.FileId));
        var membersBefore = await MemberIds(scene.RoomId);
        readerKeys.Should().NotBeEmpty("the control: an existing member holds a key");

        await InviteToRoom(scene.RoomId, invitee, access);

        (await Accesses(scene.RoomId))[invitee.Id].Should().Be(access);
        var members = await MemberIds(scene.RoomId);
        members.Should().BeEquivalentTo([.. membersBefore, invitee.Id]);

        await _filesClient.Authenticate(invitee);
        (await Reach(scene)).Should().OnlyContain(status => status == 200);
        (await OwnFileKeys(scene.FileId)).Should().BeEmpty("membership gives no file key: that is a separate step");

        (await AsAsync(reader, () => OwnFileKeys(scene.FileId))).Should().Be(readerKeys);

        await _filesClient.Authenticate(Owner);
        var missing = (await GetMissing(scene.RoomId, invitee.Id)).Should().ContainSingle().Subject;
        missing.UserId.Should().Be(invitee.Id);
        missing.FileIds.Should().Equal(scene.FileId);
    }

    private async Task<T> AsAsync<T>(User user, Func<Task<T>> read)
    {
        await _filesClient.Authenticate(user);

        try
        {
            return await read();
        }
        finally
        {
            await _filesClient.Authenticate(Owner);
        }
    }

    [Fact]
    public async Task AKeyedUser_JoinsAnEmptyRoom_AndReachesIt()
    {
        var invitee = await KeyedMember(EmployeeType.User);
        var room = await OwnerRoom();

        await InviteToRoom(room, invitee, FileShare.Read);

        (await Accesses(room))[invitee.Id].Should().Be(FileShare.Read);
        (await AsAsync(invitee, () => RoomInfoStatus(room))).Should().Be(200);
    }

    [Fact]
    public async Task InvitingAMemberAgain_ChangesNothingWithTheSameRole_AndOneEntryWithAnother()
    {
        var member = await KeyedMember(EmployeeType.User);
        var scene = await StagePrivate((member, FileShare.Read));
        var members = await MemberIds(scene.RoomId);

        await InviteToRoom(scene.RoomId, member, FileShare.Read);

        (await MemberIds(scene.RoomId)).Should().BeEquivalentTo(members);

        await InviteToRoom(scene.RoomId, member, FileShare.ContentCreator);

        (await Accesses(scene.RoomId))[member.Id].Should().Be(FileShare.ContentCreator);
        (await MemberIds(scene.RoomId)).Should().BeEquivalentTo(members);
        (await AsAsync(member, () => FileKeyValues(scene.FileId))).Should().ContainSingle("the role change leaves the key alone");
    }

    private async Task<int> InviteExpectingRefusal(int roomId, User user, string label)
    {
        var before = await MemberIds(roomId);

        var status = await InviteStatus(roomId, user.Id, FileShare.Read);

        status.Should().Be(403, label);
        (await MemberIds(roomId)).Should().BeEquivalentTo(before, $"{label}: nothing changed");

        return status;
    }

    private async Task<User> KeyedMemberWithTwoKeyRecords()
    {
        var member = await KeyedMember(EmployeeType.User);
        await _filesClient.Authenticate(member);
        await _privacyRoomApi.SetKeysAsync(
            new EncryptionKeyRequestDto(Guid.NewGuid(), "second-pk-" + Guid.NewGuid().ToString("N"), "second-prv"),
            TestContext.Current.CancellationToken);
        (await OwnKeyCount()).Should().Be(2);
        await _filesClient.Authenticate(Owner);

        return member;
    }

    [Fact]
    public async Task AUserWithTwoKeyRecords_Joins()
    {
        var member = await KeyedMemberWithTwoKeyRecords();
        var room = await OwnerRoom();

        await InviteToRoom(room, member, FileShare.Read);

        (await Accesses(room))[member.Id].Should().Be(FileShare.Read);
        (await AsAsync(member, () => RoomInfoStatus(room))).Should().Be(200);
    }

    [Fact]
    public async Task AUserWhoReplacedTheirKey_Joins()
    {
        var member = await KeyedMember(EmployeeType.User);
        await _filesClient.Authenticate(member);
        await _privacyRoomApi.ReplaceKeyAsync(
            new EncryptionKeyRequestDto(Guid.Empty, "replaced-pk-" + Guid.NewGuid().ToString("N"), "replaced-prv"),
            TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(Owner);
        var room = await OwnerRoom();

        await InviteToRoom(room, member, FileShare.Read);

        (await AsAsync(member, () => RoomInfoStatus(room))).Should().Be(200);
    }

    [Fact]
    public async Task AUserWhoDeletedEveryKey_IsRefused_AndJoinsOnceTheyStoreANewOne()
    {
        var member = await KeyedMember(EmployeeType.User);
        var scene = await StagePrivate();
        await _filesClient.Authenticate(member);
        await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);
        (await OwnKeyCount()).Should().Be(0);
        await _filesClient.Authenticate(Owner);

        await InviteExpectingRefusal(scene.RoomId, member, "a user who deleted their key");

        await _filesClient.Authenticate(member);
        await SetFakeKeys(publicKeyPrefix: "regained");
        await _filesClient.Authenticate(Owner);

        await InviteToRoom(scene.RoomId, member, FileShare.Read);

        (await Accesses(scene.RoomId))[member.Id].Should().Be(FileShare.Read);
        (await AsAsync(member, () => RoomInfoStatus(scene.RoomId))).Should().Be(200);
    }

    [Fact]
    public async Task AKeyDeletedBetweenTheCandidateListAndTheInvitation_RefusesTheInvitation()
    {
        var member = await KeyedMember(EmployeeType.User);
        var scene = await StagePrivate();
        (await _privacyRoomApi.GetRoomCandidateKeysAsync(scene.RoomId, [member.Id], TestContext.Current.CancellationToken)).Response
            .Should().ContainSingle("the candidate list shows the key");
        await _filesClient.Authenticate(member);
        await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(Owner);

        await InviteExpectingRefusal(scene.RoomId, member, "a key deleted after the list was read");
    }

    [Fact]
    public async Task AKeyReplacedBetweenTheCandidateListAndTheInvitation_StillJoins_AndTheListShowsTheNewKey()
    {
        var (member, firstKey) = await KeyedMemberWithKey(EmployeeType.User);
        var room = await OwnerRoom();
        var listed = (await _privacyRoomApi.GetRoomCandidateKeysAsync(room, [member.Id], TestContext.Current.CancellationToken)).Response;
        listed.Should().ContainSingle().Which.PublicKey.Should().Be(firstKey.PublicKey);
        await _filesClient.Authenticate(member);
        await _privacyRoomApi.ReplaceKeyAsync(
            new EncryptionKeyRequestDto(Guid.Empty, "race-new-pk-" + Guid.NewGuid().ToString("N"), "race-new-prv"),
            TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(Owner);

        await InviteToRoom(room, member, FileShare.Read);

        (await Accesses(room)).Should().ContainKey(member.Id);
        var relisted = (await _privacyRoomApi.GetRoomCandidateKeysAsync(room, [member.Id], TestContext.Current.CancellationToken)).Response;
        relisted.Should().ContainSingle().Which.PublicKey.Should().NotBe(firstKey.PublicKey);
    }

    /// <summary>One request that names several accounts: what it does is not fixed, what must hold either way is.</summary>
    private async Task<int> SendBatch(int roomId, params (Guid Id, FileShare Access)[] entries)
    {
        return await StatusOf(() => _roomsApi.SetRoomSecurityWithHttpInfoAsync(roomId, Invitations(entries), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ABatchWithAKeyedUserAndOneWithoutAKey_NeverMakesTheKeylessOneAMember()
    {
        var keyed = await KeyedMember(EmployeeType.User);
        var keyless = await KeylessMember(EmployeeType.User);
        var room = await OwnerRoom();

        var status = await SendBatch(room, (keyed.Id, FileShare.Read), (keyless.Id, FileShare.Read));

        status.Should().BeLessThan(500);
        var members = await MemberIds(room);
        members.Should().NotContain(keyless.Id);
        members.Should().OnlyHaveUniqueItems();
        (await ExactlyOne(room, Owner.Id)).Should().BeTrue("the owner stays");
    }

    private async Task<bool> ExactlyOne(int roomId, Guid id) => (await MemberIds(roomId)).Count(m => m == id) == 1;

    [Fact]
    public async Task ABatchWithAKeyedUserAndAGuest_NeverMakesTheGuestAMember()
    {
        var keyed = await KeyedMember(EmployeeType.User);
        var guest = await InviteGuest();
        var room = await OwnerRoom();

        var status = await SendBatch(room, (keyed.Id, FileShare.Read), (guest.Id, FileShare.Read));

        status.Should().BeLessThan(500);
        (await MemberIds(room)).Should().NotContain(guest.Id);
    }

    [Fact]
    public async Task ABatchWithAKeyedUserAndAnIdNobodyHolds_LeavesNobodyElseInTheRoom()
    {
        var keyed = await KeyedMember(EmployeeType.User);
        var unknown = Guid.NewGuid();
        var room = await OwnerRoom();

        var status = await SendBatch(room, (keyed.Id, FileShare.Read), (unknown, FileShare.Read));

        status.Should().BeLessThan(500);
        var members = await MemberIds(room);
        members.Should().NotContain(unknown);
        members.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task ABatchNamingTheSameUserTwice_LeavesOneMembershipWithTheLastRole()
    {
        var keyed = await KeyedMember(EmployeeType.User);
        var room = await OwnerRoom();

        var status = await SendBatch(room, (keyed.Id, FileShare.Read), (keyed.Id, FileShare.ContentCreator));

        status.Should().BeLessThan(500);
        (await ExactlyOne(room, keyed.Id)).Should().BeTrue();
        (await Accesses(room))[keyed.Id].Should().Be(FileShare.ContentCreator);
    }

    [Fact]
    public async Task SeparateRequests_AreIndependent_AndARetryAfterTheCauseIsRemovedWorks()
    {
        var first = await KeyedMember(EmployeeType.User);
        var keyless = await KeylessMember(EmployeeType.User);
        var second = await KeyedMember(EmployeeType.User);
        var room = await OwnerRoom();

        (await InviteStatus(room, first.Id, FileShare.Read)).Should().Be(200);
        (await InviteStatus(room, keyless.Id, FileShare.Read)).Should().Be(403);
        (await InviteStatus(room, second.Id, FileShare.Read)).Should().Be(200);

        (await MemberIds(room)).Should().BeEquivalentTo([Owner.Id, first.Id, second.Id]);

        await _filesClient.Authenticate(keyless);
        await SetFakeKeys(publicKeyPrefix: "retry");
        await _filesClient.Authenticate(Owner);

        (await InviteStatus(room, keyless.Id, FileShare.Read)).Should().Be(200);
        (await Accesses(room))[keyless.Id].Should().Be(FileShare.Read);
    }

    [Fact]
    public async Task ADeactivatedAndADeletedUser_AreNotInvited()
    {
        var deactivated = await KeyedMember(EmployeeType.User);
        var deleted = await KeyedMember(EmployeeType.User);
        var room = await OwnerRoom();
        var before = await MemberIds(room);

        await TerminateUser(deactivated);
        await TerminateUser(deleted);
        await _peopleClient.Authenticate(Owner);
        await _profilesApi.DeleteMemberAsync(deleted.Id.ToString(), TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(Owner);

        (await InviteStatus(room, deactivated.Id, FileShare.Read)).Should().BeLessThan(500);
        (await InviteStatus(room, deleted.Id, FileShare.Read)).Should().BeLessThan(500);

        (await MemberIds(room)).Should().BeEquivalentTo(before);
    }

    /// <summary>
    /// Inviting the owner's own id must not add a second record of the owner to the member list. No bug number is
    /// known for it yet.
    /// </summary>
    [Fact]
    [Trait("Category", "Bug")]
    public async Task InvitingTheOwnersOwnId_DoesNotListTheOwnerTwice()
    {
        var other = await KeyedMember(EmployeeType.User);
        var room = await OwnerRoom();
        await InviteToRoom(room, other, FileShare.Read);
        (await MemberIds(room)).Should().OnlyHaveUniqueItems("the control: an ordinary invitation lists the member once");

        var status = await InviteStatus(room, Owner.Id, FileShare.Read);

        status.Should().BeLessThan(500);
        (await RoomOwnerId(room)).Should().Be(Owner.Id);
        (await MemberIds(room)).Should().OnlyHaveUniqueItems("the owner is listed once");
    }

    private async Task<Guid> RoomOwnerId(int roomId) =>
        (await _roomsApi.GetRoomInfoAsync(roomId, TestContext.Current.CancellationToken)).Response.CreatedBy.Id;
}
