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



namespace ASC.Files.Tests.Tests._08_Privacy.RecoveryKey;

/// <summary>
/// The routes under <c>privacyroom/recoveryKey/users/{userId}</c> serve a recovery administrator, a member of the room
/// or not, and answer 403 to anybody else. They answer 404 while the app is off, without an active recovery key and for
/// a user who is no active account; with a room, 404 for an unknown room, 400 for one that is not private, and 403 for
/// one the user cannot read. Nothing else of the room opens to a recovery administrator.
/// </summary>
[Trait("Category", "Security")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryAccessTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task AListedAdministratorAndTheOwner_OutsideTheRoom_AreServed()
    {
        var (roomId, _, member, _) = await RoomOfAnother();
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(Owner);
        (await SetAdmins(admin.Id)).Status.Should().Be(200);

        foreach (var caller in new[] { Owner, admin })
        {
            await _filesClient.Authenticate(caller);
            (await Files(member.Id, roomId)).Should().Be(200);
            (await Rooms(member.Id)).Should().Be(200);
            (await Keys(member.Id)).Should().Be(200);
        }
    }

    [Fact]
    public async Task ADocSpaceAdminOutsideTheList_Is403()
    {
        var (roomId, _, member, fileId) = await RoomOfAnother();
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);

        await _filesClient.Authenticate(admin);
        (await RoomRoutes(member.Id, roomId, fileId)).Should().Equal(403, 403, 403);
        (await Rooms(member.Id)).Should().Be(403);
        (await Keys(member.Id)).Should().Be(403);
    }

    [Fact]
    public async Task TheRoomOwner_AMember_AndAGuest_Are403_AndAnonymous401()
    {
        var (roomId, roomOwner, member, fileId) = await RoomOfAnother();
        var guest = await InviteGuest();

        foreach (var caller in new[] { roomOwner, member, guest })
        {
            await _filesClient.Authenticate(caller);
            (await RoomRoutes(member.Id, roomId, fileId)).Should().Equal(403, 403, 403);
        }

        await _filesClient.Authenticate(null);
        (await RoomRoutes(member.Id, roomId, fileId)).Should().Equal(401, 401, 401);
    }

    [Fact]
    public async Task NoKey_AppOff_AnUnknownOrDisabledUser_Are404()
    {
        var (roomId, _, member, _) = await RoomOfAnother(withRecoveryKey: false);

        await _filesClient.Authenticate(Owner);
        (await Files(member.Id, roomId)).Should().Be(404, "the portal has no recovery key");

        await CreateRecoveryKeyAsOwner();
        (await Files(member.Id, roomId)).Should().Be(200);
        (await Files(Guid.NewGuid(), roomId)).Should().Be(404);

        await SetApp(false);
        try
        {
            (await Files(member.Id, roomId)).Should().Be(404, "the app is off");
        }
        finally
        {
            await SetApp(true);
        }

        await _peopleClient.Authenticate(Owner);
        await _userStatusApi.UpdateUserStatusAsync(EmployeeStatus.Terminated, new UpdateMembersRequestDto([member.Id], resendAll: false), TestContext.Current.CancellationToken);
        (await Files(member.Id, roomId)).Should().Be(404, "the account is disabled");
    }

    [Fact]
    public async Task AnUnknownRoom_APlainRoom_AndARoomTheUserDoesNotRead_Are404_400_403()
    {
        var (roomId, _, member, fileId) = await RoomOfAnother();
        var outsider = await InviteWithKeys(EmployeeType.User);
        await _filesClient.Authenticate(Owner);
        var plainRoomId = (await _roomsApi.CreateRoomAsync(new CreateRoomRequestDto("Autotest plain room", roomType: RoomType.CustomRoom), TestContext.Current.CancellationToken)).Response.Id;

        (await Files(member.Id, int.MaxValue)).Should().Be(404);
        (await Files(member.Id, plainRoomId)).Should().Be(400);
        (await RoomRoutes(outsider.Id, roomId, fileId)).Should().Equal(403, 403, 403);
    }

    [Fact]
    public async Task AnAdministrator_RecoversTheirOwnAccess_AndIsNamedTwiceInTheRecord()
    {
        const int accessRestored = 5180;
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(admin);
        var adminKeyId = (await SetFakeKeys(Guid.NewGuid(), "admin")).Id;
        await _filesClient.Authenticate(scene.RoomOwner);
        await InviteToRoom(scene.RoomId, admin, FileShare.RoomManager);
        await _filesClient.Authenticate(Owner);
        (await SetAdmins(admin.Id)).Status.Should().Be(200);

        await _filesClient.Authenticate(admin);
        (await RecoveryRooms(admin.Id)).Rooms.Should().Equal(new RecoveryRoomRow(scene.RoomId, scene.Title, 1, 1));
        (await RecoveryWraps(admin.Id, scene.RoomId, fileId)).Wraps.Should().ContainSingle();
        (await RecoveryWrite(admin.Id, scene.RoomId, (fileId, adminKeyId, "restored"))).Items.Should().Equal((fileId, null));

        (await OwnFileKeyPairs(fileId)).Should().Equal((adminKeyId, "restored"));
        var row = (await AuditRows(accessRestored)).Should().ContainSingle().Subject;
        row.UserId.Should().Be(admin.Id);
        row.Target.Should().Contain(admin.Id.ToString());
    }

    [Fact]
    public async Task NothingElseOpens_ToARecoveryAdministratorOutsideTheRoom()
    {
        var (roomId, _, _, fileId) = await RoomOfAnother();
        var (listed, unlisted) = (await InviteMember(EmployeeType.DocSpaceAdmin), await InviteMember(EmployeeType.DocSpaceAdmin));
        await _filesClient.Authenticate(Owner);
        (await SetAdmins(listed.Id)).Status.Should().Be(200);

        var asListed = await Probe(listed, roomId, fileId);

        asListed.Should().Equal(await Probe(unlisted, roomId, fileId));
        asListed.Should().NotContain(200);
    }

    /// <summary>
    /// A private room of a room admin with one encrypted file and a keyed member, and the portal's recovery key unless
    /// asked otherwise. The portal owner is no member.
    /// </summary>
    private async Task<(int RoomId, User RoomOwner, User Member, int FileId)> RoomOfAnother(bool withRecoveryKey = true)
    {
        var member = await InviteWithKeys(EmployeeType.User);
        var roomOwner = await InviteWithKeys(EmployeeType.RoomAdmin);
        var roomId = (await CreatePrivateRoom("Autotest Recovery " + Guid.NewGuid().ToString("N")[..6], RoomType.CustomRoom)).Id;
        await InviteToRoom(roomId, member, FileShare.ContentCreator);
        var fileId = await UploadEncryptedFile(roomId, "to-recover.docx");

        if (withRecoveryKey)
        {
            await CreateRecoveryKeyAsOwner();
        }

        return (roomId, roomOwner, member, fileId);
    }

    /// <summary>The statuses of reading the room, its file, the keys of its members and the file keys of the file.</summary>
    private async Task<int[]> Probe(User caller, int roomId, int fileId)
    {
        await _filesClient.Authenticate(caller);

        return
        [
            await StatusOf(() => _roomsApi.GetRoomInfoAsync(roomId, TestContext.Current.CancellationToken)),
            await StatusOf(() => _filesApi.GetFileInfoAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)),
            await StatusOf(() => _privacyRoomApi.GetUserKeysForRoomAsync(roomId, TestContext.Current.CancellationToken)),
            await StatusOf(() => _filesApi.GetEncryptionInfoAsync(fileId, TestContext.Current.CancellationToken))
        ];
    }

    private static async Task<int> StatusOf(Func<Task> call)
    {
        try
        {
            await call();

            return 200;
        }
        catch (ApiException exception)
        {
            return exception.ErrorCode;
        }
    }

    /// <summary>The statuses of the three routes of a user's room: the files to recover, their wraps and the write.</summary>
    private async Task<int[]> RoomRoutes(Guid userId, int roomId, int fileId) =>
    [
        await Files(userId, roomId),
        (await RecoveryWraps(userId, roomId, fileId)).Status,
        (await RecoveryWrite(userId, roomId, (fileId, Guid.NewGuid(), "restored"))).Status
    ];

    // The recovery routes are not in the pinned SDK yet.
    private Task<int> Files(Guid userId, int roomId) => Route($"users/{userId}/rooms/{roomId}/files");

    private Task<int> Rooms(Guid userId) => Route($"users/{userId}/rooms");

    private Task<int> Keys(Guid userId) => Route($"users/{userId}/keys");

    private async Task<int> Route(string path)
    {
        using var response = await new RawApiClient(_filesClient).GetAsync($"api/2.0/privacyroom/recoveryKey/{path}", TestContext.Current.CancellationToken);

        return (int)response.StatusCode;
    }
}
