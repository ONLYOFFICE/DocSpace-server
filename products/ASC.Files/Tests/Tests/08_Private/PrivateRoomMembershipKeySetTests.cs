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
/// How the key set of a private room (<c>getUserKeysForRoom</c>) follows the membership and the members' own keys,
/// read back after every change: one entry per key of each member, and an id that is no private room is refused
/// with the status of its kind.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomMembershipKeySetTests(AspireAppFixture fixture) : PrivateRoomMembersTestBase(fixture)
{
    private async Task<List<string>> PublicKeysOf(int roomId, Guid userId)
    {
        var keys = (await _privacyRoomApi.GetUserKeysForRoomAsync(roomId, TestContext.Current.CancellationToken)).Response;

        return [.. keys.Where(k => k.UserId == userId).Select(k => k.PublicKey)];
    }

    /// <summary>The public keys the account holds, read as that account; the client is the portal owner again afterwards.</summary>
    private async Task<List<string>> OwnPublicKeys(User member)
    {
        await _filesClient.Authenticate(member);
        var keys = (await _privacyRoomApi.GetUserKeysAsync(TestContext.Current.CancellationToken)).Response;
        await _filesClient.Authenticate(Owner);

        return [.. keys.Select(k => k.PublicKey)];
    }

    [Fact]
    public async Task InvitingTheSameMemberTwice_LeavesASingleEntryInTheKeySet()
    {
        var member = await KeyedMember(EmployeeType.User);
        var room = await OwnerRoom();

        await InviteToRoom(room, member, FileShare.Read);
        await InviteToRoom(room, member, FileShare.Read);

        (await RoomKeyHolders(room)).Should().BeEquivalentTo([Owner.Id, member.Id]);
        (await Accesses(room))[member.Id].Should().Be(FileShare.Read);

        // The member reads the same set, not a doubled one.
        await _filesClient.Authenticate(member);
        (await RoomKeyHolders(room)).Should().BeEquivalentTo([Owner.Id, member.Id]);
    }

    [Fact]
    public async Task ChangingAMembersRole_KeepsTheirAccessAndASingleKeyEntry()
    {
        var member = await KeyedMember(EmployeeType.User);
        var room = await OwnerRoom();
        await InviteToRoom(room, member, FileShare.Read);

        foreach (var access in new[] { FileShare.ContentCreator, FileShare.Editing, FileShare.Read })
        {
            await InviteToRoom(room, member, access);

            (await Accesses(room))[member.Id].Should().Be(access);
            (await RoomKeyHolders(room)).Should().BeEquivalentTo([Owner.Id, member.Id], $"as {access}");

            await _filesClient.Authenticate(member);
            (await KeySetStatus(room)).Should().Be(200, $"the member as {access}");
            await _filesClient.Authenticate(Owner);
        }
    }

    [Fact]
    public async Task ARemovedMember_IsDeniedAndDropped_InvitingThemAgainRestoresExactlyOneEntry()
    {
        var member = await KeyedMember(EmployeeType.User);
        var storedKeys = await OwnPublicKeys(member);
        var room = await OwnerRoom();
        await InviteToRoom(room, member, FileShare.Editing);
        await _filesClient.Authenticate(member);
        (await KeySetStatus(room)).Should().Be(200);

        await _filesClient.Authenticate(Owner);
        await InviteToRoom(room, member, FileShare.None);

        (await Accesses(room)).Should().NotContainKey(member.Id);
        (await RoomKeyHolders(room)).Should().Equal(Owner.Id);
        await _filesClient.Authenticate(member);
        (await KeySetStatus(room)).Should().Be(403);

        await _filesClient.Authenticate(Owner);
        await InviteToRoom(room, member, FileShare.Read);

        await _filesClient.Authenticate(member);
        (await KeySetStatus(room)).Should().Be(200);
        (await PublicKeysOf(room, member.Id)).Should().Equal(storedKeys);
        await _filesClient.Authenticate(Owner);
        (await RoomKeyHolders(room)).Should().BeEquivalentTo([Owner.Id, member.Id]);
    }

    [Fact]
    public async Task AMemberWhoDeletesTheirKey_LosesTheKeySetUntilTheyCreateANewOne()
    {
        var member = await KeyedMember(EmployeeType.User);
        var room = await OwnerRoom();
        await InviteToRoom(room, member, FileShare.Read);

        await _filesClient.Authenticate(member);
        (await RoomKeyHolders(room)).Should().BeEquivalentTo([Owner.Id, member.Id]);
        await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);

        (await KeySetStatus(room)).Should().Be(403);
        await _filesClient.Authenticate(Owner);
        (await RoomKeyHolders(room)).Should().Equal(Owner.Id);
        (await Accesses(room))[member.Id].Should().Be(FileShare.Read, "only the key material is gone, not the membership");

        await _filesClient.Authenticate(member);
        var created = await SetFakeKeys(publicKeyPrefix: "member-new");

        (await KeySetStatus(room)).Should().Be(200);
        (await PublicKeysOf(room, member.Id)).Should().Equal(created.PublicKey);
        await _filesClient.Authenticate(Owner);
        (await PublicKeysOf(room, member.Id)).Should().Equal(created.PublicKey);
    }

    [Fact]
    public async Task DeletingTheKey_DropsTheMemberFromEveryPrivateRoomTheyBelongTo()
    {
        var member = await KeyedMember(EmployeeType.User);
        var roomA = await OwnerRoom();
        var roomB = await OwnerRoom();
        await InviteToRoom(roomA, member, FileShare.Read);
        await InviteToRoom(roomB, member, FileShare.Read);
        (await RoomKeyHolders(roomA)).Should().BeEquivalentTo([Owner.Id, member.Id]);
        (await RoomKeyHolders(roomB)).Should().BeEquivalentTo([Owner.Id, member.Id]);

        await _filesClient.Authenticate(member);
        await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);

        (await KeySetStatus(roomA)).Should().Be(403);
        (await KeySetStatus(roomB)).Should().Be(403);

        await _filesClient.Authenticate(Owner);
        (await RoomKeyHolders(roomA)).Should().Equal(Owner.Id);
        (await RoomKeyHolders(roomB)).Should().Equal(Owner.Id);
    }

    [Fact]
    public async Task EachRoomsKeySet_ListsOnlyItsOwnMembers()
    {
        var first = await KeyedMember(EmployeeType.User);
        var second = await KeyedMember(EmployeeType.User);
        var roomA = await OwnerRoom();
        var roomB = await OwnerRoom();
        await InviteToRoom(roomA, first, FileShare.Read);
        await InviteToRoom(roomB, second, FileShare.Read);

        (await RoomKeyHolders(roomA)).Should().BeEquivalentTo([Owner.Id, first.Id]);
        (await RoomKeyHolders(roomB)).Should().BeEquivalentTo([Owner.Id, second.Id]);
    }

    [Fact]
    public async Task AMemberOfOnePrivateRoom_CannotReadTheKeySetOfAnother()
    {
        var first = await KeyedMember(EmployeeType.User);
        var second = await KeyedMember(EmployeeType.User);
        var roomA = await OwnerRoom();
        var roomB = await OwnerRoom();
        await InviteToRoom(roomA, first, FileShare.Read);
        await InviteToRoom(roomB, second, FileShare.Read);

        await _filesClient.Authenticate(first);
        (await KeySetStatus(roomA)).Should().Be(200, "the control: their own room");
        (await KeySetStatus(roomB)).Should().Be(403);

        await _filesClient.Authenticate(second);
        (await KeySetStatus(roomB)).Should().Be(200, "the control: their own room");
        (await KeySetStatus(roomA)).Should().Be(403);
    }

    [Theory]
    [InlineData(EmployeeType.RoomAdmin)]
    [InlineData(EmployeeType.Guest)]
    public async Task AnAccountWhoIsNotAMember_IsDenied_AndTheKeySetStaysUnchanged(EmployeeType type)
    {
        var room = await OwnerRoom();
        var outsider = await InviteMember(type);

        await _filesClient.Authenticate(outsider);
        (await KeySetStatus(room)).Should().Be(403);

        await _filesClient.Authenticate(Owner);
        (await RoomKeyHolders(room)).Should().Equal(Owner.Id);
    }

    [Fact]
    public async Task AMemberOfAnArchivedPrivateRoom_StillReadsItsKeySet()
    {
        var member = await KeyedMember(EmployeeType.User);
        var room = await OwnerRoom();
        await InviteToRoom(room, member, FileShare.Read);

        await ArchiveRoom(room);

        await _filesClient.Authenticate(member);
        (await RoomKeyHolders(room)).Should().BeEquivalentTo([Owner.Id, member.Id]);
    }

    [Fact]
    public async Task AFolderInsideAPrivateRoom_IsRejectedAsNoPrivateRoom()
    {
        var room = await OwnerRoom();
        var subfolder = await CreateSubfolder(room, "Autotest sub " + Guid.NewGuid().ToString("N")[..6]);

        (await KeySetStatus(subfolder.Id)).Should().Be(400);
    }

    [Fact]
    public async Task AFileId_IsReportedAsMissing()
    {
        var room = await OwnerRoom();
        var file = await UploadBytes(room);

        (await KeySetStatus(file.Id)).Should().Be(404);
    }

    [Fact]
    public async Task TheCallersMyDocumentsFolder_IsRejectedAsNoPrivateRoom()
    {
        await _filesClient.Authenticate(Owner);

        (await KeySetStatus(await GetUserFolderIdAsync(Owner))).Should().Be(400);
    }
}
