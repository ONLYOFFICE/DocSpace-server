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
/// <c>GET /api/2.0/files/file/{fileId}/publickeys</c> (<c>getEncryptionAccess</c>): the keys a client needs to wrap a file
/// key for every account that may open the file. One entry per key of each member of the file's private room, only the
/// caller's own entries carry <c>privateKeyEnc</c>; a caller outside the room gets 403, and so does an anonymous one
/// without a link session (the call is open without signing in for the visitors of a link), a missing file 404, a file
/// outside a private room 415. The set is a live view of the members' key rows, like
/// <c>GET /privacyroom/{roomId}/access</c>.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomPublicKeysTests(AspireAppFixture fixture) : PrivateRoomContentTestBase(fixture)
{
    public static TheoryData<EmployeeType> NonMemberTypes =>
    [
        EmployeeType.DocSpaceAdmin, EmployeeType.RoomAdmin, EmployeeType.Guest
    ];

    private async Task<List<EncryptionKeyDto>> PublicKeys(int fileId)
    {
        return (await _sharingApi.GetEncryptionAccessAsync(fileId, TestContext.Current.CancellationToken)).Response;
    }

    private async Task<ApiException> PublicKeysRefused(int fileId)
    {
        return await Assert.ThrowsAsync<ApiException>(async () => await PublicKeys(fileId));
    }

    [Fact]
    public async Task Owner_ReadsEveryMemberAndOnlyTheirOwnPrivateHalf()
    {
        var (m1, m1Key) = await KeyedMemberWithKey(EmployeeType.User);
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId);
        await InviteToRoom(roomId, m1, FileShare.Read);

        var entries = await PublicKeys(file.Id);

        entries.Select(e => e.UserId).Should().BeEquivalentTo([Owner.Id, m1.Id]);
        entries.Single(e => e.UserId == m1.Id).PublicKey.Should().Be(m1Key.PublicKey);
        // Positive control first: the owner's own entry carries the private half.
        entries.Single(e => e.UserId == Owner.Id).PrivateKeyEnc.Should().NotBeNullOrEmpty();
        entries.Single(e => e.UserId == m1.Id).PrivateKeyEnc.Should().BeNullOrEmpty();

        // The same set the room-level endpoint reports.
        var room = (await _privacyRoomApi.GetUserKeysForRoomAsync(roomId, TestContext.Current.CancellationToken)).Response;
        entries.Select(e => $"{e.UserId}:{e.PublicKey}").Should().BeEquivalentTo(room.Select(k => $"{k.UserId}:{k.PublicKey}"));
    }

    [Fact]
    public async Task ReadMember_GetsTheirOwnPrivateHalfAndNotTheOwners()
    {
        var (m1, m1Key) = await KeyedMemberWithKey(EmployeeType.User);
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId);
        await InviteToRoom(roomId, m1, FileShare.Read);
        await _filesClient.Authenticate(m1);

        var entries = await PublicKeys(file.Id);

        entries.Single(e => e.UserId == m1.Id).PrivateKeyEnc.Should().Be(m1Key.PrivateKeyEnc);
        var ownerEntry = entries.Should().ContainSingle(e => e.UserId == Owner.Id).Subject;
        ownerEntry.PublicKey.Should().NotBeNullOrEmpty();
        ownerEntry.PrivateKeyEnc.Should().BeNullOrEmpty();
    }

    [Fact]
    public async Task UserWhoIsNotAMember_Gets403()
    {
        var (m1, m1Key) = await KeyedMemberWithKey(EmployeeType.User);
        var outsider = await KeyedMember(EmployeeType.User);
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId);
        await InviteToRoom(roomId, m1, FileShare.Read);

        // Positive control: a member reads the same file.
        await _filesClient.Authenticate(m1);
        (await PublicKeys(file.Id)).Should().NotBeEmpty();

        await _filesClient.Authenticate(outsider);
        var exception = await PublicKeysRefused(file.Id);

        exception.ErrorCode.Should().Be(403);
        exception.ErrorContent!.ToString().Should().NotContain(m1Key.PublicKey);
    }

    [Fact]
    public async Task MemberOfAnotherPrivateRoom_Gets403()
    {
        var (m1, m1Key) = await KeyedMemberWithKey(EmployeeType.User);
        var m3 = await KeyedMember(EmployeeType.User);
        var roomA = await OwnerRoom();
        var roomB = await OwnerRoom();
        var fileA = await UploadBytes(roomA);
        await InviteToRoom(roomA, m1, FileShare.Read);
        await InviteToRoom(roomB, m3, FileShare.Read);

        await _filesClient.Authenticate(m1);
        (await PublicKeys(fileA.Id)).Should().NotBeEmpty();

        await _filesClient.Authenticate(m3);
        var exception = await PublicKeysRefused(fileA.Id);

        exception.ErrorCode.Should().Be(403);
        exception.ErrorContent!.ToString().Should().NotContain(m1Key.PublicKey);
    }

    [Theory]
    [MemberData(nameof(NonMemberTypes))]
    public async Task AccountWhoIsNotAMemberOfTheRoom_Gets403(EmployeeType type)
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId);
        var outsider = await KeylessMember(type);

        await _filesClient.Authenticate(outsider);
        var exception = await PublicKeysRefused(file.Id);

        exception.ErrorCode.Should().Be(403);

        // Positive control: the room owner reads the same file.
        await _filesClient.Authenticate(Owner);
        (await PublicKeys(file.Id)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task Anonymous_WithoutALinkSession_Gets403()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId);
        (await PublicKeys(file.Id)).Should().NotBeEmpty();

        await _filesClient.Authenticate(null);
        var exception = await PublicKeysRefused(file.Id);

        exception.ErrorCode.Should().Be(403);
    }

    [Fact]
    public async Task NonExistentFile_Is404()
    {
        await _filesClient.Authenticate(Owner);

        var exception = await PublicKeysRefused(999999999);

        exception.ErrorCode.Should().Be(404);
    }

    [Fact]
    public async Task FileOfAnArchivedPrivateRoom_StillAnswers()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId);
        await ArchiveRoom(roomId);

        var entries = await PublicKeys(file.Id);

        entries.Select(e => e.UserId).Should().BeEquivalentTo([Owner.Id]);
    }

    [Fact]
    public async Task FollowsMembership_ARemovedMemberDropsOutAndReturnsWhenInvitedAgain()
    {
        var m1 = await KeyedMember(EmployeeType.User);
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId);

        async Task<List<Guid>> Holders() => [.. (await PublicKeys(file.Id)).Select(e => e.UserId)];

        await InviteToRoom(roomId, m1, FileShare.Read);
        (await Holders()).Should().Contain(m1.Id);

        await InviteToRoom(roomId, m1, FileShare.None);
        (await Holders()).Should().NotContain(m1.Id);

        // The removed member is refused outright.
        await _filesClient.Authenticate(m1);
        (await PublicKeysRefused(file.Id)).ErrorCode.Should().Be(403);
        await _filesClient.Authenticate(Owner);

        await InviteToRoom(roomId, m1, FileShare.Read);
        (await Holders()).Count(id => id == m1.Id).Should().Be(1);
    }

    [Fact]
    public async Task FollowsTheMembersOwnKeys_DeletedKeysDropOutReplacedKeysAreUpdated()
    {
        var m1 = await KeyedMember(EmployeeType.User);
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId);
        await InviteToRoom(roomId, m1, FileShare.Read);

        var rotated = $"member-pk-rot-{Guid.NewGuid():N}";
        await _filesClient.Authenticate(m1);
        await _privacyRoomApi.ReplaceKeyAsync(new EncryptionKeyRequestDto(publicKey: rotated, privateKeyEnc: "prv-rot"), TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(Owner);

        (await PublicKeys(file.Id)).Where(e => e.UserId == m1.Id).Select(e => e.PublicKey).Should().Equal(rotated);

        await _filesClient.Authenticate(m1);
        await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(Owner);

        var entries = await PublicKeys(file.Id);

        entries.Where(e => e.UserId == m1.Id).Should().BeEmpty();
        entries.Should().ContainSingle();
    }

    [Fact]
    public async Task FileOutsideAPrivateRoom_IsRejectedAsAnUnsupportedRequest()
    {
        // The SDK says "a file kept anywhere else carries no keys and is rejected as an unsupported request";
        // it does not name the status code, so 415 is the observed value.
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest plain " + Guid.NewGuid().ToString("N")[..6]);
        var file = await CreateFile("plain.docx", room.Id);

        var exception = await PublicKeysRefused(file.Id);

        exception.ErrorCode.Should().Be(415);
    }

    [Fact]
    public async Task AGroupRecordFromBeforeTheRule_ListsNoMemberOfTheGroup()
    {
        // A group can no longer be invited, so its record is planted the way an older release stored it. A member of the
        // room is listed beside it, so the absence below is the group's and not an empty answer.
        var (direct, _) = await KeyedMemberWithKey(EmployeeType.User);
        var (inGroup, _) = await KeyedMemberWithKey(EmployeeType.User);
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId);
        await InviteToRoom(roomId, direct, FileShare.Read);

        await _peopleClient.Authenticate(Owner);
        var group = (await _groupApi.AddGroupAsync(
            new GroupRequestDto(groupManager: Owner.Id, groupName: Guid.NewGuid().ToString("N")[..10], members: [inGroup.Id]),
            TestContext.Current.CancellationToken)).Response;

        await using (var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken))
        await using (var command = connection.CreateCommand())
        {
            command.CommandText =
                "INSERT INTO files_security (tenant_id, entry_id, internal_entry_id, entry_type, subject, subject_type, owner, security, timestamp) " +
                "VALUES (@tenant, @room, @internal, 1, @group, 2, @owner, 2, UTC_TIMESTAMP());";
            command.Parameters.AddWithValue("@tenant", TenantId);
            command.Parameters.AddWithValue("@room", roomId.ToString(CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("@internal", roomId);
            command.Parameters.AddWithValue("@group", group.Id.ToString());
            command.Parameters.AddWithValue("@owner", Owner.Id.ToString());
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        await _filesClient.Authenticate(Owner);
        var userIds = (await PublicKeys(file.Id)).Select(e => e.UserId).ToList();

        userIds.Should().Contain(direct.Id);
        userIds.Should().NotContain(inGroup.Id);
    }
}
