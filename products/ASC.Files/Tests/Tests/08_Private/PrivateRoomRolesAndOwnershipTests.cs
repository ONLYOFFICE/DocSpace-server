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
/// Who may create a private room (the global role crossed with the state of the account key), who may hand it to
/// another member, what a change of role does to the rights of an unchanged session, and that a key is not a right.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomRolesAndOwnershipTests(AspireAppFixture fixture) : PrivateRoomMembersTestBase(fixture)
{
    private async Task<T> As<T>(User user, Func<Task<T>> read)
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

    private async Task<List<int>> PrivateRoomIds()
    {
        var rooms = (await _roomsApi.GetRoomsFolderAsync(searchArea: SearchArea.PrivateRooms, cancellationToken: TestContext.Current.CancellationToken)).Response;

        return [.. rooms.Folders.OfType<FolderDto>().Select(f => f.Id).Order()];
    }

    /// <summary>Tries to create a private Custom room as the current caller; returns the answer's status and the id when it was created.</summary>
    private async Task<(int Status, int? RoomId)> TryCreatePrivate(string title)
    {
        try
        {
            var created = await _roomsApi.CreateRoomWithHttpInfoAsync(
                new CreateRoomRequestDto(title, roomType: RoomType.CustomRoom, @private: true), TestContext.Current.CancellationToken);

            return ((int)created.StatusCode, created.Data.Response.Id);
        }
        catch (ApiException exception)
        {
            return (exception.ErrorCode, null);
        }
    }

    [Theory]
    [InlineData(EmployeeType.DocSpaceAdmin, true)]
    [InlineData(EmployeeType.RoomAdmin, true)]
    [InlineData(EmployeeType.User, false)]
    [InlineData(EmployeeType.Guest, false)]
    public async Task WhoMayCreateAPrivateRoom_TheGlobalRoleCrossedWithTheStateOfTheAccountKey(EmployeeType type, bool roleMayCreate)
    {
        var account = await InviteMember(type);
        await _filesClient.Authenticate(account);
        var before = await PrivateRoomIds();

        // No key yet: refused whatever the role.
        (await TryCreatePrivate("Roles none")).Status.Should().Be(403);
        (await PrivateRoomIds()).Should().Equal(before, "a refused request left a room behind");

        if (type == EmployeeType.Guest)
        {
            return;
        }

        await SetFakeKeys(publicKeyPrefix: "creator");
        var (status, roomId) = await TryCreatePrivate("Roles has");

        if (roleMayCreate)
        {
            status.Should().Be(200);
            var info = (await _roomsApi.GetRoomInfoAsync(roomId!.Value, TestContext.Current.CancellationToken)).Response;
            info.Private.Should().BeTrue();
            info.RoomType.Should().Be(RoomType.CustomRoom);
            info.CreatedBy.Id.Should().Be(account.Id);
            (await PrivateRoomIds()).Should().Contain(roomId.Value, "listed for its creator");
        }
        else
        {
            status.Should().Be(403, "this role cannot create any room");
            (await PrivateRoomIds()).Should().Equal(before);
        }

        // The key is deleted: refused again, and nothing is left behind.
        await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);
        var existing = await PrivateRoomIds();

        (await TryCreatePrivate("Roles deleted")).Status.Should().Be(403);
        (await PrivateRoomIds()).Should().Equal(existing);
    }

    [Fact]
    public async Task AnAnonymousCaller_CannotCreateAPrivateRoom()
    {
        await _filesClient.Authenticate(null);

        (await TryCreatePrivate("Roles anonymous")).Status.Should().Be(401);
    }

    public static TheoryData<EmployeeType, FileShare> NonOwnerRoles => new()
    {
        { EmployeeType.RoomAdmin, FileShare.RoomManager },
        { EmployeeType.RoomAdmin, FileShare.ContentCreator },
        { EmployeeType.RoomAdmin, FileShare.Read },
        { EmployeeType.User, FileShare.ContentCreator },
        { EmployeeType.User, FileShare.Editing },
        { EmployeeType.User, FileShare.Read }
    };

    [Theory]
    [MemberData(nameof(NonOwnerRoles))]
    public async Task OnlyTheOwnerHandsThePrivateRoomToAnotherMember(EmployeeType type, FileShare local)
    {
        var actor = await KeyedMember(type);
        var receiver = await KeyedMember(EmployeeType.RoomAdmin);
        var scene = await StagePrivate((actor, local), (receiver, FileShare.RoomManager));
        var before = await RoomCreatorId(scene.RoomId);

        var exception = await Assert.ThrowsAsync<ApiException>(() => As(actor, () => _sharingApi.ChangeFileOwnerAsync(
            new ChangeOwnerRequestDto(folderIds: [new(scene.RoomId)], userId: receiver.Id), TestContext.Current.CancellationToken)));

        exception.ErrorCode.Should().Be(403);
        (await RoomCreatorId(scene.RoomId)).Should().Be(before);
        (await RoomCreatorId(scene.RoomId)).Should().Be(Owner.Id);
    }

    /// <summary>The server rule is wider than the guide's table: a DocSpace admin who is a member may hand the room over, whatever their role in it.</summary>
    [Theory]
    [InlineData(FileShare.Read)]
    [InlineData(FileShare.ContentCreator)]
    public async Task ADocSpaceAdminWhoIsAMember_HandsThePrivateRoomToAnotherMember(FileShare local)
    {
        var actor = await KeyedMember(EmployeeType.DocSpaceAdmin);
        var receiver = await KeyedMember(EmployeeType.RoomAdmin);
        var scene = await StagePrivate((actor, local), (receiver, FileShare.RoomManager));

        await As(actor, () => _sharingApi.ChangeFileOwnerAsync(
            new ChangeOwnerRequestDto(folderIds: [new(scene.RoomId)], userId: receiver.Id), TestContext.Current.CancellationToken));

        (await RoomCreatorId(scene.RoomId)).Should().Be(receiver.Id);
    }

    [Fact]
    public async Task TheOwner_HandsThePrivateRoomToAMemberWhoHoldsTheKeys()
    {
        var receiver = await KeyedMember(EmployeeType.RoomAdmin);
        var scene = await StagePrivate((receiver, FileShare.RoomManager));

        await _sharingApi.ChangeFileOwnerAsync(
            new ChangeOwnerRequestDto(folderIds: [new(scene.RoomId)], userId: receiver.Id), TestContext.Current.CancellationToken);

        (await RoomCreatorId(scene.RoomId)).Should().Be(receiver.Id);
    }

    private async Task<Guid> RoomCreatorId(int roomId) =>
        (await _roomsApi.GetRoomInfoAsync(roomId, TestContext.Current.CancellationToken)).Response.CreatedBy.Id;

    /// <summary>What the caller may do in the room right now: add content, create a folder and invite somebody.</summary>
    private async Task<(bool Upload, bool Folder, bool Invite)> Can(int roomId, User candidate)
    {
        var upload = (await OpenSession(roomId, 20)).Status == 200;
        var folder = await StatusOf(() => _foldersApi.CreateFolderWithHttpInfoAsync(
            roomId, new CreateFolder("rc-" + Guid.NewGuid().ToString("N")[..6]), TestContext.Current.CancellationToken)) == 200;
        var invite = await InviteStatus(roomId, candidate.Id, FileShare.Read) == 200;

        if (invite)
        {
            await _filesClient.Authenticate(Owner);
            await InviteToRoom(roomId, candidate, FileShare.None);
        }

        return (upload, folder, invite);
    }

    [Fact]
    public async Task PromotingAndDemotingAMember_ChangesWhatTheirUnchangedSessionMayDo()
    {
        var member = await KeyedMember(EmployeeType.RoomAdmin);
        var candidate = await KeyedMember(EmployeeType.User);
        var room = await OwnerRoom();
        await InviteToRoom(room, member, FileShare.Read);

        async Task<(bool Upload, bool Folder, bool Invite)> CanAsMember()
        {
            var result = await As(member, () => Can(room, candidate));
            await _filesClient.Authenticate(Owner);

            return result;
        }

        (await CanAsMember()).Should().Be((false, false, false), "Read: nothing is allowed");

        await InviteToRoom(room, member, FileShare.ContentCreator);
        (await CanAsMember()).Should().Be((true, true, false), "ContentCreator: creates content, no invitations");

        await InviteToRoom(room, member, FileShare.RoomManager);
        (await CanAsMember()).Should().Be((true, true, true), "RoomManager: everything");

        await InviteToRoom(room, member, FileShare.Read);
        (await CanAsMember()).Should().Be((false, false, false), "demoted to Read: everything is taken away at once");

        await InviteToRoom(room, member, FileShare.ContentCreator);
        var before = await Accesses(room);
        await InviteToRoom(room, member, FileShare.ContentCreator);
        (await Accesses(room)).Should().BeEquivalentTo(before, "re-assigning the current role is harmless");
        (await CanAsMember()).Upload.Should().BeTrue();
    }

    [Fact]
    public async Task AKeyIsNotARight_AndTheLackOfOneIsNotTheLossOfTheRoom()
    {
        var creator = await KeyedMember(EmployeeType.User);
        var reader = await KeyedMember(EmployeeType.User);
        var scene = await StagePrivate((creator, FileShare.ContentCreator), (reader, FileShare.Read));
        var filesBefore = await FileIdsIn(scene.FolderId);
        var foldersBefore = await FolderIdsIn(scene.RoomId);
        (await As(reader, () => OwnFileKeys(scene.FileId))).Should().NotBeEmpty("the reader holds a file key and an account key");
        (await As(reader, () => OwnKeyCount())).Should().Be(1);

        await _filesClient.Authenticate(reader);
        var upload = await OpenSession(scene.RoomId, 512);
        var folder = await StatusOf(() => _foldersApi.CreateFolderWithHttpInfoAsync(
            scene.RoomId, new CreateFolder("key-is-not-a-right"), TestContext.Current.CancellationToken));
        var delete = await StatusOf(() => _filesOperationsApi.DeleteBatchItemsWithHttpInfoAsync(
            new DeleteBatchRequestDto(fileIds: [new(scene.FileId)], deleteAfter: false, immediately: true), TestContext.Current.CancellationToken));
        await _filesClient.Authenticate(Owner);

        upload.Status.Should().Be(403);
        folder.Should().Be(403);
        delete.Should().BeInRange(400, 499);
        (await UnfinishedOperations()).Should().BeEmpty();
        (await FileIdsIn(scene.FolderId)).Should().Equal(filesBefore);
        (await FolderIdsIn(scene.RoomId)).Should().Equal(foldersBefore);

        // A member whose account key is deleted keeps the room, the role and the file's stored key.
        var fileKeys = await As(creator, () => OwnFileKeys(scene.FileId));
        await As(creator, async () =>
        {
            await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);

            return 0;
        });
        (await As(creator, () => OwnKeyCount())).Should().Be(0);
        (await Accesses(scene.RoomId))[creator.Id].Should().Be(FileShare.ContentCreator);
        (await As(creator, () => OwnFileKeys(scene.FileId))).Should().Be(fileKeys);

        // After a new key the member simply continues.
        await _filesClient.Authenticate(creator);
        await SetFakeKeys(publicKeyPrefix: "new");
        var stored = await UploadBytes(scene.RoomId, MarkedBytes("KEY-IS-NOT-A-RIGHT"));
        await _filesClient.Authenticate(Owner);

        (await FileIdsIn(scene.RoomId)).Should().Contain(stored.Id, "an upload after the key is back");
    }

    private async Task<List<int>> FolderIdsIn(int folderId)
    {
        var content = (await _foldersApi.GetFolderByFolderIdAsync(folderId, cancellationToken: TestContext.Current.CancellationToken)).Response;

        return [.. content.Folders.OfType<FolderDto>().Select(f => f.Id).Order()];
    }
}
