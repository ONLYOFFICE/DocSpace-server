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
/// <c>DELETE files/{fileId}/access/own</c> answers 409 and keeps the caller's file key while nobody else could issue it
/// again: another active user with a key for a key pair they hold now, or a wrap for the active recovery key.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class OwnFileKeyStaysTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task TheOnlyHolder_Is409_AndTheKeyStays()
    {
        var scene = await RecoveryRoomOfAnother(withRecoveryKey: false);
        var fileId = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: false);

        (await DeleteOwnAs(scene.Member, fileId)).Should().Be(409);

        (await OwnFileKeyPairs(fileId)).Should().Equal((scene.MemberKeyId, "member-key"));
    }

    [Fact]
    public async Task WithoutAKeyOfTheCaller_NothingIsRefused()
    {
        var scene = await RecoveryRoomOfAnother(withRecoveryKey: false);
        var fileId = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: false);

        (await DeleteOwnAs(scene.Member, fileId)).Should().Be(204);
    }

    [Fact]
    public async Task AWrapForTheActiveKey_Is204_AndTheKeyIsDeleted()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);

        (await DeleteOwnAs(scene.Member, fileId)).Should().Be(204);

        (await StoredKeys(fileId, scene.Member.Id)).Should().BeEmpty();
        (await StoredKeys(fileId, scene.RecoveryKeyId)).Should().ContainSingle();
    }

    [Fact]
    public async Task AWrapForTheFormerKeyAlone_Is409_UntilAWrapForTheCurrentKeyIsStored()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);
        await _filesClient.Authenticate(Owner);
        var (status, replaced) = await ReplaceRecoveryKey(new { publicKey = NewPublicKey() });
        status.Should().Be(200);
        var currentId = replaced.GetProperty("id").GetGuid();

        (await DeleteOwnAs(scene.Member, fileId)).Should().Be(409);
        (await StoredKeys(fileId, scene.Member.Id)).Should().Equal("member-key");

        await _filesClient.Authenticate(scene.RoomOwner);
        (await WriteFileKeys(fileId, (currentId, Wrap(scene.RoomOwner.Id)))).Status.Should().Be(200);
        (await StoredKeys(fileId, currentId)).Should().ContainSingle();
        (await DeleteOwnAs(scene.Member, fileId)).Should().Be(204);
        (await StoredKeys(fileId, scene.Member.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task AWrapForADisabledKey_Is409_AndTheKeyStays()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);
        await _filesClient.Authenticate(Owner);
        (await SetKeyState("disable", scene.RecoveryKeyId)).Status.Should().Be(200);

        (await DeleteOwnAs(scene.Member, fileId)).Should().Be(409);

        (await StoredKeys(fileId, scene.Member.Id)).Should().Equal("member-key");
    }

    [Fact]
    public async Task AnotherHolderWithANewKeyPair_Is409_UntilAKeyForThatPairIsStored()
    {
        var (scene, fileId) = await FileOfTwoHolders();
        await _filesClient.Authenticate(scene.RoomOwner);
        await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);
        var newPair = Guid.NewGuid();
        await SetFakeKeys(newPair, "new");

        (await DeleteOwnAs(scene.Member, fileId)).Should().Be(409);
        (await StoredKeys(fileId, scene.Member.Id)).Should().Equal("member-key");

        await _filesClient.Authenticate(scene.RoomOwner);
        (await WriteFileKeys(fileId, (scene.RoomOwner.Id, newPair, "new-key"))).Status.Should().Be(200);
        (await StoredKeys(fileId, scene.RoomOwner.Id)).Should().Equal("new-key");
        (await DeleteOwnAs(scene.Member, fileId)).Should().Be(204);
        (await StoredKeys(fileId, scene.Member.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task AnotherHolderWhoMayOnlyRead_Is204_AndTheyIssueTheKeyOnceTheirRoleIsRaised()
    {
        var (scene, fileId) = await FileOfTwoHolders();
        await _filesClient.Authenticate(scene.RoomOwner);
        await InviteToRoom(scene.RoomId, scene.Member, FileShare.Read);

        (await DeleteOwnAs(scene.RoomOwner, fileId)).Should().Be(204);
        (await StoredKeys(fileId, scene.RoomOwner.Id)).Should().BeEmpty();

        await _filesClient.Authenticate(scene.Member);
        (await WriteFileKeys(fileId, (scene.RoomOwner.Id, Guid.Empty, "issued-again"))).Status.Should().Be(403);

        await _filesClient.Authenticate(scene.RoomOwner);
        await InviteToRoom(scene.RoomId, scene.Member, FileShare.ContentCreator);
        await _filesClient.Authenticate(scene.Member);
        (await WriteFileKeys(fileId, (scene.RoomOwner.Id, Guid.Empty, "issued-again"))).Status.Should().Be(200);
        (await StoredKeys(fileId, scene.RoomOwner.Id)).Should().Equal("issued-again");
    }

    [Fact]
    public async Task AnotherHolderWhoseKeySetCannotBeRead_Is409_AndTheKeyStays()
    {
        var (scene, fileId) = await FileOfTwoHolders();
        await ExecuteSql($"UPDATE account_links SET profile = 'Id→{scene.RoomOwner.Id}·APr→e2e·N→not a key set' WHERE id = '{scene.RoomOwner.Id}' AND provider = 'e2e';");

        (await DeleteOwnAs(scene.Member, fileId)).Should().Be(409);

        (await StoredKeys(fileId, scene.Member.Id)).Should().Equal("member-key");
    }

    /// <summary>
    /// Disabling an account deletes its file keys. Here a trigger refuses that deletion, so the disabled account still
    /// holds its key. The trigger names one file and one user, so parallel tests are not touched.
    /// </summary>
    [Fact]
    public async Task AnotherHolderWhoIsDisabled_Is409_UntilTheyAreActiveAgain()
    {
        var (scene, fileId) = await FileOfTwoHolders();
        var trigger = $"test_keep_disabled_key_{fileId}";
        await ExecuteSql($"""
            CREATE TRIGGER {trigger} BEFORE DELETE ON files_file_keys FOR EACH ROW
            BEGIN
                IF OLD.tenant_id = {TenantId} AND OLD.file_id = {fileId} AND OLD.user_id = '{scene.Member.Id}' THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'store failure of the test';
                END IF;
            END
            """);
        try
        {
            await ChangeStatus(scene.Member, EmployeeStatus.Terminated);

            (await DeleteOwnAs(scene.RoomOwner, fileId)).Should().Be(409);
            (await StoredKeys(fileId, scene.RoomOwner.Id)).Should().Equal("owner-key");
            (await StoredKeys(fileId, scene.Member.Id)).Should().Equal(["member-key"], "the disabled account still holds its key");

            await ChangeStatus(scene.Member, EmployeeStatus.Active);

            (await DeleteOwnAs(scene.RoomOwner, fileId)).Should().Be(204);
            (await StoredKeys(fileId, scene.RoomOwner.Id)).Should().BeEmpty();
        }
        finally
        {
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }
    }

    [Fact]
    public async Task ALinkAlone_Is409_AndTheKeyStays()
    {
        var scene = await RecoveryRoomOfAnother(withRecoveryKey: false);
        var fileId = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: false);
        var linkId = await RoomLink(scene.RoomId);
        (await WriteFileKeys(fileId, (linkId, "link-wrap"))).Status.Should().Be(200);
        (await StoredKeys(fileId, linkId)).Should().ContainSingle("the link holds a wrap of the file");

        (await DeleteOwnAs(scene.Member, fileId)).Should().Be(409);

        (await StoredKeys(fileId, scene.Member.Id)).Should().Equal("member-key");
    }

    /// <summary>
    /// The deletion of the first holder is held in the store by a trigger while the second one calls. The trigger names one
    /// file, so parallel tests are not touched.
    /// </summary>
    [Fact]
    public async Task TwoHoldersAtOnce_OneIs204_TheOther409_AndOneKeyStays()
    {
        var (scene, fileId) = await FileOfTwoHolders();
        var trigger = $"test_hold_own_key_{fileId}";
        var marker = $"test_own_key_deletion_started_{fileId}";
        await ExecuteSql($"""
            CREATE TRIGGER {trigger} BEFORE DELETE ON files_file_keys FOR EACH ROW
            BEGIN
                IF OLD.tenant_id = {TenantId} AND OLD.file_id = {fileId} THEN
                    DO GET_LOCK('{marker}', 0);
                    DO SLEEP(4);
                    DO RELEASE_LOCK('{marker}');
                END IF;
            END
            """);
        try
        {
            // The request takes the caller's sign-in when it is sent, so the shared client can change it afterwards.
            var first = DeleteOwnAs(scene.Member, fileId);
            await SaveStarted(marker);

            (await DeleteOwnAs(scene.RoomOwner, fileId)).Should().Be(409);
            (await first).Should().Be(204);
        }
        finally
        {
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }

        (await StoredKeys(fileId, scene.Member.Id)).Should().BeEmpty();
        (await StoredKeys(fileId, scene.RoomOwner.Id)).Should().Equal("owner-key");
    }

    /// <summary>A file without a wrap that the member and the owner of the room hold a key of, each for a key pair they have.</summary>
    private async Task<(RecoveryScene Scene, int FileId)> FileOfTwoHolders()
    {
        var scene = await RecoveryRoomOfAnother(withRecoveryKey: false);
        var fileId = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: false);
        (await WriteFileKeys(fileId, (scene.RoomOwner.Id, Guid.Empty, "owner-key"))).Status.Should().Be(200);
        (await StoredKeys(fileId, scene.RoomOwner.Id)).Should().Equal("owner-key");

        return (scene, fileId);
    }

    /// <summary>An external link of the room with key material, made by the current caller; returns its id.</summary>
    private async Task<Guid> RoomLink(int roomId)
    {
        static string Bytes(int count) => Convert.ToBase64String(RandomNumberGenerator.GetBytes(count));

        var link = (await _roomsApi.SetRoomLinkAsync(roomId, new RoomLinkRequest
        {
            Access = FileShare.Read,
            Title = "Private link",
            LinkType = LinkType.External,
            LinkPublicKey = Bytes(32),
            LinkPrivateKeyEnc = Bytes(96),
            LinkProofHash = Bytes(32),
            PasswordRequired = true
        }, TestContext.Current.CancellationToken)).Response;

        return link.SharedLink.Id;
    }

    private async Task ChangeStatus(User user, EmployeeStatus status)
    {
        await _peopleClient.Authenticate(Owner);
        await _userStatusApi.UpdateUserStatusAsync(status, new UpdateMembersRequestDto([user.Id], resendAll: false), TestContext.Current.CancellationToken);
    }

    // The route is not in the published SDK yet.
    private async Task<int> DeleteOwnAs(User user, int fileId)
    {
        await _filesClient.Authenticate(user);
        using var response = await _filesClient.DeleteAsync($"api/2.0/files/{fileId}/access/own", TestContext.Current.CancellationToken);

        return (int)response.StatusCode;
    }
}
