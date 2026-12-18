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
/// <c>getRoomMissingFileKeys</c> for a user counts a stored file key only when it was made for a key pair the user holds
/// now: a key of a former pair is missing, and a user without a key pair lacks every encrypted file of the room.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class MissingKeysCurrentPairTests(AspireAppFixture fixture) : PrivacyRoomTestBase(fixture)
{
    [Fact]
    public async Task ANewKeyPair_MakesTheKeysOfTheFormerMissing_UntilTheyAreIssuedForIt()
    {
        var (roomId, fileIds, member) = await RoomWithKeyedMember(2);
        (await GetMissing(roomId, member.Id)).Should().BeEmpty("the member holds a key of each file for the current pair");

        var newPairId = Guid.NewGuid();
        await _filesClient.Authenticate(member);
        await SetFakeKeys(newPairId, "user");
        await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(Owner);

        var missing = (await GetMissing(roomId, member.Id)).Should().ContainSingle().Subject;
        missing.UserId.Should().Be(member.Id);
        missing.FileIds.Should().BeEquivalentTo(fileIds);

        foreach (var fileId in fileIds)
        {
            await IssueKey(fileId, member.Id, newPairId);
        }

        (await GetMissing(roomId, member.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task WithoutAKeyPair_EveryEncryptedFileIsMissing()
    {
        var (roomId, fileIds, member) = await RoomWithKeyedMember(2);

        await _filesClient.Authenticate(member);
        await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(Owner);

        (await GetMissing(roomId, member.Id)).Should().ContainSingle().Which.FileIds.Should().BeEquivalentTo(fileIds);
    }

    /// <summary>A key of the current pair and one of a former pair, held at once: only the file of the former is missing.</summary>
    [Fact]
    public async Task OnlyTheFileOfAFormerPair_IsMissing_NextToAFileOfTheCurrentOne()
    {
        var (roomId, fileIds, member) = await RoomWithKeyedMember(2);
        var formerPairId = Guid.NewGuid();
        await IssueKey(fileIds[1], member.Id, formerPairId);

        (await GetMissing(roomId, member.Id)).Should().ContainSingle().Which.FileIds.Should().Equal(fileIds[1]);
    }

    /// <summary>
    /// A private room of the owner with <paramref name="files"/> encrypted files, a User invited as an editor who holds one
    /// key pair with the all-zero id, and a key of each file issued for that pair. The owner is signed in.
    /// </summary>
    private async Task<(int RoomId, List<int> FileIds, User Member)> RoomWithKeyedMember(int files)
    {
        var member = await InviteWithKeys(EmployeeType.User);
        await _filesClient.Authenticate(Owner);
        await SetFakeKeys(publicKeyPrefix: "owner");
        var room = await CreatePrivateRoom("Autotest Privacy Room", RoomType.CustomRoom);
        await InviteToRoom(room.Id, member, FileShare.Editing);

        var fileIds = new List<int>();
        for (var i = 0; i < files; i++)
        {
            var fileId = await UploadEncryptedFile(room.Id, $"Encrypted {i}.docx");
            (await WriteKeys(fileId, member.Id)).Should().BeEmpty();
            fileIds.Add(fileId);
        }

        return (room.Id, fileIds, member);
    }

    private async Task IssueKey(int fileId, Guid userId, Guid publicKeyId)
    {
        var written = (await _filesApi.SetEncryptionInfoAsync(fileId, [new AccessRequestKeyDto(userId, publicKeyId, "wrapped")], TestContext.Current.CancellationToken)).Response;

        written.SkippedUserIds.Should().BeEmpty();
    }
}
