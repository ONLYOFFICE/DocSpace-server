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
/// <c>GET /files/{fileId}/access</c> and <c>PUT /files/{fileId}/access</c> (<c>getEncryptionInfo</c>, <c>setEncryptionInfo</c>)
/// against room membership: who may read or issue file keys, and that a refusal stores nothing. File keys are opaque
/// strings to the portal, so these tests prove which account the portal hands which stored value to, not that a client
/// can decrypt a file. The payload rules are in <see cref="PrivateRoomFileKeysTests"/>.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomFileKeysMembershipTests(AspireAppFixture fixture) : PrivateRoomContentTestBase(fixture)
{
    [Fact]
    public async Task RemovedMember_CanNeitherReadNorIssueFileKeys()
    {
        var m1 = await KeyedMember(EmployeeType.User);
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId);
        await InviteToRoom(roomId, m1, FileShare.ContentCreator);
        (await IssueFileKey(file.Id, m1.Id, "fk-for-m1")).Should().BeEmpty();
        await _filesClient.Authenticate(m1);
        (await FileKeyValues(file.Id)).Should().Equal("fk-for-m1");

        await _filesClient.Authenticate(Owner);
        await InviteToRoom(roomId, m1, FileShare.None);

        await _filesClient.Authenticate(m1);
        (await EncryptionInfoStatus(file.Id)).Should().Be(403);
        (await IssueFileKeyStatus(file.Id, m1.Id, "fk-after-removal")).Should().Be(403);
        // The owner's view is unaffected.
        await _filesClient.Authenticate(Owner);
        (await FileKeyValues(file.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task ChangingAMembersRole_ChangesWhatTheyMayIssue_AndARefusalStoresNothing()
    {
        var m1 = await KeyedMember(EmployeeType.User);
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId);
        await InviteToRoom(roomId, m1, FileShare.Read);

        // Read: refused, nothing stored.
        await _filesClient.Authenticate(m1);
        (await IssueFileKeyStatus(file.Id, m1.Id, "from-read")).Should().Be(403);
        (await FileKeyValues(file.Id)).Should().BeEmpty();

        // ContentCreator: accepted and stored.
        await _filesClient.Authenticate(Owner);
        await InviteToRoom(roomId, m1, FileShare.ContentCreator);
        await _filesClient.Authenticate(m1);
        (await IssueFileKeyStatus(file.Id, m1.Id, "from-creator")).Should().Be(200);
        (await FileKeyValues(file.Id)).Should().Equal("from-creator");

        // Back to Read: refused again, the stored key is untouched.
        await _filesClient.Authenticate(Owner);
        await InviteToRoom(roomId, m1, FileShare.Read);
        await _filesClient.Authenticate(m1);
        (await IssueFileKeyStatus(file.Id, m1.Id, "from-read-again")).Should().Be(403);
        (await FileKeyValues(file.Id)).Should().Equal("from-creator");
    }

    [Fact]
    public async Task Member_SeesOnlyTheirOwnKeyPairAndFileKeys()
    {
        var (m1, m1Key) = await KeyedMemberWithKey(EmployeeType.User);
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId);
        await InviteToRoom(roomId, m1, FileShare.Read);
        await IssueFileKey(file.Id, Owner.Id, "fk-owner");
        await IssueFileKey(file.Id, m1.Id, "fk-m1");

        await _filesClient.Authenticate(m1);
        var info = await EncryptionInfo(file.Id);

        info.FileKeys.Select(k => k.PrivateKeyEnc).Should().Equal("fk-m1");
        info.UserKeys.Select(k => k.UserId).Should().Equal(m1.Id);
        info.UserKeys[0].PrivateKeyEnc.Should().Be(m1Key.PrivateKeyEnc);
        JsonSerializer.Serialize(info).Should().NotContain("fk-owner");

        // Positive control: the owner's own view does hold the owner's file key.
        await _filesClient.Authenticate(Owner);
        (await FileKeyValues(file.Id)).Should().Equal("fk-owner");
    }

    [Fact]
    public async Task MemberWhoDeletedTheirKey_GetsNoKeyPairBack()
    {
        var (m1, m1Key) = await KeyedMemberWithKey(EmployeeType.User);
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId);
        await InviteToRoom(roomId, m1, FileShare.Read);
        await _filesClient.Authenticate(m1);
        (await EncryptionInfo(file.Id)).UserKeys.Should().HaveCount(1);

        await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);

        var info = await EncryptionInfo(file.Id);
        info.UserKeys.Should().BeNullOrEmpty();
        JsonSerializer.Serialize(info).Should().NotContain(m1Key.PrivateKeyEnc);
    }

    [Fact]
    public async Task IssuedFileKey_IsNotRewrittenWhenTheRecipientReplacesTheirKey()
    {
        var m1 = await KeyedMember(EmployeeType.User);
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId);
        await InviteToRoom(roomId, m1, FileShare.Read);
        await IssueFileKey(file.Id, m1.Id, "fk-issued");

        await _filesClient.Authenticate(m1);
        await _privacyRoomApi.ReplaceKeyAsync(
            new EncryptionKeyRequestDto(publicKey: $"member-pk-rot-{Guid.NewGuid():N}", privateKeyEnc: "prv-rot"), TestContext.Current.CancellationToken);

        // Re-wrapping for the new key is the client's job; the portal keeps the stored row as it was issued.
        var keys = (await EncryptionInfo(file.Id)).FileKeys;

        keys.Select(k => k.PrivateKeyEnc).Should().Equal("fk-issued");
        keys[0].PublicKeyId.Should().Be(Guid.Empty);
    }

    [Fact]
    public async Task RepeatingAMultiRecipientRequest_DoesNotDuplicateAnyonesKey()
    {
        var m1 = await KeyedMember(EmployeeType.User);
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId);
        await InviteToRoom(roomId, m1, FileShare.Read);

        async Task Send(string suffix) =>
            await _filesApi.SetEncryptionInfoAsync(
                file.Id,
                [new AccessRequestKeyDto(Owner.Id, Guid.Empty, "o-" + suffix), new AccessRequestKeyDto(m1.Id, Guid.Empty, "m-" + suffix)],
                TestContext.Current.CancellationToken);

        await Send("1");
        await Send("2");

        (await FileKeyValues(file.Id)).Should().Equal("o-2");
        await _filesClient.Authenticate(m1);
        (await FileKeyValues(file.Id)).Should().Equal("m-2");
    }

    [Fact]
    public async Task MemberOfOneRoom_CannotReadOrIssueKeysForAFileInAnother()
    {
        var m1 = await KeyedMember(EmployeeType.User);
        var roomA = await OwnerRoom();
        var roomB = await OwnerRoom();
        var fileA = await UploadBytes(roomA);
        var fileB = await UploadBytes(roomB);
        await InviteToRoom(roomA, m1, FileShare.ContentCreator);

        // Positive control: m1 works in the room they belong to.
        await _filesClient.Authenticate(m1);
        (await IssueFileKeyStatus(fileA.Id, m1.Id, "fk-a")).Should().Be(200);

        (await EncryptionInfoStatus(fileB.Id)).Should().Be(403);
        (await IssueFileKeyStatus(fileB.Id, m1.Id, "fk-b")).Should().Be(403);

        // Nothing was stored for B: once m1 is let into it, their view is empty.
        await _filesClient.Authenticate(Owner);
        await InviteToRoom(roomB, m1, FileShare.Read);
        await _filesClient.Authenticate(m1);
        (await FileKeyValues(fileB.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task KeyForAnAccountOutsideTheFilesRoom_IsSkipped_AndNothingIsStored()
    {
        // The caller's own right is checked first and still refuses with 403 (the test above); a recipient the caller
        // may not serve is only skipped: the call answers 200 and names them in skippedUserIds.
        var m1 = await KeyedMember(EmployeeType.User);
        var roomA = await OwnerRoom();
        var roomB = await OwnerRoom();
        var fileB = await UploadBytes(roomB);
        await InviteToRoom(roomA, m1, FileShare.Read);

        var written = await WriteFileKeys(fileB.Id, (m1.Id, "fk-leak"));
        written.Skipped.Should().Equal(m1.Id);
        written.AlreadyWritten.Should().BeEmpty();

        await InviteToRoom(roomB, m1, FileShare.Read);
        await _filesClient.Authenticate(m1);
        (await FileKeyValues(fileB.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task KeyForAnAccountThatDoesNotExist_IsSkipped_AndNothingIsStored()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId);
        var ghost = Guid.Parse("11111111-1111-1111-1111-111111111111");

        var written = await WriteFileKeys(file.Id, (ghost, "k"));
        written.Skipped.Should().Equal(ghost);
        written.AlreadyWritten.Should().BeEmpty();

        (await FileKeyValues(file.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task KeyForAnAccountWithoutAccessToTheFile_IsSkipped_AndNothingIsStored()
    {
        var outsider = await KeyedMember(EmployeeType.User);
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId);

        (await IssueFileKey(file.Id, outsider.Id, "k")).Should().Equal(outsider.Id);

        (await FileKeyValues(file.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task FileOfAnArchivedPrivateRoom_CanBeReadButNoKeyCanBeIssued()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId);
        (await IssueFileKey(file.Id, Owner.Id, "fk-before")).Should().BeEmpty();

        await ArchiveRoom(roomId);

        (await FileKeyValues(file.Id)).Should().Equal("fk-before");
        (await IssueFileKeyStatus(file.Id, Owner.Id, "fk-after")).Should().Be(403);
        (await FileKeyValues(file.Id)).Should().Equal("fk-before");
    }
}
