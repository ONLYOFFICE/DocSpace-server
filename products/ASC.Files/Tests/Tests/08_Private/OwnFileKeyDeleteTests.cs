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
/// <c>DELETE files/{fileId}/access/own</c>: a user deletes the file key they hold for one encrypted file of a private
/// room, and no other key; the report of missing keys names the file for them afterwards.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class OwnFileKeyDeleteTests(AspireAppFixture fixture) : PrivacyRoomTestBase(fixture)
{
    [Fact]
    public async Task OnlyTheCallersKeyIsDeleted()
    {
        var (roomId, fileIds, member) = await RoomWithKeyedMemberAndOwner(2);

        await _filesClient.Authenticate(member);
        (await DeleteOwn(fileIds[0])).Should().Be(204);

        (await KeyHolders(fileIds[0])).Should().Equal(Owner.Id);
        (await KeyHolders(fileIds[1])).Should().BeEquivalentTo([Owner.Id, member.Id]);

        await _filesClient.Authenticate(Owner);
        (await GetMissing(roomId, member.Id)).Should().ContainSingle().Which.FileIds.Should().Equal(fileIds[0]);
    }

    [Fact]
    public async Task WithoutAKey_Is204_AndChangesNothing()
    {
        var (_, fileIds, member) = await RoomWithKeyedMemberAndOwner(1);

        await _filesClient.Authenticate(member);
        (await DeleteOwn(fileIds[0])).Should().Be(204);
        (await DeleteOwn(fileIds[0])).Should().Be(204);

        (await KeyHolders(fileIds[0])).Should().Equal(Owner.Id);
    }

    [Fact]
    public async Task SomebodyOutsideTheRoom_Is403_AndEveryKeyStays()
    {
        var (_, fileIds, member) = await RoomWithKeyedMemberAndOwner(1);
        var outsider = await InviteWithKeys(EmployeeType.DocSpaceAdmin);

        await _filesClient.Authenticate(outsider);
        (await DeleteOwn(fileIds[0])).Should().Be(403);

        (await KeyHolders(fileIds[0])).Should().BeEquivalentTo([Owner.Id, member.Id]);
    }

    [Fact]
    public async Task AMemberWhoWasRemoved_Is403_AndEveryKeyStays()
    {
        var (roomId, fileIds, member) = await RoomWithKeyedMemberAndOwner(1);
        var removed = await InviteWithKeys(EmployeeType.User);
        await _filesClient.Authenticate(Owner);
        await InviteToRoom(roomId, removed, FileShare.Editing);
        (await _filesApi.SetEncryptionInfoAsync(fileIds[0], [new AccessRequestKeyDto(removed.Id, Guid.Empty, "wrapped")], TestContext.Current.CancellationToken))
            .Response.SkippedUserIds.Should().BeEmpty();
        await InviteToRoom(roomId, removed, FileShare.None);
        var before = await KeyHolders(fileIds[0]);

        await _filesClient.Authenticate(removed);
        (await DeleteOwn(fileIds[0])).Should().Be(403);

        (await KeyHolders(fileIds[0])).Should().BeEquivalentTo(before).And.Contain([Owner.Id, member.Id]);
    }

    [Fact]
    public async Task AFileOfAPrivateRoomStoredWithoutEncryption_Is400()
    {
        var (_, fileIds, member) = await RoomWithKeyedMemberAndOwner(1);
        await MakeFileOpen(fileIds[0]);

        await _filesClient.Authenticate(member);
        (await DeleteOwn(fileIds[0])).Should().Be(400);

        (await KeyHolders(fileIds[0])).Should().BeEquivalentTo([Owner.Id, member.Id]);
    }

    [Fact]
    public async Task ArchivedRoom_Is403_AndTheKeyStays()
    {
        var (roomId, fileIds, member) = await RoomWithKeyedMemberAndOwner(1);
        await ArchiveRoomAndWait(roomId);

        await _filesClient.Authenticate(Owner);
        (await DeleteOwn(fileIds[0])).Should().Be(403);

        (await KeyHolders(fileIds[0])).Should().BeEquivalentTo([Owner.Id, member.Id]);
    }

    [Fact]
    public async Task AFileOutsideAPrivateRoom_Is400()
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest room");
        var file = await CreateFile("Plain.docx", room.Id);

        (await DeleteOwn(file.Id)).Should().Be(400);
    }

    [Fact]
    public async Task AFileOutsideAPrivateRoom_ThatTheCallerCannotRead_Is403()
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest room");
        var file = await CreateFile("Plain.docx", room.Id);
        var outsider = await InviteWithKeys(EmployeeType.User);

        // The kind of a file is told only to a caller who reads it, as for a file of a private room.
        await _filesClient.Authenticate(outsider);
        (await DeleteOwn(file.Id)).Should().Be(403);
    }

    [Fact]
    public async Task AnUnknownFile_Is404()
    {
        await _filesClient.Authenticate(Owner);

        (await DeleteOwn(int.MaxValue)).Should().Be(404);
    }

    [Fact]
    public async Task WithoutSigningIn_Is401()
    {
        var (_, fileIds, member) = await RoomWithKeyedMemberAndOwner(1);

        await _filesClient.Authenticate(null);
        (await DeleteOwn(fileIds[0])).Should().Be(401);

        (await KeyHolders(fileIds[0])).Should().BeEquivalentTo([Owner.Id, member.Id]);
    }

    /// <summary>
    /// A private room of the owner with <paramref name="files"/> encrypted files, a User invited as an editor, and for
    /// each file a key of the member and one of the owner, both issued for their all-zero key pair id.
    /// </summary>
    private async Task<(int RoomId, List<int> FileIds, User Member)> RoomWithKeyedMemberAndOwner(int files)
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
            var written = (await _filesApi.SetEncryptionInfoAsync(
                fileId,
                [new AccessRequestKeyDto(member.Id, Guid.Empty, "wrapped"), new AccessRequestKeyDto(Owner.Id, Guid.Empty, "wrapped")],
                TestContext.Current.CancellationToken)).Response;
            written.SkippedUserIds.Should().BeEmpty();
            fileIds.Add(fileId);
        }

        (await KeyHolders(fileIds[0])).Should().BeEquivalentTo([Owner.Id, member.Id], "both keys are stored before the call");

        return (room.Id, fileIds, member);
    }

    // The route is not in the published SDK yet.
    private async Task<int> DeleteOwn(int fileId)
    {
        using var response = await _filesClient.DeleteAsync($"api/2.0/files/{fileId}/access/own", TestContext.Current.CancellationToken);

        return (int)response.StatusCode;
    }

    private async Task<List<Guid>> KeyHolders(int fileId)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT user_id FROM files_file_keys WHERE tenant_id = @tenant AND file_id = @file ORDER BY user_id;";
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@file", fileId);

        var holders = new List<Guid>();
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            holders.Add(reader.GetGuid(0));
        }

        return holders;
    }
}
