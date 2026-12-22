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
/// <c>getFormerRecoveryKeyUsers</c>, over raw HTTP: the SDK does not have it yet. It lists the active users who hold file
/// keys issued with a former recovery key, each with the number of such files.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryFormerUsersTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task AUser_IsListedWithTheNumberOfIssuedKeys_UntilOwnOnesTakeTheirPlace()
    {
        var (scene, files, _) = await RoomIssuedWithTheFormerKey(files: 2);
        await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: false);
        await _filesClient.Authenticate(Owner);

        var page = await FormerUsers();

        page.Status.Should().Be(200);
        page.Users.Should().Equal((scene.Member.Id, 2));
        page.HasMore.Should().BeFalse();

        await _filesClient.Authenticate(scene.Member);
        foreach (var fileId in files)
        {
            (await WriteFileKeys(fileId, (scene.Member.Id, scene.MemberKeyId, Wrap(scene.Member.Id)))).Status.Should().Be(200);
        }

        await _filesClient.Authenticate(Owner);
        (await FormerUsers()).Users.Should().BeEmpty();
    }

    [Fact]
    public async Task TheFilesOfAnArchivedRoom_AreCounted_AndAFileOutsideThePrivateRoomsIsNot()
    {
        var (scene, _, _) = await RoomIssuedWithTheFormerKey(files: 1);
        await _filesClient.Authenticate(scene.RoomOwner);
        await ArchiveRoomAndWait(scene.RoomId);
        var outside = (await CreateFile("outside.docx", FolderType.USER, Owner)).Id;
        // In an ordinary room: the condition on private rooms alone leaves this file out.
        var ordinaryRoomId = (await CreateCustomRoom("Autotest ordinary")).Id;
        var inOrdinaryRoom = (await CreateFile("ordinary.docx", ordinaryRoomId)).Id;
        await ExecuteSql($"UPDATE files_file SET encrypted = 1 WHERE id IN ({outside}, {inOrdinaryRoom});");
        await IssueInTheStore(outside, scene.Member.Id, scene.RecoveryKeyId);
        await IssueInTheStore(inOrdinaryRoom, scene.Member.Id, scene.RecoveryKeyId);

        (await FormerUsers()).Users.Should().Equal((scene.Member.Id, 1));
    }

    [Fact]
    public async Task AUserOfADeletedKey_IsListedUnderTheKeyMadeAfterIt()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        await _filesClient.Authenticate(Owner);
        (await RecoveryWrite(scene.Member.Id, scene.RoomId, (fileId, scene.MemberKeyId, Wrap(scene.RecoveryKeyId)))).Items.Should().Equal((fileId, null));
        (await SetKeyState("disable", scene.RecoveryKeyId)).Status.Should().Be(200);
        (await DeleteKey(scene.RecoveryKeyId)).Should().Be(204);
        await CreateRecoveryKeyAsOwner();

        (await FormerUsers()).Users.Should().Equal((scene.Member.Id, 1));
    }

    [Fact]
    public async Task ADisabledUser_IsNotListed()
    {
        var (scene, files, _) = await RoomIssuedWithTheFormerKey(files: 1);
        var disabled = await InviteContact(EmployeeType.User);
        await _filesClient.Authenticate(Owner);
        await IssueInTheStore(files[0], disabled.Id, scene.RecoveryKeyId);
        (await FormerUsers()).Users.Select(u => u.UserId).Should().BeEquivalentTo([scene.Member.Id, disabled.Id]);

        await TerminateUser(disabled);
        // Stored again: the row of a disabled user is what the list leaves out.
        await IssueInTheStore(files[0], disabled.Id, scene.RecoveryKeyId);
        await _filesClient.Authenticate(Owner);

        (await FormerUsers()).Users.Should().Equal((scene.Member.Id, 1));
    }

    [Fact]
    public async Task TwoUsers_AreServedInPages_AscendingById()
    {
        var (scene, files, _) = await RoomIssuedWithTheFormerKey(files: 1);
        await IssueInTheStore(files[0], scene.RoomOwner.Id, scene.RecoveryKeyId);
        var ids = new[] { scene.Member.Id, scene.RoomOwner.Id }.OrderBy(id => id.ToString(), StringComparer.Ordinal).ToList();

        var first = await FormerUsers("?count=1");
        first.Users.Should().Equal((ids[0], 1));
        first.HasMore.Should().BeTrue();

        var second = await FormerUsers($"?count=1&afterUserId={ids[0]}");
        second.Users.Should().Equal((ids[1], 1));
        second.HasMore.Should().BeFalse();

        (await FormerUsers()).Users.Select(u => u.UserId).Should().Equal(ids);
    }

    [Theory]
    [InlineData("?count=1", 200)]
    [InlineData("?count=100", 200)]
    [InlineData("?count=0", 400)]
    [InlineData("?count=101", 400)]
    [InlineData("?afterUserId=x", 400)]
    public async Task APage_IsFromOneToAHundred_AndEmptyOnAPortalWithoutAFormerKey(string query, int status)
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        await _filesClient.Authenticate(Owner);
        (await RecoveryWrite(scene.Member.Id, scene.RoomId, (fileId, scene.MemberKeyId, Wrap(scene.RecoveryKeyId)))).Items.Should().Equal((fileId, null));

        var page = await FormerUsers(query);

        page.Status.Should().Be(status);
        page.Users.Should().BeEmpty();
        page.HasMore.Should().BeFalse();
    }

    [Fact]
    public async Task AListedAdministrator_ReadsTheList_AndAnybodyElseIsRefused()
    {
        var (scene, _, _) = await RoomIssuedWithTheFormerKey(files: 1);
        var unlisted = await InviteContact(EmployeeType.DocSpaceAdmin);

        await ListedAdmin();
        (await FormerUsers()).Users.Should().Equal((scene.Member.Id, 1));

        foreach (var (caller, status) in new (User?, int)[] { (unlisted, 403), (scene.Member, 403), (null, 401) })
        {
            await _filesClient.Authenticate(caller);
            (await FormerUsers()).Status.Should().Be(status);
        }
    }

    [Fact]
    public async Task WithoutAKey_OrTheApp_TheAnswerIs404()
    {
        await _filesClient.Authenticate(Owner);
        (await FormerUsers()).Status.Should().Be(404, "the portal has no key");

        await CreateRecoveryKeyAsOwner();
        (await FormerUsers()).Status.Should().Be(200);
        await SetApp(enabled: false);
        await _filesClient.Authenticate(Owner);
        (await FormerUsers()).Status.Should().Be(404, "the app is off");
    }

    /// <summary>The route as the current caller: the status and, on success, the page.</summary>
    private async Task<(int Status, List<(Guid UserId, int Files)> Users, bool HasMore)> FormerUsers(string query = "")
    {
        var (status, answer) = await RecoveryRoute($"former/users{query}");

        return status != 200
            ? (status, [], false)
            : (status, [.. answer.GetProperty("users").EnumerateArray().Select(u => (u.GetProperty("userId").GetGuid(), u.GetProperty("files").GetInt32()))],
                answer.GetProperty("hasMore").GetBoolean());
    }

    /// <summary>A file key of the user issued with the key <paramref name="senderId"/>, written straight in the database.</summary>
    private Task IssueInTheStore(int fileId, Guid userId, Guid senderId) => ExecuteSql(
        "INSERT INTO files_file_keys (tenant_id, file_id, user_id, public_key_id, private_key_enc, create_on) " +
        $"VALUES ({TenantId}, {fileId}, '{userId}', '{userId}', '{Wrap(senderId)}', UTC_TIMESTAMP()) ON DUPLICATE KEY UPDATE private_key_enc = VALUES(private_key_enc);");
}
