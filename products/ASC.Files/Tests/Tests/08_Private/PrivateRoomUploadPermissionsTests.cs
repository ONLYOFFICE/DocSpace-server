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
/// <c>POST /files/{folderId}/session</c> and <c>POST /files/{fileId}/access</c> around who may upload into a private room: the
/// roles that are refused, the uploader's account key (membership and keys are separate things), and the file key entries
/// the uploader registers afterwards (the server makes none by itself).
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomUploadPermissionsTests(AspireAppFixture fixture) : PrivateRoomContentTestBase(fixture)
{
    public static TheoryData<EmployeeType, string> Refused =>
    new()
    {
        { EmployeeType.User, "read" },
        { EmployeeType.User, "none" },
        { EmployeeType.RoomAdmin, "none" },
        { EmployeeType.DocSpaceAdmin, "none" },
        { EmployeeType.Guest, "none" },
        { EmployeeType.User, "removed" },
        { EmployeeType.User, "other" }
    };

    public static TheoryData<bool> ReplacedOrDeleted => [false, true];

    private async Task<User> Account(EmployeeType type) =>
        type == EmployeeType.Guest ? await KeylessMember(type) : await KeyedMember(type);

    [Theory]
    [MemberData(nameof(Refused))]
    public async Task Account_WithoutTheRightToAddContent_CannotUpload(EmployeeType type, string setup)
    {
        var roomId = await OwnerRoom();
        var account = await Account(type);
        // Positive control: the room takes an upload from someone allowed to.
        var control = await UploadBytes(roomId, MarkedBytes("UP-CONTROL"));

        if (setup == "read")
        {
            await InviteToRoom(roomId, account, FileShare.Read);
        }

        if (setup == "removed")
        {
            await InviteToRoom(roomId, account, FileShare.ContentCreator);
            (await AccessOf(roomId, account)).Should().Be(FileShare.ContentCreator);
            await RemoveFromRoom(roomId, account);
        }

        if (setup == "other")
        {
            var otherRoom = await OwnerRoom();
            await InviteToRoom(otherRoom, account, FileShare.ContentCreator);
            (await AccessOf(otherRoom, account)).Should().Be(FileShare.ContentCreator);
        }

        // The premise the refusal rests on.
        (await AccessOf(roomId, account)).Should().Be(setup == "read" ? FileShare.Read : null);
        (await FileIdsIn(roomId)).Should().Equal(control.Id);

        await _filesClient.Authenticate(account);
        var opened = await OpenSession(roomId, 20);

        opened.Status.Should().Be(403);
        opened.Id.Should().BeNull();
        await _filesClient.Authenticate(Owner);
        await ExpectUntouched(roomId, [control.Id]);
        await ExpectStored(control.Id, control.Bytes, roomId);
    }

    [Fact]
    public async Task PortalOwnerWhoIsNotAMemberOfAnAdminsPrivateRoom_CannotUpload()
    {
        var admin = await KeyedMember(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(admin);
        var room = await CreatePrivateRoom("Admin private " + Guid.NewGuid().ToString("N")[..6], RoomType.CustomRoom);
        var control = await UploadBytes(room.Id, MarkedBytes("UP-ADMINROOM"));
        (await MemberOfRoomAsync(room.Id, admin.Id)).Should().NotBeNull();
        (await MemberOfRoomAsync(room.Id, Owner.Id)).Should().BeNull();

        await _filesClient.Authenticate(Owner);
        var opened = await OpenSession(room.Id, 20);

        opened.Status.Should().Be(403);
        await _filesClient.Authenticate(admin);
        (await FileIdsIn(room.Id)).Should().Equal(control.Id);
    }

    [Fact]
    public async Task AnonymousCaller_CannotUpload()
    {
        var roomId = await OwnerRoom();
        var control = await UploadBytes(roomId);

        await _filesClient.Authenticate(null);
        var opened = await OpenSession(roomId, 20, fileName: control.ServerName);

        opened.Status.Should().Be(401);
        await _filesClient.Authenticate(Owner);
        (await FileIdsIn(roomId)).Should().Equal(control.Id);
    }

    [Fact]
    public async Task MemberWithAnActiveKey_Uploads_AndTheRoomKeepsWorkingForThem()
    {
        var roomId = await OwnerRoom();
        var member = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, member, FileShare.ContentCreator);
        (await RoomKeyHolders(roomId)).Should().BeEquivalentTo([member.Id, Owner.Id]);

        await _filesClient.Authenticate(member);
        var bytes = MarkedBytes("UP-KEYED");
        var file = await UploadBytes(roomId, bytes);

        await ExpectStored(file.Id, bytes, roomId);
    }

    [Fact]
    public async Task MemberWhoDeletedTheirAccountKey_StaysAMember_TheUploadIsRecordedNotAsserted()
    {
        var roomId = await OwnerRoom();
        var member = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, member, FileShare.ContentCreator);
        await _filesClient.Authenticate(member);
        await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);

        // Membership and keys are separate: the member is still in the room without a key.
        (await OwnKeyCount()).Should().Be(0);
        await _filesClient.Authenticate(Owner);
        (await AccessOf(roomId, member)).Should().Be(FileShare.ContentCreator);
        (await RoomKeyHolders(roomId)).Should().NotContain(member.Id);

        // Whether a keyless member may upload is not defined; the answers must still agree with the room.
        await _filesClient.Authenticate(member);
        var opened = await OpenSession(roomId, 20);
        opened.Status.Should().BeLessThan(500, "opening: a server error");

        if (opened.Id != null)
        {
            var sent = await SendNext(roomId, opened.Id, new byte[20]);
            await _filesClient.Authenticate(Owner);
            await ExpectSessionOutcome(roomId, sent, "keyless member");
        }
        else
        {
            await _filesClient.Authenticate(Owner);
            await ExpectUntouched(roomId, []);
        }

        // Whatever the answer, it did not change who is in the room.
        (await AccessOf(roomId, member)).Should().Be(FileShare.ContentCreator);
    }

    [Fact]
    public async Task MemberWhoReplacedTheirAccountKey_Uploads()
    {
        var roomId = await OwnerRoom();
        var member = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, member, FileShare.ContentCreator);
        await _filesClient.Authenticate(member);
        await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);
        await _privacyRoomApi.SetKeysAsync(new EncryptionKeyRequestDto(Guid.Empty, "up-new-pk", "up-new-prv"), TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(Owner);
        (await RoomKeyHolders(roomId)).Should().Contain(member.Id);

        // A ContentCreator holding an active key uploads exactly as in the test above.
        await _filesClient.Authenticate(member);
        var bytes = MarkedBytes("UP-REPLACED");
        var file = await UploadBytes(roomId, bytes);

        await ExpectStored(file.Id, bytes, roomId);
    }

    [Theory]
    [MemberData(nameof(ReplacedOrDeleted))]
    public async Task Owner_UploadsIntoARoomWhereAMemberDeletedOrReplacedTheirAccountKey(bool replaced)
    {
        var roomId = await OwnerRoom();
        var member = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, member, FileShare.Read);
        await _filesClient.Authenticate(member);
        await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);

        if (replaced)
        {
            await _privacyRoomApi.SetKeysAsync(new EncryptionKeyRequestDto(Guid.Empty, "up-r-pk", "up-r-prv"), TestContext.Current.CancellationToken);
        }

        await _filesClient.Authenticate(Owner);
        (await AccessOf(roomId, member)).Should().Be(FileShare.Read);

        var bytes = MarkedBytes(replaced ? "UP-CO-replaced" : "UP-CO-deleted");
        var file = await UploadBytes(roomId, bytes);

        await ExpectStored(file.Id, bytes, roomId);
        // The upload registered no file key for anyone, the keyless member included.
        await _filesClient.Authenticate(member);
        (await EncryptionInfo(file.Id)).FileKeys.Should().BeNullOrEmpty();
    }

    [Fact]
    public async Task TheUploadItself_RegistersNoFileKeyEntryForAnyone()
    {
        var roomId = await OwnerRoom();
        var a = await KeyedMember(EmployeeType.User);
        var b = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, a, FileShare.Read);
        await InviteToRoom(roomId, b, FileShare.Read);

        var file = await UploadBytes(roomId);

        // Entries are wrapped by the client and sent afterwards; the server makes none.
        foreach (var (who, user) in new[] { ("owner", Owner), ("member A", a), ("member B", b) })
        {
            await _filesClient.Authenticate(user);
            (await EncryptionInfo(file.Id)).FileKeys.Should().BeNullOrEmpty(who);
        }
    }

    [Fact]
    public async Task TheUploader_RegistersEntriesForSeveralMembers_AndEachReadsOnlyTheirOwn()
    {
        var roomId = await OwnerRoom();
        var a = await KeyedMember(EmployeeType.User);
        var b = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, a, FileShare.Read);
        await InviteToRoom(roomId, b, FileShare.Read);
        var file = await UploadBytes(roomId);

        var issued = (await _filesApi.SetEncryptionInfoAsync(
            file.Id,
            [new AccessRequestKeyDto(a.Id, Guid.Empty, "up-fk-A"), new AccessRequestKeyDto(b.Id, Guid.Empty, "up-fk-B")],
            TestContext.Current.CancellationToken)).Response;

        issued.SkippedUserIds.Should().BeNullOrEmpty();
        await _filesClient.Authenticate(a);
        var seenByA = await EncryptionInfo(file.Id);
        await _filesClient.Authenticate(b);
        var seenByB = await EncryptionInfo(file.Id);
        seenByA.FileKeys.Select(k => k.PrivateKeyEnc).Should().Equal("up-fk-A");
        seenByB.FileKeys.Select(k => k.PrivateKeyEnc).Should().Equal("up-fk-B");
        // The key listed beside the entry is the reader's own, not the other member's.
        seenByA.UserKeys.Select(k => k.UserId).Should().Equal(a.Id);
        seenByB.UserKeys.Select(k => k.UserId).Should().Equal(b.Id);
    }

    [Fact]
    public async Task AContentCreator_RegistersEntriesForTheirOwnUpload()
    {
        var roomId = await OwnerRoom();
        var creator = await KeyedMember(EmployeeType.User);
        var reader = await KeyedMember(EmployeeType.User);
        var stranger = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        await InviteToRoom(roomId, reader, FileShare.Read);
        await _filesClient.Authenticate(creator);
        var file = await UploadBytes(roomId);

        var issued = (await _filesApi.SetEncryptionInfoAsync(
            file.Id,
            [
                new AccessRequestKeyDto(creator.Id, Guid.Empty, "up-cc-self"),
                new AccessRequestKeyDto(reader.Id, Guid.Empty, "up-cc-reader"),
                new AccessRequestKeyDto(stranger.Id, Guid.Empty, "up-cc-stranger")
            ],
            TestContext.Current.CancellationToken)).Response;

        // The two members got an entry; the user outside the room was skipped.
        issued.SkippedUserIds.Should().Equal(stranger.Id);
        (await FileKeyValues(file.Id)).Should().Equal("up-cc-self");
        await _filesClient.Authenticate(reader);
        (await FileKeyValues(file.Id)).Should().Equal("up-cc-reader");
        // Outsiders read nothing: the user outside the room is refused, the owner is not.
        await _filesClient.Authenticate(stranger);
        var exception = await Assert.ThrowsAsync<ApiException>(async () => await EncryptionInfo(file.Id));
        exception.ErrorCode.Should().Be(403);
        exception.ErrorContent!.ToString().Should().NotContain("up-cc-");
        await _filesClient.Authenticate(Owner);
        (await EncryptionInfoStatus(file.Id)).Should().Be(200);
    }

    [Fact]
    public async Task EntriesOfTwoFiles_AreIndependent()
    {
        var roomId = await OwnerRoom();
        var a = await KeyedMember(EmployeeType.User);
        var b = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, a, FileShare.Read);
        await InviteToRoom(roomId, b, FileShare.Read);
        var first = await UploadBytes(roomId);
        var second = await UploadBytes(roomId);

        (await IssueFileKey(first.Id, a.Id, "up-ind-first-A")).Should().BeEmpty();
        (await IssueFileKey(second.Id, b.Id, "up-ind-second-B")).Should().BeEmpty();

        await _filesClient.Authenticate(a);
        (await FileKeyValues(first.Id)).Should().Equal("up-ind-first-A");
        (await FileKeyValues(second.Id)).Should().BeEmpty();
        await _filesClient.Authenticate(b);
        (await FileKeyValues(second.Id)).Should().Equal("up-ind-second-B");
        (await FileKeyValues(first.Id)).Should().BeEmpty();
    }
}
