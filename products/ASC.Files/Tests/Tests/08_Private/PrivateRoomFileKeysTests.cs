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
/// Who holds the key of which encrypted file: the check that stops a new owner from receiving a room
/// they cannot open, the route that says what is missing, and a key write that no longer fails as a
/// whole because of one recipient who has left.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
[SlowClass]
public class PrivateRoomFileKeysTests(AspireAppFixture fixture) : PrivacyRoomTestBase(fixture)
{
    private async Task<(FolderDto Room, int FileId)> CreateRoomWithEncryptedFile()
    {
        await _filesClient.Authenticate(Owner);
        await SetFakeKeys(publicKeyPrefix: "owner");
        var room = await CreatePrivateRoom("Autotest Privacy Room", RoomType.CustomRoom);

        return (room, await UploadEncryptedFile(room.Id, "Encrypted.docx"));
    }

    private async Task AssertMissingRefused(int roomId, int status)
    {
        var exception = await Assert.ThrowsAsync<ApiException>(() => GetMissing(roomId, Owner.Id));

        exception.ErrorCode.Should().Be(status);
    }

    private async Task ChangeOwner(int roomId, Guid userId)
    {
        await _sharingApi.ChangeFileOwnerAsync(
            new ChangeOwnerRequestDto(folderIds: [new(roomId)], userId: userId),
            TestContext.Current.CancellationToken);
    }

    private async Task<Guid> RoomOwner(int roomId)
    {
        return (await _roomsApi.GetRoomInfoAsync(roomId, TestContext.Current.CancellationToken)).Response.CreatedBy.Id;
    }

    [Fact]
    public async Task ChangeOwner_NewOwnerWithoutAFileKey_IsAConflict()
    {
        var newOwner = await InviteWithKeys(EmployeeType.RoomAdmin);
        var (room, _) = await CreateRoomWithEncryptedFile();

        var exception = await Assert.ThrowsAsync<ApiException>(() => ChangeOwner(room.Id, newOwner.Id));

        exception.ErrorCode.Should().Be(409);
        (await RoomOwner(room.Id)).Should().Be(Owner.Id);
    }

    [Fact]
    public async Task ChangeOwner_FileInASubfolderWithoutAKey_IsAConflict()
    {
        var newOwner = await InviteWithKeys(EmployeeType.RoomAdmin);
        await _filesClient.Authenticate(Owner);
        await SetFakeKeys(publicKeyPrefix: "owner");
        var room = await CreatePrivateRoom("Autotest Privacy Room", RoomType.CustomRoom);
        var subfolder = (await _foldersApi.CreateFolderAsync(room.Id, new CreateFolder("Subfolder"), TestContext.Current.CancellationToken)).Response;
        await UploadEncryptedFile(subfolder.Id, "Encrypted.docx");

        var exception = await Assert.ThrowsAsync<ApiException>(() => ChangeOwner(room.Id, newOwner.Id));

        exception.ErrorCode.Should().Be(409);
    }

    [Fact]
    public async Task ChangeOwner_AfterTheMissingKeyIsWritten_Succeeds()
    {
        var newOwner = await InviteWithKeys(EmployeeType.RoomAdmin);
        var (room, fileId) = await CreateRoomWithEncryptedFile();
        await InviteToRoom(room.Id, newOwner, FileShare.RoomManager);

        (await WriteKeys(fileId, newOwner.Id)).Should().BeEmpty();

        await ChangeOwner(room.Id, newOwner.Id);

        (await RoomOwner(room.Id)).Should().Be(newOwner.Id);
    }

    [Fact]
    public async Task ChangeOwner_RoomWithNoEncryptedFile_Succeeds()
    {
        var newOwner = await InviteWithKeys(EmployeeType.RoomAdmin);
        await _filesClient.Authenticate(Owner);
        var room = await CreatePrivateRoom("Autotest Privacy Room", RoomType.CustomRoom);

        await ChangeOwner(room.Id, newOwner.Id);

        (await RoomOwner(room.Id)).Should().Be(newOwner.Id);
    }

