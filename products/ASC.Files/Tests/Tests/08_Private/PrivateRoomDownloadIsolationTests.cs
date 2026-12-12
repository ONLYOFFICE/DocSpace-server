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
/// Who is refused the content of a private room file (<c>presigneduri</c> and the bulk archive of the file and of its
/// room), and what a refusal carries: nothing of the bytes. Room membership, an account key, a file key and the ability to
/// decrypt are four separate things; the REST layer only ever serves the stored bytes, so the independence tests pin the
/// facts that ARE defined (membership, which keys are stored) and assert about the download only that it is never a server
/// error and never serves anything but the uploaded bytes.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomDownloadIsolationTests(AspireAppFixture fixture) : PrivateRoomContentTestBase(fixture)
{
    public static TheoryData<EmployeeType> NonMemberTypes =>
    [
        EmployeeType.User, EmployeeType.RoomAdmin, EmployeeType.DocSpaceAdmin, EmployeeType.Guest
    ];

    private async Task<User> Account(EmployeeType type) =>
        type == EmployeeType.Guest ? await KeylessMember(type) : await KeyedMember(type);

    /// <summary>Everything a refused caller must not obtain, after proving the file is fetchable.</summary>
    private async Task ExpectRefused(User who, int roomId, Uploaded file, string marker)
    {
        // Positive control: the file exists and its owner fetches it.
        await ExpectDownloads(Owner, file, "owner (control)");

        await _filesClient.Authenticate(who);
        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _filesApi.GetPresignedUriAsync(file.Id, TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(403, "presigneduri");
        exception.ErrorContent!.ToString().Should().NotContain("stream_auth").And.NotContain(marker);

        var bulk = await BulkDownload([file.Id], []);
        bulk.Status.Should().Be(403, "bulkdownload of the file");
        bulk.Bytes.Should().BeNull();

        var bulkRoom = await BulkDownload([], [roomId]);
        bulkRoom.Status.Should().Be(403, "bulkdownload of the room");
        bulkRoom.Bytes.Should().BeNull();
    }

    private async Task<Download> ExpectOnlyUploadedBytes(User who, Uploaded file, string situation)
    {
        await _filesClient.Authenticate(who);
        var got = await DownloadVia(file.Id);

        got.Issued.Should().BeLessThan(500, $"{situation}: presigneduri");

        if (got.Issued == 200)
        {
            got.Fetched.Should().BeLessThan(500, $"{situation}: address fetch");

            if (got.Fetched == 200)
            {
                got.Bytes.Should().Equal(file.Bytes, $"{situation}: bytes");
            }
        }
        else
        {
            got.Bytes.Should().BeNull($"{situation}: no bytes without an address");
        }

        return got;
    }

    [Theory]
    [MemberData(nameof(NonMemberTypes))]
    public async Task AccountWhoIsNotAMember_IsRefused(EmployeeType type)
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId, MarkedBytes("DL-ISO"));
        var who = await Account(type);

        await ExpectRefused(who, roomId, file, "DL-ISO");

        // Not a member, and nothing about the refusal made them one.
        await _filesClient.Authenticate(Owner);
        (await MemberOfRoomAsync(roomId, who.Id)).Should().BeNull();
    }

    [Fact]
    public async Task PortalOwnerWhoIsNotAMember_IsRefused()
    {
        // A DocSpaceAdmin with a key creates the private room; the Portal Owner is never invited.
        var admin = await KeyedMember(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(admin);
        var room = await CreatePrivateRoom("Autotest Admin Private " + Guid.NewGuid().ToString("N")[..6], RoomType.CustomRoom);
        var file = await UploadBytes(room.Id, MarkedBytes("DL-OWNER-NONMEMBER"));
        await ExpectDownloads(admin, file, "creator (control)");

        await _filesClient.Authenticate(Owner);
        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _filesApi.GetPresignedUriAsync(file.Id, TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(403);
        exception.ErrorContent!.ToString().Should().NotContain("stream_auth");
        var bulk = await BulkDownload([file.Id], []);
        bulk.Status.Should().Be(403);
        bulk.Bytes.Should().BeNull();
    }

    [Fact]
    public async Task AnonymousCaller_IsRejected()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId, MarkedBytes("DL-ANON"));
        await ExpectDownloads(Owner, file, "owner (control)");

        await _filesClient.Authenticate(null);

        (await DownloadVia(file.Id)).Issued.Should().Be(401);
    }

    [Fact]
    public async Task MemberOfAnotherPrivateRoom_IsRefused()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId, MarkedBytes("DL-OTHERROOM"));
        var otherRoom = await OwnerRoom();
        var otherFile = await UploadBytes(otherRoom, MarkedBytes("DL-OTHER-ROOM-FILE"));
        var neighbour = await KeyedMember(EmployeeType.User);
        await InviteToRoom(otherRoom, neighbour, FileShare.Editing);
        await IssueFileKey(otherFile.Id, neighbour.Id, "dl-fk");
        // Control: in their own room they download; the other room's file is the refused one.
        await ExpectDownloads(neighbour, otherFile, "own room");

        await ExpectRefused(neighbour, roomId, file, "DL-OTHERROOM");
    }

    [Fact]
    public async Task RemovedMember_IsRefusedWithEveryIdTheyKnew()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId, MarkedBytes("DL-REMOVED"));
        var member = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, member, FileShare.Read);
        await IssueFileKey(file.Id, member.Id, "dl-fk");
        await ExpectDownloads(member, file, "member before removal");
        await _filesClient.Authenticate(Owner);
        await InviteToRoom(roomId, member, FileShare.None);
        (await MemberOfRoomAsync(roomId, member.Id)).Should().BeNull();

        await ExpectRefused(member, roomId, file, "DL-REMOVED");

        // The file key is gone with the membership.
        (await EncryptionInfoStatus(file.Id)).Should().Be(403);
    }

    [Fact]
    public async Task MemberWithoutAFileKeyEntry_MembershipAndKeysAreSeparate()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId, MarkedBytes("DL-NOFK"));
        var member = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, member, FileShare.Read);
        await ExpectDownloads(Owner, file, "owner (control)");

        (await AccessOf(roomId, member)).Should().Be(FileShare.Read);
        await _filesClient.Authenticate(member);
        var info = await EncryptionInfo(file.Id);
        info.FileKeys.Should().BeNullOrEmpty();
        info.UserKeys.Should().HaveCount(1);

        await ExpectOnlyUploadedBytes(member, file, "member with no file key entry");
    }

    [Fact]
    public async Task MemberWithoutAnActiveAccountKey_MembershipStays_NoKeyPairComesBack()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId, MarkedBytes("DL-NOACCT"));
        var member = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, member, FileShare.Read);
        await IssueFileKey(file.Id, member.Id, "dl-fk");
        await ExpectDownloads(member, file, "member with keys (control)");

        // The all-zero id removes the caller's current key.
        await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);

        (await OwnKeyCount()).Should().Be(0);
        await _filesClient.Authenticate(Owner);
        (await AccessOf(roomId, member)).Should().Be(FileShare.Read);
        // The owner is unaffected by the member's key deletion.
        (await EncryptionInfoStatus(file.Id)).Should().Be(200);
        await ExpectDownloads(Owner, file, "owner (control)");

        await ExpectOnlyUploadedBytes(member, file, "member who deleted their account key");
    }

    [Fact]
    public async Task MemberWhoReplacedTheirAccountKey_BeforeAndAfterANewFileKeyIsIssued()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId, MarkedBytes("DL-REPLACED"));
        var member = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, member, FileShare.Read);
        await IssueFileKey(file.Id, member.Id, "fk-for-old-key");
        await ExpectDownloads(member, file, "member with the old key (control)");

        // Delete the key and register a new one: the member keeps the room but the stored file key was wrapped for the old key.
        await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);
        await _privacyRoomApi.SetKeysAsync(new EncryptionKeyRequestDto(Guid.Empty, "dl-new-pk", "dl-new-prv"), TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(Owner);
        (await AccessOf(roomId, member)).Should().Be(FileShare.Read);
        await _filesClient.Authenticate(member);
        var stale = await EncryptionInfo(file.Id);
        stale.UserKeys.Select(k => k.PublicKey).Should().Equal("dl-new-pk");
        stale.FileKeys.Select(k => k.PrivateKeyEnc).Should().Equal("fk-for-old-key");
        await ExpectOnlyUploadedBytes(member, file, "after key replacement, before re-issue");

        // The manager issues a file key again.
        await _filesClient.Authenticate(Owner);
        await IssueFileKey(file.Id, member.Id, "fk-for-new-key");
        await _filesClient.Authenticate(member);
        (await FileKeyValues(file.Id)).Should().Equal("fk-for-new-key");
        var after = await ExpectOnlyUploadedBytes(member, file, "after re-issue");

        // Once the file key is re-issued nothing blocks the member any more.
        after.Issued.Should().Be(200);
        after.Bytes.Should().Equal(file.Bytes);
    }
}
