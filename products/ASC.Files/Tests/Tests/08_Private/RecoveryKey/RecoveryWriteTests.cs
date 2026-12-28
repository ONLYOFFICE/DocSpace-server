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
/// <c>setRecoveryAccess</c> stores the file keys a recovery administrator wrote for the user, one per file, and answers
/// each file in the order sent.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
[Collection(nameof(HeldFileKeysCollection))]
public class RecoveryWriteTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task KeysWritten_AreReadByTheUser_AndTheFilesNeedNoRecovery()
    {
        var scene = await RecoveryRoomOfAnother();
        var first = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        var second = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);

        await _filesClient.Authenticate(Owner);
        var (status, items) = await RecoveryWrite(scene.Member.Id, scene.RoomId, (second, scene.MemberKeyId, "restored-2"), (first, scene.MemberKeyId, "restored-1"));

        status.Should().Be(200);
        items.Should().Equal((second, null), (first, null));
        (await RecoveryFiles(scene.Member.Id, scene.RoomId)).FileIds.Should().BeEmpty();

        await _filesClient.Authenticate(scene.Member);
        (await OwnFileKeyPairs(first)).Should().Equal((scene.MemberKeyId, "restored-1"));
        (await OwnFileKeyPairs(second)).Should().Equal((scene.MemberKeyId, "restored-2"));
    }

    [Fact]
    public async Task AFormerPublicKeyId_RefusesItsItemAlone()
    {
        var scene = await RecoveryRoomOfAnother();
        var first = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        var second = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);

        await _filesClient.Authenticate(scene.Member);
        await _privacyRoomApi.DeleteKeysAsync(scene.MemberKeyId, TestContext.Current.CancellationToken);

        var newKeyId = (await SetFakeKeys(Guid.NewGuid(), "member-new")).Id;

        await _filesClient.Authenticate(Owner);
        var (_, items) = await RecoveryWrite(scene.Member.Id, scene.RoomId, (first, scene.MemberKeyId, "former"), (second, newKeyId, "current"));

        items.Should().Equal((first, 400), (second, null));
        (await RecoveryFiles(scene.Member.Id, scene.RoomId)).FileIds.Should().Equal(first);
    }

    [Fact]
    public async Task AFileOfAnotherRoom_Is404_AndAFileThatNeedsNoRecovery_409_WithTheStoredKeyKept()
    {
        var scene = await RecoveryRoomOfAnother();
        var held = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);
        var otherRoomId = (await CreatePrivateRoom("Autotest Other " + Guid.NewGuid().ToString("N")[..6], RoomType.CustomRoom)).Id;
        await InviteToRoom(otherRoomId, scene.Member, FileShare.ContentCreator);
        var ofAnotherRoom = await FileToRecover(scene, otherRoomId, memberKeyId: null, wrapped: true);

        await _filesClient.Authenticate(Owner);
        var (_, items) = await RecoveryWrite(scene.Member.Id, scene.RoomId, (ofAnotherRoom, scene.MemberKeyId, "x"), (held, scene.MemberKeyId, "x"));

        items.Should().Equal((ofAnotherRoom, 404), (held, 409));
        await _filesClient.Authenticate(scene.Member);
        (await OwnFileKeyPairs(held)).Should().Equal((scene.MemberKeyId, "member-key"));
    }

    [Fact]
    public async Task AFileWithoutAWrap_Is404_AndTheEventNamesTheOtherFileAlone()
    {
        var scene = await RecoveryRoomOfAnother();
        var wrapped = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        var unwrapped = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: false);

        await _filesClient.Authenticate(Owner);
        var (_, items) = await RecoveryWrite(scene.Member.Id, scene.RoomId, (wrapped, scene.MemberKeyId, "restored"), (unwrapped, scene.MemberKeyId, "x"));

        items.Should().Equal((wrapped, null), (unwrapped, 404));
        (await AuditRows(5180)).Should().ContainSingle().Which.Description.Should().Contain($"1 ({wrapped})");
        await _filesClient.Authenticate(scene.Member);
        (await OwnFileKeyPairs(unwrapped)).Should().BeEmpty();
    }

    [Fact]
    public async Task AKeyOf4096Characters_IsStored_And4097Is400()
    {
        var scene = await RecoveryRoomOfAnother();
        var first = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        var second = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);

        await _filesClient.Authenticate(Owner);
        var (_, items) = await RecoveryWrite(scene.Member.Id, scene.RoomId, (first, scene.MemberKeyId, new string('k', 4096)), (second, scene.MemberKeyId, new string('k', 4097)));

        items.Should().Equal((first, null), (second, 400));
    }

    [Fact]
    public async Task ARepeatedCall_Is409ForEveryItem_AndKeepsTheKeys()
    {
        var scene = await RecoveryRoomOfAnother();
        var first = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        var second = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        (int, Guid, string)[] list = [(first, scene.MemberKeyId, "restored-1"), (second, scene.MemberKeyId, "restored-2")];

        await _filesClient.Authenticate(Owner);
        (await RecoveryWrite(scene.Member.Id, scene.RoomId, list)).Items.Should().Equal((first, null), (second, null));
        (await RecoveryWrite(scene.Member.Id, scene.RoomId, [(first, scene.MemberKeyId, "again"), list[1]])).Items.Should().Equal((first, 409), (second, 409));

        await _filesClient.Authenticate(scene.Member);
        (await OwnFileKeyPairs(first)).Should().Equal((scene.MemberKeyId, "restored-1"));
    }

    [Fact]
    public async Task Anonymous_Gets401()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        await _filesClient.Authenticate(null);

        (await RecoveryWrite(scene.Member.Id, scene.RoomId, (fileId, scene.MemberKeyId, "k1"))).Status.Should().Be(401);
        (await StoredKeys(fileId, scene.Member.Id)).Should().BeEmpty();
    }

    /// <summary>
    /// A trigger of the test database holds the insert of the member's file key on a named lock of the database server that
    /// the test owns, so the member leaves the room after the item was checked and before its key is stored. The trigger
    /// and the locks name one portal; the trigger is dropped after the test. A link of the room the write comes on keeps
    /// nothing for the member.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task AUserRemovedOrDisabledDuringTheCall_KeepsNoKey_AndNothingIsRecorded(bool disabled, bool onLink)
    {
        const int accessRestored = 5180;
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        var link = onLink ? await OpenedRoomLink(scene) : null;
        var trigger = $"test_hold_recovered_key_{TenantId}";
        var marker = $"test_recovered_key_started_{TenantId}";
        var gate = $"test_recovered_key_gate_{TenantId}";
        await using var socket = await ConnectSocket(scene.RoomOwner);
        await socket.SubscribeAsync(true, TestContext.Current.CancellationToken, $"DIR-{scene.RoomId}");
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT GET_LOCK('{gate}', 0);";
        Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture).Should().Be(1);
        await ExecuteSql($"""
            CREATE TRIGGER {trigger} BEFORE INSERT ON files_file_keys FOR EACH ROW
            BEGIN
                IF NEW.tenant_id = {TenantId} AND NEW.user_id = '{scene.Member.Id}' THEN
                    DO GET_LOCK('{marker}', 0);
                    DO GET_LOCK('{gate}', 20);
                    DO RELEASE_LOCK('{gate}');
                    DO RELEASE_LOCK('{marker}');
                END IF;
            END
            """);
        try
        {
            await _filesClient.Authenticate(Owner);
            if (link != null)
            {
                PutOnLink(link);
            }

            // The request takes the headers of the client when it starts.
            var write = RecoveryWrite(scene.Member.Id, scene.RoomId, (fileId, scene.MemberKeyId, "restored"));
            TakeOffLink();
            await SaveStarted(marker);

            if (disabled)
            {
                await TerminateUser(scene.Member);
            }
            else
            {
                await _filesClient.Authenticate(scene.RoomOwner);
                await InviteToRoom(scene.RoomId, scene.Member, FileShare.None);
            }

            command.CommandText = $"SELECT RELEASE_LOCK('{gate}');";
            await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);

            var (status, items) = await write;
            status.Should().Be(200);
            items.Should().Equal((fileId, 403));
            (await StoredKeys(fileId, scene.Member.Id)).Should().BeEmpty();
            (await AuditRecordsOf(accessRestored)).Should().Be(0);
            await socket.WaitForAsync("s:change-room-file-keys", p => p.GetProperty("id").GetInt32() == scene.RoomId, cancellationToken: TestContext.Current.CancellationToken);
        }
        finally
        {
            command.CommandText = $"SELECT RELEASE_LOCK('{gate}');";
            await command.ExecuteScalarAsync(CancellationToken.None);
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }
    }
}