    [Fact]
    public async Task EncryptionAccess_ListsTheOwnerAfterAnOwnerChange()
    {
        var newOwner = await InviteWithKeys(EmployeeType.RoomAdmin);
        var (room, fileId) = await CreateRoomWithEncryptedFile();
        await InviteToRoom(room.Id, newOwner, FileShare.RoomManager);
        await WriteKeys(fileId, newOwner.Id);
        await ChangeOwner(room.Id, newOwner.Id);

        await _filesClient.Authenticate(newOwner);
        var keys = (await _sharingApi.GetEncryptionAccessAsync(fileId, TestContext.Current.CancellationToken)).Response;

        keys.Should().Contain(k => k.UserId == newOwner.Id);
    }

    [Fact]
    public async Task EncryptionAccess_LeavesOutACreatorWhoLeftTheRoom()
    {
        var uploader = await InviteWithKeys(EmployeeType.RoomAdmin);
        await _filesClient.Authenticate(Owner);
        await SetFakeKeys(publicKeyPrefix: "owner");
        var room = await CreatePrivateRoom("Autotest Privacy Room", RoomType.CustomRoom);
        await InviteToRoom(room.Id, uploader, FileShare.ContentCreator);

        await _filesClient.Authenticate(uploader);
        var fileId = await UploadEncryptedFile(room.Id, "Encrypted.docx");

        await _filesClient.Authenticate(Owner);
        (await _sharingApi.GetEncryptionAccessAsync(fileId, TestContext.Current.CancellationToken)).Response
            .Should().Contain(k => k.UserId == uploader.Id);

        await InviteToRoom(room.Id, uploader, FileShare.None);

        var keys = (await _sharingApi.GetEncryptionAccessAsync(fileId, TestContext.Current.CancellationToken)).Response;
        keys.Should().NotContain(k => k.UserId == uploader.Id).And.Contain(k => k.UserId == Owner.Id);
    }

    [Fact]
    public async Task ChangeOwner_KeepsTheKeysOfTheNewOwner()
    {
        // Changing the owner removes the new owner's share first, which must not count as them leaving the room.
        var newOwner = await InviteWithKeys(EmployeeType.RoomAdmin);
        var (room, fileId) = await CreateRoomWithEncryptedFile();
        await InviteToRoom(room.Id, newOwner, FileShare.RoomManager);
        await WriteKeys(fileId, newOwner.Id);

        await ChangeOwner(room.Id, newOwner.Id);

        await _filesClient.Authenticate(newOwner);
        (await GetMissing(room.Id, newOwner.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task RemovingAMember_DeletesTheirKeysAndKeepsTheOthers()
    {
        var leaving = await InviteWithKeys(EmployeeType.User);
        var staying = await InviteWithKeys(EmployeeType.User);
        var (room, fileId) = await CreateRoomWithEncryptedFile();
        await InviteToRoom(room.Id, leaving, FileShare.Read);
        await InviteToRoom(room.Id, staying, FileShare.Read);
        await WriteKeys(fileId, leaving.Id, staying.Id);

        await InviteToRoom(room.Id, leaving, FileShare.None);

        (await GetMissing(room.Id, leaving.Id, staying.Id)).Select(m => m.UserId).Should().BeEquivalentTo([leaving.Id]);

        var recorded = await PollUntil(() => AuditEvents(5165, leaving.Id), count => count > 0);
        recorded.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task RemovingAMember_ReachesTheFilesInSubfolders()
    {
        var leaving = await InviteWithKeys(EmployeeType.User);
        await _filesClient.Authenticate(Owner);
        await SetFakeKeys(publicKeyPrefix: "owner");
        var room = await CreatePrivateRoom("Autotest Privacy Room", RoomType.CustomRoom);
        var subfolder = (await _foldersApi.CreateFolderAsync(room.Id, new CreateFolder("Subfolder"), TestContext.Current.CancellationToken)).Response;
        var fileId = await UploadEncryptedFile(subfolder.Id, "Encrypted.docx");
        await InviteToRoom(room.Id, leaving, FileShare.Read);
        await WriteKeys(fileId, leaving.Id);

        await InviteToRoom(room.Id, leaving, FileShare.None);

        (await GetMissing(room.Id, leaving.Id)).Should().ContainSingle();
    }

    [Fact]
    public async Task ChangingTheAccessOfAMember_KeepsTheirKeys()
    {
        var member = await InviteWithKeys(EmployeeType.RoomAdmin);
        var (room, fileId) = await CreateRoomWithEncryptedFile();
        await InviteToRoom(room.Id, member, FileShare.ContentCreator);
        await WriteKeys(fileId, member.Id);

        await InviteToRoom(room.Id, member, FileShare.Read);

        (await GetMissing(room.Id, member.Id)).Should().BeEmpty();
    }

    private async Task<long> AuditEvents(int action, Guid mentionedUser)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT COUNT(*) FROM audit_events WHERE action = @action AND description LIKE @user;";
        command.Parameters.AddWithValue("@action", action);
        command.Parameters.AddWithValue("@user", $"%{mentionedUser}%");

        return Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Missing_NamesTheFileOfTheListedUser_UntilTheKeyIsWritten()
    {
        var member = await InviteWithKeys(EmployeeType.User);
        var (room, fileId) = await CreateRoomWithEncryptedFile();
        await InviteToRoom(room.Id, member, FileShare.Read);

        var missing = (await GetMissing(room.Id, member.Id)).Should().ContainSingle().Subject;
        missing.UserId.Should().Be(member.Id);
        missing.FileIds.Should().BeEquivalentTo([fileId]);

        await WriteKeys(fileId, member.Id);

        (await GetMissing(room.Id, member.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task Missing_WithoutUsers_CoversTheMembersOfTheRoom()
    {
        var member = await InviteWithKeys(EmployeeType.User);
        var outsider = await InviteWithKeys(EmployeeType.User);
        var (room, _) = await CreateRoomWithEncryptedFile();
        await InviteToRoom(room.Id, member, FileShare.Read);

        var userIds = (await GetMissing(room.Id)).Select(m => m.UserId).ToList();

        userIds.Should().Contain(member.Id).And.NotContain(outsider.Id);
    }

    [Fact]
    public async Task Missing_PlainFile_IsNotReported()
    {
        var member = await InviteWithKeys(EmployeeType.User);
        await _filesClient.Authenticate(Owner);
        var room = await CreatePrivateRoom("Autotest Privacy Room", RoomType.CustomRoom);
        await MakeFileOpen(await UploadEncryptedFile(room.Id, "Plain.docx"));

        (await GetMissing(room.Id, member.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task Missing_SomebodyOutsideThePortal_IsNotReported()
    {
        var (room, _) = await CreateRoomWithEncryptedFile();

        (await GetMissing(room.Id, Guid.NewGuid())).Should().BeEmpty();
    }

    [Fact]
    public async Task Missing_MemberWhoCannotManageAccess_IsRefused()
    {
        var member = await InviteWithKeys(EmployeeType.User);
        var (room, _) = await CreateRoomWithEncryptedFile();
        await InviteToRoom(room.Id, member, FileShare.Read);

        await _filesClient.Authenticate(member);

        await AssertMissingRefused(room.Id, 403);
    }

    [Fact]
    public async Task Missing_AdminWhoIsNotAMember_IsRefused()
    {
        var admin = await InviteWithKeys(EmployeeType.DocSpaceAdmin);
        var (room, _) = await CreateRoomWithEncryptedFile();

        await _filesClient.Authenticate(admin);

        await AssertMissingRefused(room.Id, 403);
    }

    [Fact]
    public async Task Missing_ArchivedRoom_IsRefused()
    {
        var (room, _) = await CreateRoomWithEncryptedFile();
        await ArchiveRoom(room.Id);

        await AssertMissingRefused(room.Id, 403);
    }

    [Fact]
    public async Task Missing_OrdinaryRoom_IsABadRequest()
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest room");

        await AssertMissingRefused(room.Id, 400);
    }

    [Fact]
    public async Task Missing_UnknownRoom_IsNotFound()
    {
        await _filesClient.Authenticate(Owner);

        await AssertMissingRefused(int.MaxValue, 404);
    }

    [Fact]
    public async Task Missing_Anonymous_IsUnauthorized()
    {
        var (room, _) = await CreateRoomWithEncryptedFile();

        await _filesClient.Authenticate(null);

        await AssertMissingRefused(room.Id, 401);
    }

    [Fact]
    public async Task Missing_MalformedUserId_IsABadRequest()
    {
        var (room, _) = await CreateRoomWithEncryptedFile();

        // raw: the typed signature takes Guid values and cannot produce a malformed one
        using var response = await SendRawPrivacyRoomRequest(HttpMethod.Get, $"api/2.0/privacyroom/{room.Id}/access/missing?userIds=not-a-guid");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WriteKeys_ARecipientWhoCannotRead_IsSkippedAndTheOthersAreStored(bool memberFirst)
    {
        // A security check keeps what it found on the entry, so the order is what used to let the second one through.
        var member = await InviteWithKeys(EmployeeType.User);
        var gone = await InviteWithKeys(EmployeeType.User);
        var (room, fileId) = await CreateRoomWithEncryptedFile();
        await InviteToRoom(room.Id, member, FileShare.Read);

        // The member's key is made for the pair they hold, the all-zero id, so the report counts it.
        var written = memberFirst
            ? await WriteFileKeys(fileId, (member.Id, Guid.Empty, "wrapped"), (gone.Id, Guid.Empty, "wrapped"))
            : await WriteFileKeys(fileId, (gone.Id, Guid.Empty, "wrapped"), (member.Id, Guid.Empty, "wrapped"));

        written.Skipped.Should().BeEquivalentTo([gone.Id]);
        written.AlreadyWritten.Should().BeEmpty();
        (await GetMissing(room.Id, member.Id)).Should().BeEmpty();
        (await GetMissing(room.Id, gone.Id)).Should().ContainSingle();
    }

    [Fact]
    public async Task WriteKeys_EveryRecipientGone_StoresNothingAndRecordsNothing()
    {
        var gone = await InviteWithKeys(EmployeeType.User);
        var member = await InviteWithKeys(EmployeeType.User);
        var (room, fileId) = await CreateRoomWithEncryptedFile();
        await InviteToRoom(room.Id, member, FileShare.Read);

        var written = await WriteFileKeys(fileId, (gone.Id, "wrapped"));
        written.Skipped.Should().BeEquivalentTo([gone.Id]);
        written.AlreadyWritten.Should().BeEmpty();

        (await GetMissing(room.Id, gone.Id)).Should().ContainSingle();

        // the entry goes over the event bus: once the one of a later write is there, one of the first write would be too
        (await WriteFileKeys(fileId, (member.Id, "wrapped"))).Skipped.Should().BeEmpty();
        var recipients = await PollUntil(FileKeysSetRecipients, r => r.Exists(d => d.Contains(member.Id.ToString(), StringComparison.Ordinal)));

        recipients.Should().ContainSingle().Which.Should().Contain(member.Id.ToString()).And.NotContain(gone.Id.ToString());
    }

    /// <summary>The descriptions of the portal's <c>FileKeysSet</c> audit rows, which name the recipients.</summary>
    private async Task<List<string>> FileKeysSetRecipients()
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT description FROM audit_events WHERE tenant_id = @tenant AND action = @action;";
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@action", (int)MessageAction.FileKeysSet);

        var descriptions = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            descriptions.Add(reader.GetString(0));
        }

        return descriptions;
    }

    [Fact]
    public async Task WriteKeys_IsRecordedInTheFileHistory()
    {
        var member = await InviteWithKeys(EmployeeType.User);
        var (room, fileId) = await CreateRoomWithEncryptedFile();
        await InviteToRoom(room.Id, member, FileShare.Read);

        (await WriteFileKeys(fileId, (member.Id, "wrapped"))).AlreadyWritten.Should().BeEmpty();

        var history = await PollUntil(
            async () => (await _filesApi.GetFileHistoryAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)).Response,
            entries => entries.Exists(e => e.Action?.Id == MessageAction.FileKeysSet));

        history.Should().Contain(e => e.Action!.Id == MessageAction.FileKeysSet);
    }
}
